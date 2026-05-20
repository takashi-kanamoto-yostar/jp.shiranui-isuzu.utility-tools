using System.Collections.Generic;
using System.Linq;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal static class ContextMenuController
    {
        internal static void Show(Rect rect, IReadOnlyList<string> guids, ProjectBrowserWindow window)
        {
            if (guids == null)
            {
                guids = new List<string>();
            }

            // 現在フォルダの解決 (作成先強制ターゲット)
            var currentFolderPath = window != null
                ? AssetCreator.EnsureFolder(window.State.CurrentFolderGuid)
                : "Assets";

            // 空クリック (アセット未選択) → 標準 Project メニューを直接表示
            // Selection は現在フォルダに固定 (フォーカスは奪わない)
            if (guids.Count == 0)
            {
                AssetCreator.PinSelection(currentFolderPath);
                EditorApplication.delayCall += () => EditorUtility.DisplayPopupMenu(rect, "Assets/", null);
                return;
            }

            // 1. Selection.objects を同期 (Unity 標準項目が Selection.objects を参照するため、メニュー構築前に実行)
            ProjectBrowserAssetOperations.SyncUnitySelection(guids);

            var menu = new GenericMenu();

            // 2. Isuzu 上部
            menu.AddItem(new GUIContent("Open"), false, () => OpenAssets(guids));
            menu.AddItem(new GUIContent("Find in Project"), false, () => FindInProject(guids));
            menu.AddItem(new GUIContent("Show in Explorer"), false, () => ShowInExplorer(guids));

            menu.AddSeparator(string.Empty);

            // New Folder: 設計 §4 の必須項目。現在フォルダ直下に作って即リネーム。
            menu.AddItem(new GUIContent("New Folder"), false, () =>
            {
                window?.CreateNewFolder();
            });

            // 3. Create サブメニュー → 標準 Create メニューを delayCall で表示 (Selection 固定下)
            menu.AddItem(new GUIContent("Create..."), false, () =>
            {
                AssetCreator.PinSelection(currentFolderPath);
                EditorApplication.delayCall += () => EditorUtility.DisplayPopupMenu(rect, "Assets/Create", null);
            });

            // 標準項目 (選択依存): Selection.objects が既に同期済みなので問題なし
            menu.AddItem(new GUIContent("Cut"), false, () => ProjectBrowserAssetOperations.Cut(guids));
            menu.AddItem(new GUIContent("Copy"), false, () => ProjectBrowserAssetOperations.Copy(guids));
            menu.AddItem(new GUIContent("Duplicate"), false, () =>
                ProjectBrowserAssetOperations.Duplicate(
                    guids,
                    () => window?.RefreshAssetView(),
                    pasted => window?.AssetView?.SetSelectionByGuids(pasted)));

            if (ProjectBrowserAssetOperations.HasClipboard)
            {
                menu.AddItem(new GUIContent("Paste"), false, () =>
                    ProjectBrowserAssetOperations.Paste(
                        currentFolderPath,
                        () => window?.RefreshAssetView(),
                        pasted => window?.AssetView?.SetSelectionByGuids(pasted)));
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Paste"));
            }

            menu.AddSeparator(string.Empty);

            AddStandardItem(menu, "Reimport", "Assets/Reimport");
            menu.AddItem(new GUIContent("Delete"), false, () =>
                ProjectBrowserAssetOperations.Delete(guids, () => window?.RefreshAssetView()));

            if (guids.Count == 1)
            {
                menu.AddItem(new GUIContent("Rename"), false, () =>
                    ProjectBrowserAssetOperations.Rename(
                        window,
                        guids[0],
                        () => window?.RefreshAssetView(),
                        guid => window?.AssetView?.SetSelectionByGuid(guid)));
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Rename"));
            }

            menu.AddItem(new GUIContent("Copy Path"), false, () => ProjectBrowserAssetOperations.CopyPaths(guids));
            menu.AddItem(new GUIContent("Refresh"), false, AssetDatabase.Refresh);

            menu.AddSeparator(string.Empty);

            // 標準 Project メニュー全体をポップアップ
            menu.AddItem(new GUIContent("Open Standard Project Menu"), false, () =>
            {
                EditorApplication.delayCall += () => EditorUtility.DisplayPopupMenu(rect, "Assets/", null);
            });

            menu.AddSeparator(string.Empty);

            // 4. Isuzu 下部
            // お気に入り (フォルダ単一選択時のみ)
            if (guids.Count == 1 && IsFolder(guids[0]))
            {
                var folderGuid = guids[0];
                var fav = ProjectBrowserSettings.Instance.IsFavorite(folderGuid);
                menu.AddItem(
                    new GUIContent(fav ? "Remove from Favorites" : "Add to Favorites"),
                    false,
                    () => ToggleFavorite(folderGuid));

                AddFolderCommentItems(menu, folderGuid, window);
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Add to Favorites"));
                menu.AddDisabledItem(new GUIContent("Folder Comment/Edit..."));
                menu.AddDisabledItem(new GUIContent("Folder Comment/Clear"));
            }

            // カラーラベル (フォルダ単一選択時のみ)
            if (guids.Count == 1 && IsFolder(guids[0]))
            {
                var folderGuid = guids[0];
                var presets = ProjectBrowserStyles.FolderColorPresets;
                for (var i = 0; i < presets.Length; i++)
                {
                    var idx = i;
                    var colorLocal = presets[i];
                    menu.AddItem(new GUIContent($"Set Folder Color/Preset {idx + 1}"), false,
                        () => ProjectBrowserSettings.Instance.SetFolderColor(folderGuid, colorLocal));
                }
                menu.AddItem(new GUIContent("Set Folder Color/Clear"), false,
                    () => ProjectBrowserSettings.Instance.SetFolderColor(folderGuid, null));
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Set Folder Color"));
            }

            // コレクションへ追加 (1つ以上選択 かつ フォルダ以外)
            if (guids.Count > 0 && !IsAnyFolder(guids))
            {
                var collections = ProjectBrowserSettings.Instance.Collections;
                if (collections == null || collections.Count == 0)
                {
                    menu.AddDisabledItem(new GUIContent("Add to Collection/(コレクションなし)"));
                }
                else
                {
                    var guidsCopy = guids.ToList();
                    foreach (var c in collections)
                    {
                        var localCollection = c;
                        menu.AddItem(new GUIContent($"Add to Collection/{localCollection.Name}"), false,
                            () => AddToCollection(localCollection, guidsCopy));
                    }
                }
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Add to Collection"));
            }

            // コレクションビュー中の Remove from Collection
            // (Window 側で「コレクション表示モード」の場合、別途呼び出し可能)

            menu.ShowAsContext();
        }

        internal static void ShowForCollection(Rect rect, LocalStaticCollection collection, IReadOnlyList<string> guids, ProjectBrowserWindow window)
        {
            if (collection == null || guids == null || guids.Count == 0)
            {
                Show(rect, guids, window);
                return;
            }

            ProjectBrowserAssetOperations.SyncUnitySelection(guids);

            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Open"), false, () => OpenAssets(guids));
            menu.AddItem(new GUIContent("Find in Project"), false, () => FindInProject(guids));
            menu.AddItem(new GUIContent("Show in Explorer"), false, () => ShowInExplorer(guids));

            menu.AddSeparator(string.Empty);

            var guidsCopy = guids.ToList();
            menu.AddItem(new GUIContent($"Remove from Collection: {collection.Name}"), false,
                () => RemoveFromCollection(collection, guidsCopy));

            menu.ShowAsContext();
        }

        private static void AddStandardItem(GenericMenu menu, string display, string menuPath)
        {
            // ExecuteMenuItem は存在しない項目で false を返すが、それは実行時にしか分からない。
            // ここでは常に項目を追加し、実行時に失敗した場合のみログを出す。
            menu.AddItem(new GUIContent(display), false, () =>
            {
                var ok = EditorApplication.ExecuteMenuItem(menuPath);
                if (!ok)
                {
                    Debug.LogWarning($"[IsuzuProjectBrowser] Menu item not found: {menuPath}");
                }
            });
        }

        private static void OpenAssets(IReadOnlyList<string> guids)
        {
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                var obj = AssetDatabase.LoadMainAssetAtPath(path);
                if (obj != null)
                {
                    AssetDatabase.OpenAsset(obj);
                }
            }
        }

        private static void FindInProject(IReadOnlyList<string> guids)
        {
            if (guids.Count == 0)
            {
                return;
            }

            var path = AssetDatabase.GUIDToAssetPath(guids[0]);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            var obj = AssetDatabase.LoadMainAssetAtPath(path);
            if (obj != null)
            {
                IsuzuUtilityTools.UtilityPing.Ping(obj);
            }
        }

        private static void ShowInExplorer(IReadOnlyList<string> guids)
        {
            if (guids.Count == 0)
            {
                return;
            }

            var path = AssetDatabase.GUIDToAssetPath(guids[0]);
            if (!string.IsNullOrEmpty(path))
            {
                EditorUtility.RevealInFinder(path);
            }
        }

        private static bool IsFolder(string guid)
        {
            var entry = ProjectBrowserDatabase.GetEntryByGuid(guid);
            return entry != null && entry.IsFolder;
        }

        private static bool IsAnyFolder(IReadOnlyList<string> guids)
        {
            for (var i = 0; i < guids.Count; i++)
            {
                if (IsFolder(guids[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private static void ToggleFavorite(string folderGuid)
        {
            var settings = ProjectBrowserSettings.Instance;
            if (settings.IsFavorite(folderGuid))
            {
                settings.RemoveFavorite(folderGuid);
            }
            else
            {
                settings.AddFavorite(folderGuid);
            }
        }

        private static void AddFolderCommentItems(GenericMenu menu, string folderGuid, ProjectBrowserWindow window)
        {
            var settings = ProjectBrowserSettings.Instance;
            var hasComment = settings.GetFolderComment(folderGuid) != null;

            menu.AddItem(new GUIContent("Folder Comment/Edit..."), false,
                () => FolderCommentDialog.Open(folderGuid, () => window?.RefreshAssetView()));

            if (hasComment)
            {
                menu.AddItem(new GUIContent("Folder Comment/Clear"), false,
                    () => settings.RemoveFolderComment(folderGuid));
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Folder Comment/Clear"));
            }
        }

        private static void AddToCollection(LocalStaticCollection c, IReadOnlyList<string> guids)
        {
            if (c == null)
            {
                return;
            }

            var changed = false;
            foreach (var g in guids)
            {
                if (!c.AssetGuids.Contains(g))
                {
                    c.AssetGuids.Add(g);
                    changed = true;
                }
            }

            if (changed)
            {
                ProjectBrowserSettings.Instance.NotifyChanged();
            }
        }

        private static void RemoveFromCollection(LocalStaticCollection c, IReadOnlyList<string> guids)
        {
            if (c == null)
            {
                return;
            }

            var changed = false;
            foreach (var g in guids)
            {
                if (c.AssetGuids.Remove(g))
                {
                    changed = true;
                }
            }

            if (changed)
            {
                ProjectBrowserSettings.Instance.NotifyChanged();
            }
        }
    }
}
