using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// Writes a transform edit onto the targets. Every apply starts from the session's snapshot
    /// and assigns an absolute value, so repeated calls during a drag never accumulate drift.
    /// </summary>
    internal static class ModalTransformApplier
    {
        /// <summary>Offsets every target by the same world-space delta.</summary>
        public static void ApplyTranslate(ModalTransformTargets targets, Vector3 worldDelta)
        {
            foreach (var snapshot in targets.Snapshots)
            {
                if (snapshot.Target == null)
                {
                    continue;
                }

                snapshot.Target.position = snapshot.WorldPosition + worldDelta;
            }
        }

        /// <summary>
        /// Rotates every target about <paramref name="axisWorld"/>.
        /// </summary>
        /// <param name="aroundEachPivot">
        /// True to spin each target in place, false to orbit them around the shared pivot.
        /// </param>
        /// <param name="syncInspectorEuler">
        /// Rewrites the euler hint so the Inspector keeps counting past 180 degrees instead of wrapping.
        /// </param>
        public static void ApplyRotate(
            ModalTransformTargets targets,
            Vector3 axisWorld,
            float angleDegrees,
            bool aroundEachPivot,
            bool syncInspectorEuler)
        {
            if (axisWorld == Vector3.zero)
            {
                return;
            }

            var rotation = Quaternion.AngleAxis(angleDegrees, axisWorld.normalized);

            foreach (var snapshot in targets.Snapshots)
            {
                var target = snapshot.Target;
                if (target == null)
                {
                    continue;
                }

                if (!aroundEachPivot)
                {
                    target.position = ModalTransformMath.RotatePointAround(
                        snapshot.WorldPosition, targets.Pivot, rotation);
                }
                else
                {
                    target.position = snapshot.WorldPosition;
                }

                target.rotation = rotation * snapshot.WorldRotation;

                if (syncInspectorEuler)
                {
                    TransformUtils.SetInspectorRotation(target, TransformUtils.GetInspectorRotation(target));
                }
            }
        }

        /// <summary>
        /// Scales every target by <paramref name="scaleVector"/>, expressed in the axes of
        /// <paramref name="frame"/>.
        /// </summary>
        /// <param name="aroundEachPivot">
        /// True to scale each target about its own origin, false to also push positions away from
        /// the shared pivot.
        /// </param>
        public static void ApplyScale(
            ModalTransformTargets targets,
            Vector3 scaleVector,
            Quaternion frame,
            bool aroundEachPivot)
        {
            foreach (var snapshot in targets.Snapshots)
            {
                var target = snapshot.Target;
                if (target == null)
                {
                    continue;
                }

                if (!aroundEachPivot)
                {
                    target.position = ModalTransformMath.ScalePointAround(
                        snapshot.WorldPosition, targets.Pivot, scaleVector, frame);
                }
                else
                {
                    target.position = snapshot.WorldPosition;
                }

                var factors = ResolveLocalScaleFactors(snapshot.WorldRotation, scaleVector, frame);
                target.localScale = Vector3.Scale(snapshot.LocalScale, factors);
            }
        }

        /// <summary>
        /// Projects a scale expressed in <paramref name="frame"/> onto a target's own axes.
        /// Exact when the target's axes line up with the frame; elsewhere it is the signed
        /// stretch along each axis, because a Transform cannot represent shear.
        /// </summary>
        private static Vector3 ResolveLocalScaleFactors(
            Quaternion targetRotation,
            Vector3 scaleVector,
            Quaternion frame)
        {
            var intoFrame = Quaternion.Inverse(frame) * targetRotation;

            return new Vector3(
                StretchAlong(intoFrame * Vector3.right, scaleVector),
                StretchAlong(intoFrame * Vector3.up, scaleVector),
                StretchAlong(intoFrame * Vector3.forward, scaleVector));
        }

        private static float StretchAlong(Vector3 unitAxisInFrame, Vector3 scaleVector)
        {
            return Vector3.Dot(Vector3.Scale(unitAxisInFrame, scaleVector), unitAxisInFrame);
        }
    }
}
