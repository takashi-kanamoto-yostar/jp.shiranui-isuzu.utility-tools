using UnityEngine;
using UnityEditor.ShortcutManagement;

using IsuzuUtilityTools.Shared.Shortcuts;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// Static container for all <c>[Shortcut]</c> attribute methods registered against
    /// <see cref="ProjectBrowserShortcutContext"/>. Each method delegates to the focused
    /// window so multi-window scenarios work via context instance routing.
    /// </summary>
    internal static class ProjectBrowserShortcuts
    {
        // FR-2.4 / FR-2.7: Rename はデフォルトキーを割り当てない (Unity 標準 F2 と衝突するため、
        // ユーザが Shortcut Manager で任意のキーを設定する)。
        [Shortcut(IsuzuShortcutIds.ProjectBrowserRename,
            typeof(ProjectBrowserShortcutContext))]
        private static void Rename(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.BeginRenameActiveItem();
            }
        }

        // FR-2.4 / FR-2.7: Open は Unity 標準と衝突する Return をデフォルト指定しない。
        // ユーザは Shortcut Manager で任意のキーを割り当てる。
        [Shortcut(IsuzuShortcutIds.ProjectBrowserOpen,
            typeof(ProjectBrowserShortcutContext))]
        private static void Open(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.OpenActiveItem();
            }
        }

        [Shortcut(IsuzuShortcutIds.ProjectBrowserFrame,
            typeof(ProjectBrowserShortcutContext),
            KeyCode.F)]
        private static void Frame(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.FrameActiveItem();
            }
        }

        // GoToParent: default = Backspace (Win/Linux), Cmd+UpArrow (macOS).
        // Replaces the previous Backspace -> SoftDelete mapping in EditorCommandRouter.
#if UNITY_EDITOR_OSX
        [Shortcut(IsuzuShortcutIds.ProjectBrowserGoToParent,
            typeof(ProjectBrowserShortcutContext),
            KeyCode.UpArrow,
            ShortcutModifiers.Action)]
#else
        [Shortcut(IsuzuShortcutIds.ProjectBrowserGoToParent,
            typeof(ProjectBrowserShortcutContext),
            KeyCode.Backspace)]
#endif
        private static void GoToParent(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.NavigateToParent();
            }
        }

        [Shortcut(IsuzuShortcutIds.ProjectBrowserHistoryBack,
            typeof(ProjectBrowserShortcutContext),
            KeyCode.LeftArrow,
            ShortcutModifiers.Alt)]
        private static void HistoryBack(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.NavigateBack();
            }
        }

        [Shortcut(IsuzuShortcutIds.ProjectBrowserHistoryForward,
            typeof(ProjectBrowserShortcutContext),
            KeyCode.RightArrow,
            ShortcutModifiers.Alt)]
        private static void HistoryForward(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.NavigateForward();
            }
        }

        [Shortcut(IsuzuShortcutIds.ProjectBrowserNewFolder,
            typeof(ProjectBrowserShortcutContext))]
        private static void NewFolder(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.CreateNewFolder();
            }
        }

        // Delete (SoftDelete): MoveAssetsToTrash without confirmation. Default = Delete key.
        [Shortcut(IsuzuShortcutIds.ProjectBrowserDelete,
            typeof(ProjectBrowserShortcutContext),
            KeyCode.Delete)]
        private static void Delete(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.DeleteSelected(confirm: false);
            }
        }

        // Delete (with confirmation dialog): same MoveAssetsToTrash path, just prompts first.
        // Default = Shift+Delete. AssetDatabase.DeleteAsset (permanent) is never used.
        [Shortcut(IsuzuShortcutIds.ProjectBrowserDeletePermanent,
            typeof(ProjectBrowserShortcutContext),
            KeyCode.Delete,
            ShortcutModifiers.Shift)]
        private static void DeletePermanent(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.DeleteSelected(confirm: true);
            }
        }

        // FR-2.4 / FR-2.7: Duplicate は Unity 標準 Ctrl+D / Cmd+D と衝突するため、
        // デフォルトキーは割り当てない。ユーザが Shortcut Manager で任意キーを設定する。
        [Shortcut(IsuzuShortcutIds.ProjectBrowserDuplicate,
            typeof(ProjectBrowserShortcutContext))]
        private static void Duplicate(ShortcutArguments args)
        {
            if (args.context is ProjectBrowserShortcutContext ctx)
            {
                ctx.Window?.DuplicateSelected();
            }
        }
    }
}
