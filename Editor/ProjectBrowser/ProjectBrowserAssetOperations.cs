using System;
using System.Collections.Generic;
using System.Linq;

using UnityEngine;
using UnityEditor;

using IsuzuUtilityTools.Shared.Clipboard;
using IsuzuUtilityTools.Shared.Selection;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// Thin facade over <see cref="IsuzuAssetClipboard"/> plus a few convenience helpers
    /// (Duplicate, Delete, Copy Path, Rename). State is no longer maintained locally —
    /// the shared clipboard owns Cut/Copy/Paste; this class just translates
    /// guid-shaped call sites into the path-shaped shared API. Modal prompts are kept
    /// only as a fallback when the inline rename overlay cannot be displayed.
    /// </summary>
    internal static class ProjectBrowserAssetOperations
    {
        internal static bool HasClipboard => IsuzuAssetClipboard.State != IsuzuAssetClipboard.Op.None;

        internal static void SyncUnitySelection(IReadOnlyList<string> guids)
        {
            // FR-1.9: Selection.objects 直接代入を禁止。SelectionSync.PushSelection 経由で同期する。
            var ids = ResolveInstanceIDs(guids);
            var activeID = ids.Length > 0 ? ids[ids.Length - 1] : 0;
            SelectionSync.PushSelection(ids, activeID);
        }

        private static int[] ResolveInstanceIDs(IReadOnlyList<string> guids)
        {
            var paths = GetAssetPaths(guids);
            var ids = new List<int>(paths.Count);
            foreach (var path in paths)
            {
                var obj = AssetDatabase.LoadMainAssetAtPath(path);
                if (obj != null)
                {
                    ids.Add(obj.GetInstanceID());
                }
            }
            return ids.ToArray();
        }

        internal static bool Rename(ProjectBrowserWindow window, string guid, Action refresh, Action<string> selectGuid)
        {
            if (window == null)
            {
                return false;
            }
            window.RenameAdapter.BeginRename(window, guid, refresh, selectGuid);
            return true;
        }

        internal static bool Delete(IReadOnlyList<string> guids, Action refresh, bool confirm = true)
        {
            // FR-8.7: project roots (Assets, package roots) と immutable package は
            // 破壊的操作の対象から除外する。
            var paths = FilterDestructive(GetAssetPaths(guids)).ToArray();
            if (paths.Length == 0)
            {
                return false;
            }

            // FR-8.6:
            //   confirm == true  (Delete / Shift+Delete) → 確認ダイアログ → MoveAssetsToTrash
            //   confirm == false (SoftDelete / Backspace) → 確認なしで MoveAssetsToTrash
            // どちらも OS ゴミ箱経由で復元可能とし、AssetDatabase.DeleteAsset (永久削除) は呼ばない。
            if (confirm)
            {
                var message = paths.Length == 1
                    ? $"Move \"{paths[0]}\" to the trash?"
                    : $"Move {paths.Length} assets to the trash?";

                if (!EditorUtility.DisplayDialog("Delete", message, "Delete", "Cancel"))
                {
                    return false;
                }
            }

            var failed = new List<string>();
            AssetDatabase.MoveAssetsToTrash(paths, failed);

            AssetDatabase.Refresh();
            refresh?.Invoke();
            return failed.Count < paths.Length;
        }

        internal static bool Duplicate(IReadOnlyList<string> guids, Action refresh, Action<IReadOnlyList<string>> selectGuids)
        {
            // FR-8.7: project roots / immutable package は複製対象から除外する。
            var paths = FilterDestructive(GetAssetPaths(guids)).ToArray();
            if (paths.Length == 0)
            {
                return false;
            }

            var createdGuids = new List<string>(paths.Length);

            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var path in paths)
                {
                    var unique = AssetDatabase.GenerateUniqueAssetPath(path);

                    if (!AssetDatabase.CopyAsset(path, unique))
                    {
                        Debug.LogWarning($"[IsuzuProjectBrowser] Duplicate failed: {path}");
                        continue;
                    }

                    var guid = AssetDatabase.AssetPathToGUID(unique);
                    if (!string.IsNullOrEmpty(guid))
                    {
                        createdGuids.Add(guid);
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            if (createdGuids.Count == 0)
            {
                return false;
            }

            AssetDatabase.Refresh();
            refresh?.Invoke();
            selectGuids?.Invoke(createdGuids);
            return true;
        }

        private static IEnumerable<string> FilterDestructive(IEnumerable<string> paths)
        {
            if (paths == null)
            {
                yield break;
            }
            foreach (var path in paths)
            {
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }
                if (IsuzuAssetClipboard.IsRootOrImmutable(path))
                {
                    continue;
                }
                yield return path;
            }
        }

        internal static bool Copy(IReadOnlyList<string> guids)
        {
            var paths = GetAssetPaths(guids);
            IsuzuAssetClipboard.CopyAssets(paths);
            SyncUnitySelection(guids);
            return paths.Count > 0;
        }

        internal static bool Cut(IReadOnlyList<string> guids)
        {
            var paths = GetAssetPaths(guids);
            IsuzuAssetClipboard.CutAssets(paths);
            SyncUnitySelection(guids);
            return paths.Count > 0;
        }

        internal static bool Paste(
            string targetFolderPath,
            Action refresh,
            Action<IReadOnlyList<string>> selectGuids)
        {
            if (!HasClipboard)
            {
                return false;
            }

            targetFolderPath = AssetCreator.NormalizeWritable(targetFolderPath);
            var pasted = IsuzuAssetClipboard.PasteToFolder(targetFolderPath);
            if (pasted.Count == 0)
            {
                return false;
            }

            AssetDatabase.Refresh();
            refresh?.Invoke();
            var pastedGuids = pasted
                .Select(AssetDatabase.AssetPathToGUID)
                .Where(g => !string.IsNullOrEmpty(g))
                .ToList();
            selectGuids?.Invoke(pastedGuids);
            return true;
        }

        internal static bool CopyPaths(IReadOnlyList<string> guids)
        {
            var paths = GetAssetPaths(guids);
            if (paths.Count == 0)
            {
                return false;
            }
            EditorGUIUtility.systemCopyBuffer = string.Join(Environment.NewLine, paths);
            return true;
        }

        private static List<string> GetExistingGuids(IReadOnlyList<string> guids)
        {
            if (guids == null)
            {
                return new List<string>();
            }

            return guids
                .Where(g => !string.IsNullOrEmpty(g))
                .Where(g => !string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(g)))
                .Distinct()
                .ToList();
        }

        private static List<string> GetAssetPaths(IReadOnlyList<string> guids)
        {
            return GetExistingGuids(guids)
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToList();
        }

    }
}
