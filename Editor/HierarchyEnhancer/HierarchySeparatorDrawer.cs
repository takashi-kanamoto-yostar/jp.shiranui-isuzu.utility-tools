using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    internal static class HierarchySeparatorDrawer
    {
        private const string SeparatorPrefix = "---";
        private const float LineThickness = 1f;
        private const float HeaderLineMargin = 4f;

        internal static bool IsSeparator(GameObject go)
        {
            return go.name.StartsWith(SeparatorPrefix);
        }

        internal static void Draw(GameObject go, Rect selectionRect)
        {
            var settings = HierarchyEnhancerSettings.Instance;

            // 行全体を背景で塗りつぶし（デフォルトラベルを隠す）
            var fullRect = new Rect(0, selectionRect.y, selectionRect.xMax + 100, selectionRect.height);
            var bgColor = EditorGUIUtility.isProSkin
                ? new Color(0.22f, 0.22f, 0.22f, 1f)
                : new Color(0.76f, 0.76f, 0.76f, 1f);
            EditorGUI.DrawRect(fullRect, bgColor);

            var headerText = ExtractHeaderText(go.name);

            if (string.IsNullOrEmpty(headerText))
            {
                // 純粋なセパレーター: 中央に水平線
                var lineRect = new Rect(
                    selectionRect.x,
                    selectionRect.y + selectionRect.height / 2f - LineThickness / 2f,
                    selectionRect.width,
                    LineThickness
                );
                EditorGUI.DrawRect(lineRect, settings.SeparatorLineColor);
            }
            else
            {
                // ヘッダー: テキスト中央配置 + 左右に線
                var style = HierarchyEnhancerStyles.HeaderLabelStyle;
                var textSize = style.CalcSize(new GUIContent(headerText));
                var textWidth = textSize.x + 16f;
                var centerX = selectionRect.x + selectionRect.width / 2f;
                var lineY = selectionRect.y + selectionRect.height / 2f - LineThickness / 2f;

                // 左線
                var leftLineRect = new Rect(
                    selectionRect.x,
                    lineY,
                    centerX - textWidth / 2f - selectionRect.x - HeaderLineMargin,
                    LineThickness
                );

                if (leftLineRect.width > 0)
                {
                    EditorGUI.DrawRect(leftLineRect, settings.SeparatorLineColor);
                }

                // テキスト
                var textRect = new Rect(
                    centerX - textWidth / 2f,
                    selectionRect.y,
                    textWidth,
                    selectionRect.height
                );
                GUI.Label(textRect, headerText, style);

                // 右線
                var rightLineRect = new Rect(
                    centerX + textWidth / 2f + HeaderLineMargin,
                    lineY,
                    selectionRect.xMax - (centerX + textWidth / 2f + HeaderLineMargin),
                    LineThickness
                );

                if (rightLineRect.width > 0)
                {
                    EditorGUI.DrawRect(rightLineRect, settings.SeparatorLineColor);
                }
            }
        }

        private static string ExtractHeaderText(string name)
        {
            var trimmed = name.Substring(SeparatorPrefix.Length).Trim();
            return string.IsNullOrEmpty(trimmed) ? null : trimmed;
        }
    }
}
