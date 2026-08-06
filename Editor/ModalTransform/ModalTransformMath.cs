using UnityEngine;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// Pure geometry helpers for the modal transform session. Everything here is free of
    /// editor state so it can be exercised directly from EditMode tests.
    /// </summary>
    internal static class ModalTransformMath
    {
        /// <summary>
        /// Below this dot product between the view direction and a plane normal, the ray
        /// intersection becomes numerically useless and the caller must fall back.
        /// </summary>
        public const float PlaneParallelThreshold = 0.05f;

        /// <summary>Screen radius under which a scale gesture has no meaningful reference length.</summary>
        public const float MinScaleReferenceRadius = 1f;

        /// <summary>Resolves a constrained axis into a world-space direction.</summary>
        /// <param name="axis">Which axis to resolve.</param>
        /// <param name="space">Global world axes, or the frame supplied by <paramref name="localFrame"/>.</param>
        /// <param name="localFrame">Rotation defining the local frame, typically the active transform's rotation.</param>
        public static Vector3 ResolveAxis(ConstraintAxis axis, ConstraintSpace space, Quaternion localFrame)
        {
            var baseAxis = axis switch
            {
                ConstraintAxis.X => Vector3.right,
                ConstraintAxis.Y => Vector3.up,
                ConstraintAxis.Z => Vector3.forward,
                _ => Vector3.zero,
            };

            if (baseAxis == Vector3.zero)
            {
                return Vector3.zero;
            }

            return space == ConstraintSpace.Local ? (localFrame * baseAxis).normalized : baseAxis;
        }

        /// <summary>
        /// Intersects a mouse ray with the plane through <paramref name="pivot"/> facing the camera.
        /// Falls back to the pivot when the ray runs parallel to the plane.
        /// </summary>
        public static Vector3 ProjectOntoViewPlane(Ray ray, Vector3 pivot, Vector3 cameraForward)
        {
            var plane = new Plane(-cameraForward.normalized, pivot);
            return plane.Raycast(ray, out var enter) ? ray.GetPoint(enter) : pivot;
        }

        /// <summary>
        /// Intersects a mouse ray with the plane through <paramref name="pivot"/> whose normal is
        /// <paramref name="planeNormal"/>. Returns false when the camera looks along that plane,
        /// where the intersection would shoot off to infinity.
        /// </summary>
        public static bool TryProjectOntoAxisPlane(
            Ray ray,
            Vector3 pivot,
            Vector3 planeNormal,
            Vector3 cameraForward,
            out Vector3 point)
        {
            point = pivot;

            var normal = planeNormal.normalized;
            if (Mathf.Abs(Vector3.Dot(cameraForward.normalized, normal)) < PlaneParallelThreshold)
            {
                return false;
            }

            var plane = new Plane(normal, pivot);
            if (!plane.Raycast(ray, out var enter))
            {
                return false;
            }

            point = ray.GetPoint(enter);
            return true;
        }

        /// <summary>Strips the component of <paramref name="delta"/> that lies along <paramref name="axis"/>.</summary>
        public static Vector3 RemoveAxisComponent(Vector3 delta, Vector3 axis)
        {
            var normal = axis.normalized;
            if (normal == Vector3.zero)
            {
                return delta;
            }

            return delta - normal * Vector3.Dot(delta, normal);
        }

        /// <summary>
        /// Angle in degrees from the pivot to a point in GUI space, measured counter-clockwise
        /// as seen on screen. GUI space has Y growing downwards, hence the negation.
        /// </summary>
        public static float ScreenAngle(Vector2 pivotGui, Vector2 point)
        {
            var dx = point.x - pivotGui.x;
            var dy = point.y - pivotGui.y;
            return Mathf.Atan2(-dy, dx) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Ratio between the current and initial mouse distance from the pivot, in GUI space.
        /// Returns 1 when the gesture started too close to the pivot to have a reference length.
        /// </summary>
        public static float ScaleFactorFromScreen(Vector2 pivotGui, Vector2 start, Vector2 now)
        {
            var reference = Vector2.Distance(start, pivotGui);
            if (reference < MinScaleReferenceRadius)
            {
                return 1f;
            }

            return Vector2.Distance(now, pivotGui) / reference;
        }

        /// <summary>Clamps a scale factor to non-negative values unless mirroring is allowed.</summary>
        public static float ClampScaleFactor(float factor, bool allowNegative)
        {
            return allowNegative ? factor : Mathf.Max(0f, factor);
        }

        /// <summary>Expands a uniform factor into a per-axis scale honouring the constraint.</summary>
        public static Vector3 ComposeScaleVector(float factor, in AxisConstraint constraint)
        {
            switch (constraint.Kind)
            {
                case ConstraintKind.Axis:
                    return constraint.Axis switch
                    {
                        ConstraintAxis.X => new Vector3(factor, 1f, 1f),
                        ConstraintAxis.Y => new Vector3(1f, factor, 1f),
                        ConstraintAxis.Z => new Vector3(1f, 1f, factor),
                        _ => new Vector3(factor, factor, factor),
                    };

                case ConstraintKind.Plane:
                    return constraint.Axis switch
                    {
                        ConstraintAxis.X => new Vector3(1f, factor, factor),
                        ConstraintAxis.Y => new Vector3(factor, 1f, factor),
                        ConstraintAxis.Z => new Vector3(factor, factor, 1f),
                        _ => new Vector3(factor, factor, factor),
                    };

                default:
                    return new Vector3(factor, factor, factor);
            }
        }

        /// <summary>
        /// Rounds a value to the nearest multiple of <paramref name="step"/>. A non-positive step
        /// leaves the value untouched, and <paramref name="fine"/> divides the step down.
        /// </summary>
        public static float SnapScalar(float value, float step, bool fine, float fineDivisor)
        {
            var effective = EffectiveStep(step, fine, fineDivisor);
            return effective <= 0f ? value : Snapping.Snap(value, effective);
        }

        /// <summary>Component-wise <see cref="SnapScalar"/>.</summary>
        public static Vector3 SnapVector(Vector3 value, Vector3 step, bool fine, float fineDivisor)
        {
            return new Vector3(
                SnapScalar(value.x, step.x, fine, fineDivisor),
                SnapScalar(value.y, step.y, fine, fineDivisor),
                SnapScalar(value.z, step.z, fine, fineDivisor));
        }

        /// <summary>Rotates a world point about a pivot.</summary>
        public static Vector3 RotatePointAround(Vector3 point, Vector3 pivot, Quaternion rotation)
        {
            return pivot + rotation * (point - pivot);
        }

        /// <summary>Scales a world point about a pivot, along the axes of <paramref name="frame"/>.</summary>
        public static Vector3 ScalePointAround(Vector3 point, Vector3 pivot, Vector3 scale, Quaternion frame)
        {
            var local = Quaternion.Inverse(frame) * (point - pivot);
            return pivot + frame * Vector3.Scale(local, scale);
        }

        private static float EffectiveStep(float step, bool fine, float fineDivisor)
        {
            if (step <= 0f)
            {
                return 0f;
            }

            return fine && fineDivisor > 0f ? step / fineDivisor : step;
        }
    }
}
