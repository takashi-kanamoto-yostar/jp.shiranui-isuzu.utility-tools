using System.Collections.Generic;

using UnityEngine;

namespace IsuzuUtilityTools.Shared.Keyboard
{
    /// <summary>
    /// Keyboard navigation for flat list-style UIs (Hierarchy / ProjectBrowser rows).
    /// Handles Up / Down (±1), Home / End (clamp), and PageUp / PageDown
    /// (±<c>rowsPerPage</c>). Left / Right and tree-expand behaviour are intentionally
    /// out of scope and left to the caller.
    /// </summary>
    public static class ListKeyboardNavigator
    {
        /// <summary>
        /// Returns the new active id if <paramref name="evt"/> is a recognised
        /// navigation key, otherwise null. The event is not consumed; the caller is
        /// responsible for <c>Event.Use()</c> when a non-null result is acted upon.
        /// </summary>
        public static int? HandleKey(
            Event evt,
            IReadOnlyList<int> visibleOrder,
            int activeID,
            int rowsPerPage)
        {
            if (evt == null || visibleOrder == null || visibleOrder.Count == 0)
            {
                return null;
            }
            if (evt.type != EventType.KeyDown)
            {
                return null;
            }

            var currentIdx = IndexOf(visibleOrder, activeID);
            var last = visibleOrder.Count - 1;

            switch (evt.keyCode)
            {
                case KeyCode.UpArrow:
                    if (currentIdx < 0)
                    {
                        return visibleOrder[0];
                    }
                    return currentIdx > 0 ? visibleOrder[currentIdx - 1] : visibleOrder[0];

                case KeyCode.DownArrow:
                    if (currentIdx < 0)
                    {
                        return visibleOrder[0];
                    }
                    return currentIdx < last ? visibleOrder[currentIdx + 1] : visibleOrder[last];

                case KeyCode.Home:
                    return visibleOrder[0];

                case KeyCode.End:
                    return visibleOrder[last];

                case KeyCode.PageUp:
                    if (currentIdx < 0)
                    {
                        return visibleOrder[0];
                    }
                    return visibleOrder[Mathf.Max(0, currentIdx - Mathf.Max(1, rowsPerPage))];

                case KeyCode.PageDown:
                    if (currentIdx < 0)
                    {
                        return visibleOrder[0];
                    }
                    return visibleOrder[Mathf.Min(last, currentIdx + Mathf.Max(1, rowsPerPage))];

                default:
                    return null;
            }
        }

        private static int IndexOf(IReadOnlyList<int> list, int value)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] == value)
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
