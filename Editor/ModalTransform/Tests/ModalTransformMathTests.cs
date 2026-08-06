using NUnit.Framework;

using UnityEngine;

using IsuzuUtilityTools.ModalTransform;

namespace IsuzuUtilityTools.Tests.ModalTransform
{
    [TestFixture]
    internal sealed class ModalTransformMathTests
    {
        private const float Tolerance = 1e-4f;

        private static void AssertVector(Vector3 expected, Vector3 actual, string message = null)
        {
            Assert.AreEqual(expected.x, actual.x, Tolerance, $"{message} x");
            Assert.AreEqual(expected.y, actual.y, Tolerance, $"{message} y");
            Assert.AreEqual(expected.z, actual.z, Tolerance, $"{message} z");
        }

        [Test]
        public void GlobalAxesIgnoreTheLocalFrame()
        {
            var frame = Quaternion.Euler(30f, 45f, 60f);

            AssertVector(Vector3.right, ModalTransformMath.ResolveAxis(ConstraintAxis.X, ConstraintSpace.Global, frame));
            AssertVector(Vector3.up, ModalTransformMath.ResolveAxis(ConstraintAxis.Y, ConstraintSpace.Global, frame));
            AssertVector(Vector3.forward, ModalTransformMath.ResolveAxis(ConstraintAxis.Z, ConstraintSpace.Global, frame));
        }

        [Test]
        public void LocalAxesFollowTheFrame()
        {
            var frame = Quaternion.Euler(0f, 90f, 0f);

            // Y を 90 度回すと、ローカル X はワールド -Z を向く。
            AssertVector(
                new Vector3(0f, 0f, -1f),
                ModalTransformMath.ResolveAxis(ConstraintAxis.X, ConstraintSpace.Local, frame));
        }

        [Test]
        public void NoAxisResolvesToZero()
        {
            AssertVector(
                Vector3.zero,
                ModalTransformMath.ResolveAxis(ConstraintAxis.None, ConstraintSpace.Global, Quaternion.identity));
        }

        [Test]
        public void ViewPlaneProjectionLandsOnThePivotPlane()
        {
            var pivot = new Vector3(0f, 0f, 5f);
            var cameraForward = Vector3.forward;
            var ray = new Ray(new Vector3(1f, 2f, 0f), Vector3.forward);

            var point = ModalTransformMath.ProjectOntoViewPlane(ray, pivot, cameraForward);

            Assert.AreEqual(5f, point.z, Tolerance, "The hit must lie on the plane through the pivot.");
            Assert.AreEqual(1f, point.x, Tolerance);
            Assert.AreEqual(2f, point.y, Tolerance);
        }

        [Test]
        public void AxisPlaneProjectionSucceedsWhenTheCameraLooksAtThePlane()
        {
            var pivot = Vector3.zero;
            var ray = new Ray(new Vector3(3f, 4f, 0f), Vector3.down);

            var hit = ModalTransformMath.TryProjectOntoAxisPlane(
                ray, pivot, Vector3.up, Vector3.down, out var point);

            Assert.IsTrue(hit);
            Assert.AreEqual(0f, point.y, Tolerance);
            Assert.AreEqual(3f, point.x, Tolerance);
        }

        [Test]
        public void AxisPlaneProjectionFailsWhenTheCameraIsParallelToThePlane()
        {
            // カメラが XZ 平面に沿って見ている場合、Y=0 平面との交点は発散する。
            var hit = ModalTransformMath.TryProjectOntoAxisPlane(
                new Ray(new Vector3(0f, 1f, -5f), Vector3.forward),
                Vector3.zero,
                Vector3.up,
                Vector3.forward,
                out var point);

            Assert.IsFalse(hit);
            AssertVector(Vector3.zero, point, "Failure must fall back to the pivot.");
        }

        [Test]
        public void RemoveAxisComponentFlattensAlongTheAxis()
        {
            var result = ModalTransformMath.RemoveAxisComponent(new Vector3(3f, 7f, -2f), Vector3.up);

            AssertVector(new Vector3(3f, 0f, -2f), result);
        }

        [Test]
        public void RemoveAxisComponentIgnoresAZeroAxis()
        {
            var delta = new Vector3(3f, 7f, -2f);

            AssertVector(delta, ModalTransformMath.RemoveAxisComponent(delta, Vector3.zero));
        }

        [Test]
        public void ScreenAngleTreatsUpwardsOnScreenAsPositive()
        {
            var pivot = new Vector2(100f, 100f);

            // GUI 座標は Y が下向きなので、画面上方向は y の小さい側。
            Assert.AreEqual(0f, ModalTransformMath.ScreenAngle(pivot, new Vector2(110f, 100f)), Tolerance);
            Assert.AreEqual(90f, ModalTransformMath.ScreenAngle(pivot, new Vector2(100f, 90f)), Tolerance);
            Assert.AreEqual(-90f, ModalTransformMath.ScreenAngle(pivot, new Vector2(100f, 110f)), Tolerance);
        }

        [Test]
        public void ScaleFactorIsTheRatioOfScreenDistances()
        {
            var pivot = new Vector2(100f, 100f);
            var start = new Vector2(150f, 100f);
            var now = new Vector2(200f, 100f);

            Assert.AreEqual(2f, ModalTransformMath.ScaleFactorFromScreen(pivot, start, now), Tolerance);
        }

        [Test]
        public void ScaleFactorFallsBackToOneWhenTheGestureStartsOnThePivot()
        {
            var pivot = new Vector2(100f, 100f);

            var factor = ModalTransformMath.ScaleFactorFromScreen(pivot, pivot, new Vector2(200f, 100f));

            Assert.AreEqual(1f, factor, Tolerance, "A zero reference length must not divide by zero.");
        }

        [Test]
        public void ScaleFactorClampsToZeroUnlessMirroringIsAllowed()
        {
            Assert.AreEqual(0f, ModalTransformMath.ClampScaleFactor(-2f, allowNegative: false), Tolerance);
            Assert.AreEqual(-2f, ModalTransformMath.ClampScaleFactor(-2f, allowNegative: true), Tolerance);
        }

        [Test]
        public void ScaleVectorAppliesTheFactorOnlyToConstrainedAxes()
        {
            var axisX = AxisConstraint.Free.Toggle(ConstraintAxis.X, plane: false);
            AssertVector(new Vector3(3f, 1f, 1f), ModalTransformMath.ComposeScaleVector(3f, axisX));

            var planeX = AxisConstraint.Free.Toggle(ConstraintAxis.X, plane: true);
            AssertVector(new Vector3(1f, 3f, 3f), ModalTransformMath.ComposeScaleVector(3f, planeX));

            AssertVector(new Vector3(3f, 3f, 3f), ModalTransformMath.ComposeScaleVector(3f, AxisConstraint.Free));
        }

        [Test]
        public void SnapRoundsToTheNearestIncrement()
        {
            Assert.AreEqual(1f, ModalTransformMath.SnapScalar(1.2f, 1f, fine: false, fineDivisor: 10f), Tolerance);
            Assert.AreEqual(2f, ModalTransformMath.SnapScalar(1.7f, 1f, fine: false, fineDivisor: 10f), Tolerance);
        }

        [Test]
        public void FineSnapDividesTheIncrement()
        {
            Assert.AreEqual(1.2f, ModalTransformMath.SnapScalar(1.23f, 1f, fine: true, fineDivisor: 10f), Tolerance);
        }

        [Test]
        public void NonPositiveStepLeavesTheValueAlone()
        {
            Assert.AreEqual(1.23f, ModalTransformMath.SnapScalar(1.23f, 0f, fine: false, fineDivisor: 10f), Tolerance);
            Assert.AreEqual(1.23f, ModalTransformMath.SnapScalar(1.23f, -1f, fine: false, fineDivisor: 10f), Tolerance);
        }

        [Test]
        public void FineSnapWithoutADivisorLeavesTheStepAlone()
        {
            Assert.AreEqual(1f, ModalTransformMath.SnapScalar(1.2f, 1f, fine: true, fineDivisor: 0f), Tolerance);
        }

        [Test]
        public void SnapVectorSnapsEachAxisIndependently()
        {
            var result = ModalTransformMath.SnapVector(
                new Vector3(1.2f, 1.7f, 1.23f), new Vector3(1f, 1f, 0f), fine: false, fineDivisor: 10f);

            AssertVector(new Vector3(1f, 2f, 1.23f), result);
        }

        [Test]
        public void RotatePointAroundOrbitsThePivot()
        {
            var result = ModalTransformMath.RotatePointAround(
                new Vector3(1f, 0f, 0f), Vector3.zero, Quaternion.Euler(0f, 90f, 0f));

            AssertVector(new Vector3(0f, 0f, -1f), result);
        }

        [Test]
        public void RotatePointAroundLeavesThePivotItselfInPlace()
        {
            var pivot = new Vector3(4f, -2f, 7f);

            var result = ModalTransformMath.RotatePointAround(pivot, pivot, Quaternion.Euler(10f, 20f, 30f));

            AssertVector(pivot, result);
        }

        [Test]
        public void ScalePointAroundStretchesFromThePivot()
        {
            var result = ModalTransformMath.ScalePointAround(
                new Vector3(2f, 0f, 0f), Vector3.zero, new Vector3(3f, 1f, 1f), Quaternion.identity);

            AssertVector(new Vector3(6f, 0f, 0f), result);
        }

        [Test]
        public void ScalePointAroundUsesTheSuppliedFrame()
        {
            // フレームを Y 周りに 90 度回すと、スケールの X 成分はワールド Z に効く。
            var frame = Quaternion.Euler(0f, 90f, 0f);

            var result = ModalTransformMath.ScalePointAround(
                new Vector3(0f, 0f, -2f), Vector3.zero, new Vector3(3f, 1f, 1f), frame);

            AssertVector(new Vector3(0f, 0f, -6f), result);
        }
    }
}
