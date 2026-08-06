using System.Globalization;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// One run of a modal transform, from the moment G, R or S is pressed until it is confirmed
    /// or cancelled. Holds the axis constraint, the numeric entry and the motion accumulators,
    /// and rewrites the targets from their snapshot on every change.
    /// </summary>
    internal sealed class ModalTransformSession
    {
        private const string UndoLabel = "Modal Transform";
        private const float MinScaleForLog = 1e-4f;

        private readonly ModalTransformSettings settings;
        private readonly ModalTransformTargets targets;
        private readonly NumericInputBuffer numericInput = new();
        private readonly int undoGroup;
        private readonly bool toolsHiddenBefore;
        private readonly bool wantsMouseMoveBefore;

        private ModalOperation operation;
        private AxisConstraint constraint = AxisConstraint.Free;
        private Vector2 anchorMouse;
        private Vector2 currentMouse;
        private bool precise;
        private bool snapping;
        private string blockedInputNotice;

        private Vector3 translateAnchorPoint;
        private Vector3 translateAccumulated;
        private Vector3 translateRawPrevious;
        private float rotateAccumulated;
        private float rotateRawPrevious;
        private float scaleLogAccumulated;
        private float scaleLogRawPrevious;

        private ModalTransformSession(
            ModalOperation operation,
            SceneView owner,
            ModalTransformSettings settings,
            ModalTransformTargets targets)
        {
            this.operation = operation;
            this.Owner = owner;
            this.settings = settings;
            this.targets = targets;

            this.undoGroup = targets.BeginUndoGroup(UndoLabel);

            this.toolsHiddenBefore = Tools.hidden;
            this.wantsMouseMoveBefore = owner.wantsMouseMove;

            // 標準ギズモを黙らせる。Tools.current は触らないので、終了時に元の値へ戻すだけで復帰する。
            Tools.hidden = true;
            owner.wantsMouseMove = true;

            // テキストフィールドにフォーカスが残っていると KeyDown を横取りされる。
            GUIUtility.keyboardControl = 0;
        }

        /// <summary>The Scene View the session was started from. Other views stay untouched.</summary>
        public SceneView Owner { get; }

        /// <summary>The transform being edited.</summary>
        public ModalOperation Operation => this.operation;

        /// <summary>The current axis or plane restriction.</summary>
        public AxisConstraint Constraint => this.constraint;

        /// <summary>The transforms under edit, for validity checks by the driver.</summary>
        public ModalTransformTargets Targets => this.targets;

        /// <summary>True until the first Scene View event has told us where the mouse is.</summary>
        public bool IsPending { get; private set; } = true;

        /// <summary>True once the session has been confirmed or cancelled and must be discarded.</summary>
        public bool IsFinished { get; private set; }

        /// <summary>Whether the numeric entry currently drives the value instead of the mouse.</summary>
        public bool HasNumericInput => this.numericInput.HasInput;

        /// <summary>
        /// Starts a session, or returns null when there is nothing to edit. The caller keeps the
        /// returned instance until it reports <see cref="IsFinished"/>.
        /// </summary>
        public static ModalTransformSession Begin(
            ModalOperation operation,
            SceneView owner,
            ModalTransformSettings settings)
        {
            if (operation == ModalOperation.None || owner == null)
            {
                return null;
            }

            var targets = ModalTransformTargets.Capture(settings);
            if (targets == null)
            {
                return null;
            }

            return new ModalTransformSession(operation, owner, settings, targets);
        }

        /// <summary>
        /// Fixes the reference mouse position. Called on the first Scene View event, because the
        /// shortcut that started the session does not carry a reliable pointer position.
        /// </summary>
        public void LatchAnchor(Vector2 mouseGui)
        {
            this.anchorMouse = mouseGui;
            this.currentMouse = mouseGui;
            this.IsPending = false;
            this.RebaseAccumulators();
        }

        /// <summary>Restarts the session as a different operation, keeping the same undo group.</summary>
        public void SwitchOperation(ModalOperation next)
        {
            if (next == ModalOperation.None || next == this.operation)
            {
                return;
            }

            this.targets.RestoreAll();
            this.operation = next;
            this.constraint = AxisConstraint.Free;
            this.numericInput.Clear();
            this.blockedInputNotice = null;
            this.anchorMouse = this.currentMouse;
            this.RebaseAccumulators();
            this.Apply();
        }

        /// <summary>
        /// Handles a key that carries a key code: axis keys, confirm, cancel, backspace and the
        /// operation keys. Returns true when the session consumed it.
        /// </summary>
        public bool HandleCommandKey(Event evt)
        {
            switch (evt.keyCode)
            {
                case KeyCode.X:
                    return this.ApplyAxisKey(ConstraintAxis.X, evt.shift);

                case KeyCode.Y:
                    return this.ApplyAxisKey(ConstraintAxis.Y, evt.shift);

                case KeyCode.Z:
                    return this.ApplyAxisKey(ConstraintAxis.Z, evt.shift);

                case KeyCode.G:
                    this.SwitchOperation(ModalOperation.Translate);
                    return true;

                case KeyCode.R:
                    this.SwitchOperation(ModalOperation.Rotate);
                    return true;

                case KeyCode.S:
                    this.SwitchOperation(ModalOperation.Scale);
                    return true;

                case KeyCode.Backspace:
                case KeyCode.Delete:
                    if (this.numericInput.Backspace())
                    {
                        this.blockedInputNotice = null;
                        this.Apply();
                    }

                    return true;

                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    this.Confirm();
                    return true;

                case KeyCode.Escape:
                    this.Cancel();
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>Feeds a printable character to the numeric entry.</summary>
        public bool HandleCharacter(char c)
        {
            if (!this.numericInput.Append(c))
            {
                return false;
            }

            if (this.operation == ModalOperation.Translate && !this.constraint.IsSingleAxis)
            {
                // 軸が決まっていない移動では、単一の数値が world のどの方向を指すか定まらない。
                this.blockedInputNotice = "Axis required (X / Y / Z)";
            }
            else
            {
                this.blockedInputNotice = null;
            }

            this.Apply();
            return true;
        }

        /// <summary>Advances the edit to follow the pointer, unless numeric entry has taken over.</summary>
        public void UpdateFromMouse(Vector2 mouseGui, bool preciseModifier, bool snapModifier)
        {
            this.precise = preciseModifier;
            this.snapping = snapModifier;

            if (this.IsPending)
            {
                this.LatchAnchor(mouseGui);
                return;
            }

            if (!this.numericInput.HasInput)
            {
                this.currentMouse = mouseGui;
                this.AdvanceAccumulators();
            }

            this.Apply();
        }

        /// <summary>Keeps the edit and folds it into a single undo entry.</summary>
        public void Confirm()
        {
            if (this.IsFinished)
            {
                return;
            }

            this.targets.CollapseUndoGroup(this.undoGroup, $"Modal {this.operation}");
            this.Teardown();
        }

        /// <summary>
        /// Puts every target back where it started. The snapshot is restored first and the undo
        /// stack unwound after, so the restore itself is never recorded as a fresh edit.
        /// </summary>
        public void Cancel()
        {
            if (this.IsFinished)
            {
                return;
            }

            this.targets.RestoreAll();
            this.targets.RevertUndoGroup(this.undoGroup);
            this.Teardown();
        }

        /// <summary>
        /// Drops the session without touching the transforms or the undo stack.
        /// <para>
        /// Used when an undo or redo has already rewound the scene: the snapshot no longer
        /// describes a state worth restoring, and calling any undo API from inside
        /// <see cref="Undo.undoRedoPerformed"/> trips Unity's "already undoing" assertion.
        /// </para>
        /// </summary>
        public void Abandon()
        {
            if (this.IsFinished)
            {
                return;
            }

            this.Teardown();
        }

        /// <summary>Heading for the HUD, naming the operation and the constraint.</summary>
        public string BuildHeaderLine()
        {
            return $"{this.operation}  {this.constraint.ToDisplayString()}";
        }

        /// <summary>The current amount, either the typed digits or the resolved value.</summary>
        public string BuildValueLine()
        {
            if (this.numericInput.HasInput)
            {
                return $"{this.ValuePrefix()}{this.numericInput.ToDisplayString()}";
            }

            switch (this.operation)
            {
                case ModalOperation.Translate:
                    var delta = this.ResolveTranslateDelta();
                    return this.constraint.IsSingleAxis
                        ? $"D: {Format(delta.magnitude * Mathf.Sign(Vector3.Dot(delta, this.ResolvedAxis())))}"
                        : $"D: {Format(delta.x)}, {Format(delta.y)}, {Format(delta.z)}";

                case ModalOperation.Rotate:
                    return $"Angle: {Format(this.ResolveRotationAngle())}°";

                case ModalOperation.Scale:
                    return $"Factor: {Format(this.ResolveScaleFactor())}";

                default:
                    return string.Empty;
            }
        }

        /// <summary>Warning text for the HUD, or null when there is nothing to say.</summary>
        public string BuildWarningLine()
        {
            if (this.blockedInputNotice != null)
            {
                return this.blockedInputNotice;
            }

            if (this.settings.WarnInPlayMode && EditorApplication.isPlaying)
            {
                return "PLAY MODE — changes are discarded when play stops";
            }

            if (this.operation == ModalOperation.Scale
                && this.constraint.Kind != ConstraintKind.None
                && this.constraint.Space == ConstraintSpace.Global
                && this.targets.Transforms.Length > 0)
            {
                // Transform はシアーを表現できないため、対象の軸がフレームとずれていると近似になる。
                return "approx — non-uniform scale on global axes";
            }

            return null;
        }

        /// <summary>The world-space direction of the constrained axis, or zero when unconstrained.</summary>
        public Vector3 ResolvedAxis()
        {
            return ModalTransformMath.ResolveAxis(this.constraint.Axis, this.constraint.Space, this.targets.LocalFrame);
        }

        private static string Format(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private string ValuePrefix()
        {
            return this.operation switch
            {
                ModalOperation.Translate => "D: ",
                ModalOperation.Rotate => "Angle: ",
                ModalOperation.Scale => "Factor: ",
                _ => string.Empty,
            };
        }

        private bool ApplyAxisKey(ConstraintAxis axis, bool plane)
        {
            this.constraint = this.constraint.Toggle(axis, plane);

            if (this.operation == ModalOperation.Translate
                && this.numericInput.HasInput
                && !this.constraint.IsSingleAxis)
            {
                this.blockedInputNotice = "Axis required (X / Y / Z)";
            }
            else
            {
                this.blockedInputNotice = null;
            }

            // 拘束が変わったら、アンカーから現在位置までを新しい拘束で測り直す。
            this.RebaseAccumulators();
            this.Apply();
            return true;
        }

        private void Teardown()
        {
            this.IsFinished = true;

            Tools.hidden = this.toolsHiddenBefore;

            if (this.Owner != null)
            {
                this.Owner.wantsMouseMove = this.wantsMouseMoveBefore;
                this.Owner.Repaint();
            }
        }

        private float PrecisionFactor()
        {
            return this.precise ? Mathf.Max(0.001f, this.settings.PrecisionFactor) : 1f;
        }

        private bool FineSnap()
        {
            return this.precise;
        }

        private float MoveSnapStep()
        {
            return this.settings.UseUnitySnapSettings
                ? EditorSnapSettings.move.x
                : this.settings.FixedMoveSnap;
        }

        private Vector3 MoveSnapVector()
        {
            return this.settings.UseUnitySnapSettings
                ? EditorSnapSettings.move
                : Vector3.one * this.settings.FixedMoveSnap;
        }

        private float RotateSnapStep()
        {
            return this.settings.UseUnitySnapSettings
                ? EditorSnapSettings.rotate
                : this.settings.FixedRotateSnap;
        }

        private float ScaleSnapStep()
        {
            return this.settings.UseUnitySnapSettings
                ? EditorSnapSettings.scale
                : this.settings.FixedScaleSnap;
        }

        private Camera OwnerCamera()
        {
            return this.Owner == null ? null : this.Owner.camera;
        }

        /// <summary>
        /// Re-measures the raw motion for the current constraint and adopts it wholesale, so that
        /// changing the constraint mid-drag jumps straight to what the pointer now implies.
        /// </summary>
        private void RebaseAccumulators()
        {
            switch (this.operation)
            {
                case ModalOperation.Translate:
                    this.translateAnchorPoint = this.MeasureTranslateReference(this.anchorMouse);
                    var raw = this.MeasureTranslateRaw();
                    this.translateAccumulated = raw;
                    this.translateRawPrevious = raw;
                    break;

                case ModalOperation.Rotate:
                    this.rotateAccumulated = 0f;
                    this.rotateRawPrevious = this.MeasureRotateRaw();
                    break;

                case ModalOperation.Scale:
                    this.scaleLogAccumulated = 0f;
                    this.scaleLogRawPrevious = this.MeasureScaleLogRaw();
                    break;
            }
        }

        private void AdvanceAccumulators()
        {
            var factor = this.PrecisionFactor();

            switch (this.operation)
            {
                case ModalOperation.Translate:
                {
                    var raw = this.MeasureTranslateRaw();
                    this.translateAccumulated += (raw - this.translateRawPrevious) * factor;
                    this.translateRawPrevious = raw;
                    break;
                }

                case ModalOperation.Rotate:
                {
                    var raw = this.MeasureRotateRaw();
                    // 1回転を超えても連続するよう、生の角度そのものではなく最短差分を積む。
                    this.rotateAccumulated += Mathf.DeltaAngle(this.rotateRawPrevious, raw) * factor;
                    this.rotateRawPrevious = raw;
                    break;
                }

                case ModalOperation.Scale:
                {
                    var raw = this.MeasureScaleLogRaw();
                    // Shift の精密モードが乗法的に効くよう、対数空間で積む。
                    this.scaleLogAccumulated += (raw - this.scaleLogRawPrevious) * factor;
                    this.scaleLogRawPrevious = raw;
                    break;
                }
            }
        }

        private Vector3 MeasureTranslateReference(Vector2 mouseGui)
        {
            var camera = this.OwnerCamera();
            if (camera == null)
            {
                return this.targets.Pivot;
            }

            var ray = HandleUtility.GUIPointToWorldRay(mouseGui);
            var forward = camera.transform.forward;

            if (this.constraint.IsPlane)
            {
                var normal = this.ResolvedAxis();
                if (ModalTransformMath.TryProjectOntoAxisPlane(ray, this.targets.Pivot, normal, forward, out var onPlane))
                {
                    return onPlane;
                }
            }

            return ModalTransformMath.ProjectOntoViewPlane(ray, this.targets.Pivot, forward);
        }

        private Vector3 MeasureTranslateRaw()
        {
            if (this.constraint.IsSingleAxis)
            {
                var axis = this.ResolvedAxis();
                if (axis == Vector3.zero)
                {
                    return Vector3.zero;
                }

                // 軸がカメラ方向を向いたときの反転を内部で処理してくれるので自前投影はしない。
                var distance = HandleUtility.CalcLineTranslation(
                    this.anchorMouse, this.currentMouse, this.targets.Pivot, axis);
                return axis * distance;
            }

            var delta = this.MeasureTranslateReference(this.currentMouse) - this.translateAnchorPoint;

            if (this.constraint.IsPlane)
            {
                // 平面に落とせなかったときのビュー平面フォールバックでも法線成分を残さない。
                delta = ModalTransformMath.RemoveAxisComponent(delta, this.ResolvedAxis());
            }

            return delta;
        }

        private float MeasureRotateRaw()
        {
            var pivotGui = HandleUtility.WorldToGUIPoint(this.targets.Pivot);
            return ModalTransformMath.ScreenAngle(pivotGui, this.currentMouse);
        }

        private float MeasureScaleLogRaw()
        {
            var pivotGui = HandleUtility.WorldToGUIPoint(this.targets.Pivot);
            var factor = ModalTransformMath.ScaleFactorFromScreen(pivotGui, this.anchorMouse, this.currentMouse);
            return Mathf.Log(Mathf.Max(factor, MinScaleForLog));
        }

        private Vector3 ResolveTranslateDelta()
        {
            if (this.numericInput.HasInput)
            {
                if (!this.constraint.IsSingleAxis || !this.numericInput.TryGetValue(out var typed))
                {
                    return Vector3.zero;
                }

                return this.ResolvedAxis() * typed;
            }

            var delta = this.translateAccumulated;

            if (!this.snapping)
            {
                return delta;
            }

            if (this.constraint.IsSingleAxis)
            {
                var axis = this.ResolvedAxis();
                var along = Vector3.Dot(delta, axis);
                return axis * ModalTransformMath.SnapScalar(
                    along, this.MoveSnapStep(), this.FineSnap(), this.settings.FineSnapDivisor);
            }

            return ModalTransformMath.SnapVector(
                delta, this.MoveSnapVector(), this.FineSnap(), this.settings.FineSnapDivisor);
        }

        private float ResolveRotationAngle()
        {
            if (this.numericInput.HasInput)
            {
                return this.numericInput.TryGetValue(out var typed) ? typed : 0f;
            }

            var angle = this.rotateAccumulated;

            if (this.snapping)
            {
                angle = ModalTransformMath.SnapScalar(
                    angle, this.RotateSnapStep(), this.FineSnap(), this.settings.FineSnapDivisor);
            }

            return angle;
        }

        private float ResolveScaleFactor()
        {
            if (this.numericInput.HasInput)
            {
                var typed = this.numericInput.TryGetValue(out var value) ? value : 1f;
                return ModalTransformMath.ClampScaleFactor(typed, this.settings.AllowNegativeScale);
            }

            var factor = Mathf.Exp(this.scaleLogAccumulated);

            if (this.snapping)
            {
                factor = ModalTransformMath.SnapScalar(
                    factor, this.ScaleSnapStep(), this.FineSnap(), this.settings.FineSnapDivisor);
            }

            return ModalTransformMath.ClampScaleFactor(factor, this.settings.AllowNegativeScale);
        }

        private Vector3 ResolveRotationAxis()
        {
            var camera = this.OwnerCamera();
            var forward = camera == null ? Vector3.forward : camera.transform.forward;

            if (this.constraint.IsFree)
            {
                return -forward;
            }

            var axis = this.ResolvedAxis();
            if (axis == Vector3.zero)
            {
                return -forward;
            }

            // 軸が奥を向いているときは、画面上の回し方向と一致するよう符号を反転する。
            return Vector3.Dot(axis, forward) > 0f ? -axis : axis;
        }

        private void Apply()
        {
            if (this.IsFinished || !this.targets.IsValid)
            {
                return;
            }

            switch (this.operation)
            {
                case ModalOperation.Translate:
                    ModalTransformApplier.ApplyTranslate(this.targets, this.ResolveTranslateDelta());
                    break;

                case ModalOperation.Rotate:
                    ModalTransformApplier.ApplyRotate(
                        this.targets,
                        this.ResolveRotationAxis(),
                        this.ResolveRotationAngle(),
                        Tools.pivotMode == PivotMode.Pivot,
                        this.settings.SyncInspectorEuler);
                    break;

                case ModalOperation.Scale:
                    var frame = this.constraint.Space == ConstraintSpace.Local
                        ? this.targets.LocalFrame
                        : Quaternion.identity;
                    ModalTransformApplier.ApplyScale(
                        this.targets,
                        ModalTransformMath.ComposeScaleVector(this.ResolveScaleFactor(), this.constraint),
                        frame,
                        Tools.pivotMode == PivotMode.Pivot);
                    break;
            }
        }
    }
}
