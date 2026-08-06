using System;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>The kind of transform edit performed by the active modal session.</summary>
    internal enum ModalOperation
    {
        None,
        Translate,
        Rotate,
        Scale,
    }

    /// <summary>How the modal session restricts the degrees of freedom of the edit.</summary>
    internal enum ConstraintKind
    {
        /// <summary>No restriction. The edit follows the view plane.</summary>
        None,

        /// <summary>The edit is locked to a single axis.</summary>
        Axis,

        /// <summary>The edit is locked to the plane perpendicular to a single axis.</summary>
        Plane,
    }

    /// <summary>The axis a constraint refers to.</summary>
    internal enum ConstraintAxis
    {
        None,
        X,
        Y,
        Z,
    }

    /// <summary>The frame a constrained axis is resolved in.</summary>
    internal enum ConstraintSpace
    {
        Global,
        Local,
    }

    /// <summary>
    /// An immutable axis restriction, cycled by repeated presses of an axis key the way
    /// Blender does: global, then local, then off.
    /// </summary>
    internal readonly struct AxisConstraint : IEquatable<AxisConstraint>
    {
        /// <summary>The unconstrained state.</summary>
        public static AxisConstraint Free => new(ConstraintKind.None, ConstraintAxis.None, ConstraintSpace.Global);

        public AxisConstraint(ConstraintKind kind, ConstraintAxis axis, ConstraintSpace space)
        {
            this.Kind = kind;
            this.Axis = axis;
            this.Space = space;
        }

        public ConstraintKind Kind { get; }

        public ConstraintAxis Axis { get; }

        public ConstraintSpace Space { get; }

        /// <summary>True when the edit is not restricted to any axis or plane.</summary>
        public bool IsFree => this.Kind == ConstraintKind.None;

        /// <summary>True when the edit is locked to exactly one axis.</summary>
        public bool IsSingleAxis => this.Kind == ConstraintKind.Axis;

        /// <summary>True when the edit is locked to the plane perpendicular to <see cref="Axis"/>.</summary>
        public bool IsPlane => this.Kind == ConstraintKind.Plane;

        /// <summary>
        /// Applies an axis key press and returns the resulting constraint.
        /// Pressing the same key with the same modifier cycles global, local, then off;
        /// pressing a different axis or switching between axis and plane restarts at global.
        /// </summary>
        /// <param name="axis">The axis key that was pressed.</param>
        /// <param name="plane">True when the key was pressed with Shift, meaning "exclude this axis".</param>
        public AxisConstraint Toggle(ConstraintAxis axis, bool plane)
        {
            if (axis == ConstraintAxis.None)
            {
                return this;
            }

            var requested = plane ? ConstraintKind.Plane : ConstraintKind.Axis;

            // 別の軸、あるいは軸拘束と平面拘束の切り替えなら、必ずグローバルからやり直す。
            if (this.Kind != requested || this.Axis != axis)
            {
                return new AxisConstraint(requested, axis, ConstraintSpace.Global);
            }

            return this.Space == ConstraintSpace.Global
                ? new AxisConstraint(requested, axis, ConstraintSpace.Local)
                : Free;
        }

        /// <summary>Returns a short label for the HUD, such as "X", "YZ local", or "Free".</summary>
        public string ToDisplayString()
        {
            if (this.IsFree)
            {
                return "Free";
            }

            var axes = this.Kind == ConstraintKind.Axis ? this.Axis.ToString() : PlaneAxesOf(this.Axis);
            return this.Space == ConstraintSpace.Local ? $"{axes} local" : axes;
        }

        public bool Equals(AxisConstraint other)
        {
            return this.Kind == other.Kind && this.Axis == other.Axis && this.Space == other.Space;
        }

        public override bool Equals(object obj)
        {
            return obj is AxisConstraint other && this.Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine((int)this.Kind, (int)this.Axis, (int)this.Space);
        }

        public override string ToString()
        {
            return this.ToDisplayString();
        }

        private static string PlaneAxesOf(ConstraintAxis excluded)
        {
            return excluded switch
            {
                ConstraintAxis.X => "YZ",
                ConstraintAxis.Y => "XZ",
                ConstraintAxis.Z => "XY",
                _ => string.Empty,
            };
        }
    }
}
