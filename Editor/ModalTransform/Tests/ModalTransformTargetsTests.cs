using System.Collections.Generic;

using NUnit.Framework;

using UnityEngine;
using UnityEditor;

using IsuzuUtilityTools.ModalTransform;

using Object = UnityEngine.Object;

namespace IsuzuUtilityTools.Tests.ModalTransform
{
    [TestFixture]
    internal sealed class ModalTransformTargetsTests
    {
        private const float Tolerance = 1e-3f;

        private readonly List<GameObject> spawned = new();
        private Object[] previousSelection;

        [SetUp]
        public void SetUp()
        {
            this.previousSelection = Selection.objects;
        }

        [TearDown]
        public void TearDown()
        {
            // Undo スタックにテスト用オブジェクトへの参照を残したまま破棄すると後続に影響するため、先に消す。
            Undo.ClearAll();
            Selection.objects = this.previousSelection ?? new Object[0];

            foreach (var go in this.spawned)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }

            this.spawned.Clear();
        }

        private Transform NewTransform(string name, Vector3 position)
        {
            var go = new GameObject(name);
            this.spawned.Add(go);
            go.transform.position = position;
            return go.transform;
        }

        private static void Select(params Transform[] transforms)
        {
            var objects = new Object[transforms.Length];
            for (var i = 0; i < transforms.Length; i++)
            {
                objects[i] = transforms[i].gameObject;
            }

            Selection.objects = objects;
        }

        [Test]
        public void CaptureReturnsNullWithoutASelection()
        {
            Selection.objects = new Object[0];

            Assert.IsNull(ModalTransformTargets.Capture(ModalTransformSettings.Instance));
        }

        [Test]
        public void CaptureCollectsTheSelection()
        {
            var a = this.NewTransform("A", new Vector3(1f, 0f, 0f));
            var b = this.NewTransform("B", new Vector3(-1f, 0f, 0f));
            Select(a, b);

            var targets = ModalTransformTargets.Capture(ModalTransformSettings.Instance);

            Assert.IsNotNull(targets);
            Assert.AreEqual(2, targets.Transforms.Length);
            Assert.IsTrue(targets.IsValid);
            CollectionAssert.Contains(targets.Transforms, a);
            CollectionAssert.Contains(targets.Transforms, b);
        }

        [Test]
        public void CaptureDropsChildrenWhoseParentIsAlsoSelected()
        {
            var parent = this.NewTransform("Parent", Vector3.zero);
            var child = this.NewTransform("Child", new Vector3(1f, 0f, 0f));
            child.SetParent(parent, worldPositionStays: true);
            Select(parent, child);

            var targets = ModalTransformTargets.Capture(ModalTransformSettings.Instance);

            Assert.IsNotNull(targets);
            Assert.AreEqual(1, targets.Transforms.Length, "Selection.transforms filters to top level.");
            Assert.AreSame(parent, targets.Transforms[0]);
        }

        [Test]
        public void CaptureRecordsThePivotAsFinite()
        {
            var a = this.NewTransform("A", new Vector3(3f, 4f, 5f));
            Select(a);

            var targets = ModalTransformTargets.Capture(ModalTransformSettings.Instance);

            Assert.IsNotNull(targets);
            Assert.IsFalse(float.IsInfinity(targets.Pivot.x), "Tools.handlePosition must not leak its infinity sentinel.");
            Assert.IsFalse(float.IsNaN(targets.Pivot.x));
        }

        [Test]
        public void CaptureKeepsOnlyTheTopmostOfAThreeLevelSelection()
        {
            var parent = this.NewTransform("Parent", Vector3.zero);
            var child = this.NewTransform("Child", new Vector3(1f, 0f, 0f));
            var grandChild = this.NewTransform("GrandChild", new Vector3(2f, 0f, 0f));
            child.SetParent(parent, worldPositionStays: true);
            grandChild.SetParent(child, worldPositionStays: true);
            Select(grandChild, parent, child);

            var targets = ModalTransformTargets.Capture(ModalTransformSettings.Instance);

            Assert.IsNotNull(targets);
            Assert.AreEqual(1, targets.Transforms.Length);
            Assert.AreSame(parent, targets.Transforms[0]);
        }

        [Test]
        public void IsValidTurnsFalseOnceATargetIsDestroyed()
        {
            var a = this.NewTransform("A", Vector3.zero);
            var targets = new ModalTransformTargets(new[] { a }, Vector3.zero, Quaternion.identity);

            Assert.IsTrue(targets.IsValid);

            Object.DestroyImmediate(a.gameObject);

            Assert.IsFalse(targets.IsValid);
        }

        [Test]
        public void IsValidIsFalseForAnEmptyTargetSet()
        {
            var targets = new ModalTransformTargets(new Transform[0], Vector3.zero, Quaternion.identity);

            Assert.IsFalse(targets.IsValid);
        }

        [Test]
        public void CollapsedUndoGroupDoesNotSwallowEarlierUnrelatedEdits()
        {
            var unrelated = this.NewTransform("Unrelated", Vector3.zero);
            var subject = this.NewTransform("Subject", Vector3.zero);

            Undo.RecordObject(unrelated, "Unrelated Change");
            unrelated.position = new Vector3(1f, 0f, 0f);
            Undo.FlushUndoRecordObjects();

            var targets = new ModalTransformTargets(new[] { subject }, Vector3.zero, Quaternion.identity);
            var group = targets.BeginUndoGroup("Modal Transform");
            subject.position = new Vector3(5f, 0f, 0f);
            Undo.FlushUndoRecordObjects();
            targets.CollapseUndoGroup(group, "Modal Translate");

            Undo.PerformUndo();

            Assert.AreEqual(0f, subject.position.x, Tolerance, "The modal edit must be undone.");
            Assert.AreEqual(
                1f,
                unrelated.position.x,
                Tolerance,
                "IncrementCurrentGroup must keep the earlier edit out of this group.");
        }

        [Test]
        public void RevertingTheGroupDropsTheModalEdit()
        {
            var subject = this.NewTransform("Subject", Vector3.zero);

            var targets = new ModalTransformTargets(new[] { subject }, Vector3.zero, Quaternion.identity);
            var group = targets.BeginUndoGroup("Modal Transform");
            subject.position = new Vector3(5f, 0f, 0f);
            Undo.FlushUndoRecordObjects();

            targets.RevertUndoGroup(group);

            Assert.AreEqual(0f, subject.position.x, Tolerance);
        }
    }
}
