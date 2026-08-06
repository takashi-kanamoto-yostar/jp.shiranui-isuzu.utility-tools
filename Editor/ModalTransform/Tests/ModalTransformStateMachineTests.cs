using NUnit.Framework;

using IsuzuUtilityTools.ModalTransform;

namespace IsuzuUtilityTools.Tests.ModalTransform
{
    /// <summary>
    /// Covers the Blender-style axis cycling: the same key walks global, local, then off,
    /// while any change of axis or of axis/plane kind restarts at global.
    /// </summary>
    [TestFixture]
    internal sealed class ModalTransformStateMachineTests
    {
        private static void AssertConstraint(
            AxisConstraint actual,
            ConstraintKind kind,
            ConstraintAxis axis,
            ConstraintSpace space)
        {
            Assert.AreEqual(kind, actual.Kind, "kind");
            Assert.AreEqual(axis, actual.Axis, "axis");
            Assert.AreEqual(space, actual.Space, "space");
        }

        [Test]
        public void FreeIsUnconstrained()
        {
            Assert.IsTrue(AxisConstraint.Free.IsFree);
            Assert.IsFalse(AxisConstraint.Free.IsSingleAxis);
            Assert.IsFalse(AxisConstraint.Free.IsPlane);
        }

        [Test]
        public void FreePlusAxisKeyGivesGlobalAxis()
        {
            var result = AxisConstraint.Free.Toggle(ConstraintAxis.X, plane: false);

            AssertConstraint(result, ConstraintKind.Axis, ConstraintAxis.X, ConstraintSpace.Global);
        }

        [Test]
        public void GlobalAxisPlusSameKeyGivesLocalAxis()
        {
            var result = AxisConstraint.Free
                .Toggle(ConstraintAxis.X, plane: false)
                .Toggle(ConstraintAxis.X, plane: false);

            AssertConstraint(result, ConstraintKind.Axis, ConstraintAxis.X, ConstraintSpace.Local);
        }

        [Test]
        public void LocalAxisPlusSameKeyClearsConstraint()
        {
            var result = AxisConstraint.Free
                .Toggle(ConstraintAxis.X, plane: false)
                .Toggle(ConstraintAxis.X, plane: false)
                .Toggle(ConstraintAxis.X, plane: false);

            Assert.IsTrue(result.IsFree);
        }

        [Test]
        public void DifferentAxisKeyRestartsAtGlobal()
        {
            var local = AxisConstraint.Free
                .Toggle(ConstraintAxis.X, plane: false)
                .Toggle(ConstraintAxis.X, plane: false);

            var result = local.Toggle(ConstraintAxis.Y, plane: false);

            AssertConstraint(result, ConstraintKind.Axis, ConstraintAxis.Y, ConstraintSpace.Global);
        }

        [Test]
        public void FreePlusShiftAxisKeyGivesGlobalPlane()
        {
            var result = AxisConstraint.Free.Toggle(ConstraintAxis.X, plane: true);

            AssertConstraint(result, ConstraintKind.Plane, ConstraintAxis.X, ConstraintSpace.Global);
        }

        [Test]
        public void GlobalPlanePlusSameKeyGivesLocalPlane()
        {
            var result = AxisConstraint.Free
                .Toggle(ConstraintAxis.X, plane: true)
                .Toggle(ConstraintAxis.X, plane: true);

            AssertConstraint(result, ConstraintKind.Plane, ConstraintAxis.X, ConstraintSpace.Local);
        }

        [Test]
        public void LocalPlanePlusSameKeyClearsConstraint()
        {
            var result = AxisConstraint.Free
                .Toggle(ConstraintAxis.X, plane: true)
                .Toggle(ConstraintAxis.X, plane: true)
                .Toggle(ConstraintAxis.X, plane: true);

            Assert.IsTrue(result.IsFree);
        }

        [Test]
        public void SwitchingFromAxisToPlaneRestartsAtGlobal()
        {
            var localAxis = AxisConstraint.Free
                .Toggle(ConstraintAxis.X, plane: false)
                .Toggle(ConstraintAxis.X, plane: false);

            var result = localAxis.Toggle(ConstraintAxis.X, plane: true);

            AssertConstraint(result, ConstraintKind.Plane, ConstraintAxis.X, ConstraintSpace.Global);
        }

        [Test]
        public void SwitchingFromPlaneToAxisRestartsAtGlobal()
        {
            var localPlane = AxisConstraint.Free
                .Toggle(ConstraintAxis.X, plane: true)
                .Toggle(ConstraintAxis.X, plane: true);

            var result = localPlane.Toggle(ConstraintAxis.X, plane: false);

            AssertConstraint(result, ConstraintKind.Axis, ConstraintAxis.X, ConstraintSpace.Global);
        }

        [Test]
        public void NoneAxisLeavesConstraintUntouched()
        {
            var constraint = AxisConstraint.Free.Toggle(ConstraintAxis.Y, plane: false);

            var result = constraint.Toggle(ConstraintAxis.None, plane: false);

            Assert.AreEqual(constraint, result);
        }

        [Test]
        public void DisplayStringNamesAxisAndSpace()
        {
            Assert.AreEqual("Free", AxisConstraint.Free.ToDisplayString());

            var globalAxis = AxisConstraint.Free.Toggle(ConstraintAxis.X, plane: false);
            Assert.AreEqual("X", globalAxis.ToDisplayString());

            var localAxis = globalAxis.Toggle(ConstraintAxis.X, plane: false);
            Assert.AreEqual("X local", localAxis.ToDisplayString());
        }

        [Test]
        public void DisplayStringNamesTheTwoFreeAxesOfAPlane()
        {
            Assert.AreEqual("YZ", AxisConstraint.Free.Toggle(ConstraintAxis.X, plane: true).ToDisplayString());
            Assert.AreEqual("XZ", AxisConstraint.Free.Toggle(ConstraintAxis.Y, plane: true).ToDisplayString());
            Assert.AreEqual("XY", AxisConstraint.Free.Toggle(ConstraintAxis.Z, plane: true).ToDisplayString());
        }
    }
}
