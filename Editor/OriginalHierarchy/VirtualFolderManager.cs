using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Virtual folder CRUD and GlobalObjectId resolution for the Original Hierarchy window.
    /// Members are stored either as raw GlobalObjectId strings (saved scenes) or
    /// "instanceid:NNN" fallbacks (unsaved scenes). Fallbacks are promoted to
    /// GlobalObjectId form on scene save.
    /// </summary>
    internal static class VirtualFolderManager
    {
        private const string InstanceIdPrefix = "instanceid:";

        /// <summary>
        /// Creates a new virtual folder under the given parent and returns its folderId.
        /// </summary>
        internal static string CreateFolder(string sceneGuid, string parentFolderId, string name)
        {
            var folderId = Guid.NewGuid().ToString("N");
            var folder = new VirtualFolder(folderId, string.IsNullOrEmpty(name) ? "New Folder" : name,
                string.IsNullOrEmpty(parentFolderId) ? null : parentFolderId,
                sceneGuid);
            OriginalHierarchySettings.Data.Folders.Add(folder);
            OriginalHierarchySettings.Save();
            return folderId;
        }

        /// <summary>
        /// Deletes a virtual folder. When <paramref name="recursive"/> is false (default),
        /// child folders and members are promoted to the deleted folder's parent (root if
        /// none). When true, all descendant folders are also removed; their GameObject
        /// members fall back to the scene root (members are NEVER deleted from the scene).
        /// </summary>
        internal static void DeleteFolder(string folderId, bool recursive = false)
        {
            if (string.IsNullOrEmpty(folderId))
            {
                return;
            }

            var folders = OriginalHierarchySettings.Data.Folders;
            var target = FindFolderById(folderId);

            if (target == null)
            {
                return;
            }

            if (recursive)
            {
                var toRemove = new List<string> { folderId };
                CollectDescendantFolderIds(folderId, toRemove);
                folders.RemoveAll(f => toRemove.Contains(f.FolderId));
            }
            else
            {
                var newParent = target.ParentFolderId;

                // 子フォルダを親フォルダに昇格
                foreach (var f in folders)
                {
                    if (f.ParentFolderId == folderId)
                    {
                        f.ParentFolderId = newParent;
                    }
                }

                // メンバーを親フォルダに移動 (親がnull=ルートならフォルダ所属を解除)
                if (!string.IsNullOrEmpty(newParent))
                {
                    var parent = FindFolderById(newParent);

                    if (parent != null)
                    {
                        foreach (var memberId in target.Members)
                        {
                            if (!parent.Members.Contains(memberId))
                            {
                                parent.Members.Add(memberId);
                            }
                        }
                    }
                }

                folders.Remove(target);
            }

            OriginalHierarchySettings.Save();
        }

        /// <summary>
        /// Renames a virtual folder.
        /// </summary>
        internal static void RenameFolder(string folderId, string newName)
        {
            if (string.IsNullOrEmpty(folderId) || string.IsNullOrEmpty(newName))
            {
                return;
            }

            var folder = FindFolderById(folderId);

            if (folder == null)
            {
                return;
            }

            folder.Name = newName;
            OriginalHierarchySettings.Save();
        }

        /// <summary>
        /// Moves a member from one folder to another. Pass null/empty for
        /// <paramref name="toFolderId"/> to remove the membership entirely.
        /// </summary>
        internal static void MoveMember(string memberId, string fromFolderId, string toFolderId)
        {
            if (string.IsNullOrEmpty(memberId))
            {
                return;
            }

            if (!string.IsNullOrEmpty(fromFolderId))
            {
                var from = FindFolderById(fromFolderId);
                from?.Members.Remove(memberId);
            }
            else
            {
                // fromが指定されていなくても、他のフォルダに属している場合は除去 (一意性確保)
                RemoveMemberFromAllFolders(memberId);
            }

            if (!string.IsNullOrEmpty(toFolderId))
            {
                var to = FindFolderById(toFolderId);

                if (to != null && !to.Members.Contains(memberId))
                {
                    to.Members.Add(memberId);
                }
            }

            OriginalHierarchySettings.Save();
        }

        /// <summary>
        /// Moves a folder under a new parent. Rejects the move if it would form a cycle
        /// (i.e. the new parent is the folder itself or a descendant).
        /// </summary>
        internal static bool MoveFolder(string folderId, string newParentFolderId, string newSceneGuid = null)
        {
            if (string.IsNullOrEmpty(folderId))
            {
                return false;
            }

            var folder = FindFolderById(folderId);

            if (folder == null)
            {
                return false;
            }

            // 同じ位置への移動は何もしない
            // 循環参照チェック: 自分自身が新しい親になることはできない
            if (folderId == newParentFolderId)
            {
                Debug.LogWarning($"[IsuzuOriginalHierarchy] Cannot move folder into itself: {folder.Name}");
                return false;
            }

            // 新しい親が自分の子孫であれば拒否
            if (!string.IsNullOrEmpty(newParentFolderId) && IsDescendantOf(newParentFolderId, folderId))
            {
                Debug.LogWarning($"[IsuzuOriginalHierarchy] Cannot move folder into its own descendant: {folder.Name}");
                return false;
            }

            var normalizedParentId = string.IsNullOrEmpty(newParentFolderId) ? null : newParentFolderId;
            var targetSceneGuid = string.IsNullOrEmpty(newSceneGuid) ? folder.SceneGuid : newSceneGuid;

            if (!string.IsNullOrEmpty(normalizedParentId))
            {
                var parent = FindFolderById(normalizedParentId);

                if (parent == null)
                {
                    return false;
                }

                targetSceneGuid = parent.SceneGuid;
            }

            if (folder.ParentFolderId == normalizedParentId && folder.SceneGuid == targetSceneGuid)
            {
                return false;
            }

            folder.ParentFolderId = normalizedParentId;

            if (!string.IsNullOrEmpty(targetSceneGuid) && folder.SceneGuid != targetSceneGuid)
            {
                ApplySceneGuidRecursive(folderId, targetSceneGuid);
            }

            OriginalHierarchySettings.Save();
            return true;
        }

        /// <summary>
        /// Resolves a member id back to a live GameObject. Supports both
        /// "instanceid:NNN" fallbacks and GlobalObjectId-formatted strings.
        /// Returns null when the object cannot be resolved (scene unloaded, etc.).
        /// </summary>
        internal static GameObject ResolveMember(string memberId)
        {
            if (string.IsNullOrEmpty(memberId))
            {
                return null;
            }

            if (memberId.StartsWith(InstanceIdPrefix, StringComparison.Ordinal))
            {
                var idStr = memberId.Substring(InstanceIdPrefix.Length);

                if (int.TryParse(idStr, out var instanceId))
                {
                    return EditorUtility.InstanceIDToObject(instanceId) as GameObject;
                }

                return null;
            }

            if (GlobalObjectId.TryParse(memberId, out var gid))
            {
                return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as GameObject;
            }

            return null;
        }

        /// <summary>
        /// Promotes every "instanceid:" member entry that belongs to the saved scene
        /// to a GlobalObjectId-formatted entry. Called automatically on sceneSaved.
        /// </summary>
        internal static void PromoteInstanceIdsToGlobalObjectId(Scene scene)
        {
            if (!scene.IsValid())
            {
                return;
            }

            var sceneGuid = AssetDatabase.AssetPathToGUID(scene.path);

            if (string.IsNullOrEmpty(sceneGuid))
            {
                return;
            }

            var changed = false;
            var folders = OriginalHierarchySettings.Data.Folders;

            // 未保存時に scene:{handle} で作成されたフォルダを、保存後の asset GUID へ昇格させる
            var preSaveSceneId = $"scene:{scene.handle}";

            foreach (var folder in folders)
            {
                if (folder.SceneGuid == preSaveSceneId)
                {
                    folder.SceneGuid = sceneGuid;
                    changed = true;
                }
            }

            foreach (var folder in folders)
            {
                if (folder.SceneGuid != sceneGuid)
                {
                    continue;
                }

                var members = folder.Members;

                for (var i = 0; i < members.Count; i++)
                {
                    var memberId = members[i];

                    if (!memberId.StartsWith(InstanceIdPrefix, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var idStr = memberId.Substring(InstanceIdPrefix.Length);

                    if (!int.TryParse(idStr, out var instanceId))
                    {
                        continue;
                    }

                    var go = EditorUtility.InstanceIDToObject(instanceId) as GameObject;

                    if (go == null)
                    {
                        continue;
                    }

                    // GameObjectが対象シーンに属しているか確認
                    if (go.scene != scene)
                    {
                        continue;
                    }

                    var gid = GlobalObjectId.GetGlobalObjectIdSlow(go);
                    var newId = gid.ToString();

                    if (string.IsNullOrEmpty(newId) || newId == memberId)
                    {
                        continue;
                    }

                    members[i] = newId;
                    changed = true;
                }
            }

            if (changed)
            {
                OriginalHierarchySettings.Save();
            }
        }

        /// <summary>
        /// Returns the canonical member id for a GameObject. Unsaved scenes yield
        /// "instanceid:NNN"; saved scenes yield the GlobalObjectId string form.
        /// </summary>
        internal static string GetMemberId(GameObject go)
        {
            if (go == null)
            {
                return null;
            }

            var scene = go.scene;

            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path))
            {
                return $"{InstanceIdPrefix}{go.GetInstanceID()}";
            }

            var gid = GlobalObjectId.GetGlobalObjectIdSlow(go);
            return gid.ToString();
        }

        /// <summary>
        /// Returns the folderId that contains the given member, or null when unowned.
        /// </summary>
        internal static string FindFolderOfMember(string memberId)
        {
            if (string.IsNullOrEmpty(memberId))
            {
                return null;
            }

            foreach (var folder in OriginalHierarchySettings.Data.Folders)
            {
                if (folder.Members.Contains(memberId))
                {
                    return folder.FolderId;
                }
            }

            return null;
        }

        /// <summary>
        /// Returns every virtual folder anchored in the given scene (by sceneGuid).
        /// </summary>
        internal static IReadOnlyList<VirtualFolder> GetFoldersInScene(string sceneGuid)
        {
            var result = new List<VirtualFolder>();

            if (string.IsNullOrEmpty(sceneGuid))
            {
                return result;
            }

            foreach (var folder in OriginalHierarchySettings.Data.Folders)
            {
                if (folder.SceneGuid == sceneGuid)
                {
                    result.Add(folder);
                }
            }

            return result;
        }

        /// <summary>
        /// Adds a member to a folder. Removes the member from any other folder first
        /// to keep membership unique across folders.
        /// </summary>
        internal static void AddMember(string memberId, string folderId)
        {
            if (string.IsNullOrEmpty(memberId) || string.IsNullOrEmpty(folderId))
            {
                return;
            }

            var folder = FindFolderById(folderId);

            if (folder == null)
            {
                return;
            }

            RemoveMemberFromAllFolders(memberId);

            if (!folder.Members.Contains(memberId))
            {
                folder.Members.Add(memberId);
            }

            OriginalHierarchySettings.Save();
        }

        /// <summary>
        /// Removes the member from every folder it might be registered in.
        /// </summary>
        internal static void RemoveMember(string memberId)
        {
            if (string.IsNullOrEmpty(memberId))
            {
                return;
            }

            if (RemoveMemberFromAllFolders(memberId))
            {
                OriginalHierarchySettings.Save();
            }
        }

        private static void ApplySceneGuidRecursive(string folderId, string sceneGuid)
        {
            var folder = FindFolderById(folderId);

            if (folder == null)
            {
                return;
            }

            folder.SceneGuid = sceneGuid;
            MoveMembersToScene(folder, sceneGuid);

            foreach (var child in OriginalHierarchySettings.Data.Folders)
            {
                if (child.ParentFolderId == folderId)
                {
                    ApplySceneGuidRecursive(child.FolderId, sceneGuid);
                }
            }
        }

        private static void MoveMembersToScene(VirtualFolder folder, string sceneGuid)
        {
            if (folder == null || string.IsNullOrEmpty(sceneGuid))
            {
                return;
            }

            var targetScene = FindSceneById(sceneGuid);

            if (!targetScene.IsValid())
            {
                return;
            }

            for (var i = 0; i < folder.Members.Count; i++)
            {
                var memberId = folder.Members[i];
                var go = ResolveMember(memberId);

                if (go == null || go.scene == targetScene)
                {
                    continue;
                }

                var oldScene = go.scene;

                if (go.transform.parent != null)
                {
                    Undo.SetTransformParent(go.transform, null, "Move Folder To Scene");
                }

                Undo.MoveGameObjectToScene(go, targetScene, "Move Folder To Scene");
                EditorSceneManager.MarkSceneDirty(targetScene);

                if (oldScene.IsValid())
                {
                    EditorSceneManager.MarkSceneDirty(oldScene);
                }

                var updatedMemberId = GetMemberId(go);

                if (!string.IsNullOrEmpty(updatedMemberId))
                {
                    folder.Members[i] = updatedMemberId;
                }
            }
        }

        private static Scene FindSceneById(string sceneGuid)
        {
            if (string.IsNullOrEmpty(sceneGuid))
            {
                return default;
            }

            var sceneCount = SceneManager.sceneCount;

            for (var i = 0; i < sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);

                if (HierarchyDatabase.GetSceneId(scene) == sceneGuid)
                {
                    return scene;
                }
            }

            return default;
        }

        private static void OnSceneSaved(Scene scene)
        {
            PromoteInstanceIdsToGlobalObjectId(scene);
        }

        internal static VirtualFolder FindFolderById(string folderId)
        {
            if (string.IsNullOrEmpty(folderId))
            {
                return null;
            }

            foreach (var folder in OriginalHierarchySettings.Data.Folders)
            {
                if (folder.FolderId == folderId)
                {
                    return folder;
                }
            }

            return null;
        }

        private static bool IsDescendantOf(string candidateId, string ancestorId)
        {
            // candidate の親チェーンを辿り、ancestor に到達すれば descendant
            var current = FindFolderById(candidateId);
            var safety = 0;

            while (current != null && safety < 4096)
            {
                if (current.FolderId == ancestorId)
                {
                    return true;
                }

                if (string.IsNullOrEmpty(current.ParentFolderId))
                {
                    return false;
                }

                current = FindFolderById(current.ParentFolderId);
                safety++;
            }

            return false;
        }

        private static void CollectDescendantFolderIds(string rootFolderId, List<string> output)
        {
            foreach (var folder in OriginalHierarchySettings.Data.Folders)
            {
                if (folder.ParentFolderId == rootFolderId)
                {
                    output.Add(folder.FolderId);
                    CollectDescendantFolderIds(folder.FolderId, output);
                }
            }
        }

        private static bool RemoveMemberFromAllFolders(string memberId)
        {
            var removed = false;

            foreach (var folder in OriginalHierarchySettings.Data.Folders)
            {
                if (folder.Members.Remove(memberId))
                {
                    removed = true;
                }
            }

            return removed;
        }
    }
}
