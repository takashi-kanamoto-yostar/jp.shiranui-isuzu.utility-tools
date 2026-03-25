using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    internal static class HierarchyActiveToggleDrawer
    {
        private const float ToggleSize = 16f;
        private const float RightPadding = 2f;

        /// <summary>
        /// Returns the width consumed on the right side of the row.
        /// </summary>
        internal static float Draw(GameObject go, Rect selectionRect)
        {
            var toggleRect = new Rect(
                selectionRect.xMax - ToggleSize - RightPadding,
                selectionRect.y + (selectionRect.height - ToggleSize) / 2f,
                ToggleSize,
                ToggleSize
            );

            EditorGUI.BeginChangeCheck();
            var isActive = GUI.Toggle(toggleRect, go.activeSelf, GUIContent.none);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(go, "Toggle Active");
                go.SetActive(isActive);
                EditorUtility.SetDirty(go);
            }

            return ToggleSize + RightPadding;
        }
    }
}
