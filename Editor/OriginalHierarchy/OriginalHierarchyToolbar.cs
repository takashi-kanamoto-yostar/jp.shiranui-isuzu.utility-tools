using System;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// IMGUI-based toolbar styled after the UE5 Outliner reference. Drawn at the
    /// top of the Original Hierarchy window. Stateless renderer: each frame the
    /// window calls <see cref="Draw"/> with the current search string and
    /// receives change events back through the public events.
    /// </summary>
    internal sealed class OriginalHierarchyToolbar
    {
        private const float ToolbarHeight = OriginalHierarchyStyles.ToolbarHeight;
        private const float IconButtonSize = 22f;
        private const float IconButtonSpacing = 2f;
        private const float SearchHeight = 22f;
        private const string SearchControlName = "OriginalHierarchyToolbar.Search";

        private bool focusSearchPending;

        /// <summary>Raised when the search field's text changes.</summary>
        public event Action<string> SearchChanged;

        /// <summary>Raised when the Create Empty button is clicked.</summary>
        public event Action CreateEmptyClicked;

        /// <summary>Raised when the Create Folder/Header button is clicked.</summary>
        public event Action CreateFolderClicked;

        /// <summary>Raised when the Refresh button is clicked.</summary>
        public event Action RefreshClicked;

        /// <summary>The toolbar height (so callers can lay out the tree view).</summary>
        public float Height => ToolbarHeight;

        /// <summary>Forces keyboard focus to the search field on the next OnGUI.</summary>
        public void FocusSearch()
        {
            this.focusSearchPending = true;
        }

        /// <summary>
        /// Draws the toolbar inside <paramref name="rect"/> using the current
        /// <paramref name="searchString"/>. Updates state through the public events.
        /// </summary>
        public void Draw(Rect rect, string searchString)
        {
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, OriginalHierarchyStyles.BackgroundToolbar);
                var bottomBorder = new Rect(rect.x, rect.yMax - 1f, rect.width, 1f);
                EditorGUI.DrawRect(bottomBorder, OriginalHierarchyStyles.BorderStrong);
            }

            var inner = new Rect(rect.x + 6f, rect.y + (rect.height - SearchHeight) * 0.5f,
                rect.width - 12f, SearchHeight);
            var x = inner.x;
            var y = inner.y;

            // Refresh icon button
            if (this.DrawIconButton(new Rect(x, y, IconButtonSize, IconButtonSize),
                "Refresh", "Refresh the hierarchy"))
            {
                this.RefreshClicked?.Invoke();
            }
            x += IconButtonSize + IconButtonSpacing;

            // Vertical separator (1px x 16px)
            var sep1 = new Rect(x + 1f, y + 3f, 1f, IconButtonSize - 6f);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(sep1, OriginalHierarchyStyles.BorderInput);
            }
            x += 4f;

            // Search box
            var searchWidth = inner.xMax - x - (IconButtonSize + IconButtonSpacing) * 2 - 4f;
            var searchRect = new Rect(x, y, Mathf.Max(80f, searchWidth), SearchHeight);
            GUI.SetNextControlName(SearchControlName);
            if (this.focusSearchPending)
            {
                EditorGUI.FocusTextInControl(SearchControlName);
                this.focusSearchPending = false;
            }
            EditorGUI.BeginChangeCheck();
            var nextSearch = GUI.TextField(searchRect, searchString ?? string.Empty,
                OriginalHierarchyStyles.ToolbarSearchField);
            if (EditorGUI.EndChangeCheck())
            {
                this.SearchChanged?.Invoke(nextSearch ?? string.Empty);
            }
            x = searchRect.xMax + 4f;

            // Create-empty icon button
            if (this.DrawIconButton(new Rect(x, y, IconButtonSize, IconButtonSize),
                "CreateAddNew", "Create Empty GameObject"))
            {
                this.CreateEmptyClicked?.Invoke();
            }
            x += IconButtonSize + IconButtonSpacing;

            // Create-folder/header icon button
            if (this.DrawIconButton(new Rect(x, y, IconButtonSize, IconButtonSize),
                "Folder Icon", "Create Header"))
            {
                this.CreateFolderClicked?.Invoke();
            }
        }

        private bool DrawIconButton(Rect rect, string iconName, string tooltip)
        {
            var evt = Event.current;
            var hovered = rect.Contains(evt.mousePosition);

            if (evt.type == EventType.Repaint)
            {
                if (hovered)
                {
                    EditorGUI.DrawRect(rect, OriginalHierarchyStyles.BorderInput);
                }
                var iconTex = EditorGUIUtility.IconContent(iconName).image as Texture2D;
                if (iconTex != null)
                {
                    var iconSize = 14f;
                    var ir = new Rect(rect.x + (rect.width - iconSize) * 0.5f,
                        rect.y + (rect.height - iconSize) * 0.5f, iconSize, iconSize);
                    var prev = GUI.color;
                    GUI.color = hovered
                        ? OriginalHierarchyStyles.ForegroundActive
                        : OriginalHierarchyStyles.ForegroundIconHover;
                    GUI.DrawTexture(ir, iconTex, ScaleMode.ScaleToFit, true, 0f);
                    GUI.color = prev;
                }
            }

            if (evt.type == EventType.MouseDown && evt.button == 0 && hovered)
            {
                evt.Use();
                return true;
            }
            // Tooltip support
            GUI.Label(rect, new GUIContent(string.Empty, tooltip));
            return false;
        }
    }
}
