using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// Draws the modal readout in the Scene View: the operation and constraint, the current
    /// amount, any warning, and the key hints. Also draws the constraint guide lines.
    /// </summary>
    internal static class ModalTransformHud
    {
        private const float Margin = 8f;
        private const float PanelWidth = 420f;
        private const float LineHeight = 18f;
        private const float PanelPadding = 8f;
        private const float AxisLineLength = 10000f;

        /// <summary>Draws the guides and the panel. Call only on repaint.</summary>
        public static void Draw(SceneView view, ModalTransformSession session)
        {
            if (view == null || session == null)
            {
                return;
            }

            var settings = ModalTransformSettings.Instance;

            if (settings.ShowAxisLine)
            {
                DrawConstraintGuides(session);
            }

            DrawPanel(view, session);
        }

        private static void DrawConstraintGuides(ModalTransformSession session)
        {
            var constraint = session.Constraint;
            if (constraint.IsFree)
            {
                return;
            }

            var pivot = session.Targets.Pivot;
            var frame = session.Targets.LocalFrame;
            var zTestBefore = Handles.zTest;

            // 拘束軸は形状に隠れていても見えているほうが分かりやすい。
            Handles.zTest = CompareFunction.Always;

            if (constraint.IsSingleAxis)
            {
                DrawAxisLine(pivot, constraint.Axis, constraint.Space, frame);
            }
            else
            {
                foreach (var axis in PlaneAxesOf(constraint.Axis))
                {
                    DrawAxisLine(pivot, axis, constraint.Space, frame);
                }
            }

            Handles.zTest = zTestBefore;
        }

        private static void DrawAxisLine(Vector3 pivot, ConstraintAxis axis, ConstraintSpace space, Quaternion frame)
        {
            var direction = ModalTransformMath.ResolveAxis(axis, space, frame);
            if (direction == Vector3.zero)
            {
                return;
            }

            using (new Handles.DrawingScope(ColorOf(axis)))
            {
                Handles.DrawLine(pivot - direction * AxisLineLength, pivot + direction * AxisLineLength);
            }
        }

        private static ConstraintAxis[] PlaneAxesOf(ConstraintAxis excluded)
        {
            return excluded switch
            {
                ConstraintAxis.X => new[] { ConstraintAxis.Y, ConstraintAxis.Z },
                ConstraintAxis.Y => new[] { ConstraintAxis.X, ConstraintAxis.Z },
                ConstraintAxis.Z => new[] { ConstraintAxis.X, ConstraintAxis.Y },
                _ => new ConstraintAxis[0],
            };
        }

        private static Color ColorOf(ConstraintAxis axis)
        {
            return axis switch
            {
                ConstraintAxis.X => Styles.AxisX,
                ConstraintAxis.Y => Styles.AxisY,
                ConstraintAxis.Z => Styles.AxisZ,
                _ => Color.white,
            };
        }

        private static void DrawPanel(SceneView view, ModalTransformSession session)
        {
            var warning = session.BuildWarningLine();
            var lineCount = warning == null ? 3 : 4;
            var panelHeight = (LineHeight * lineCount) + (PanelPadding * 2f);

            Handles.BeginGUI();

            var panel = new Rect(
                Margin,
                view.position.height - panelHeight - Margin,
                PanelWidth,
                panelHeight);

            var backgroundBefore = GUI.color;
            GUI.color = Styles.PanelBackground;
            GUI.DrawTexture(panel, EditorGUIUtility.whiteTexture);
            GUI.color = backgroundBefore;

            var line = new Rect(
                panel.x + PanelPadding,
                panel.y + PanelPadding,
                panel.width - (PanelPadding * 2f),
                LineHeight);

            Styles.Header.text = session.BuildHeaderLine();
            var headerColorBefore = GUI.contentColor;
            GUI.contentColor = ColorOf(session.Constraint.Axis);
            GUI.Label(line, Styles.Header, Styles.HeaderLabel);
            GUI.contentColor = headerColorBefore;

            line.y += LineHeight;
            Styles.Value.text = session.BuildValueLine();
            GUI.Label(line, Styles.Value, Styles.ValueLabel);

            if (warning != null)
            {
                line.y += LineHeight;
                Styles.Warning.text = warning;
                var warningColorBefore = GUI.contentColor;
                GUI.contentColor = Styles.WarningText;
                GUI.Label(line, Styles.Warning, Styles.ValueLabel);
                GUI.contentColor = warningColorBefore;
            }

            line.y += LineHeight;
            GUI.Label(line, Styles.Hint, Styles.HintLabel);

            Handles.EndGUI();
        }

        private static class Styles
        {
            public static readonly Color PanelBackground = new(0f, 0f, 0f, 0.72f);
            public static readonly Color AxisX = new(0.90f, 0.30f, 0.32f, 1f);
            public static readonly Color AxisY = new(0.45f, 0.80f, 0.20f, 1f);
            public static readonly Color AxisZ = new(0.25f, 0.55f, 0.95f, 1f);
            public static readonly Color WarningText = new(1f, 0.75f, 0.25f, 1f);

            public static readonly GUIContent Header = new();
            public static readonly GUIContent Value = new();
            public static readonly GUIContent Warning = new();

            public static readonly GUIContent Hint = new(
                "X / Y / Z axis    Shift+X plane    type a number    Ctrl snap    Shift precise    " +
                "Enter or LMB confirm    Esc or RMB cancel");

            private static GUIStyle headerLabel;
            private static GUIStyle valueLabel;
            private static GUIStyle hintLabel;

            // EditorStyles は domain reload 前に触れないので、初回アクセスまで生成を遅らせる。
            public static GUIStyle HeaderLabel => headerLabel ??= new GUIStyle(EditorStyles.boldLabel)
            {
                normal = { textColor = Color.white },
                fontSize = 13,
            };

            public static GUIStyle ValueLabel => valueLabel ??= new GUIStyle(EditorStyles.label)
            {
                normal = { textColor = Color.white },
                fontSize = 12,
            };

            public static GUIStyle HintLabel => hintLabel ??= new GUIStyle(EditorStyles.miniLabel)
            {
                normal = { textColor = new Color(0.75f, 0.75f, 0.75f, 1f) },
            };
        }
    }
}
