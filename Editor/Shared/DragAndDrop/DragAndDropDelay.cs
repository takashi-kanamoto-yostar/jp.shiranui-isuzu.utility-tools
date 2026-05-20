using System;

using UnityEngine;

namespace IsuzuUtilityTools.Shared.DragAndDrop
{
    /// <summary>
    /// Tracks the mouse-down position and reports when the cursor has moved far enough
    /// to begin an OS drag. Mirrors Unity's internal <c>DragAndDropDelay</c> (6 px
    /// threshold) and is stored per control via <see cref="GUIUtility.GetStateObject"/>.
    /// </summary>
    [Serializable]
    public sealed class DragAndDropDelay
    {
        /// <summary>The 6-pixel drag threshold used by Unity's IMGUI controls.</summary>
        public const float DragOffset = 6f;

        /// <summary>Mouse position captured on the initiating MouseDown event.</summary>
        public Vector2 MouseDownPosition;

        /// <summary>True once the cursor has moved more than <see cref="DragOffset"/> pixels.</summary>
        public bool CanStartDrag(Vector2 currentPos)
            => Vector2.Distance(this.MouseDownPosition, currentPos) > DragOffset;

        /// <summary>
        /// Retrieves (or lazily creates) the per-control delay state object via
        /// <see cref="GUIUtility.GetStateObject"/>.
        /// </summary>
        public static DragAndDropDelay Get(int controlID)
            => (DragAndDropDelay)GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID);
    }
}
