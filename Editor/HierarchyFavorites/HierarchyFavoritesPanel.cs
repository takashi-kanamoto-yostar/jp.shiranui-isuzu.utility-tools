using System.Collections.Generic;
using System.Linq;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditorInternal;

namespace IsuzuUtilityTools.HierarchyFavorites
{
    /// <summary>
    /// Hierarchyウィンドウ下部に表示するFavoritesパネル。
    /// SceneHierarchyWindowHookのOnGUI差し替えから呼び出される純粋なIMGUI描画クラス。
    /// </summary>
    internal static class HierarchyFavoritesPanel
    {
        internal const float HandleHeight = 6f;
        private const float MinPanelHeight = 60f;
        private const float MaxPanelHeight = 600f;
        private const float EntryHeight = 22f;

        // IMGUI描画用の共有ステート
        private static Vector2 scrollPosition;
        private static string searchFilter = string.Empty;
        private static bool needsRefresh = true;
        private static List<SceneGroup> sceneGroups = new();
        private static Dictionary<string, Object> resolvedObjects = new();

        // ReorderableListキャッシュ（シーンGuid → ReorderableList）
        private static Dictionary<string, ReorderableList> reorderableLists = new();

        // ドラッグリサイズ用
        private static bool isDraggingHandle;

        #region Public API

        internal static void MarkDirty()
        {
            needsRefresh = true;
        }

        /// <summary>
        /// SceneHierarchyWindowHookから呼び出されるエントリポイント。
        /// オリジナルOnGUI完了後、復元されたwindowRect内のパネル領域に描画する。
        /// </summary>
        internal static void DrawPanel(EditorWindow window, Rect windowRect, float totalReserved)
        {
            float panelHeight = HierarchyFavoritesSettings.Instance.PanelHeight;
            float panelY = windowRect.height - totalReserved;

            // リサイズハンドル
            var handleRect = new Rect(0, panelY, windowRect.width, HandleHeight);
            DrawHandle(handleRect, window);

            // パネル本体
            var panelRect = new Rect(0, panelY + HandleHeight, windowRect.width, panelHeight);
            GUILayout.BeginArea(panelRect);
            DrawPanelGUI();
            GUILayout.EndArea();
        }

        #endregion

        #region Handle Drag Resize

        private static void DrawHandle(Rect handleRect, EditorWindow window)
        {
            var evt = Event.current;

            // ハンドル描画
            EditorGUI.DrawRect(handleRect, new Color(0.22f, 0.22f, 0.22f, 1f));
            var gripRect = new Rect(handleRect.x + 40, handleRect.y + 2, handleRect.width - 80, 2);
            EditorGUI.DrawRect(gripRect, new Color(0.4f, 0.4f, 0.4f, 1f));

            // リサイズカーソル
            EditorGUIUtility.AddCursorRect(handleRect, MouseCursor.ResizeVertical);

            var controlId = GUIUtility.GetControlID(FocusType.Passive);

            switch (evt.type)
            {
                case EventType.MouseDown when evt.button == 0 && handleRect.Contains(evt.mousePosition):
                    GUIUtility.hotControl = controlId;
                    isDraggingHandle = true;
                    evt.Use();
                    break;

                case EventType.MouseDrag when isDraggingHandle && GUIUtility.hotControl == controlId:
                    var settings = HierarchyFavoritesSettings.Instance;
                    settings.PanelHeight = Mathf.Clamp(
                        settings.PanelHeight - evt.delta.y, MinPanelHeight, MaxPanelHeight);
                    window.Repaint();
                    evt.Use();
                    break;

                case EventType.MouseUp when isDraggingHandle:
                    GUIUtility.hotControl = 0;
                    isDraggingHandle = false;
                    HierarchyFavoritesSettings.Instance.Save();
                    evt.Use();
                    break;
            }
        }

        #endregion

        #region IMGUI Drawing

        private static void DrawPanelGUI()
        {
            // 背景
            var bgRect = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUI.DrawRect(bgRect, new Color(0.2f, 0.2f, 0.2f, 1f));

            if (needsRefresh)
            {
                RefreshGroups();
                needsRefresh = false;
            }

            DrawToolbar();
            DrawFavoritesList();
            DrawDropArea();
        }

        private static void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            GUILayout.Label("Favorites", EditorStyles.boldLabel, GUILayout.Width(60));

            EditorGUI.BeginChangeCheck();
            searchFilter = EditorGUILayout.TextField(
                searchFilter,
                EditorStyles.toolbarSearchField,
                GUILayout.MinWidth(60)
            );
            if (EditorGUI.EndChangeCheck())
            {
                needsRefresh = true;
            }

            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Refresh", EditorStyles.toolbarButton))
            {
                needsRefresh = true;
            }

            EditorGUILayout.EndHorizontal();
        }

        private static void DrawFavoritesList()
        {
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

            if (sceneGroups.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "Hierarchyで右クリック →「お気に入りに追加」\nまたはドラッグ＆ドロップで登録",
                    MessageType.None
                );

                EditorGUILayout.EndScrollView();
                return;
            }

            foreach (var group in sceneGroups)
            {
                if (reorderableLists.TryGetValue(group.SceneGuid, out var list))
                {
                    list.DoLayoutList();
                }
            }

            EditorGUILayout.EndScrollView();
        }

        private static ReorderableList CreateReorderableList(SceneGroup group)
        {
            var list = new ReorderableList(
                group.Entries, typeof(HierarchyFavoriteEntry),
                draggable: true, displayHeader: true,
                displayAddButton: false, displayRemoveButton: true
            );

            list.elementHeight = EntryHeight;

            // ヘッダー: シーン名 + Clearボタン
            list.drawHeaderCallback = rect =>
            {
                var sceneName = System.IO.Path.GetFileNameWithoutExtension(group.ScenePath);
                var headerLabel = group.IsLoaded ? sceneName : $"{sceneName} (未ロード)";

                var labelRect = new Rect(rect.x, rect.y, rect.width - 50, rect.height);
                GUI.Label(labelRect, headerLabel, EditorStyles.boldLabel);

                var clearRect = new Rect(rect.xMax - 45, rect.y + 1, 40, rect.height - 2);
                if (GUI.Button(clearRect, "Clear", EditorStyles.miniButton))
                {
                    if (EditorUtility.DisplayDialog(
                            "Hierarchy Favorites",
                            $"{sceneName} のお気に入りをすべて削除しますか？",
                            "削除", "キャンセル"))
                    {
                        HierarchyFavoritesDatabase.Instance.ClearByScene(group.SceneGuid);
                        needsRefresh = true;
                    }
                }
            };

            // 要素描画: アイコン + 名前
            list.drawElementCallback = (rect, index, isActive, isFocused) =>
            {
                if (index < 0 || index >= group.Entries.Count) return;

                var entry = group.Entries[index];
                resolvedObjects.TryGetValue(entry.GlobalObjectId, out var resolved);
                var isAvailable = resolved != null;

                var iconContent = isAvailable
                    ? EditorGUIUtility.IconContent("GameObject Icon")
                    : EditorGUIUtility.IconContent("console.warnicon.sml");

                var iconRect = new Rect(rect.x, rect.y + 2, 18, EntryHeight - 4);
                GUI.Label(iconRect, iconContent);

                var displayText = isAvailable ? entry.DisplayName : $"{entry.DisplayName} (missing)";
                var style = isAvailable
                    ? HierarchyFavoritesStyles.EntryLabelStyle
                    : HierarchyFavoritesStyles.EntryLabelUnavailableStyle;

                var labelRect = new Rect(rect.x + 22, rect.y, rect.width - 22, EntryHeight);

                // ホバーハイライト
                if (isAvailable && labelRect.Contains(Event.current.mousePosition))
                {
                    EditorGUI.DrawRect(labelRect, new Color(1f, 1f, 1f, 0.05f));
                }

                GUI.Label(labelRect, displayText, style);

                // クリック処理
                HandleEntryClick(labelRect, entry, resolved);
            };

            // 並び替え完了時
            list.onReorderCallbackWithDetails = (_, oldIndex, newIndex) =>
            {
                HierarchyFavoritesDatabase.Instance.ReorderSortOrders(group.Entries);
            };

            // 削除
            list.onRemoveCallback = reorderableList =>
            {
                var index = reorderableList.index;
                if (index >= 0 && index < group.Entries.Count)
                {
                    HierarchyFavoritesDatabase.Instance.RemoveEntry(group.Entries[index].GlobalObjectId);
                    needsRefresh = true;
                }
            };

            // 選択時: PingObject
            list.onSelectCallback = reorderableList =>
            {
                var index = reorderableList.index;
                if (index >= 0 && index < group.Entries.Count)
                {
                    var entry = group.Entries[index];
                    if (resolvedObjects.TryGetValue(entry.GlobalObjectId, out var obj) && obj != null)
                    {
                        Selection.activeObject = obj;
                        EditorGUIUtility.PingObject(obj);
                    }
                }
            };

            return list;
        }

        private static void HandleEntryClick(Rect rect, HierarchyFavoriteEntry entry, Object resolved)
        {
            var e = Event.current;

            if (e.type != EventType.MouseDown || !rect.Contains(e.mousePosition))
            {
                return;
            }

            if (resolved == null)
            {
                return;
            }

            if (e.button == 0 && e.clickCount == 2)
            {
                Selection.activeObject = resolved;
                EditorGUIUtility.PingObject(resolved);
                SceneView.FrameLastActiveSceneView();
                e.Use();
            }
            else if (e.button == 1)
            {
                ShowEntryContextMenu(entry, resolved);
                e.Use();
            }
        }

        private static void ShowEntryContextMenu(HierarchyFavoriteEntry entry, Object resolved)
        {
            var menu = new GenericMenu();

            if (resolved != null)
            {
                menu.AddItem(new GUIContent("選択"), false, () =>
                {
                    Selection.activeObject = resolved;
                    EditorGUIUtility.PingObject(resolved);
                });

                menu.AddItem(new GUIContent("SceneViewでフレーミング"), false, () =>
                {
                    Selection.activeObject = resolved;
                    SceneView.FrameLastActiveSceneView();
                });
            }

            menu.AddSeparator("");

            menu.AddItem(new GUIContent("お気に入りから削除"), false, () =>
            {
                HierarchyFavoritesDatabase.Instance.RemoveEntry(entry.GlobalObjectId);
                needsRefresh = true;
            });

            menu.ShowAsContext();
        }

        #endregion

        #region Drag and Drop

        private static void DrawDropArea()
        {
            var dropRect = GUILayoutUtility.GetRect(0, 24, GUILayout.ExpandWidth(true));

            GUI.Box(dropRect, "D&DでGameObjectを追加", HierarchyFavoritesStyles.DropAreaStyle);

            var e = Event.current;

            switch (e.type)
            {
                case EventType.DragUpdated when dropRect.Contains(e.mousePosition):
                {
                    var hasGameObject = DragAndDrop.objectReferences.Any(o => o is GameObject);

                    if (hasGameObject)
                    {
                        DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                        e.Use();
                    }

                    break;
                }

                case EventType.DragPerform when dropRect.Contains(e.mousePosition):
                {
                    DragAndDrop.AcceptDrag();

                    foreach (var obj in DragAndDrop.objectReferences)
                    {
                        if (obj is GameObject go)
                        {
                            AddFavoriteFromDrop(go);
                        }
                    }

                    needsRefresh = true;
                    e.Use();
                    break;
                }
            }
        }

        private static void AddFavoriteFromDrop(GameObject go)
        {
            var id = GlobalObjectId.GetGlobalObjectIdSlow(go);
            var idString = id.ToString();

            if (HierarchyFavoritesDatabase.Instance.HasEntry(idString))
            {
                return;
            }

            var sceneGuid = id.assetGUID.ToString();
            var scenePath = go.scene.path;
            var hierarchyPath = GetHierarchyPath(go);
            var sortOrder = HierarchyFavoritesDatabase.Instance.GetNextSortOrder(sceneGuid);

            var entry = new HierarchyFavoriteEntry(
                idString, sceneGuid, scenePath,
                go.name, hierarchyPath, sortOrder
            );

            HierarchyFavoritesDatabase.Instance.AddEntry(entry);
        }

        #endregion

        #region Data Refresh

        private static void RefreshGroups()
        {
            sceneGroups.Clear();
            resolvedObjects.Clear();
            reorderableLists.Clear();

            var db = HierarchyFavoritesDatabase.Instance;
            var allEntries = db.Entries;

            if (allEntries.Count == 0)
            {
                return;
            }

            var loadedSceneGuids = new HashSet<string>();

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);

                if (scene.isLoaded && !string.IsNullOrEmpty(scene.path))
                {
                    var guid = AssetDatabase.AssetPathToGUID(scene.path);
                    loadedSceneGuids.Add(guid);
                }
            }

            var grouped = allEntries
                .GroupBy(e => e.SceneGuid)
                .OrderBy(g => loadedSceneGuids.Contains(g.Key) ? 0 : 1)
                .ThenBy(g => g.First().ScenePath);

            var showUnloaded = HierarchyFavoritesSettings.Instance.ShowUnloadedScenes;

            foreach (var group in grouped)
            {
                var isLoaded = loadedSceneGuids.Contains(group.Key);

                if (!isLoaded && !showUnloaded)
                {
                    continue;
                }

                var filteredEntries = ApplySearchFilter(group.OrderBy(e => e.SortOrder).ToList());

                if (filteredEntries.Count == 0)
                {
                    continue;
                }

                sceneGroups.Add(new SceneGroup
                {
                    SceneGuid = group.Key,
                    ScenePath = group.First().ScenePath,
                    IsLoaded = isLoaded,
                    Entries = filteredEntries
                });

                if (isLoaded)
                {
                    ResolveObjects(filteredEntries);
                }
            }

            // 各SceneGroupに対してReorderableListを生成
            foreach (var group in sceneGroups)
            {
                reorderableLists[group.SceneGuid] = CreateReorderableList(group);
            }
        }

        private static List<HierarchyFavoriteEntry> ApplySearchFilter(List<HierarchyFavoriteEntry> entries)
        {
            if (string.IsNullOrEmpty(searchFilter))
            {
                return entries;
            }

            var filter = searchFilter.ToLowerInvariant();
            return entries
                .Where(e =>
                    e.DisplayName.ToLowerInvariant().Contains(filter) ||
                    e.HierarchyPath.ToLowerInvariant().Contains(filter))
                .ToList();
        }

        private static void ResolveObjects(List<HierarchyFavoriteEntry> entries)
        {
            foreach (var entry in entries)
            {
                if (resolvedObjects.ContainsKey(entry.GlobalObjectId))
                {
                    continue;
                }

                if (GlobalObjectId.TryParse(entry.GlobalObjectId, out var id))
                {
                    var obj = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id);
                    resolvedObjects[entry.GlobalObjectId] = obj;

                    if (obj is GameObject go && go.name != entry.DisplayName)
                    {
                        entry.DisplayName = go.name;
                        entry.HierarchyPath = GetHierarchyPath(go);
                    }
                }
            }
        }

        private static string GetHierarchyPath(GameObject go)
        {
            var path = go.name;
            var current = go.transform.parent;

            while (current != null)
            {
                path = $"{current.name}/{path}";
                current = current.parent;
            }

            return path;
        }

        #endregion

        private sealed class SceneGroup
        {
            internal string SceneGuid;
            internal string ScenePath;
            internal bool IsLoaded;
            internal List<HierarchyFavoriteEntry> Entries;
        }
    }
}
