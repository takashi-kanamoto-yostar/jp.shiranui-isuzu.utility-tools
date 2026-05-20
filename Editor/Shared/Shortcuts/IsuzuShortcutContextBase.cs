using UnityEditor;
using UnityEditor.ShortcutManagement;

namespace IsuzuUtilityTools.Shared.Shortcuts
{
    /// <summary>
    /// Base class for IShortcutContext implementations bound to a single
    /// <typeparamref name="TWindow"/> instance. Active when that window is focused and
    /// is not currently in an inline rename session.
    /// </summary>
    public abstract class IsuzuShortcutContextBase<TWindow> : IShortcutContext
        where TWindow : EditorWindow
    {
        protected IsuzuShortcutContextBase(TWindow window)
        {
            this.Window = window;
        }

        /// <summary>The window this context is bound to.</summary>
        public TWindow Window { get; }

        /// <summary>
        /// True when shortcuts should fire: window exists, owns keyboard focus, and is
        /// not in a rename session.
        /// </summary>
        public bool active
        {
            get
            {
                if (this.Window == null)
                {
                    return false;
                }
                if (EditorWindow.focusedWindow != this.Window)
                {
                    return false;
                }
                if (this.IsRenaming(this.Window))
                {
                    return false;
                }
                return true;
            }
        }

        /// <summary>
        /// Subclass hook: return true while <paramref name="window"/> is hosting an
        /// inline rename overlay so shortcuts (Enter, F2, Delete, etc.) yield to the
        /// text field.
        /// </summary>
        protected abstract bool IsRenaming(TWindow window);
    }
}
