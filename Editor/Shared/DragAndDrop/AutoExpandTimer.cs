using System;

namespace IsuzuUtilityTools.Shared.DragAndDrop
{
    /// <summary>
    /// Tracks how long the drag cursor has hovered a single row id and fires
    /// <see cref="OnExpand"/> once a configurable timeout (default 0.7 s, matching
    /// Unity's <c>TreeViewDragging.k_DropExpandTimeout</c>) has elapsed.
    /// </summary>
    public sealed class AutoExpandTimer
    {
        /// <summary>Default expand timeout in seconds, matching Unity's value.</summary>
        public const double DefaultTimeout = 0.7;

        private readonly double timeout;
        private int hoveredId;
        private double hoverStartTime;
        private bool fired;

        /// <summary>Invoked once when the cursor lingers on a row for <see cref="DefaultTimeout"/> seconds.</summary>
        public event Action<int> OnExpand;

        public AutoExpandTimer(double timeout = DefaultTimeout)
        {
            this.timeout = timeout;
        }

        /// <summary>The id currently being hovered (0 = none).</summary>
        public int HoveredId => this.hoveredId;

        /// <summary>
        /// Reports that the cursor is currently over <paramref name="id"/> at
        /// <paramref name="time"/> (seconds since editor start).
        /// </summary>
        public void Hover(int id, double time)
        {
            if (id == 0)
            {
                this.Reset();
                return;
            }

            if (id != this.hoveredId)
            {
                this.hoveredId = id;
                this.hoverStartTime = time;
                this.fired = false;
            }
        }

        /// <summary>
        /// Should be called every frame while a drag is in progress; raises
        /// <see cref="OnExpand"/> once the timeout has been crossed.
        /// </summary>
        public void Update(double time)
        {
            if (this.fired || this.hoveredId == 0)
            {
                return;
            }

            if (time - this.hoverStartTime >= this.timeout)
            {
                this.fired = true;
                this.OnExpand?.Invoke(this.hoveredId);
            }
        }

        /// <summary>Clears the timer (call when the drag exits or completes).</summary>
        public void Reset()
        {
            this.hoveredId = 0;
            this.hoverStartTime = 0;
            this.fired = false;
        }
    }
}
