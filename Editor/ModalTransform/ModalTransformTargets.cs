using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// The state of one transform as it was when the modal session began. Cancelling restores
    /// from this rather than from the undo stack, so it also works during Play Mode.
    /// </summary>
    internal readonly struct TransformSnapshot
    {
        public TransformSnapshot(Transform target)
        {
            this.Target = target;
            this.WorldPosition = target.position;
            this.WorldRotation = target.rotation;
            this.LocalPosition = target.localPosition;
            this.LocalRotation = target.localRotation;
            this.LocalScale = target.localScale;
            this.InspectorEuler = TransformUtils.GetInspectorRotation(target);
        }

        public Transform Target { get; }

        public Vector3 WorldPosition { get; }

        public Quaternion WorldRotation { get; }

        public Vector3 LocalPosition { get; }

        public Quaternion LocalRotation { get; }

        public Vector3 LocalScale { get; }

        public Vector3 InspectorEuler { get; }

        /// <summary>
        /// Writes the captured values back. Local values are used so the result is unambiguous
        /// even if an ancestor moved in the meantime.
        /// </summary>
        public void Restore()
        {
            if (this.Target == null)
            {
                return;
            }

            this.Target.localPosition = this.LocalPosition;
            this.Target.localRotation = this.LocalRotation;
            this.Target.localScale = this.LocalScale;

            // localRotation の代入で euler ヒントが失われるため、最後にヒントを書き戻す。
            TransformUtils.SetInspectorRotation(this.Target, this.InspectorEuler);
        }
    }

    /// <summary>
    /// The transforms a modal session edits, together with the pivot and reference frame that
    /// were resolved when it started.
    /// </summary>
    internal sealed class ModalTransformTargets
    {
        private readonly Transform[] transforms;
        private readonly TransformSnapshot[] snapshots;

        /// <summary>
        /// Builds a target set from an explicit list. <see cref="Capture"/> is the normal entry
        /// point; this stays reachable so callers can supply their own pivot and frame.
        /// </summary>
        internal ModalTransformTargets(Transform[] transforms, Vector3 pivot, Quaternion localFrame)
        {
            this.transforms = transforms;
            this.Pivot = pivot;
            this.LocalFrame = localFrame;

            this.snapshots = new TransformSnapshot[transforms.Length];
            for (var i = 0; i < transforms.Length; i++)
            {
                this.snapshots[i] = new TransformSnapshot(transforms[i]);
            }
        }

        /// <summary>The transforms being edited, ordered parents before children.</summary>
        public Transform[] Transforms => this.transforms;

        /// <summary>Per-transform state captured when the session began.</summary>
        public TransformSnapshot[] Snapshots => this.snapshots;

        /// <summary>World-space point the edit rotates and scales about.</summary>
        public Vector3 Pivot { get; }

        /// <summary>Rotation defining the local axes, taken from the active transform.</summary>
        public Quaternion LocalFrame { get; }

        /// <summary>False once any target has been destroyed, which must abort the session.</summary>
        public bool IsValid
        {
            get
            {
                if (this.transforms.Length == 0)
                {
                    return false;
                }

                foreach (var target in this.transforms)
                {
                    if (target == null)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <summary>
        /// Collects the current selection. Returns null when there is nothing editable, which the
        /// caller treats as "do not start a session".
        /// </summary>
        public static ModalTransformTargets Capture(ModalTransformSettings settings)
        {
            var active = Selection.activeTransform;
            if (active == null)
            {
                return null;
            }

            // Selection.transforms はネイティブ側で TopLevel フィルタ済みなので、
            // 親と子が同時に選択されていても親だけが返る。Unity 標準ツールと同じ挙動。
            var selected = settings.IncludeNestedSelection
                ? Selection.GetTransforms(SelectionMode.Editable)
                : Selection.transforms;

            if (selected == null || selected.Length == 0)
            {
                return null;
            }

            var ordered = OrderParentsFirst(selected);
            if (ordered.Length == 0)
            {
                return null;
            }

            // Selection.activeTransform が null のとき Tools.handlePosition は無限大を返す。
            var pivot = Tools.handlePosition;
            if (!IsFinite(pivot))
            {
                return null;
            }

            return new ModalTransformTargets(ordered, pivot, active.rotation);
        }

        /// <summary>
        /// Opens a fresh undo group and records the targets once. Incrementing first matters:
        /// without it, unrelated edits made earlier collapse into this group.
        /// </summary>
        public int BeginUndoGroup(string label)
        {
            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.RecordObjects(this.transforms, label);
            return group;
        }

        /// <summary>Folds everything recorded since <paramref name="group"/> into one undo entry.</summary>
        public void CollapseUndoGroup(int group, string name)
        {
            Undo.CollapseUndoOperations(group);
            Undo.SetCurrentGroupName(name);
        }

        /// <summary>Drops everything recorded since <paramref name="group"/> off the undo stack.</summary>
        public void RevertUndoGroup(int group)
        {
            Undo.RevertAllDownToGroup(group);
        }

        /// <summary>Restores every target to the state captured when the session began.</summary>
        public void RestoreAll()
        {
            foreach (var snapshot in this.snapshots)
            {
                snapshot.Restore();
            }
        }

        private static Transform[] OrderParentsFirst(Transform[] source)
        {
            var alive = new List<Transform>(source.Length);
            foreach (var transform in source)
            {
                if (transform != null)
                {
                    alive.Add(transform);
                }
            }

            // 親を先に書き換えないと、子のワールド値を絶対代入したあとに親が動いてずれる。
            alive.Sort(static (a, b) => DepthOf(a).CompareTo(DepthOf(b)));
            return alive.ToArray();
        }

        private static int DepthOf(Transform transform)
        {
            var depth = 0;
            var parent = transform.parent;
            while (parent != null)
            {
                depth++;
                parent = parent.parent;
            }

            return depth;
        }

        private static bool IsFinite(Vector3 value)
        {
            return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
        }
    }
}
