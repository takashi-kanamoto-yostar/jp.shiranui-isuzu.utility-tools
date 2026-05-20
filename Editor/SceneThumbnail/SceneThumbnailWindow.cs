using System.Collections.Generic;
using System.Linq;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace IsuzuUtilityTools.SceneThumbnail
{
    internal sealed class SceneThumbnailWindow : EditorWindow
    {
        private const float MinThumbnailSize = 64f;
        private const float MaxThumbnailSize = 256f;
        private const float DefaultThumbnailSize = 128f;
        private const float Padding = 8f;
        private const float LabelHeight = 20f;

        private Vector2 scrollPosition;
        private string searchFilter = string.Empty;
        private float thumbnailSize = DefaultThumbnailSize;
        private List<SceneEntry> sceneEntries = new();
        private bool needsRefresh = true;

        [MenuItem("IsuzuUtilityTools/Scene Thumbnails", priority = 20)]
        private static void ShowWindow()
        {
            var window = GetWindow<SceneThumbnailWindow>("Scene Thumbnails");
            window.minSize = new Vector2(300, 200);
        }

        private void OnEnable()
        {
            this.needsRefresh = true;
        }

        private void OnFocus()
        {
            this.needsRefresh = true;
        }

        private void OnGUI()
        {
            if (this.needsRefresh)
            {
                this.RefreshSceneList();
                this.needsRefresh = false;
            }

            this.DrawToolbar();
            EditorGUILayout.Space(4);
            this.DrawSceneGrid();
        }

        #region Toolbar

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            // 検索フィールド
            EditorGUI.BeginChangeCheck();
            this.searchFilter = EditorGUILayout.TextField(
                this.searchFilter,
                EditorStyles.toolbarSearchField,
                GUILayout.MinWidth(100)
            );

            if (EditorGUI.EndChangeCheck())
            {
                this.needsRefresh = true;
            }

            GUILayout.FlexibleSpace();

            // Capture Current Scene ボタン
            if (GUILayout.Button("Capture Current", EditorStyles.toolbarButton))
            {
                this.CaptureCurrentSceneThumbnail();
            }

            // Generate All ボタン
            if (GUILayout.Button("Generate All", EditorStyles.toolbarButton))
            {
                this.GenerateAllThumbnails();
            }

            // Refresh ボタン
            if (GUILayout.Button("Refresh", EditorStyles.toolbarButton))
            {
                this.needsRefresh = true;
                this.Repaint();
            }

            EditorGUILayout.EndHorizontal();

            // サムネイルサイズスライダー
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("Size", GUILayout.Width(30));
            this.thumbnailSize = GUILayout.HorizontalSlider(this.thumbnailSize, MinThumbnailSize, MaxThumbnailSize);
            EditorGUILayout.EndHorizontal();
        }

        #endregion

        #region Scene Grid

        private void DrawSceneGrid()
        {
            var cellWidth = this.thumbnailSize + Padding;
            var cellHeight = this.thumbnailSize + LabelHeight + Padding;
            var viewWidth = this.position.width - 20f;
            var columns = Mathf.Max(1, Mathf.FloorToInt(viewWidth / cellWidth));

            this.scrollPosition = EditorGUILayout.BeginScrollView(this.scrollPosition);

            var filteredEntries = this.GetFilteredEntries();

            if (filteredEntries.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "シーンが見つかりません。\n検索フィルタを確認するか、「Generate All」でサムネイルを生成してください。",
                    MessageType.Info
                );

                EditorGUILayout.EndScrollView();
                return;
            }

            var rows = Mathf.CeilToInt((float)filteredEntries.Count / columns);
            var totalHeight = rows * cellHeight;

            var gridRect = GUILayoutUtility.GetRect(viewWidth, totalHeight);

            for (var i = 0; i < filteredEntries.Count; i++)
            {
                var entry = filteredEntries[i];
                var col = i % columns;
                var row = i / columns;

                var cellRect = new Rect(
                    gridRect.x + col * cellWidth + Padding * 0.5f,
                    gridRect.y + row * cellHeight,
                    this.thumbnailSize,
                    cellHeight
                );

                this.DrawSceneCell(cellRect, entry);
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawSceneCell(Rect cellRect, SceneEntry entry)
        {
            var thumbnailRect = new Rect(
                cellRect.x,
                cellRect.y,
                this.thumbnailSize,
                this.thumbnailSize
            );

            var labelRect = new Rect(
                cellRect.x,
                cellRect.y + this.thumbnailSize,
                this.thumbnailSize,
                LabelHeight
            );

            // 背景
            EditorGUI.DrawRect(thumbnailRect, new Color(0.15f, 0.15f, 0.15f, 1f));

            // サムネイル
            if (entry.Thumbnail != null)
            {
                GUI.DrawTexture(thumbnailRect, entry.Thumbnail, ScaleMode.ScaleToFit);

                // 陳腐化インジケータ
                if (entry.IsStale && SceneThumbnailSettings.Instance.ShowStaleIndicator)
                {
                    var overlayRect = new Rect(thumbnailRect.x, thumbnailRect.y, thumbnailRect.width, thumbnailRect.height);
                    EditorGUI.DrawRect(overlayRect, new Color(1f, 0.5f, 0f, 0.15f));
                }
            }
            else
            {
                // サムネイルなし: プレースホルダー
                var iconContent = EditorGUIUtility.IconContent("SceneAsset Icon");

                if (iconContent != null && iconContent.image != null)
                {
                    var iconSize = Mathf.Min(this.thumbnailSize * 0.5f, 48f);
                    var iconRect = new Rect(
                        thumbnailRect.x + (thumbnailRect.width - iconSize) * 0.5f,
                        thumbnailRect.y + (thumbnailRect.height - iconSize) * 0.5f,
                        iconSize,
                        iconSize
                    );

                    GUI.DrawTexture(iconRect, iconContent.image, ScaleMode.ScaleToFit);
                }
            }

            // ラベル
            var labelStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Clip
            };

            GUI.Label(labelRect, entry.Name, labelStyle);

            // クリックイベント
            var e = Event.current;

            if (e.type == EventType.MouseDown && cellRect.Contains(e.mousePosition))
            {
                if (e.button == 0 && e.clickCount == 2)
                {
                    // ダブルクリック: シーンを開く
                    if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    {
                        EditorSceneManager.OpenScene(entry.Path, OpenSceneMode.Single);
                    }

                    e.Use();
                }
                else if (e.button == 0)
                {
                    // シングルクリック: Projectウィンドウで選択
                    var asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.Path);

                    if (asset != null)
                    {
                        Selection.activeObject = asset;
                        IsuzuUtilityTools.UtilityPing.Ping(asset);
                    }

                    e.Use();
                }
                else if (e.button == 1)
                {
                    // 右クリック: コンテキストメニュー
                    this.ShowContextMenu(entry);
                    e.Use();
                }
            }
        }

        private void ShowContextMenu(SceneEntry entry)
        {
            var menu = new GenericMenu();

            menu.AddItem(new GUIContent("シーンを開く"), false, () =>
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    EditorSceneManager.OpenScene(entry.Path, OpenSceneMode.Single);
                }
            });

            menu.AddSeparator("");

            menu.AddItem(new GUIContent("サムネイルを再生成"), false, () =>
            {
                SceneThumbnailCapture.CaptureScenesAsync(new[] { entry.Path }, () =>
                {
                    this.needsRefresh = true;
                    this.Repaint();
                });
            });

            if (entry.HasThumbnail)
            {
                menu.AddItem(new GUIContent("サムネイルを削除"), false, () =>
                {
                    SceneThumbnailCache.Instance.DeleteThumbnail(entry.Guid);
                    this.needsRefresh = true;
                    this.Repaint();
                    EditorApplication.RepaintProjectWindow();
                });
            }

            menu.AddSeparator("");

            menu.AddItem(new GUIContent("Projectウィンドウで表示"), false, () =>
            {
                var asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.Path);

                if (asset != null)
                {
                    IsuzuUtilityTools.UtilityPing.Ping(asset);
                }
            });

            menu.ShowAsContext();
        }

        #endregion

        #region Data

        private void RefreshSceneList()
        {
            this.sceneEntries.Clear();

            var sceneGuids = AssetDatabase.FindAssets("t:SceneAsset");

            foreach (var guid in sceneGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);

                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                var name = System.IO.Path.GetFileNameWithoutExtension(path);
                var hasThumbnail = SceneThumbnailCache.Instance.HasThumbnail(guid);
                var thumbnail = hasThumbnail ? SceneThumbnailCache.Instance.GetThumbnail(guid) : null;
                var isStale = hasThumbnail && SceneThumbnailCache.Instance.IsThumbnailStale(guid);

                this.sceneEntries.Add(new SceneEntry
                {
                    Guid = guid,
                    Path = path,
                    Name = name,
                    HasThumbnail = hasThumbnail,
                    Thumbnail = thumbnail,
                    IsStale = isStale
                });
            }

            // 名前順にソート
            this.sceneEntries.Sort((a, b) => string.Compare(a.Name, b.Name, System.StringComparison.Ordinal));
        }

        private List<SceneEntry> GetFilteredEntries()
        {
            if (string.IsNullOrEmpty(this.searchFilter))
            {
                return this.sceneEntries;
            }

            var filter = this.searchFilter.ToLowerInvariant();
            return this.sceneEntries
                .Where(e => e.Name.ToLowerInvariant().Contains(filter) || e.Path.ToLowerInvariant().Contains(filter))
                .ToList();
        }

        private void CaptureCurrentSceneThumbnail()
        {
            var scene = SceneManager.GetActiveScene();

            if (string.IsNullOrEmpty(scene.path))
            {
                EditorUtility.DisplayDialog(
                    "Scene Thumbnail",
                    "現在のシーンが保存されていません。先にシーンを保存してください。",
                    "OK"
                );
                return;
            }

            var resolution = SceneThumbnailSettings.Instance.ThumbnailResolution;
            var scenePath = scene.path;

            // Camera.RenderはOnGUI中に呼べないため、delayCallで遅延実行
            SceneThumbnailCapture.CaptureCurrentSceneAsync(resolution, texture =>
            {
                if (texture == null)
                {
                    Debug.LogWarning("[SceneThumbnail] キャプチャに失敗しました。シーンにカメラがあることを確認してください。");
                    return;
                }

                var guid = AssetDatabase.AssetPathToGUID(scenePath);
                SceneThumbnailCache.Instance.SaveThumbnail(guid, texture);
                UnityEngine.Object.DestroyImmediate(texture);

                this.needsRefresh = true;
                this.Repaint();
                EditorApplication.RepaintProjectWindow();

                Debug.Log($"[SceneThumbnail] Captured thumbnail for: {scenePath}");
            });
        }

        private void GenerateAllThumbnails()
        {
            var sceneGuids = AssetDatabase.FindAssets("t:SceneAsset");
            var scenePaths = sceneGuids
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToArray();

            if (scenePaths.Length == 0)
            {
                EditorUtility.DisplayDialog(
                    "Scene Thumbnail",
                    "プロジェクト内にシーンが見つかりません。",
                    "OK"
                );
                return;
            }

            var confirm = EditorUtility.DisplayDialog(
                "Scene Thumbnail",
                $"{scenePaths.Length}個のシーンのサムネイルを生成します。\n現在のシーンが一時的に閉じられます。",
                "生成",
                "キャンセル"
            );

            if (!confirm)
            {
                return;
            }

            SceneThumbnailCapture.CaptureScenesAsync(scenePaths, () =>
            {
                this.needsRefresh = true;
                this.Repaint();
            });
        }

        #endregion

        private sealed class SceneEntry
        {
            internal string Guid;
            internal string Path;
            internal string Name;
            internal bool HasThumbnail;
            internal Texture2D Thumbnail;
            internal bool IsStale;
        }
    }
}
