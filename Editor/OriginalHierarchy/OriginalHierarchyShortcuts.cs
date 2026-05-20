using UnityEngine;
using UnityEditor.ShortcutManagement;

using IsuzuUtilityTools.Shared.Shortcuts;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Static collection of <c>[Shortcut]</c> attribute hosts for the Original
    /// Hierarchy window. Bound to <see cref="OriginalHierarchyShortcutContext"/>
    /// so that they only fire while the window is focused and not in a rename
    /// session.
    /// </summary>
    /// <remarks>
    /// All IDs come from <see cref="IsuzuShortcutIds"/>. Defaults follow FR-2.4:
    /// keys that collide with Unity built-in shortcuts (F2, Delete, ...) are
    /// left unassigned so the user can configure them via the Shortcuts Manager.
    /// </remarks>
    internal static class OriginalHierarchyShortcuts
    {
        // Default = F2 (Unity Hierarchy parity on Windows/Linux). macOS users can
        // remap via the Shortcuts Manager.
        [Shortcut(IsuzuShortcutIds.OriginalHierarchyRename, typeof(OriginalHierarchyShortcutContext), KeyCode.F2)]
        private static void Rename(ShortcutArguments args)
        {
            if (args.context is OriginalHierarchyShortcutContext ctx && ctx.Window != null)
            {
                ctx.Window.BeginRenameActiveItem();
            }
        }

        [Shortcut(IsuzuShortcutIds.OriginalHierarchyFrame, typeof(OriginalHierarchyShortcutContext), KeyCode.F)]
        private static void Frame(ShortcutArguments args)
        {
            if (args.context is OriginalHierarchyShortcutContext ctx && ctx.Window != null)
            {
                ctx.Window.FrameActiveItem();
            }
        }

        [Shortcut(IsuzuShortcutIds.OriginalHierarchyExpandAll, typeof(OriginalHierarchyShortcutContext))]
        private static void ExpandAll(ShortcutArguments args)
        {
            if (args.context is OriginalHierarchyShortcutContext ctx && ctx.Window != null)
            {
                ctx.Window.ExpandAll();
            }
        }

        [Shortcut(IsuzuShortcutIds.OriginalHierarchyCollapseAll, typeof(OriginalHierarchyShortcutContext))]
        private static void CollapseAll(ShortcutArguments args)
        {
            if (args.context is OriginalHierarchyShortcutContext ctx && ctx.Window != null)
            {
                ctx.Window.CollapseAll();
            }
        }

        [Shortcut(IsuzuShortcutIds.OriginalHierarchySetAsDefaultParent, typeof(OriginalHierarchyShortcutContext))]
        private static void SetAsDefaultParent(ShortcutArguments args)
        {
            if (args.context is OriginalHierarchyShortcutContext ctx && ctx.Window != null)
            {
                ctx.Window.SetActiveAsDefaultParent();
            }
        }

        [Shortcut(IsuzuShortcutIds.OriginalHierarchyToggleActive, typeof(OriginalHierarchyShortcutContext),
            KeyCode.A, ShortcutModifiers.Alt | ShortcutModifiers.Shift)]
        private static void ToggleActive(ShortcutArguments args)
        {
            if (args.context is OriginalHierarchyShortcutContext ctx && ctx.Window != null)
            {
                ctx.Window.ToggleActiveOnSelection();
            }
        }
    }
}
