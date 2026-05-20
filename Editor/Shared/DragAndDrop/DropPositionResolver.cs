using UnityEngine;

namespace IsuzuUtilityTools.Shared.DragAndDrop
{
    /// <summary>
    /// Resolves where (above / upon / below a row) a drop should land based on the
    /// cursor's vertical offset, matching Unity's <c>TreeViewDragging</c> (4 px bands).
    /// </summary>
    public static class DropPositionResolver
    {
        /// <summary>The relative position of the cursor compared to a row.</summary>
        public enum DropPosition
        {
            Above,
            Upon,
            Below,
        }

        /// <summary>
        /// Default half-height (in pixels) of the Above / Below bands when the row can
        /// accept children. Matches <c>TreeViewGUI.halfDropBetweenHeight</c>.
        /// </summary>
        public const float HalfDropBetweenHeight = 4f;

        /// <summary>
        /// Returns the cursor's relative position within <paramref name="rowRect"/>. When
        /// <paramref name="canBeParent"/> is false the row is split equally into Above /
        /// Below; Upon is never returned.
        /// </summary>
        public static DropPosition Resolve(Rect rowRect, Vector2 mousePos, bool canBeParent)
        {
            var halfBetween = canBeParent ? HalfDropBetweenHeight : rowRect.height * 0.5f;

            if (mousePos.y <= rowRect.yMin + halfBetween)
            {
                return DropPosition.Above;
            }
            if (mousePos.y >= rowRect.yMax - halfBetween)
            {
                return DropPosition.Below;
            }
            return DropPosition.Upon;
        }
    }
}
