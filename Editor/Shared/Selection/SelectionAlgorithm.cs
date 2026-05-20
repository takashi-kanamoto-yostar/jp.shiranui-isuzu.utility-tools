using System;
using System.Collections.Generic;
using System.Linq;

namespace IsuzuUtilityTools.Shared.Selection
{
    /// <summary>
    /// Reimplements Unity's <c>InternalEditorUtility.GetNewSelection</c> behavior for
    /// list-style selection (Hierarchy / ProjectBrowser). Pure / stateless: caller owns
    /// the visible order, current selection, active id and anchor id.
    /// </summary>
    public static class SelectionAlgorithm
    {
        /// <summary>
        /// Modifier flags coming from the input event. <c>Action</c> means Ctrl on
        /// Win/Linux and Cmd on macOS.
        /// </summary>
        public enum Modifier
        {
            None,
            Action,
            Shift,
            ShiftAction,
        }

        /// <summary>
        /// Computes the new selection set, active id and anchor id given a click /
        /// arrow-key event at <paramref name="clickedID"/>.
        /// </summary>
        /// <param name="visibleOrder">All currently visible row ids in display order.</param>
        /// <param name="current">The current selection set.</param>
        /// <param name="activeID">Currently active (focused) row id.</param>
        /// <param name="anchor">The previously stored anchor id (lastClickedID). 0 if none.</param>
        /// <param name="clickedID">The row id that was just clicked or moved to.</param>
        /// <param name="mod">Modifier state for the event.</param>
        /// <param name="usingArrowKeys">True if the event came from an arrow / page navigation key.</param>
        /// <param name="allowEmpty">If false, an attempt to deselect everything keeps at least the active id.</param>
        public static (int[] newSelection, int newActive, int newAnchor) ComputeNewSelection(
            IReadOnlyList<int> visibleOrder,
            IReadOnlyCollection<int> current,
            int activeID,
            int anchor,
            int clickedID,
            Modifier mod,
            bool usingArrowKeys,
            bool allowEmpty = true)
        {
            if (visibleOrder == null)
            {
                throw new ArgumentNullException(nameof(visibleOrder));
            }
            current ??= Array.Empty<int>();

            if (mod == Modifier.None)
            {
                return (new[] { clickedID }, clickedID, clickedID);
            }

            if (mod == Modifier.Action)
            {
                if (usingArrowKeys)
                {
                    // Ctrl/Cmd + arrow: only the active row moves, selection set is unchanged.
                    var ids = current.ToArray();
                    return (ids, clickedID, anchor);
                }

                var set = new HashSet<int>(current);
                if (!set.Add(clickedID))
                {
                    set.Remove(clickedID);
                }

                if (!allowEmpty && set.Count == 0)
                {
                    set.Add(clickedID);
                }

                return (set.ToArray(), clickedID, clickedID);
            }

            // Shift / ShiftAction: range based on (anchor -> clicked) in visible order.
            var effectiveAnchor = anchor != 0 ? anchor : activeID;
            var anchorIdx = IndexOf(visibleOrder, effectiveAnchor);
            var clickedIdx = IndexOf(visibleOrder, clickedID);

            if (clickedIdx < 0)
            {
                // Clicked id not in visible order — treat as plain click.
                return (new[] { clickedID }, clickedID, clickedID);
            }

            if (anchorIdx < 0)
            {
                anchorIdx = clickedIdx;
                effectiveAnchor = clickedID;
            }

            var lo = Math.Min(anchorIdx, clickedIdx);
            var hi = Math.Max(anchorIdx, clickedIdx);
            var rangeCount = hi - lo + 1;
            var range = new int[rangeCount];
            for (var i = 0; i < rangeCount; i++)
            {
                range[i] = visibleOrder[lo + i];
            }

            if (mod == Modifier.ShiftAction)
            {
                // Ctrl/Cmd + Shift: union of current and range. Anchor preserved.
                var union = new HashSet<int>(current);
                foreach (var id in range)
                {
                    union.Add(id);
                }
                return (union.ToArray(), clickedID, effectiveAnchor);
            }

            // Modifier.Shift
            // 公式 InternalEditorUtility.GetNewSelection (TreeViewController.noGapsInSelection 経路) と同様、
            // Shift+矢印 / Shift+クリックともに anchor->clicked の range で current を「置換」する。
            // union は Ctrl+Shift+矢印 (Modifier.ShiftAction) 専用。range で置換すれば Shift+Up で
            // 範囲縮小 (FR-1.6) も自然に成立する。
            return (range, clickedID, effectiveAnchor);
        }

        /// <summary>
        /// Returns true when every visible row between the topmost and bottommost
        /// member of <paramref name="current"/> is itself selected (no gaps).
        /// </summary>
        public static bool HasNoGaps(IReadOnlyList<int> visibleOrder, IReadOnlyCollection<int> current)
        {
            if (visibleOrder == null || current == null || current.Count == 0)
            {
                return true;
            }

            var set = current as HashSet<int> ?? new HashSet<int>(current);
            var first = -1;
            var last = -1;
            for (var i = 0; i < visibleOrder.Count; i++)
            {
                if (set.Contains(visibleOrder[i]))
                {
                    if (first < 0)
                    {
                        first = i;
                    }
                    last = i;
                }
            }

            if (first < 0)
            {
                return true;
            }

            for (var i = first; i <= last; i++)
            {
                if (!set.Contains(visibleOrder[i]))
                {
                    return false;
                }
            }
            return true;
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
