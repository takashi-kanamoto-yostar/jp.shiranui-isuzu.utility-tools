using IsuzuUtilityTools.Shared.Shortcuts;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// <c>IShortcutContext</c> implementation for <see cref="OriginalHierarchyWindow"/>.
    /// Bridges <see cref="IsuzuShortcutContextBase{TWindow}"/> with the window's
    /// inline rename state so shortcuts (F2, Delete, Enter, ...) yield to the
    /// rename overlay when it is active.
    /// </summary>
    internal sealed class OriginalHierarchyShortcutContext : IsuzuShortcutContextBase<OriginalHierarchyWindow>
    {
        public OriginalHierarchyShortcutContext(OriginalHierarchyWindow window) : base(window)
        {
        }

        protected override bool IsRenaming(OriginalHierarchyWindow window)
            => window != null && window.IsRenaming;
    }
}
