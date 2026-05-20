using System.Collections.Generic;
using System.Text.RegularExpressions;

using UnityEngine;
using UnityEditor;

using IsuzuUtilityTools.Shared.Rename;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// <see cref="IRenameTarget{T}"/> implementation that backs
    /// <see cref="IsuzuRenameOverlay{Int32}"/> with a GameObject identified by its
    /// instance id. Commits use only public API (<c>Undo.RecordObject</c> +
    /// direct <c>GameObject.name</c> assignment) since Unity's
    /// <c>ObjectNames.SetNameSmartWithInstanceID</c> is internal and inaccessible
    /// from packages. Duplicate suffix " (1)" handling stays in the caller — the
    /// Duplicate command routes through Unity's built-in <c>Edit/Duplicate</c>
    /// menu item which already produces correctly-suffixed names.
    /// </summary>
    internal sealed class HierarchyRenameAdapter : IRenameTarget<int>
    {
        private static readonly Regex NumberedSuffixRegex = new(@"^(.*) \((\d+)\)$", RegexOptions.Compiled);

        public bool CanRename(int id)
        {
            var go = EditorUtility.InstanceIDToObject(id) as GameObject;
            if (go == null)
            {
                return false;
            }
            // Inner prefab children may not be renamed in the Hierarchy.
            return !HierarchyPrefabGuard.IsInnerPrefabChild(go);
        }

        public string GetCurrentName(int id)
        {
            var go = EditorUtility.InstanceIDToObject(id) as GameObject;
            return go != null ? go.name : string.Empty;
        }

        public bool RenameEnded(int id, string newName, bool accepted)
        {
            if (!accepted)
            {
                return false;
            }
            var go = EditorUtility.InstanceIDToObject(id) as GameObject;
            if (go == null)
            {
                return false;
            }

            var trimmed = (newName ?? string.Empty).Trim();
            // Empty rename keeps the original name (no commit, no error).
            if (string.IsNullOrEmpty(trimmed) || trimmed == go.name)
            {
                return false;
            }

            Undo.RecordObject(go, "Rename GameObject");
            var unique = MakeUniqueAmongSiblings(go.transform.parent, trimmed, go);
            go.name = unique;
            EditorUtility.SetDirty(go);
            return true;
        }

        // 同階層 (parent の child / parent == null なら Scene root) で重複する場合に " (1)"
        // (or 既存の連番をインクリメント) を付与してユニーク名を返す。Unity 標準の
        // GameObjectUtility.GetUniqueNameForSibling 相当の挙動を public API のみで実装。
        private static string MakeUniqueAmongSiblings(Transform parent, string baseName, GameObject exclude)
        {
            var existing = new HashSet<string>();
            if (parent != null)
            {
                for (var i = 0; i < parent.childCount; i++)
                {
                    var c = parent.GetChild(i);
                    if (c.gameObject != exclude)
                    {
                        existing.Add(c.gameObject.name);
                    }
                }
            }
            else if (exclude != null && exclude.scene.IsValid())
            {
                // Scene root の同階層
                var roots = exclude.scene.GetRootGameObjects();
                foreach (var r in roots)
                {
                    if (r != exclude)
                    {
                        existing.Add(r.name);
                    }
                }
            }

            if (!existing.Contains(baseName))
            {
                return baseName;
            }

            // 既存の " (N)" サフィックスを検出。あれば N+1 から、なければ baseName + " (1)" から探す。
            var match = NumberedSuffixRegex.Match(baseName);
            var stem = match.Success ? match.Groups[1].Value : baseName;
            var n = match.Success ? int.Parse(match.Groups[2].Value) + 1 : 1;
            string candidate;
            do
            {
                candidate = $"{stem} ({n})";
                n++;
            }
            while (existing.Contains(candidate));
            return candidate;
        }
    }
}
