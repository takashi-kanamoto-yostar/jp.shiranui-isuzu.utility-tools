using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Centralises restructure / delete / duplicate guards for <see cref="GameObject"/>s
    /// that belong to non-asset prefab instances. Mirrors the rejection semantics
    /// used by Unity's official Scene Hierarchy (FR-5.1).
    /// </summary>
    internal static class HierarchyPrefabGuard
    {
        private const string DialogTitle = "Restructure Prefab Instance";

        /// <summary>
        /// True when <paramref name="go"/> may be re-parented under
        /// <paramref name="newParent"/>. Inner prefab children (non-root, not added
        /// override) are rejected with an info dialog (FR-5.1).
        /// </summary>
        public static bool CanReparent(GameObject go, GameObject newParent)
        {
            if (go == null)
            {
                return false;
            }

            if (IsInnerPrefabChild(go))
            {
                DisplayRestructureDialog();
                return false;
            }

            // Detect impossible cycles ("go is an ancestor of newParent").
            if (newParent != null && IsAncestorOf(go.transform, newParent.transform))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// True when <paramref name="go"/> may be deleted from a hierarchy. Inner
        /// prefab children cannot be deleted directly.
        /// </summary>
        public static bool CanDelete(GameObject go)
        {
            if (go == null)
            {
                return false;
            }
            if (IsInnerPrefabChild(go))
            {
                DisplayRestructureDialog();
                return false;
            }
            return true;
        }

        /// <summary>
        /// True when <paramref name="go"/> may be duplicated in-place. Outermost
        /// prefab instances duplicate as full instances; inner children cannot be
        /// duplicated independently of their root.
        /// </summary>
        public static bool CanDuplicate(GameObject go)
        {
            if (go == null)
            {
                return false;
            }
            if (IsInnerPrefabChild(go))
            {
                DisplayRestructureDialog();
                return false;
            }
            return true;
        }

        /// <summary>
        /// Returns true when <paramref name="go"/> is part of a prefab instance but
        /// is neither the outermost root nor an added-game-object override. These
        /// objects are owned by the prefab asset and must be edited in Prefab Mode.
        /// </summary>
        public static bool IsInnerPrefabChild(GameObject go)
        {
            if (go == null)
            {
                return false;
            }
            return PrefabUtility.IsPartOfNonAssetPrefabInstance(go)
                && !PrefabUtility.IsOutermostPrefabInstanceRoot(go)
                && !PrefabUtility.IsAddedGameObjectOverride(go);
        }

        private static void DisplayRestructureDialog()
        {
            EditorUtility.DisplayDialog(
                DialogTitle,
                "Cannot restructure children of a Prefab Instance. Open the Prefab in Prefab Mode to make structural changes.",
                "OK");
        }

        private static bool IsAncestorOf(Transform ancestor, Transform target)
        {
            if (ancestor == null || target == null)
            {
                return false;
            }
            var t = target.parent;
            while (t != null)
            {
                if (t == ancestor)
                {
                    return true;
                }
                t = t.parent;
            }
            return false;
        }
    }
}
