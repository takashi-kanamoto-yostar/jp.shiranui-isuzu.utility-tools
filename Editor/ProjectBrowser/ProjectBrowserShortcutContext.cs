using IsuzuUtilityTools.Shared.Shortcuts;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// Shortcut Manager context for <see cref="ProjectBrowserWindow"/>. Active while the
    /// window owns keyboard focus and is not in an inline rename session.
    /// </summary>
    internal sealed class ProjectBrowserShortcutContext : IsuzuShortcutContextBase<ProjectBrowserWindow>
    {
        internal ProjectBrowserShortcutContext(ProjectBrowserWindow window)
            : base(window)
        {
        }

        protected override bool IsRenaming(ProjectBrowserWindow window)
            => window != null && window.IsRenaming;
    }
}
