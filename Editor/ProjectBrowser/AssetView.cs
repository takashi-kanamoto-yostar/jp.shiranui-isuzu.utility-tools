using System;
using System.Collections.Generic;
using System.Linq;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

using IsuzuUtilityTools.Shared.Clipboard;
using IsuzuUtilityTools.Shared.Selection;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// Right-hand asset view supporting three layout modes (Tiles / List / Details).
    /// Selection is delegated to <see cref="SelectionAlgorithm"/> so click semantics
    /// match the official Project Browser. Cut/Copy state is mirrored from
    /// <see cref="IsuzuAssetClipboard"/> with a 50% alpha fade on row visuals.
    /// </summary>
    internal sealed class AssetView : VisualElement
    {
        private const int ModeTiles = 0;
        private const int ModeList = 1;
        private const int ModeMultiColumn = 2;
        private const float TilePadding = 8f;     // タイル内の左右パディング合計 (USS の tile-padding × 2)
        private const float TileMargin = 6f;      // タイル外側マージン合計 (USS の tile-margin × 2)
        private const float TileInfoHeight = 28f; // 情報セクション (Name + Type タグ + パディング)
        private const float ListRowHeight = 22f;
        private const float MinThumbnailScale = 32f;
        private const float MaxThumbnailScale = 128f;
        private const int PingHighlightMilliseconds = 1000;

        private readonly ProjectBrowserWindow window;
        private readonly List<AssetEntry> entries = new();
        private readonly HashSet<string> selectedGuids = new();
        private readonly HashSet<string> pingedGuids = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> pingVersions = new(StringComparer.Ordinal);

        private ListView listView;
        private MultiColumnListView multiColumnListView;
        private int currentColumns = 1;
        private int currentMode;
        private int sortDirection; // 0 = none, 1 = asc, -1 = desc
        private string sortColumnName;
        private string multiColumnSignature;
        private int pingVersion;

        internal int EntryCount => this.entries.Count;
        internal IReadOnlyList<AssetEntry> Entries => this.entries;
        internal IReadOnlyCollection<string> SelectedGuids => this.selectedGuids;

        /// <summary>
        /// FR-1.10 / FR-11.4: 直近クリック行の GUID。実体は <see cref="ViewState.LastClickedInstanceID"/>
        /// (Domain Reload を跨いで [SerializeField] で永続化される) から復元する。
        /// </summary>
        private string LastClickedGuid
        {
            get
            {
                var instanceID = this.window?.State?.LastClickedInstanceID ?? 0;
                if (instanceID == 0)
                {
                    return null;
                }
                var path = AssetDatabase.GetAssetPath(instanceID);
                if (string.IsNullOrEmpty(path))
                {
                    return null;
                }
                var guid = AssetDatabase.AssetPathToGUID(path);
                return string.IsNullOrEmpty(guid) ? null : guid;
            }
            set
            {
                if (this.window?.State == null)
                {
                    return;
                }
                if (string.IsNullOrEmpty(value))
                {
                    this.window.State.LastClickedInstanceID = 0;
                    return;
                }
                this.window.State.LastClickedInstanceID = ResolveInstanceID(value);
            }
        }

        private static int ResolveInstanceID(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return 0;
            }
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path))
            {
                return 0;
            }
            // AssetDatabase.GetMainAssetInstanceID は internal なので LoadMainAssetAtPath 経由で取得。
            var obj = AssetDatabase.LoadMainAssetAtPath(path);
            return obj != null ? obj.GetInstanceID() : 0;
        }

        internal event Action<List<string>> OnSelectionChanged;

        internal AssetView(ProjectBrowserWindow window)
        {
            this.window = window;
            this.style.flexGrow = 1;
            this.style.flexDirection = FlexDirection.Column;

            this.currentMode = window != null ? window.State.ViewMode : ModeTiles;

            this.BuildListView();

            this.RegisterCallback<GeometryChangedEvent>(this.HandleGeometryChanged);
            this.RegisterCallback<WheelEvent>(this.HandleWheel);
            this.focusable = true;
            // FR-2.5 / 設計 §4.4: コマンド経路は ProjectBrowserWindow.HandleProjectCommandKeyDown
            //   → ProjectBrowserExecuteCommands.Handle に一本化。AssetView は矢印ナビゲーション
            //     と空エリアクリックのみ自前で扱う。
            this.RegisterCallback<KeyDownEvent>(this.HandleKeyDown);
            this.RegisterCallback<MouseDownEvent>(this.HandleEmptyAreaMouseDown);
        }

        private void HandleEmptyAreaMouseDown(MouseDownEvent evt)
        {
            // 右クリックで何も選択されていない場合 → 空エリア用コンテキストメニュー (Create 等)
            if (evt.button != 1)
            {
                return;
            }

            // クリックされた element がタイルや行であれば、それらが先に処理する (Stop されない場合のみここに来る)
            if (this.selectedGuids.Count > 0)
            {
                return;
            }

            var rect = new Rect(evt.mousePosition.x, evt.mousePosition.y, 0f, 0f);
            ContextMenuController.Show(rect, new List<string>(), this.window);
            evt.StopPropagation();
        }

        internal void SetEntries(IReadOnlyList<AssetEntry> source)
        {
            this.entries.Clear();
            if (source != null)
            {
                this.entries.AddRange(source);
            }

            // 選択削除のフォローアップ
            var existingGuids = new HashSet<string>(this.entries.Select(e => e.Guid));
            this.selectedGuids.RemoveWhere(g => !existingGuids.Contains(g));
            this.pingedGuids.RemoveWhere(g => !existingGuids.Contains(g));
            foreach (var guid in this.pingVersions.Keys.Where(g => !existingGuids.Contains(g)).ToList())
            {
                this.pingVersions.Remove(guid);
            }

            this.RebuildItems();
            this.NotifySelectionChanged();
        }

        internal void SetViewMode(int mode)
        {
            mode = Mathf.Clamp(mode, ModeTiles, ModeMultiColumn);
            if (mode == this.currentMode)
            {
                return;
            }

            this.currentMode = mode;
            if (this.window != null)
            {
                this.window.State.ViewMode = mode;
            }

            this.BuildListView();
            this.RebuildItems();
        }

        private void BuildListView()
        {
            // 既存ビューを撤去
            if (this.listView != null && this.Contains(this.listView))
            {
                this.Remove(this.listView);
            }
            if (this.multiColumnListView != null && this.Contains(this.multiColumnListView))
            {
                this.Remove(this.multiColumnListView);
            }
            this.listView = null;
            this.multiColumnListView = null;

            if (this.currentMode == ModeTiles)
            {
                this.BuildTilesListView();
            }
            else if (this.currentMode == ModeList)
            {
                this.BuildMultiColumnView(AssetColumns.ListDefaults);
            }
            else
            {
                this.BuildMultiColumnView(this.BuildDetailsColumnIds());
            }
        }

        private void BuildTilesListView()
        {
            this.listView = new ListView
            {
                fixedItemHeight = this.GetTileRowHeight(),
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
                selectionType = SelectionType.None,
                showBorder = false,
                style = { flexGrow = 1 },
                makeItem = this.MakeTileRow,
                bindItem = this.BindTileRow,
                unbindItem = this.UnbindTileRow,
            };
            this.Add(this.listView);
        }

        private void BuildMultiColumnView(string[] columnIds)
        {
            this.multiColumnSignature = GetColumnSignature(columnIds);

            var columns = new Columns();
            foreach (var id in columnIds)
            {
                var col = this.CreateColumn(id);
                if (col != null)
                {
                    columns.Add(col);
                }
            }

            this.multiColumnListView = new MultiColumnListView(columns)
            {
                fixedItemHeight = ListRowHeight,
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
                selectionType = SelectionType.Multiple,
                showBorder = false,
                showAlternatingRowBackgrounds = AlternatingRowBackground.None,
                sortingMode = ColumnSortingMode.Custom,
                style = { flexGrow = 1 },
            };

            this.multiColumnListView.AddToClassList("isuzu-pb-multicolumn");
            this.multiColumnListView.columnSortingChanged += this.OnSortingChanged;
            this.multiColumnListView.selectionChanged += this.OnMultiColumnSelectionChanged;

            // ダブルクリック/右クリック処理を行レベルで実装 (左クリック選択は Unity 標準に委ねる)
            this.multiColumnListView.RegisterCallback<MouseDownEvent>(this.HandleMultiColumnMouseDown);

            this.Add(this.multiColumnListView);
        }

        private void EnsureDetailsColumns()
        {
            if (this.currentMode != ModeMultiColumn)
            {
                return;
            }

            var columnIds = this.BuildDetailsColumnIds();
            var signature = GetColumnSignature(columnIds);
            if (signature == this.multiColumnSignature && this.multiColumnListView != null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(this.sortColumnName) && !columnIds.Contains(this.sortColumnName))
            {
                this.sortColumnName = null;
                this.sortDirection = 0;
            }

            if (this.multiColumnListView != null && this.Contains(this.multiColumnListView))
            {
                this.Remove(this.multiColumnListView);
            }

            this.multiColumnListView = null;
            this.BuildMultiColumnView(columnIds);
        }

        private string[] BuildDetailsColumnIds()
        {
            var result = new List<string>
            {
                AssetColumns.Icon,
                AssetColumns.Name,
                AssetColumns.Type,
            };

            if (this.entries.Any(e => !string.IsNullOrEmpty(GetFolderCommentText(e))))
            {
                AddColumn(result, AssetColumns.Comment);
            }

            if (this.entries.Any(e => !string.IsNullOrEmpty(e.Extension)))
            {
                AddColumn(result, AssetColumns.Extension);
            }

            var hasTexture = this.entries.Any(IsTextureAsset);
            var hasAudio = this.entries.Any(IsAudioAsset);
            var hasVideo = this.entries.Any(IsVideoAsset);
            var hasAnimation = this.entries.Any(IsAnimationAsset);
            var hasMeshOrModel = this.entries.Any(IsMeshOrModelAsset);
            var hasMaterial = this.entries.Any(IsMaterialAsset);
            var hasShader = this.entries.Any(IsShaderAsset);
            var hasPrefab = this.entries.Any(IsPrefabAsset);
            var hasScript = this.entries.Any(IsScriptAsset);

            if (hasTexture || hasVideo)
            {
                AddColumn(result, AssetColumns.Resolution);
            }

            if (hasTexture || hasAudio)
            {
                AddColumn(result, AssetColumns.Format);
            }

            if (hasTexture)
            {
                AddColumn(result, AssetColumns.ColorSpace);
            }

            if (hasAudio || hasVideo || hasAnimation)
            {
                AddColumn(result, AssetColumns.Duration);
            }

            if (hasVideo || hasAnimation)
            {
                AddColumn(result, AssetColumns.FrameRate);
            }

            if (hasAudio)
            {
                AddColumn(result, AssetColumns.Channels);
                AddColumn(result, AssetColumns.SampleRate);
            }

            if (hasMeshOrModel)
            {
                AddColumn(result, AssetColumns.Vertices);
                AddColumn(result, AssetColumns.Triangles);
            }

            if (hasMaterial || hasShader)
            {
                AddColumn(result, AssetColumns.Shader);
            }

            if (hasMaterial)
            {
                AddColumn(result, AssetColumns.RenderQueue);
            }

            if (hasPrefab)
            {
                AddColumn(result, AssetColumns.Objects);
                AddColumn(result, AssetColumns.Components);
            }

            if (hasScript)
            {
                AddColumn(result, AssetColumns.ScriptClass);
            }

            AddColumn(result, AssetColumns.Size);
            AddColumn(result, AssetColumns.Modified);
            AddColumn(result, AssetColumns.Created);

            if (this.HasMultipleDirectories())
            {
                AddColumn(result, AssetColumns.Directory);
            }

            return result.ToArray();
        }

        private bool HasMultipleDirectories()
        {
            string first = null;
            foreach (var entry in this.entries)
            {
                var directory = AssetEntryFormatter.DirectoryPath(entry.Path);
                if (first == null)
                {
                    first = directory;
                    continue;
                }

                if (!string.Equals(first, directory, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddColumn(List<string> columns, string column)
        {
            if (!columns.Contains(column))
            {
                columns.Add(column);
            }
        }

        private static string GetColumnSignature(IReadOnlyList<string> columnIds)
        {
            return columnIds == null ? string.Empty : string.Join("|", columnIds);
        }

        private static string GetFolderCommentText(AssetEntry entry)
        {
            if (entry == null || !entry.IsFolder)
            {
                return string.Empty;
            }

            return ProjectBrowserSettings.Instance.GetFolderComment(entry.Guid)?.DisplayText ?? string.Empty;
        }

        private static bool IsTextureAsset(AssetEntry entry)
        {
            return TypeNameContains(entry, "Texture") || HasExtension(entry, ".png", ".jpg", ".jpeg", ".tga", ".psd", ".tif", ".tiff", ".bmp", ".exr", ".hdr");
        }

        private static bool IsAudioAsset(AssetEntry entry)
        {
            return TypeNameContains(entry, "AudioClip") || HasExtension(entry, ".wav", ".mp3", ".ogg", ".aiff", ".aif", ".mod", ".it", ".s3m", ".xm");
        }

        private static bool IsVideoAsset(AssetEntry entry)
        {
            return TypeNameContains(entry, "VideoClip") || HasExtension(entry, ".mp4", ".mov", ".webm", ".avi", ".asf", ".wmv", ".m4v", ".mpg", ".mpeg");
        }

        private static bool IsAnimationAsset(AssetEntry entry)
        {
            return TypeNameContains(entry, "AnimationClip") || HasExtension(entry, ".anim");
        }

        private static bool IsMeshOrModelAsset(AssetEntry entry)
        {
            return TypeNameContains(entry, "Mesh") || HasExtension(entry, ".fbx", ".obj", ".blend", ".dae", ".3ds", ".max", ".ma", ".mb");
        }

        private static bool IsMaterialAsset(AssetEntry entry)
        {
            return TypeNameEquals(entry, "UnityEngine.Material") || HasExtension(entry, ".mat");
        }

        private static bool IsShaderAsset(AssetEntry entry)
        {
            return TypeNameContains(entry, "Shader") || HasExtension(entry, ".shader", ".compute", ".shadergraph");
        }

        private static bool IsPrefabAsset(AssetEntry entry)
        {
            return HasExtension(entry, ".prefab") || (TypeNameEquals(entry, "UnityEngine.GameObject") && !IsMeshOrModelAsset(entry));
        }

        private static bool IsScriptAsset(AssetEntry entry)
        {
            return TypeNameContains(entry, "MonoScript") || HasExtension(entry, ".cs", ".asmdef");
        }

        private static bool TypeNameContains(AssetEntry entry, string value)
        {
            return entry != null && !string.IsNullOrEmpty(entry.TypeName) &&
                entry.TypeName.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool TypeNameEquals(AssetEntry entry, string value)
        {
            return entry != null && string.Equals(entry.TypeName, value, StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasExtension(AssetEntry entry, params string[] extensions)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Extension))
            {
                return false;
            }

            foreach (var extension in extensions)
            {
                if (string.Equals(entry.Extension, extension, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private Column CreateColumn(string id)
        {
            switch (id)
            {
                case AssetColumns.Icon:
                    return new Column
                    {
                        name = AssetColumns.Icon,
                        title = string.Empty,
                        width = 22, minWidth = 22, maxWidth = 22,
                        resizable = false, sortable = false,
                        makeCell = () =>
                        {
                            var icon = new VisualElement();
                            icon.AddToClassList("isuzu-pb-multicolumn-cell");
                            icon.AddToClassList("isuzu-pb-multicolumn-cell--icon");
                            icon.style.width = 16; icon.style.height = 16;
                            icon.style.alignSelf = Align.Center;
                            return icon;
                        },
                        bindCell = (e, idx) =>
                        {
                            if (idx < 0 || idx >= this.entries.Count)
                            {
                                e.userData = null;
                                this.ApplyMultiColumnCellSelection(e, null);
                                e.style.backgroundImage = new StyleBackground();
                                return;
                            }

                            var entry = this.entries[idx];
                            e.userData = entry.Guid;
                            this.ApplyMultiColumnCellSelection(e, entry.Guid);

                            // フォルダはゴールド tint、他は通常
                            e.style.unityBackgroundImageTintColor = entry.IsFolder
                                ? (StyleColor)new Color(0.91f, 0.63f, 0.19f)
                                : (StyleColor)Color.white;

                            // 即時: キャッシュ or ミニアイコン
                            var initial = ThumbnailCache.GetCachedOrMini(entry.Guid);
                            e.style.backgroundImage = initial != null
                                ? Background.FromTexture2D(initial)
                                : new StyleBackground();

                            // 非同期: 実プレビューが取れたら更新 (currentGuid ガード付き)
                            var requestedGuid = entry.Guid;
                            ThumbnailCache.RequestPreview(requestedGuid, (g, tex) =>
                            {
                                if ((e.userData as string) != g || tex == null) return;
                                e.style.backgroundImage = Background.FromTexture2D(tex);
                            });
                        },
                    };
                case AssetColumns.Name:
                    return new Column
                    {
                        name = AssetColumns.Name, title = "Name",
                        width = 260, minWidth = 80,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__name"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.Name),
                    };
                case AssetColumns.Type:
                    return new Column
                    {
                        name = AssetColumns.Type, title = "Type",
                        width = 140, minWidth = 60,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__type"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.ShortTypeName(en.TypeName)),
                    };
                case AssetColumns.Comment:
                    return new Column
                    {
                        name = AssetColumns.Comment, title = "Comment",
                        width = 180, minWidth = 80,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__comment"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, GetFolderCommentText),
                    };
                case AssetColumns.FullType:
                    return new Column
                    {
                        name = AssetColumns.FullType, title = "Full Type",
                        width = 240, minWidth = 100,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__full-type"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.TypeName),
                    };
                case AssetColumns.Size:
                    return new Column
                    {
                        name = AssetColumns.Size, title = "Size",
                        width = 80, minWidth = 50,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__size");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => en.IsFolder ? string.Empty : AssetEntryFormatter.FormatSize(en.Size)),
                    };
                case AssetColumns.Resolution:
                    return new Column
                    {
                        name = AssetColumns.Resolution, title = "Resolution",
                        width = 100, minWidth = 70,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__resolution"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.Resolution, true),
                    };
                case AssetColumns.Format:
                    return new Column
                    {
                        name = AssetColumns.Format, title = "Format",
                        width = 120, minWidth = 70,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__format"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.Format, true),
                    };
                case AssetColumns.ColorSpace:
                    return new Column
                    {
                        name = AssetColumns.ColorSpace, title = "sRGB",
                        width = 70, minWidth = 50,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__color-space"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.ColorSpace, true),
                    };
                case AssetColumns.Duration:
                    return new Column
                    {
                        name = AssetColumns.Duration, title = "Length",
                        width = 70, minWidth = 50,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__duration");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatDuration(en.DurationSeconds), true),
                    };
                case AssetColumns.FrameRate:
                    return new Column
                    {
                        name = AssetColumns.FrameRate, title = "FPS",
                        width = 60, minWidth = 45,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__frame-rate");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatFrameRate(en.FrameRate), true),
                    };
                case AssetColumns.Channels:
                    return new Column
                    {
                        name = AssetColumns.Channels, title = "Ch",
                        width = 44, minWidth = 36,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__channels");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatPositiveInt(en.Channels), true),
                    };
                case AssetColumns.SampleRate:
                    return new Column
                    {
                        name = AssetColumns.SampleRate, title = "Rate",
                        width = 70, minWidth = 50,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__sample-rate");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatSampleRate(en.SampleRate), true),
                    };
                case AssetColumns.Vertices:
                    return new Column
                    {
                        name = AssetColumns.Vertices, title = "Verts",
                        width = 70, minWidth = 50,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__vertices");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatPositiveInt(en.VertexCount), true),
                    };
                case AssetColumns.Triangles:
                    return new Column
                    {
                        name = AssetColumns.Triangles, title = "Tris",
                        width = 70, minWidth = 50,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__triangles");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatPositiveInt(en.TriangleCount), true),
                    };
                case AssetColumns.Shader:
                    return new Column
                    {
                        name = AssetColumns.Shader, title = "Shader",
                        width = 180, minWidth = 80,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__shader"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.ShaderName, true),
                    };
                case AssetColumns.RenderQueue:
                    return new Column
                    {
                        name = AssetColumns.RenderQueue, title = "Queue",
                        width = 62, minWidth = 45,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__render-queue");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatPositiveInt(en.RenderQueue), true),
                    };
                case AssetColumns.Objects:
                    return new Column
                    {
                        name = AssetColumns.Objects, title = "Objects",
                        width = 70, minWidth = 50,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__objects");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatPositiveInt(en.ObjectCount), true),
                    };
                case AssetColumns.Components:
                    return new Column
                    {
                        name = AssetColumns.Components, title = "Comps",
                        width = 70, minWidth = 50,
                        resizable = true, sortable = true,
                        makeCell = () =>
                        {
                            var lbl = MakeTextCell("isuzu-pb-multicolumn-cell__components");
                            lbl.style.unityTextAlign = TextAnchor.MiddleRight;
                            return lbl;
                        },
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatPositiveInt(en.ComponentCount), true),
                    };
                case AssetColumns.ScriptClass:
                    return new Column
                    {
                        name = AssetColumns.ScriptClass, title = "Script Class",
                        width = 180, minWidth = 80,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__script-class"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.ScriptClass, true),
                    };
                case AssetColumns.Modified:
                    return new Column
                    {
                        name = AssetColumns.Modified, title = "Modified",
                        width = 140, minWidth = 80,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__modified"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatModified(en.LastModifiedTicks)),
                    };
                case AssetColumns.Created:
                    return new Column
                    {
                        name = AssetColumns.Created, title = "Created",
                        width = 140, minWidth = 80,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__created"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.FormatCreated(en.CreatedTicks)),
                    };
                case AssetColumns.Directory:
                    return new Column
                    {
                        name = AssetColumns.Directory, title = "Folder",
                        width = 220, minWidth = 100,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__directory"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries,
                            en => AssetEntryFormatter.DirectoryPath(en.Path)),
                    };
                case AssetColumns.Path:
                    return new Column
                    {
                        name = AssetColumns.Path, title = "Path",
                        width = 320, minWidth = 100,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__path"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.Path),
                    };
                case AssetColumns.Extension:
                    return new Column
                    {
                        name = AssetColumns.Extension, title = "Ext",
                        width = 60, minWidth = 40,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__ext"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.Extension),
                    };
                case AssetColumns.Labels:
                    return new Column
                    {
                        name = AssetColumns.Labels, title = "Labels",
                        width = 160, minWidth = 80,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__labels"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.Labels, true),
                    };
                case AssetColumns.Bundle:
                    return new Column
                    {
                        name = AssetColumns.Bundle, title = "Bundle",
                        width = 160, minWidth = 80,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__bundle"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.AssetBundleName, true),
                    };
                case AssetColumns.Guid:
                    return new Column
                    {
                        name = AssetColumns.Guid, title = "GUID",
                        width = 220, minWidth = 80,
                        resizable = true, sortable = true,
                        makeCell = () => MakeTextCell("isuzu-pb-multicolumn-cell__guid"),
                        bindCell = (e, idx) => BindTextCell(e, idx, this.entries, en => en.Guid),
                    };
                default:
                    return null;
            }
        }

        private static Label MakeTextCell(string cssClass)
        {
            var lbl = new Label();
            lbl.AddToClassList("isuzu-pb-multicolumn-cell");
            if (!string.IsNullOrEmpty(cssClass))
            {
                lbl.AddToClassList(cssClass);
            }
            lbl.style.unityTextAlign = TextAnchor.MiddleLeft;
            lbl.style.overflow = Overflow.Hidden;
            lbl.style.textOverflow = TextOverflow.Ellipsis;
            return lbl;
        }

        private void BindTextCell(
            VisualElement e,
            int idx,
            IList<AssetEntry> source,
            System.Func<AssetEntry, string> getter,
            bool ensureRichMetadata = false)
        {
            if (e is not Label lbl)
            {
                return;
            }

            if (idx < 0 || idx >= source.Count)
            {
                lbl.text = string.Empty;
                e.userData = null;
                this.ApplyMultiColumnCellSelection(e, null);
                return;
            }

            var entry = source[idx];
            if (ensureRichMetadata)
            {
                ProjectBrowserDatabase.EnsureRichMetadata(entry);
            }

            lbl.text = getter(entry) ?? string.Empty;
            e.userData = entry.Guid;
            this.ApplyMultiColumnCellSelection(e, entry.Guid);
        }

        private void ApplyMultiColumnCellSelection(VisualElement cell, string guid)
        {
            if (cell == null)
            {
                return;
            }

            var selected = !string.IsNullOrEmpty(guid) && this.selectedGuids.Contains(guid);
            if (selected)
            {
                cell.AddToClassList("isuzu-pb-multicolumn-cell--selected");
            }
            else
            {
                cell.RemoveFromClassList("isuzu-pb-multicolumn-cell--selected");
            }

            var pinged = !string.IsNullOrEmpty(guid) && this.pingedGuids.Contains(guid);
            if (pinged)
            {
                cell.AddToClassList("isuzu-pb-multicolumn-cell--ping");
            }
            else
            {
                cell.RemoveFromClassList("isuzu-pb-multicolumn-cell--ping");
            }

            // Cut fade — 50% alpha on the cell when its source path sits on the cut clipboard.
            var cutPath = string.IsNullOrEmpty(guid)
                ? null
                : AssetDatabase.GUIDToAssetPath(guid);
            var cut = !string.IsNullOrEmpty(cutPath) && IsuzuAssetClipboard.IsCut(cutPath);
            cell.style.opacity = cut ? new StyleFloat(0.5f) : new StyleFloat(StyleKeyword.Null);
        }

        private void OnSortingChanged()
        {
            this.EnsureDetailsColumns();
            if (this.multiColumnListView == null)
            {
                return;
            }

            var sorted = this.multiColumnListView.sortedColumns.FirstOrDefault();
            if (sorted == null)
            {
                this.sortDirection = 0;
                this.sortColumnName = null;
                this.RebuildItems();
                return;
            }

            this.sortColumnName = sorted.columnName;
            this.sortDirection = sorted.direction == SortDirection.Ascending ? 1 : -1;
            this.ApplySort();
            this.multiColumnListView.RefreshItems();
        }

        private void ApplySort()
        {
            if (string.IsNullOrEmpty(this.sortColumnName) || this.sortDirection == 0)
            {
                return;
            }

            int Cmp<T>(T a, T b) where T : System.IComparable<T> => this.sortDirection * a.CompareTo(b);

            if (RequiresRichMetadataColumn(this.sortColumnName))
            {
                this.EnsureRichMetadataForEntries();
            }

            switch (this.sortColumnName)
            {
                case AssetColumns.Name:
                    this.entries.Sort((a, b) => Cmp(a.Name ?? string.Empty, b.Name ?? string.Empty));
                    break;
                case AssetColumns.Type:
                    this.entries.Sort((a, b) => Cmp(a.TypeName ?? string.Empty, b.TypeName ?? string.Empty));
                    break;
                case AssetColumns.Comment:
                    this.entries.Sort((a, b) => Cmp(GetFolderCommentText(a), GetFolderCommentText(b)));
                    break;
                case AssetColumns.FullType:
                    this.entries.Sort((a, b) => Cmp(a.TypeName ?? string.Empty, b.TypeName ?? string.Empty));
                    break;
                case AssetColumns.Size:
                    this.entries.Sort((a, b) => Cmp(a.Size, b.Size));
                    break;
                case AssetColumns.Resolution:
                    this.entries.Sort((a, b) => Cmp(a.Resolution ?? string.Empty, b.Resolution ?? string.Empty));
                    break;
                case AssetColumns.Format:
                    this.entries.Sort((a, b) => Cmp(a.Format ?? string.Empty, b.Format ?? string.Empty));
                    break;
                case AssetColumns.ColorSpace:
                    this.entries.Sort((a, b) => Cmp(a.ColorSpace ?? string.Empty, b.ColorSpace ?? string.Empty));
                    break;
                case AssetColumns.Duration:
                    this.entries.Sort((a, b) => Cmp(a.DurationSeconds, b.DurationSeconds));
                    break;
                case AssetColumns.FrameRate:
                    this.entries.Sort((a, b) => Cmp(a.FrameRate, b.FrameRate));
                    break;
                case AssetColumns.Channels:
                    this.entries.Sort((a, b) => Cmp(a.Channels, b.Channels));
                    break;
                case AssetColumns.SampleRate:
                    this.entries.Sort((a, b) => Cmp(a.SampleRate, b.SampleRate));
                    break;
                case AssetColumns.Vertices:
                    this.entries.Sort((a, b) => Cmp(a.VertexCount, b.VertexCount));
                    break;
                case AssetColumns.Triangles:
                    this.entries.Sort((a, b) => Cmp(a.TriangleCount, b.TriangleCount));
                    break;
                case AssetColumns.Shader:
                    this.entries.Sort((a, b) => Cmp(a.ShaderName ?? string.Empty, b.ShaderName ?? string.Empty));
                    break;
                case AssetColumns.RenderQueue:
                    this.entries.Sort((a, b) => Cmp(a.RenderQueue, b.RenderQueue));
                    break;
                case AssetColumns.Objects:
                    this.entries.Sort((a, b) => Cmp(a.ObjectCount, b.ObjectCount));
                    break;
                case AssetColumns.Components:
                    this.entries.Sort((a, b) => Cmp(a.ComponentCount, b.ComponentCount));
                    break;
                case AssetColumns.ScriptClass:
                    this.entries.Sort((a, b) => Cmp(a.ScriptClass ?? string.Empty, b.ScriptClass ?? string.Empty));
                    break;
                case AssetColumns.Modified:
                    this.entries.Sort((a, b) => Cmp(a.LastModifiedTicks, b.LastModifiedTicks));
                    break;
                case AssetColumns.Created:
                    this.entries.Sort((a, b) => Cmp(a.CreatedTicks, b.CreatedTicks));
                    break;
                case AssetColumns.Directory:
                    this.entries.Sort((a, b) => Cmp(
                        AssetEntryFormatter.DirectoryPath(a.Path),
                        AssetEntryFormatter.DirectoryPath(b.Path)));
                    break;
                case AssetColumns.Path:
                    this.entries.Sort((a, b) => Cmp(a.Path ?? string.Empty, b.Path ?? string.Empty));
                    break;
                case AssetColumns.Extension:
                    this.entries.Sort((a, b) => Cmp(a.Extension ?? string.Empty, b.Extension ?? string.Empty));
                    break;
                case AssetColumns.Labels:
                    this.entries.Sort((a, b) => Cmp(a.Labels ?? string.Empty, b.Labels ?? string.Empty));
                    break;
                case AssetColumns.Bundle:
                    this.entries.Sort((a, b) => Cmp(a.AssetBundleName ?? string.Empty, b.AssetBundleName ?? string.Empty));
                    break;
                case AssetColumns.Guid:
                    this.entries.Sort((a, b) => Cmp(a.Guid ?? string.Empty, b.Guid ?? string.Empty));
                    break;
            }
        }

        private void EnsureRichMetadataForEntries()
        {
            foreach (var entry in this.entries)
            {
                ProjectBrowserDatabase.EnsureRichMetadata(entry);
            }
        }

        private static bool RequiresRichMetadataColumn(string columnName)
        {
            switch (columnName)
            {
                case AssetColumns.Resolution:
                case AssetColumns.Format:
                case AssetColumns.ColorSpace:
                case AssetColumns.Duration:
                case AssetColumns.FrameRate:
                case AssetColumns.Channels:
                case AssetColumns.SampleRate:
                case AssetColumns.Vertices:
                case AssetColumns.Triangles:
                case AssetColumns.Shader:
                case AssetColumns.RenderQueue:
                case AssetColumns.Objects:
                case AssetColumns.Components:
                case AssetColumns.ScriptClass:
                case AssetColumns.Labels:
                case AssetColumns.Bundle:
                    return true;
                default:
                    return false;
            }
        }

        private void OnMultiColumnSelectionChanged(IEnumerable<object> items)
        {
            // Unity 標準の selection → selectedGuids 同期
            this.selectedGuids.Clear();
            if (items != null)
            {
                foreach (var item in items)
                {
                    if (item is AssetEntry entry && !string.IsNullOrEmpty(entry.Guid))
                    {
                        this.selectedGuids.Add(entry.Guid);
                    }
                }
            }

            // FR-1.9: Selection.SetSelectionWithActiveInstanceID 経由で同期 (SelectionSync が re-entry を抑止)
            this.PushSelectionToEditor();

            this.NotifySelectionChanged();
        }

        private void HandleMultiColumnMouseDown(MouseDownEvent evt)
        {
            if (this.multiColumnListView == null)
            {
                return;
            }

            // ヒットテスト: クリック位置からインデックスを算出
            var localY = evt.localMousePosition.y;
            var scroll = this.multiColumnListView.Q<ScrollView>();
            if (scroll != null)
            {
                localY += scroll.scrollOffset.y;
            }
            // ヘッダ分のオフセット (約 22-26px) を引く
            localY -= 24f;
            if (localY < 0f)
            {
                return; // ヘッダ領域
            }
            var idx = Mathf.FloorToInt(localY / ListRowHeight);
            if (idx < 0 || idx >= this.entries.Count)
            {
                // 空エリアクリック → 選択解除 (左クリックのみ)
                if (evt.button == 0 && evt.clickCount == 1)
                {
                    this.multiColumnListView.ClearSelection();
                    this.ClearSelection();
                }
                return;
            }

            var guid = this.entries[idx].Guid;
            if (evt.button == 1)
            {
                if (!this.selectedGuids.Contains(guid))
                {
                    // Unity の selection も同期
                    this.multiColumnListView.SetSelection(new[] { idx });
                }
                this.ShowContextMenuForSelection(evt.mousePosition);
                evt.StopPropagation();
                return;
            }

            if (evt.button == 0 && evt.clickCount == 2)
            {
                this.OpenAsset(guid);
                evt.StopPropagation();
                return;
            }

            // 左クリックの単一選択は Unity 標準 (selectionType=Multiple) に委ねる。
            // StopPropagation せず、Unity の selectionChanged → OnMultiColumnSelectionChanged で同期。
        }

        private void RefreshSelectionVisuals()
        {
            // MultiColumnListView の行を内部 ListView API 経由でリフレッシュ
            this.multiColumnListView?.RefreshItems();
            this.listView?.RefreshItems();
            this.NotifySelectionChanged();
        }

        private void RebuildItems()
        {
            if (this.currentMode == ModeTiles)
            {
                if (this.listView == null)
                {
                    return;
                }
                this.RecomputeColumns();
                this.listView.fixedItemHeight = this.GetTileRowHeight();
                this.listView.itemsSource = this.BuildTileRowsSource();
                this.listView.RefreshItems();
                return;
            }

            // List / MultiColumn 共通
            if (this.multiColumnListView == null)
            {
                return;
            }

            this.EnsureDetailsColumns();
            this.ApplySort();
            this.multiColumnListView.itemsSource = this.entries;
            this.multiColumnListView.RefreshItems();
        }

        private List<List<AssetEntry>> BuildTileRowsSource()
        {
            var columns = Mathf.Max(1, this.currentColumns);
            var rowCount = (this.entries.Count + columns - 1) / columns;
            var result = new List<List<AssetEntry>>(rowCount);

            for (var i = 0; i < rowCount; i++)
            {
                var row = new List<AssetEntry>(columns);
                var startIndex = i * columns;
                for (var c = 0; c < columns && startIndex + c < this.entries.Count; c++)
                {
                    row.Add(this.entries[startIndex + c]);
                }
                result.Add(row);
            }

            return result;
        }

        private void RecomputeColumns()
        {
            var width = this.resolvedStyle.width;
            if (width <= 0f)
            {
                this.currentColumns = 1;
                return;
            }

            var cellWidth = this.GetTileCellWidth();
            var columns = Mathf.FloorToInt(width / Mathf.Max(1f, cellWidth));
            this.currentColumns = Mathf.Max(1, columns);
        }

        private float GetTileCellWidth()
        {
            // 実タイル幅 (scale + 内側パディング) + 外側マージン
            return this.GetThumbnailScale() + TilePadding + TileMargin;
        }

        private float GetTileRowHeight()
        {
            // サムネイルエリア (scale + 内側パディング) + 情報セクション (name + type tag) + 外側マージン
            return this.GetThumbnailScale() + TilePadding + TileInfoHeight + TileMargin;
        }

        private float GetThumbnailScale()
        {
            if (this.window == null)
            {
                return 64f;
            }

            return Mathf.Clamp(this.window.State.ThumbnailScale, MinThumbnailScale, MaxThumbnailScale);
        }

        private VisualElement MakeTileRow()
        {
            var row = new VisualElement();
            row.AddToClassList("isuzu-pb-tile-row");
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexShrink = 0;

            return row;
        }

        private void BindTileRow(VisualElement element, int index)
        {
            var source = this.listView.itemsSource as List<List<AssetEntry>>;
            if (source == null || index < 0 || index >= source.Count)
            {
                return;
            }

            var row = source[index];
            var rowElement = element;

            // 必要数までタイルを補充
            while (rowElement.childCount < row.Count)
            {
                var tile = new AssetTile();
                tile.OnTileClicked += this.HandleTileClicked;
                tile.OnTileDoubleClicked += this.HandleTileDoubleClicked;
                tile.OnTileContextClicked += this.HandleTileContextClicked;
                rowElement.Add(tile);
            }

            // 余分なタイルを非表示
            for (var i = 0; i < rowElement.childCount; i++)
            {
                var child = rowElement[i] as AssetTile;
                if (child == null)
                {
                    continue;
                }

                if (i < row.Count)
                {
                    var entry = row[i];
                    var path = entry?.Path;
                    child.style.display = DisplayStyle.Flex;
                    child.SetThumbnailSize(this.GetThumbnailScale());
                    child.Bind(entry);
                    child.SetSelected(this.selectedGuids.Contains(entry.Guid));
                    child.SetPinged(this.pingedGuids.Contains(entry.Guid));
                    child.SetCut(!string.IsNullOrEmpty(path) && IsuzuAssetClipboard.IsCut(path));
                }
                else
                {
                    child.style.display = DisplayStyle.None;
                    child.Unbind();
                }
            }
        }

        private void UnbindTileRow(VisualElement element, int index)
        {
            for (var i = 0; i < element.childCount; i++)
            {
                if (element[i] is AssetTile tile)
                {
                    tile.Unbind();
                }
            }
        }

        private VisualElement MakeListRow()
        {
            var row = new VisualElement();
            row.AddToClassList("isuzu-pb-asset-row");

            var icon = new VisualElement();
            icon.AddToClassList("isuzu-pb-asset-row__icon");
            icon.pickingMode = PickingMode.Ignore;
            row.Add(icon);

            var label = new Label();
            label.AddToClassList("isuzu-pb-asset-row__name");
            label.pickingMode = PickingMode.Ignore;
            row.Add(label);

            row.RegisterCallback<MouseDownEvent>(evt => this.HandleListRowMouseDown(row, evt));

            return row;
        }

        private void BindListRow(VisualElement element, int index)
        {
            if (index < 0 || index >= this.entries.Count)
            {
                return;
            }

            var entry = this.entries[index];
            element.userData = entry.Guid;

            var icon = element.ElementAt(0);
            var label = element.ElementAt(1) as Label;

            if (label != null)
            {
                label.text = entry.Name;
            }

            // アイコン (キャッシュかミニ)
            var iconTex = ThumbnailCache.GetCachedOrMini(entry.Guid);
            if (iconTex != null)
            {
                icon.style.backgroundImage = Background.FromTexture2D(iconTex);
            }
            else
            {
                icon.style.backgroundImage = new StyleBackground();
            }

            var capturedGuid = entry.Guid;
            ThumbnailCache.RequestPreview(capturedGuid, (g, tex) =>
            {
                if ((string)element.userData != g)
                {
                    return;
                }

                if (tex == null)
                {
                    return;
                }

                icon.style.backgroundImage = Background.FromTexture2D(tex);
            });

            this.UpdateListRowSelection(element, entry.Guid);
        }

        private void UnbindListRow(VisualElement element, int index)
        {
            element.userData = null;
            var icon = element.ElementAt(0);
            if (icon != null)
            {
                icon.style.backgroundImage = new StyleBackground();
            }

            element.RemoveFromClassList("isuzu-pb-asset-row--selected");
        }

        private void UpdateListRowSelection(VisualElement row, string guid)
        {
            if (this.selectedGuids.Contains(guid))
            {
                row.AddToClassList("isuzu-pb-asset-row--selected");
            }
            else
            {
                row.RemoveFromClassList("isuzu-pb-asset-row--selected");
            }
        }

        private void HandleListRowMouseDown(VisualElement row, MouseDownEvent evt)
        {
            var guid = row.userData as string;
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            if (evt.button == 1)
            {
                if (!this.selectedGuids.Contains(guid))
                {
                    this.ApplySingleSelect(guid);
                }
                this.ShowContextMenuForSelection(evt.mousePosition);
                evt.StopPropagation();
                return;
            }

            if (evt.button != 0)
            {
                return;
            }

            if (evt.clickCount == 2)
            {
                this.OpenAsset(guid);
                evt.StopPropagation();
                return;
            }

            if (evt.shiftKey)
            {
                this.ApplyRangeSelect(guid);
            }
            else if (evt.ctrlKey || evt.commandKey)
            {
                this.ApplyToggleSelect(guid);
            }
            else
            {
                this.ApplySingleSelect(guid);
            }

            evt.StopPropagation();
        }

        private void HandleTileClicked(AssetTile tile, IMouseEvent evt)
        {
            var guid = tile.CurrentGuid;
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            if (evt.shiftKey)
            {
                this.ApplyRangeSelect(guid);
            }
            else if (evt.ctrlKey || evt.commandKey)
            {
                this.ApplyToggleSelect(guid);
            }
            else
            {
                this.ApplySingleSelect(guid);
            }
        }

        private void HandleTileDoubleClicked(AssetTile tile)
        {
            var guid = tile.CurrentGuid;
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            this.OpenAsset(guid);
        }

        private void HandleTileContextClicked(AssetTile tile, IMouseEvent evt)
        {
            var guid = tile.CurrentGuid;
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            if (!this.selectedGuids.Contains(guid))
            {
                this.ApplySingleSelect(guid);
            }

            this.ShowContextMenuForSelection(evt.mousePosition);
        }

        private void ShowContextMenuForSelection(Vector2 worldPos)
        {
            var rect = new Rect(worldPos.x, worldPos.y, 0f, 0f);
            var guids = this.selectedGuids.ToList();

            // F8.3: コレクション表示中なら Remove from Collection を含むメニューを表示
            var activeCollection = this.window?.ActiveCollection;
            if (activeCollection != null && guids.Count > 0)
            {
                ContextMenuController.ShowForCollection(rect, activeCollection, guids, this.window);
                return;
            }

            ContextMenuController.Show(rect, guids, this.window);
        }

        private void OpenAsset(string guid)
        {
            var entry = ProjectBrowserDatabase.GetEntryByGuid(guid);
            if (entry == null)
            {
                return;
            }

            if (entry.IsFolder)
            {
                this.window?.NavigateToFolder(guid);
                return;
            }

            var obj = AssetDatabase.LoadMainAssetAtPath(entry.Path);
            if (obj != null)
            {
                AssetDatabase.OpenAsset(obj);
            }
        }

        /// <summary>
        /// Returns the world-space rect of the row hosting <paramref name="guid"/>, or
        /// <c>default</c> if it is not currently visible / virtualised out. Used by the
        /// inline rename overlay to position its TextField.
        /// </summary>
        internal Rect GetRowWorldRect(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return default;
            }

            // Tiles: search children of the listView's ScrollView for the AssetTile.
            if (this.currentMode == ModeTiles && this.listView != null)
            {
                var scroll = this.listView.Q<ScrollView>();
                if (scroll != null)
                {
                    var tile = FindTileByGuid(scroll, guid);
                    if (tile != null)
                    {
                        var rect = tile.worldBound;
                        // Use just the name-label area at the bottom of the tile.
                        var labelHeight = Mathf.Min(20f, rect.height * 0.35f);
                        return new Rect(rect.x, rect.yMax - labelHeight, rect.width, labelHeight);
                    }
                }
            }

            // List / Details: locate the cell in the MultiColumnListView by userData.
            if (this.multiColumnListView != null)
            {
                var scroll = this.multiColumnListView.Q<ScrollView>();
                if (scroll != null)
                {
                    var cell = FindCellByGuid(scroll, guid);
                    if (cell != null)
                    {
                        return cell.worldBound;
                    }
                }
            }

            return default;
        }

        private static AssetTile FindTileByGuid(VisualElement root, string guid)
        {
            for (var i = 0; i < root.childCount; i++)
            {
                var child = root[i];
                if (child is AssetTile tile && tile.CurrentGuid == guid)
                {
                    return tile;
                }
                var nested = FindTileByGuid(child, guid);
                if (nested != null)
                {
                    return nested;
                }
            }
            return null;
        }

        private static VisualElement FindCellByGuid(VisualElement root, string guid)
        {
            for (var i = 0; i < root.childCount; i++)
            {
                var child = root[i];
                if (child is Label && (child.userData as string) == guid)
                {
                    return child;
                }
                var nested = FindCellByGuid(child, guid);
                if (nested != null)
                {
                    return nested;
                }
            }
            return null;
        }

        /// <summary>
        /// List / Details モードの MultiColumnListView 上の世界座標から行の Guid を取得。
        /// Grid モードでは null。範囲外も null。
        /// </summary>
        internal string HitTestRowAt(Vector2 worldPos)
        {
            if (this.multiColumnListView == null || this.currentMode == ModeTiles)
            {
                return null;
            }

            var mcvBound = this.multiColumnListView.worldBound;
            if (!mcvBound.Contains(worldPos))
            {
                return null;
            }

            var localY = worldPos.y - mcvBound.y;
            var scroll = this.multiColumnListView.Q<ScrollView>();
            if (scroll != null)
            {
                localY += scroll.scrollOffset.y;
            }
            localY -= 24f; // ヘッダ高
            if (localY < 0f)
            {
                return null;
            }

            var idx = Mathf.FloorToInt(localY / ListRowHeight);
            if (idx < 0 || idx >= this.entries.Count)
            {
                return null;
            }

            return this.entries[idx].Guid;
        }

        /// <summary>
        /// 指定 GUID を単一選択する。Grid / List / Details いずれのモードでも動作。
        /// </summary>
        internal void SetSelectionByGuid(string guid, bool syncUnitySelection = true)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            this.selectedGuids.Clear();
            this.selectedGuids.Add(guid);
            this.LastClickedGuid = guid;

            // MultiColumnListView の Unity 標準 selection を同期 (--selected class 反映)
            if (this.multiColumnListView != null && this.currentMode != ModeTiles)
            {
                var idx = this.entries.FindIndex(e => e.Guid == guid);
                if (idx >= 0)
                {
                    this.multiColumnListView.SetSelectionWithoutNotify(new[] { idx });
                }
            }

            if (syncUnitySelection)
            {
                this.SyncUnitySelectionAndRefresh();
            }
            else
            {
                this.RefreshSelectionVisuals();
            }
        }

        internal void SetSelectionByGuids(IEnumerable<string> guids, bool syncUnitySelection = true)
        {
            this.selectedGuids.Clear();

            if (guids != null)
            {
                var entryGuids = new HashSet<string>(this.entries.Select(e => e.Guid));

                foreach (var guid in guids)
                {
                    if (!string.IsNullOrEmpty(guid) && entryGuids.Contains(guid))
                    {
                        this.selectedGuids.Add(guid);
                        this.LastClickedGuid = guid;
                    }
                }
            }

            if (syncUnitySelection)
            {
                this.SyncUnitySelectionAndRefresh();
            }
            else
            {
                this.RefreshSelectionVisuals();
            }
        }

        internal bool PingGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }

            var index = this.entries.FindIndex(e => e.Guid == guid);
            if (index < 0)
            {
                return false;
            }

            var version = ++this.pingVersion;
            this.pingedGuids.Add(guid);
            this.pingVersions[guid] = version;

            this.ScrollToGuidIndex(index);
            this.RefreshSelectionVisuals();

            this.schedule.Execute(() => this.ClearPing(guid, version)).StartingIn(PingHighlightMilliseconds);
            return true;
        }

        private void ClearPing(string guid, int version)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            if (!this.pingVersions.TryGetValue(guid, out var currentVersion) || currentVersion != version)
            {
                return;
            }

            this.pingVersions.Remove(guid);
            this.pingedGuids.Remove(guid);
            this.RefreshSelectionVisuals();
        }

        private void ScrollToGuidIndex(int index)
        {
            if (index < 0)
            {
                return;
            }

            if (this.currentMode == ModeTiles)
            {
                if (this.listView == null)
                {
                    return;
                }

                var columns = Mathf.Max(1, this.currentColumns);
                this.listView.ScrollToItem(index / columns);
                return;
            }

            this.multiColumnListView?.ScrollToItem(index);
        }

        internal void ClearSelection()
        {
            if (this.selectedGuids.Count == 0)
            {
                return;
            }

            this.selectedGuids.Clear();
            this.LastClickedGuid = null;
            this.SyncUnitySelectionAndRefresh();
        }

        private void ApplySingleSelect(string guid)
        {
            this.ApplySelection(guid, SelectionAlgorithm.Modifier.None);
        }

        private void ApplyToggleSelect(string guid)
        {
            this.ApplySelection(guid, SelectionAlgorithm.Modifier.Action);
        }

        private void ApplyRangeSelect(string guid)
        {
            this.ApplySelection(guid, SelectionAlgorithm.Modifier.Shift);
        }

        /// <summary>
        /// Routes a click through <see cref="SelectionAlgorithm"/> using string GUIDs as
        /// ids. We hash GUIDs to ints because the algorithm operates on int ids.
        /// </summary>
        private void ApplySelection(string guid, SelectionAlgorithm.Modifier mod)
        {
            if (string.IsNullOrEmpty(guid) || this.entries.Count == 0)
            {
                return;
            }

            // Map GUID -> int via index in entries (stable for the duration of a click).
            var idMap = new Dictionary<int, string>(this.entries.Count);
            var reverseMap = new Dictionary<string, int>(this.entries.Count, StringComparer.Ordinal);
            var order = new List<int>(this.entries.Count);
            for (var i = 0; i < this.entries.Count; i++)
            {
                var key = i + 1; // avoid 0 (used as "no anchor")
                idMap[key] = this.entries[i].Guid;
                reverseMap[this.entries[i].Guid] = key;
                order.Add(key);
            }

            if (!reverseMap.TryGetValue(guid, out var clickedId))
            {
                return;
            }

            var currentIds = new HashSet<int>();
            foreach (var g in this.selectedGuids)
            {
                if (reverseMap.TryGetValue(g, out var id))
                {
                    currentIds.Add(id);
                }
            }
            var anchorId = !string.IsNullOrEmpty(this.LastClickedGuid)
                           && reverseMap.TryGetValue(this.LastClickedGuid, out var aId)
                ? aId
                : 0;
            var activeId = anchorId;

            var (newSel, newActive, _) = SelectionAlgorithm.ComputeNewSelection(
                order, currentIds, activeId, anchorId, clickedId, mod, usingArrowKeys: false);

            this.selectedGuids.Clear();
            foreach (var id in newSel)
            {
                if (idMap.TryGetValue(id, out var g))
                {
                    this.selectedGuids.Add(g);
                }
            }
            this.LastClickedGuid = idMap.TryGetValue(newActive, out var activeGuid) ? activeGuid : guid;
            this.SyncUnitySelectionAndRefresh();
        }

        internal void SelectAll()
        {
            this.selectedGuids.Clear();
            foreach (var entry in this.entries)
            {
                this.selectedGuids.Add(entry.Guid);
            }
            this.SyncUnitySelectionAndRefresh();
        }

        /// <summary>Scrolls to the currently active row and pings it briefly.</summary>
        internal bool FrameActive()
        {
            if (string.IsNullOrEmpty(this.LastClickedGuid))
            {
                return false;
            }
            return this.PingGuid(this.LastClickedGuid);
        }

        /// <summary>The current active (last-clicked) asset guid, or empty.</summary>
        internal string ActiveGuid => this.LastClickedGuid ?? string.Empty;

        private void SyncUnitySelectionAndRefresh()
        {
            this.PushSelectionToEditor();
            this.RefreshSelectionVisuals();
        }

        /// <summary>
        /// FR-1.9: 選択集合と active InstanceID を <see cref="SelectionSync.PushSelection"/> 経由で
        /// アトミックに反映する。Re-entry は <see cref="SelectionSync.IsSuppressed"/> で抑止される。
        /// </summary>
        private void PushSelectionToEditor()
        {
            var ids = new List<int>(this.selectedGuids.Count);
            foreach (var guid in this.selectedGuids)
            {
                var id = ResolveInstanceID(guid);
                if (id != 0)
                {
                    ids.Add(id);
                }
            }

            var activeID = this.window?.State?.LastClickedInstanceID ?? 0;
            if (activeID == 0 && ids.Count > 0)
            {
                activeID = ids[ids.Count - 1];
            }

            SelectionSync.PushSelection(ids.ToArray(), activeID);
        }

        private void NotifySelectionChanged()
        {
            var list = this.selectedGuids.ToList();
            this.OnSelectionChanged?.Invoke(list);
        }

        private void HandleGeometryChanged(GeometryChangedEvent evt)
        {
            if (this.currentMode != ModeTiles)
            {
                return;
            }

            var oldColumns = this.currentColumns;
            this.RecomputeColumns();
            if (oldColumns != this.currentColumns)
            {
                this.RebuildItems();
            }
        }

        private void HandleWheel(WheelEvent evt)
        {
            if (!evt.ctrlKey && !evt.commandKey)
            {
                return;
            }

            if (this.window == null)
            {
                return;
            }

            var current = this.window.State.ThumbnailScale;
            var delta = -evt.delta.y * 4f; // 上スクロールで拡大
            var next = Mathf.Clamp(current + delta, MinThumbnailScale, MaxThumbnailScale);

            if (!Mathf.Approximately(current, next))
            {
                this.window.State.ThumbnailScale = next;
                if (this.currentMode == ModeTiles)
                {
                    this.RebuildItems();
                }
            }

            evt.StopPropagation();
        }

        private void HandleKeyDown(KeyDownEvent evt)
        {
            // 矢印ナビゲーションのみ AssetView 内で処理。Cut/Copy/Paste/Duplicate/Delete/Rename
            // 等の EditMenu コマンドは ProjectBrowserWindow → ProjectBrowserExecuteCommands に
            // 委譲する (FR-2.5 / 設計 §4.4)。
            if (this.HandleArrowNavigation(evt))
            {
                evt.StopPropagation();
            }
        }

        /// <summary>
        /// Up / Down / Home / End / PageUp / PageDown navigation backed by the shared
        /// <see cref="IsuzuUtilityTools.Shared.Keyboard.ListKeyboardNavigator"/>. Modifier
        /// state is translated into <see cref="SelectionAlgorithm.Modifier"/> for proper
        /// Shift-extend / Ctrl-move semantics.
        /// </summary>
        private bool HandleArrowNavigation(KeyDownEvent evt)
        {
            if (this.entries.Count == 0)
            {
                return false;
            }

            // Build the visible order on demand. We use the same index-based mapping as
            // ApplySelection to keep ids stable within the call.
            var order = new List<int>(this.entries.Count);
            var idMap = new Dictionary<int, string>(this.entries.Count);
            var reverseMap = new Dictionary<string, int>(this.entries.Count, StringComparer.Ordinal);
            for (var i = 0; i < this.entries.Count; i++)
            {
                var key = i + 1;
                order.Add(key);
                idMap[key] = this.entries[i].Guid;
                reverseMap[this.entries[i].Guid] = key;
            }

            var activeId = !string.IsNullOrEmpty(this.LastClickedGuid)
                           && reverseMap.TryGetValue(this.LastClickedGuid, out var id)
                ? id
                : 0;

            // Synthesize a UnityEngine.Event so the shared navigator can read keyCode/type.
            // (UI Toolkit's KeyDownEvent is not directly accepted by ListKeyboardNavigator.)
            var synth = new Event
            {
                type = EventType.KeyDown,
                keyCode = evt.keyCode,
            };
            var rowsPerPage = Mathf.Max(1, Mathf.FloorToInt(this.resolvedStyle.height / Mathf.Max(1f, ListRowHeight)));
            var newActive = IsuzuUtilityTools.Shared.Keyboard.ListKeyboardNavigator
                .HandleKey(synth, order, activeId, rowsPerPage);
            if (newActive == null)
            {
                return false;
            }
            if (!idMap.TryGetValue(newActive.Value, out var newGuid))
            {
                return false;
            }

            var mod = ResolveModifier(evt);
            if (mod == SelectionAlgorithm.Modifier.None || mod == SelectionAlgorithm.Modifier.Action)
            {
                // Ctrl+Arrow keeps selection, Plain Arrow replaces.
                this.ApplyArrowSelection(newGuid, mod, order, idMap, reverseMap, activeId);
            }
            else
            {
                // Shift / ShiftAction extend.
                this.ApplyArrowSelection(newGuid, mod, order, idMap, reverseMap, activeId);
            }

            this.ScrollToGuidIndex(this.entries.FindIndex(e => e.Guid == newGuid));
            return true;
        }

        private static SelectionAlgorithm.Modifier ResolveModifier(KeyDownEvent evt)
        {
            var action = evt.ctrlKey || evt.commandKey;
            if (action && evt.shiftKey)
            {
                return SelectionAlgorithm.Modifier.ShiftAction;
            }
            if (action)
            {
                return SelectionAlgorithm.Modifier.Action;
            }
            if (evt.shiftKey)
            {
                return SelectionAlgorithm.Modifier.Shift;
            }
            return SelectionAlgorithm.Modifier.None;
        }

        private void ApplyArrowSelection(
            string clickedGuid,
            SelectionAlgorithm.Modifier mod,
            List<int> order,
            Dictionary<int, string> idMap,
            Dictionary<string, int> reverseMap,
            int activeId)
        {
            if (!reverseMap.TryGetValue(clickedGuid, out var clickedId))
            {
                return;
            }
            var currentIds = new HashSet<int>();
            foreach (var g in this.selectedGuids)
            {
                if (reverseMap.TryGetValue(g, out var idx))
                {
                    currentIds.Add(idx);
                }
            }
            var anchor = activeId;
            var (newSel, newActive, _) = SelectionAlgorithm.ComputeNewSelection(
                order, currentIds, activeId, anchor, clickedId, mod, usingArrowKeys: true);
            this.selectedGuids.Clear();
            foreach (var id in newSel)
            {
                if (idMap.TryGetValue(id, out var g))
                {
                    this.selectedGuids.Add(g);
                }
            }
            this.LastClickedGuid = idMap.TryGetValue(newActive, out var activeGuid) ? activeGuid : clickedGuid;
            this.SyncUnitySelectionAndRefresh();
        }

        /// <summary>
        /// Begins an inline rename session for the currently active (single-selected)
        /// asset. Falls back to the modal prompt only when no row is selected.
        /// </summary>
        internal void BeginRenameActiveItem()
        {
            if (this.selectedGuids.Count == 1)
            {
                this.RenameSelected();
            }
        }

        /// <summary>True while an inline rename session is in progress in this window.</summary>
        internal bool IsRenaming => this.window?.RenameAdapter?.IsActive ?? false;

        private void RenameSelected()
        {
            if (this.selectedGuids.Count != 1)
            {
                return;
            }
            if (this.window == null)
            {
                return;
            }

            var guid = this.selectedGuids.First();
            this.window.RenameAdapter.BeginRename(
                this.window,
                guid,
                this.RefreshFromWindow,
                renamedGuid => this.SetSelectionByGuid(renamedGuid));
        }

        private void RefreshFromWindow()
        {
            this.window?.RefreshAssetView();
        }
    }
}
