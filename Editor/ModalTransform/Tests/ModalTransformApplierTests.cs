using System.Collections.Generic;

using NUnit.Framework;

using UnityEngine;

using IsuzuUtilityTools.ModalTransform;

namespace IsuzuUtilityTools.Tests.ModalTransform
{
    [TestFixture]
    internal sealed class ModalTransformApplierTests
    {
        private const float Tolerance = 1e-3f;

        private readonly List<GameObject> spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in this.spawned)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }

            this.spawned.Clear();
        }

        private Transform NewTransform(Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var go = new GameObject("ModalTransformTest");
            this.spawned.Add(go);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.localScale = scale;
            return go.transform;
        }

        private Transform NewTransform(Vector3 position)
        {
            return this.NewTransform(position, Quaternion.identity, Vector3.one);
        }

        private static ModalTransformTargets TargetsOf(Vector3 pivot, Quaternion frame, params Transform[] transforms)
        {
            return new ModalTransformTargets(transforms, pivot, frame);
        }

        private static void AssertVector(Vector3 expected, Vector3 actual, string message = null)
        {
            Assert.AreEqual(expected.x, actual.x, Tolerance, $"{message} x");
            Assert.AreEqual(expected.y, actual.y, Tolerance, $"{message} y");
            Assert.AreEqual(expected.z, actual.z, Tolerance, $"{message} z");
        }

        [Test]
        public void TranslateMovesEveryTargetByTheSameDelta()
        {
            var a = this.NewTransform(new Vector3(1f, 0f, 0f));
            var b = this.NewTransform(new Vector3(-4f, 2f, 3f));
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a, b);

            ModalTransformApplier.ApplyTranslate(targets, new Vector3(0f, 5f, 0f));

            AssertVector(new Vector3(1f, 5f, 0f), a.position, "a");
            AssertVector(new Vector3(-4f, 7f, 3f), b.position, "b");
        }

        [Test]
        public void TranslateIsAbsoluteSoRepeatedCallsDoNotAccumulate()
        {
            var a = this.NewTransform(new Vector3(1f, 0f, 0f));
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyTranslate(targets, new Vector3(0f, 5f, 0f));
            ModalTransformApplier.ApplyTranslate(targets, new Vector3(0f, 5f, 0f));

            AssertVector(new Vector3(1f, 5f, 0f), a.position);
        }

        [Test]
        public void RotateAroundSharedPivotAlsoMovesPositions()
        {
            var a = this.NewTransform(new Vector3(1f, 0f, 0f));
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyRotate(
                targets, Vector3.up, 90f, aroundEachPivot: false, syncInspectorEuler: false);

            AssertVector(new Vector3(0f, 0f, -1f), a.position, "orbited position");
        }

        [Test]
        public void RotateAroundSharedPivotLeavesATargetOnThePivotInPlace()
        {
            var onPivot = this.NewTransform(new Vector3(3f, 1f, 2f));
            var targets = TargetsOf(new Vector3(3f, 1f, 2f), Quaternion.identity, onPivot);

            ModalTransformApplier.ApplyRotate(
                targets, Vector3.up, 45f, aroundEachPivot: false, syncInspectorEuler: false);

            AssertVector(new Vector3(3f, 1f, 2f), onPivot.position);
        }

        [Test]
        public void RotateAroundEachPivotKeepsPositionsButTurnsTheTargets()
        {
            var a = this.NewTransform(new Vector3(1f, 0f, 0f));
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyRotate(
                targets, Vector3.up, 90f, aroundEachPivot: true, syncInspectorEuler: false);

            AssertVector(new Vector3(1f, 0f, 0f), a.position, "position must not move");
            AssertVector(new Vector3(0f, 0f, -1f), a.rotation * Vector3.right, "local X must now face world -Z");
        }

        [Test]
        public void RotateComposesOntoTheCapturedRotation()
        {
            var a = this.NewTransform(Vector3.zero, Quaternion.Euler(0f, 45f, 0f), Vector3.one);
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyRotate(
                targets, Vector3.up, 45f, aroundEachPivot: true, syncInspectorEuler: false);

            AssertVector(new Vector3(0f, 0f, -1f), a.rotation * Vector3.right, "45 + 45 must land on -Z");
        }

        [Test]
        public void RotateWithAZeroAxisDoesNothing()
        {
            var a = this.NewTransform(new Vector3(1f, 0f, 0f));
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyRotate(
                targets, Vector3.zero, 90f, aroundEachPivot: false, syncInspectorEuler: false);

            AssertVector(new Vector3(1f, 0f, 0f), a.position);
        }

        [Test]
        public void ScaleAboutSharedPivotPushesPositionsOutward()
        {
            var a = this.NewTransform(new Vector3(2f, 0f, 0f));
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyScale(
                targets, new Vector3(3f, 3f, 3f), Quaternion.identity, aroundEachPivot: false);

            AssertVector(new Vector3(6f, 0f, 0f), a.position, "position");
            AssertVector(new Vector3(3f, 3f, 3f), a.localScale, "scale");
        }

        [Test]
        public void ScaleAboutEachPivotLeavesPositionsAlone()
        {
            var a = this.NewTransform(new Vector3(2f, 0f, 0f));
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyScale(
                targets, new Vector3(3f, 3f, 3f), Quaternion.identity, aroundEachPivot: true);

            AssertVector(new Vector3(2f, 0f, 0f), a.position);
            AssertVector(new Vector3(3f, 3f, 3f), a.localScale);
        }

        [Test]
        public void SingleAxisScaleOnlyStretchesThatAxis()
        {
            var a = this.NewTransform(Vector3.zero);
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyScale(
                targets, new Vector3(4f, 1f, 1f), Quaternion.identity, aroundEachPivot: true);

            AssertVector(new Vector3(4f, 1f, 1f), a.localScale);
        }

        [Test]
        public void AxisAlignedScaleIsExactWhenTheTargetIsTurnedAQuarterTurn()
        {
            // ワールド X を伸ばす指示は、Y 周りに 90 度回った対象ではローカル Z の伸びになる。
            var a = this.NewTransform(Vector3.zero, Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyScale(
                targets, new Vector3(4f, 1f, 1f), Quaternion.identity, aroundEachPivot: true);

            AssertVector(new Vector3(1f, 1f, 4f), a.localScale);
        }

        [Test]
        public void ScaleUsesTheSuppliedFrame()
        {
            // フレームを Y 周りに 90 度回すと、スケールの X 成分はワールド Z に効く。
            var a = this.NewTransform(new Vector3(0f, 0f, 2f));
            var frame = Quaternion.Euler(0f, 90f, 0f);
            var targets = TargetsOf(Vector3.zero, frame, a);

            ModalTransformApplier.ApplyScale(
                targets, new Vector3(3f, 1f, 1f), frame, aroundEachPivot: false);

            AssertVector(new Vector3(0f, 0f, 6f), a.position);
        }

        [Test]
        public void ScaleIsAbsoluteSoRepeatedCallsDoNotAccumulate()
        {
            var a = this.NewTransform(new Vector3(2f, 0f, 0f), Quaternion.identity, new Vector3(2f, 2f, 2f));
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            ModalTransformApplier.ApplyScale(
                targets, new Vector3(3f, 3f, 3f), Quaternion.identity, aroundEachPivot: true);
            ModalTransformApplier.ApplyScale(
                targets, new Vector3(3f, 3f, 3f), Quaternion.identity, aroundEachPivot: true);

            AssertVector(new Vector3(6f, 6f, 6f), a.localScale, "captured scale 2 times factor 3");
        }

        [Test]
        public void RotatingAParentKeepsTheChildAttachedWithoutDoubleTransforming()
        {
            var parent = this.NewTransform(Vector3.zero);
            var child = this.NewTransform(new Vector3(1f, 0f, 0f));
            child.SetParent(parent, worldPositionStays: true);

            // 親だけを対象にする（Selection.transforms の TopLevel フィルタと同じ状況）。
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, parent);

            ModalTransformApplier.ApplyRotate(
                targets, Vector3.up, 90f, aroundEachPivot: true, syncInspectorEuler: false);

            AssertVector(new Vector3(0f, 0f, -1f), child.position, "child follows its parent exactly once");
        }

        [Test]
        public void TranslateAppliedToBothParentAndChildMovesEachExactlyOnce()
        {
            var parent = this.NewTransform(Vector3.zero);
            var child = this.NewTransform(new Vector3(1f, 0f, 0f));
            child.SetParent(parent, worldPositionStays: true);

            // 親が先に来る順序であることが前提（ModalTransformTargets が深さ順に並べる）。
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, parent, child);

            ModalTransformApplier.ApplyTranslate(targets, new Vector3(0f, 10f, 0f));

            AssertVector(new Vector3(0f, 10f, 0f), parent.position, "parent");
            AssertVector(new Vector3(1f, 10f, 0f), child.position, "child must not receive the delta twice");
        }

        [Test]
        public void SnapshotRestoreReturnsEverythingToTheCapturedState()
        {
            var a = this.NewTransform(new Vector3(1f, 2f, 3f), Quaternion.Euler(10f, 20f, 30f), new Vector3(2f, 3f, 4f));
            var targets = TargetsOf(Vector3.zero, Quaternion.identity, a);

            a.position = new Vector3(-9f, -9f, -9f);
            a.rotation = Quaternion.Euler(80f, 10f, 5f);
            a.localScale = new Vector3(0.1f, 0.1f, 0.1f);

            targets.RestoreAll();

            AssertVector(new Vector3(1f, 2f, 3f), a.position, "position");
            AssertVector(new Vector3(2f, 3f, 4f), a.localScale, "scale");
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.Euler(10f, 20f, 30f), a.rotation), 0.01f, "rotation");
        }

        [Test]
        public void SnapshotRestoreUsesLocalValuesSoAMovedParentDoesNotBreakIt()
        {
            var parent = this.NewTransform(Vector3.zero);
            var child = this.NewTransform(new Vector3(1f, 0f, 0f));
            child.SetParent(parent, worldPositionStays: true);

            var targets = TargetsOf(Vector3.zero, Quaternion.identity, child);

            child.position = new Vector3(5f, 5f, 5f);
            parent.position = new Vector3(0f, 10f, 0f);

            targets.RestoreAll();

            AssertVector(new Vector3(1f, 0f, 0f), child.localPosition, "local position is restored verbatim");
            AssertVector(new Vector3(1f, 10f, 0f), child.position, "world position follows the parent's new place");
        }
    }
}
