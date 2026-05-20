using System.Collections.Generic;

using UnityEngine;
using UnityEditor;

using IsuzuUtilityTools.EditorShared;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Routes <c>EventType.ValidateCommand</c> / <c>ExecuteCommand</c> dispatches
    /// received by <see cref="OriginalHierarchyWindow"/> to the appropriate
    /// GameObject-manipulation primitive. Mirrors Unity's Scene Hierarchy
    /// behaviour for Cut / Copy / Paste / Duplicate / Delete / SelectAll /
    /// DeselectAll / InvertSelection / SelectChildren / FrameSelected (FR-2.5).
    /// </summary>
    internal static class HierarchyExecuteCommands
    {
        /// <summary>
        /// Intercepts the command if it matches one of the handled names. Returns
        /// true when the event was consumed (and <c>Event.Use()</c> was called).
        /// </summary>
        public static bool Handle(Event evt, OriginalHierarchyWindow window)
        {
            if (evt == null || window == null)
            {
                return false;
            }
            if (evt.type != EventType.ExecuteCommand && evt.type != EventType.ValidateCommand)
            {
                return false;
            }

            var execute = evt.type == EventType.ExecuteCommand;

            switch (evt.commandName)
            {
                case "Cut":
                    if (execute)
                    {
                        DoCut(window);
                    }
                    evt.Use();
                    return true;
                case "Copy":
                    if (execute)
                    {
                        DoCopy(window);
                    }
                    evt.Use();
                    return true;
                case "Paste":
                    if (execute)
                    {
                        DoPaste(window);
                    }
                    evt.Use();
                    return true;
                case "Duplicate":
                    if (execute)
                    {
                        DoDuplicate(window);
                    }
                    evt.Use();
                    return true;
                case "SoftDelete":
                case "Delete":
                    if (execute)
                    {
                        DoDelete(window);
                    }
                    evt.Use();
                    return true;
                case "SelectAll":
                    if (execute)
                    {
                        DoSelectAll(window);
                    }
                    evt.Use();
                    return true;
                case "DeselectAll":
                    if (execute)
                    {
                        DoDeselectAll(window);
                    }
                    evt.Use();
                    return true;
                case "InvertSelection":
                    if (execute)
                    {
                        DoInvertSelection(window);
                    }
                    evt.Use();
                    return true;
                case "SelectChildren":
                    if (execute)
                    {
                        DoSelectChildren(window);
                    }
                    evt.Use();
                    return true;
                case "FrameSelected":
                    if (execute)
                    {
                        window.FrameActiveItem();
                    }
                    evt.Use();
                    return true;
                case "Find":
                    if (execute)
                    {
                        window.FocusSearch();
                    }
                    evt.Use();
                    return true;
            }
            return false;
        }

        private static void DoCut(OriginalHierarchyWindow window)
        {
            // Cut is implemented as Copy + flag; Unity's Unsupported.* doesn't have a Cut
            // built-in. The window keeps track of cut ids so they can be marked.
            if (window.SelectedInstanceIDs.Count == 0)
            {
                return;
            }
            UnityGameObjectClipboard.Copy();
            window.MarkAsCut(window.SelectedInstanceIDs);
        }

        private static void DoCopy(OriginalHierarchyWindow window)
        {
            if (window.SelectedInstanceIDs.Count == 0)
            {
                return;
            }
            UnityGameObjectClipboard.Copy();
            window.ClearCutState();
        }

        private static void DoPaste(OriginalHierarchyWindow window)
        {
            UnityGameObjectClipboard.Paste();
            // If a cut was outstanding, destroy the original objects now (Cut semantics).
            window.ConsumeCutAfterPaste();
        }

        private static void DoDuplicate(OriginalHierarchyWindow window)
        {
            var selected = CollectAllowed(window.SelectedInstanceIDs, HierarchyPrefabGuard.CanDuplicate);
            if (selected.Count == 0)
            {
                return;
            }
            UnityGameObjectClipboard.Duplicate();
        }

        private static void DoDelete(OriginalHierarchyWindow window)
        {
            var selected = CollectAllowed(window.SelectedInstanceIDs, HierarchyPrefabGuard.CanDelete);
            if (selected.Count == 0)
            {
                return;
            }
            foreach (var go in selected)
            {
                if (go != null)
                {
                    Undo.DestroyObjectImmediate(go);
                }
            }
            window.ClearCutState();
            window.RequestRefresh();
        }

        private static void DoSelectAll(OriginalHierarchyWindow window)
        {
            window.SelectAllVisible();
        }

        private static void DoDeselectAll(OriginalHierarchyWindow window)
        {
            window.DeselectAll();
        }

        private static void DoInvertSelection(OriginalHierarchyWindow window)
        {
            window.InvertSelection();
        }

        private static void DoSelectChildren(OriginalHierarchyWindow window)
        {
            window.SelectChildrenOfSelection();
        }

        private static List<GameObject> CollectAllowed(IReadOnlyList<int> ids, System.Func<GameObject, bool> predicate)
        {
            var result = new List<GameObject>(ids.Count);
            foreach (var id in ids)
            {
                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (go != null && predicate(go))
                {
                    result.Add(go);
                }
            }
            return result;
        }
    }
}
