using System;
using System.Reflection;

using UnityEditor;

namespace IsuzuUtilityTools.Shared.Selection
{
    /// <summary>
    /// Thin wrapper around <c>Selection.SetSelectionWithActiveInstanceID</c> (internal)
    /// with a static reentrancy guard, used to keep TreeView and the Editor's selection
    /// in sync without recursive <c>selectionChanged</c> dispatches.
    /// </summary>
    public static class SelectionSync
    {
        private static readonly MethodInfo SetSelectionWithActiveInstanceIDMethod =
            typeof(UnityEditor.Selection).GetMethod(
                "SetSelectionWithActiveInstanceID",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(int[]), typeof(int) },
                modifiers: null);

        private static bool suppressed;

        /// <summary>
        /// True while a <see cref="PushSelection"/> call is in flight. Subscribers to
        /// <c>Selection.selectionChanged</c> should early-return when this is true to
        /// avoid feedback loops.
        /// </summary>
        public static bool IsSuppressed => suppressed;

        /// <summary>
        /// Atomically sets both the selection set and the active id. Falls back to the
        /// two-step public API when the internal method is unavailable.
        /// </summary>
        public static void PushSelection(int[] ids, int activeID)
        {
            ids ??= Array.Empty<int>();

            suppressed = true;
            try
            {
                if (SetSelectionWithActiveInstanceIDMethod != null)
                {
                    SetSelectionWithActiveInstanceIDMethod.Invoke(null, new object[] { ids, activeID });
                    return;
                }

                if (ids.Length == 0)
                {
                    UnityEditor.Selection.activeInstanceID = 0;
                }
                else
                {
                    UnityEditor.Selection.instanceIDs = ids;
                    UnityEditor.Selection.activeInstanceID = activeID;
                }
            }
            finally
            {
                suppressed = false;
            }
        }

        /// <summary>
        /// Subscribes <paramref name="handler"/> to <c>Selection.selectionChanged</c>
        /// wrapped in an automatic suppression guard. Returns an <see cref="Action"/>
        /// callers can store and invoke to unsubscribe.
        /// </summary>
        public static Action SubscribeWithGuard(Action handler)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            Action wrapped = () =>
            {
                if (suppressed)
                {
                    return;
                }
                handler();
            };

            UnityEditor.Selection.selectionChanged += wrapped;
            return () => UnityEditor.Selection.selectionChanged -= wrapped;
        }
    }
}
