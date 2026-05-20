using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;
using UnityEditor.UIElements;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal sealed class ProjectBrowserToolbar
    {
        private const int SearchDebounceMs = 80;
        private const float MinThumbnailScale = 32f;
        private const float MaxThumbnailScale = 128f;

        private static readonly (string Display, string TypeName)[] FilterTypes =
        {
            ("Texture", CommonAssetTypes.Texture),
            ("Material", CommonAssetTypes.Material),
            ("Prefab", CommonAssetTypes.Prefab),
            ("Scene", CommonAssetTypes.Scene),
            ("Script", CommonAssetTypes.Script),
            ("Audio", CommonAssetTypes.Audio),
            ("Animation", CommonAssetTypes.Animation),
            ("ScriptableObject", CommonAssetTypes.ScriptableObject),
            ("Folder", CommonAssetTypes.Folder),
        };

        private readonly ProjectBrowserWindow window;

        private Button addButton;
        private Button backButton;
        private Button forwardButton;
        private Button upButton;
        private ToolbarSearchField searchField;
        private Button viewModeButton;
        private Slider thumbnailSlider;
        private Button filterButton;
        private Button settingsButton;
        private IVisualElementScheduledItem searchDebounceItem;
        private IEnumerator runningFilter;
        private bool mounted;

        internal ProjectBrowserToolbar(ProjectBrowserWindow window)
        {
            this.window = window;
        }

        internal void Mount()
        {
            if (this.window == null || this.mounted)
            {
                return;
            }

            this.BuildToolbar();
            this.BuildPathBar();
            this.BuildFilterChipRow();

            // ショートカット: Alt+← / Alt+→
            this.window.rootVisualElement.RegisterCallback<KeyDownEvent>(this.HandleRootKeyDown);

            this.mounted = true;
        }

        internal void Refresh()
        {
            if (!this.mounted)
            {
                return;
            }

            this.UpdateNavButtonsEnabled();
            this.UpdateViewModeSegmentActive();
            this.SyncSliderFromState();
            this.RebuildPathBar();
            this.RebuildFilterChipRow();
        }

        internal void FocusSearch()
        {
            this.searchField?.Focus();
        }

        private void BuildToolbar()
        {
            var container = this.window.ToolbarContainer;
            container.Clear();

            // UE5 風: 緑色プライマリ "+ Add" ボタン (Create Asset)
            this.addButton = new Button(this.ShowAddMenu);
            this.addButton.AddToClassList("isuzu-pb-toolbar-button");
            this.addButton.AddToClassList("isuzu-pb-toolbar-button--primary");
            this.addButton.text = "+ Add";
            this.addButton.tooltip = "Create new asset";
            container.Add(this.addButton);

            // Import ボタン
            var importButton = new Button(this.ImportAssets);
            importButton.AddToClassList("isuzu-pb-toolbar-button");
            importButton.text = "Import";
            importButton.tooltip = "Import external files";
            container.Add(importButton);

            container.Add(this.MakeSeparator());

            // ナビゲーション (Back / Forward / Up)
            this.backButton = this.MakeIconButton(ProjectBrowserStyles.BackIcon, () => this.window.NavigateBack());
            this.backButton.AddToClassList("isuzu-pb-toolbar-button--icon");
            container.Add(this.backButton);

            this.forwardButton = this.MakeIconButton(ProjectBrowserStyles.ForwardIcon, () => this.window.NavigateForward());
            this.forwardButton.AddToClassList("isuzu-pb-toolbar-button--icon");
            container.Add(this.forwardButton);

            this.upButton = this.MakeIconButton(ProjectBrowserStyles.UpIcon, this.NavigateUp);
            this.upButton.AddToClassList("isuzu-pb-toolbar-button--icon");
            container.Add(this.upButton);

            container.Add(this.MakeSeparator());

            // 検索フィールド (Toolbar 領域内に置く)
            this.searchField = new ToolbarSearchField();
            this.searchField.tooltip = "Search by name. Filters: t:Texture, ext:png, path:Assets, label:Addressable, bundle:main.";
            this.searchField.AddToClassList("isuzu-pb-search-field");
            this.searchField.value = this.window.State.SearchText ?? string.Empty;
            this.searchField.RegisterValueChangedCallback(evt => this.OnSearchTextChanged(evt.newValue));
            container.Add(this.searchField);

            // View Mode 3状態セグメント (Grid / List / Details)
            container.Add(this.BuildViewModeSegment());

            // Thumbnail scale slider
            this.thumbnailSlider = new Slider(MinThumbnailScale, MaxThumbnailScale)
            {
                value = Mathf.Clamp(this.window.State.ThumbnailScale, MinThumbnailScale, MaxThumbnailScale)
            };
            this.thumbnailSlider.style.width = 80;
            this.thumbnailSlider.style.marginLeft = 4;
            this.thumbnailSlider.style.marginRight = 4;
            this.thumbnailSlider.RegisterValueChangedCallback(evt => this.OnThumbnailScaleChanged(evt.newValue));
            container.Add(this.thumbnailSlider);

            // Filter dropdown
            var filterContent = EditorGUIUtility.IconContent("d_FilterByType", "Type filter");
            this.filterButton = this.MakeIconButton(filterContent, this.ShowFilterDropdown);
            this.filterButton.AddToClassList("isuzu-pb-toolbar-button--icon");
            container.Add(this.filterButton);

            // Sort dropdown
            var sortContent = EditorGUIUtility.IconContent("d_AlphabeticalSorting", "Sort");
            var sortButton = this.MakeIconButton(sortContent, this.ShowSortDropdown);
            sortButton.AddToClassList("isuzu-pb-toolbar-button--icon");
            container.Add(sortButton);

            // Settings
            this.settingsButton = this.MakeIconButton(ProjectBrowserStyles.SettingsIcon,
                () => SettingsService.OpenProjectSettings("Project/Isuzu Utility Tools/Project Browser"));
            this.settingsButton.AddToClassList("isuzu-pb-toolbar-button--icon");
            container.Add(this.settingsButton);

            this.UpdateNavButtonsEnabled();
        }

        private VisualElement viewModeSegment;
        private readonly Dictionary<int, Button> viewModeButtonsByMode = new();

        private VisualElement BuildViewModeSegment()
        {
            this.viewModeSegment = new VisualElement();
            this.viewModeSegment.AddToClassList("isuzu-pb-viewmode-segment");
            this.viewModeButtonsByMode.Clear();

            var modes = new (string Label, string Tooltip, int Mode)[]
            {
                ("Grid", "Grid view", 0),
                ("List", "List view (Type/Size columns)", 1),
                ("Details", "Details view (asset metadata columns)", 2),
            };

            foreach (var m in modes)
            {
                var localMode = m.Mode;
                var btn = new Button(() => this.SwitchViewMode(localMode))
                {
                    text = m.Label,
                    tooltip = m.Tooltip,
                };
                btn.AddToClassList("isuzu-pb-viewmode-segment__button");
                this.viewModeSegment.Add(btn);
                this.viewModeButtonsByMode[localMode] = btn;
            }

            this.UpdateViewModeSegmentActive();
            return this.viewModeSegment;
        }

        private void SwitchViewMode(int mode)
        {
            this.window.AssetView?.SetViewMode(mode);
            this.UpdateViewModeSegmentActive();
        }

        private void UpdateViewModeSegmentActive()
        {
            if (this.viewModeButtonsByMode.Count == 0)
            {
                return;
            }

            var current = this.window.State.ViewMode;
            foreach (var kv in this.viewModeButtonsByMode)
            {
                if (kv.Key == current)
                {
                    kv.Value.AddToClassList("isuzu-pb-viewmode-segment__button--active");
                }
                else
                {
                    kv.Value.RemoveFromClassList("isuzu-pb-viewmode-segment__button--active");
                }
            }
        }

        private VisualElement MakeSeparator()
        {
            var sep = new VisualElement();
            sep.AddToClassList("isuzu-pb-toolbar__sep");
            sep.pickingMode = PickingMode.Ignore;
            return sep;
        }

        private void ShowAddMenu()
        {
            // Unity 標準 Create メニューを直接表示。Selection を現在フォルダに固定
            // (PinSelection は標準 Project Window のフォーカスを奪わない実装に変更済み)
            var folderPath = AssetCreator.EnsureFolder(this.window.State.CurrentFolderGuid);
            AssetCreator.PinSelection(folderPath);

            // ボタンの実位置 (worldBound) をメニューアンカーに使用
            var anchor = this.addButton != null
                ? this.addButton.worldBound
                : new Rect(0, 22, 0, 0);
            EditorUtility.DisplayPopupMenu(anchor, "Assets/Create", null);
        }

        private void ImportAssets()
        {
            var folderPath = AssetCreator.EnsureFolder(this.window.State.CurrentFolderGuid);
            var path = EditorUtility.OpenFilePanel("Import", folderPath, "");
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            AssetCreator.ImportFile(folderPath, path);
        }

        private void BuildPathBar()
        {
            this.RebuildPathBar();
        }

        private void BuildFilterChipRow()
        {
            this.RebuildFilterChipRow();
        }

        private Button MakeIconButton(GUIContent content, System.Action onClick)
        {
            var button = new Button(onClick);
            button.AddToClassList("isuzu-pb-toolbar-button");
            button.text = string.Empty;
            button.tooltip = content?.tooltip ?? string.Empty;

            var tex = content?.image as Texture2D;
            if (tex != null)
            {
                button.style.backgroundImage = Background.FromTexture2D(tex);
            }

            return button;
        }

        private GUIContent GetViewModeIcon()
        {
            // 現在モードに応じたアイコンを返す (Tiles なら ListIcon: 「次に切替」表示)
            return this.window.State.ViewMode == 0 ? ProjectBrowserStyles.ListIcon : ProjectBrowserStyles.TilesIcon;
        }

        private void UpdateViewModeButtonIcon()
        {
            if (this.viewModeButton == null)
            {
                return;
            }

            var content = this.GetViewModeIcon();
            var tex = content?.image as Texture2D;
            this.viewModeButton.style.backgroundImage = tex != null
                ? Background.FromTexture2D(tex)
                : new StyleBackground();
            this.viewModeButton.tooltip = content?.tooltip ?? string.Empty;
        }

        private void SyncSliderFromState()
        {
            if (this.thumbnailSlider == null)
            {
                return;
            }

            var clamped = Mathf.Clamp(this.window.State.ThumbnailScale, MinThumbnailScale, MaxThumbnailScale);
            if (!Mathf.Approximately(this.thumbnailSlider.value, clamped))
            {
                this.thumbnailSlider.SetValueWithoutNotify(clamped);
            }
        }

        private void NavigateUp()
        {
            var currentGuid = this.window.State.CurrentFolderGuid;
            var currentPath = ProjectBrowserDatabase.GetFolderPath(currentGuid);
            if (string.IsNullOrEmpty(currentPath) || currentPath == "Assets")
            {
                return;
            }

            var parentPath = Path.GetDirectoryName(currentPath);
            if (string.IsNullOrEmpty(parentPath))
            {
                return;
            }

            parentPath = parentPath.Replace('\\', '/');
            var parentGuid = AssetDatabase.AssetPathToGUID(parentPath);
            if (!string.IsNullOrEmpty(parentGuid))
            {
                this.window.NavigateToFolder(parentGuid);
            }
        }

        private void UpdateNavButtonsEnabled()
        {
            if (this.backButton != null)
            {
                this.backButton.SetEnabled(this.window.History.CanBack);
            }

            if (this.forwardButton != null)
            {
                this.forwardButton.SetEnabled(this.window.History.CanForward);
            }

            if (this.upButton != null)
            {
                var currentPath = ProjectBrowserDatabase.GetFolderPath(this.window.State.CurrentFolderGuid);
                this.upButton.SetEnabled(!string.IsNullOrEmpty(currentPath) && currentPath.Contains('/'));
            }
        }

        private void ToggleViewMode()
        {
            var current = this.window.State.ViewMode;
            var next = current == 0 ? 1 : 0;
            this.window.AssetView?.SetViewMode(next);
            this.UpdateViewModeButtonIcon();
        }

        private void OnThumbnailScaleChanged(float newValue)
        {
            var clamped = Mathf.Clamp(newValue, MinThumbnailScale, MaxThumbnailScale);
            this.window.State.ThumbnailScale = clamped;
            this.window.RefreshAssetView();
        }

        private void OnSearchTextChanged(string newValue)
        {
            // 80ms デバウンス
            this.searchDebounceItem?.Pause();
            this.searchDebounceItem = this.window.rootVisualElement.schedule.Execute(() => this.ApplySearchAndFilters(newValue ?? string.Empty));
            this.searchDebounceItem.StartingIn(SearchDebounceMs);
        }

        private void ApplySearchAndFilters(string searchText)
        {
            this.window.State.SearchText = searchText;
            this.RunFilter();
            this.RebuildFilterChipRow();
        }

        private void RunFilter()
        {
            var generation = FilterEngine.BeginEvaluation();

            var folderGuid = this.window.State.CurrentFolderGuid;
            var source = ProjectBrowserDatabase.GetEntriesInFolder(folderGuid, false);

            var criteria = new FilterCriteria
            {
                SearchText = this.window.State.SearchText ?? string.Empty,
                Generation = generation
            };
            criteria.ActiveTypeFilters.AddRange(this.window.State.ActiveTypeFilters);

            // 既存実行中フィルタを停止
            if (this.runningFilter != null)
            {
                EditorApplication.update -= this.StepRunningFilter;
                this.runningFilter = null;
            }

            this.runningFilter = FilterEngine.EvaluateAsync(source, criteria, new BasicFilter(), result =>
            {
                if (!FilterEngine.IsCurrent(generation))
                {
                    return;
                }

                this.window.AssetView?.SetEntries(result);
            });

            EditorApplication.update += this.StepRunningFilter;
        }

        private void StepRunningFilter()
        {
            if (this.runningFilter == null)
            {
                EditorApplication.update -= this.StepRunningFilter;
                return;
            }

            try
            {
                if (!this.runningFilter.MoveNext())
                {
                    EditorApplication.update -= this.StepRunningFilter;
                    this.runningFilter = null;
                }
            }
            catch
            {
                EditorApplication.update -= this.StepRunningFilter;
                this.runningFilter = null;
            }
        }

        private void ShowSortDropdown()
        {
            var menu = new GenericMenu();
            var current = (AssetSortMode)this.window.State.SortMode;

            foreach (AssetSortMode m in System.Enum.GetValues(typeof(AssetSortMode)))
            {
                var localMode = m;
                menu.AddItem(new GUIContent(AssetSorter.GetDisplayName(m)), current == m, () =>
                {
                    this.window.State.SortMode = (int)localMode;
                    this.window.RefreshAssetView();
                });
            }

            menu.ShowAsContext();
        }

        private void ShowFilterDropdown()
        {
            var menu = new GenericMenu();
            var active = this.window.State.ActiveTypeFilters;

            foreach (var filter in FilterTypes)
            {
                var isOn = active.Contains(filter.TypeName);
                var typeNameLocal = filter.TypeName;
                menu.AddItem(new GUIContent(filter.Display), isOn, () => this.ToggleTypeFilter(typeNameLocal));
            }

            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Clear All"), false, this.ClearAllFilters);

            menu.ShowAsContext();
        }

        private void ToggleTypeFilter(string typeName)
        {
            var active = this.window.State.ActiveTypeFilters;
            if (active.Contains(typeName))
            {
                active.Remove(typeName);
            }
            else
            {
                active.Add(typeName);
            }

            this.RunFilter();
            this.RebuildFilterChipRow();
        }

        private void ClearAllFilters()
        {
            this.window.State.ActiveTypeFilters.Clear();
            this.window.State.SearchText = string.Empty;

            if (this.searchField != null)
            {
                this.searchField.SetValueWithoutNotify(string.Empty);
            }

            this.RunFilter();
            this.RebuildFilterChipRow();
        }

        private void RebuildPathBar()
        {
            var pathBar = this.window.PathBarContainer;
            if (pathBar == null)
            {
                return;
            }

            pathBar.Clear();

            // UE5 風: 内側に枠付きコンテナを置きセグメントを横並び
            var inner = new VisualElement();
            inner.AddToClassList("isuzu-pb-pathbar__inner");
            pathBar.Add(inner);

            var currentGuid = this.window.State.CurrentFolderGuid;
            var path = ProjectBrowserDatabase.GetFolderPath(currentGuid);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            var segments = path.Split('/');
            var accumulated = string.Empty;

            for (var i = 0; i < segments.Length; i++)
            {
                if (i == 0)
                {
                    accumulated = segments[i];
                }
                else
                {
                    accumulated = $"{accumulated}/{segments[i]}";
                }

                var segmentPath = accumulated;
                var segmentLabel = new Label(segments[i]);
                segmentLabel.AddToClassList("isuzu-pb-pathbar__segment");

                // フォルダカラーがある場合は文字色を着色
                var segmentGuid = AssetDatabase.AssetPathToGUID(segmentPath);
                if (!string.IsNullOrEmpty(segmentGuid))
                {
                    var color = ProjectBrowserSettings.Instance.GetFolderColor(segmentGuid);
                    if (color != null)
                    {
                        segmentLabel.style.color = color.Value;
                    }
                }

                segmentLabel.RegisterCallback<MouseDownEvent>(evt =>
                {
                    if (evt.button == 0)
                    {
                        var guid = AssetDatabase.AssetPathToGUID(segmentPath);
                        if (!string.IsNullOrEmpty(guid))
                        {
                            this.window.NavigateToFolder(guid);
                        }
                        evt.StopPropagation();
                    }
                });

                var innerContainer = pathBar.Q(className: "isuzu-pb-pathbar__inner");
                innerContainer?.Add(segmentLabel);

                if (i < segments.Length - 1)
                {
                    var sep = new Label(">");
                    sep.AddToClassList("isuzu-pb-pathbar__separator");
                    sep.pickingMode = PickingMode.Ignore;
                    innerContainer?.Add(sep);
                }
            }
        }

        private void RebuildFilterChipRow()
        {
            var chipRow = this.window.FilterChipRowContainer;
            if (chipRow == null)
            {
                return;
            }

            chipRow.Clear();

            var hasSearch = !string.IsNullOrEmpty(this.window.State.SearchText);
            var activeTypes = this.window.State.ActiveTypeFilters;
            var hasFilters = hasSearch || activeTypes.Count > 0;

            if (!hasFilters)
            {
                chipRow.style.display = DisplayStyle.None;
                return;
            }

            chipRow.style.display = DisplayStyle.Flex;

            if (hasSearch)
            {
                this.AddChip(chipRow, $"検索: {this.window.State.SearchText}", () =>
                {
                    this.window.State.SearchText = string.Empty;
                    this.searchField?.SetValueWithoutNotify(string.Empty);
                    this.RunFilter();
                    this.RebuildFilterChipRow();
                });
            }

            foreach (var typeName in activeTypes.ToList())
            {
                var display = this.GetTypeDisplayName(typeName);
                var captured = typeName;
                this.AddChip(chipRow, display, () =>
                {
                    this.window.State.ActiveTypeFilters.Remove(captured);
                    this.RunFilter();
                    this.RebuildFilterChipRow();
                });
            }

            // Clear All — 右寄せ + 上下中央
            var clearAll = new Label("Clear All");
            clearAll.AddToClassList("isuzu-pb-filter-chip__clear-all");
            clearAll.RegisterCallback<MouseDownEvent>(evt =>
            {
                if (evt.button == 0)
                {
                    this.ClearAllFilters();
                    evt.StopPropagation();
                }
            });
            chipRow.Add(clearAll);
        }

        private void AddChip(VisualElement parent, string text, System.Action onClose)
        {
            var chip = new VisualElement();
            chip.AddToClassList("isuzu-pb-filter-chip");

            var label = new Label(text);
            label.pickingMode = PickingMode.Ignore;
            chip.Add(label);

            var close = new Label("×");
            close.AddToClassList("isuzu-pb-filter-chip__close");
            close.RegisterCallback<MouseDownEvent>(evt =>
            {
                if (evt.button == 0)
                {
                    onClose?.Invoke();
                    evt.StopPropagation();
                }
            });
            chip.Add(close);

            parent.Add(chip);
        }

        private string GetTypeDisplayName(string typeName)
        {
            for (var i = 0; i < FilterTypes.Length; i++)
            {
                if (FilterTypes[i].TypeName == typeName)
                {
                    return FilterTypes[i].Display;
                }
            }
            return typeName;
        }

        private void HandleRootKeyDown(KeyDownEvent evt)
        {
            if (!evt.altKey)
            {
                return;
            }

            if (evt.keyCode == KeyCode.LeftArrow)
            {
                this.window.NavigateBack();
                evt.StopPropagation();
            }
            else if (evt.keyCode == KeyCode.RightArrow)
            {
                this.window.NavigateForward();
                evt.StopPropagation();
            }
        }
    }
}
