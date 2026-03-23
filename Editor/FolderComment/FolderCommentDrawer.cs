using System;
using System.Collections.Generic;
using System.Reflection;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.FolderComment
{
    [InitializeOnLoad]
    internal static class FolderCommentDrawer
    {
        private static readonly Dictionary<Color, GUIStyle> listStyleCache = new();
        private static readonly Dictionary<Color, GUIStyle> iconStyleCache = new();
        private static readonly Dictionary<Color, GUIStyle> outlineStyleCache = new();
        private static readonly GUIContent tempContent = new();

        private static MethodInfo getNumCharsFitMethod;
        private static bool reflectionAttempted;

        static FolderCommentDrawer()
        {
            EditorApplication.projectWindowItemOnGUI -= OnProjectWindowItemGUI;
            EditorApplication.projectWindowItemOnGUI += OnProjectWindowItemGUI;

            FolderCommentSettings.OnSettingsChanged -= ClearStyleCache;
            FolderCommentSettings.OnSettingsChanged += ClearStyleCache;
        }

        private static void OnProjectWindowItemGUI(string guid, Rect selectionRect)
        {
            var settings = FolderCommentSettings.Instance;

            if (!settings.EnableFolderComment)
            {
                return;
            }

            var data = FolderCommentManager.Instance.GetComment(guid);

            if (data == null || string.IsNullOrEmpty(data.Title))
            {
                return;
            }

            var isListView = IsListView(selectionRect);

            if (isListView)
            {
                DrawListViewLabel(data, selectionRect, settings);
            }
            else
            {
                DrawIconViewLabel(data, selectionRect, settings);
            }
        }

        #region List View

        private static void DrawListViewLabel(FolderCommentData data, Rect rect, FolderCommentSettings settings)
        {
            var style = GetLabelStyle(data.TitleColor, true);
            var availableWidth = rect.width * 0.4f;
            var text = CropText(style, data.Title, availableWidth);

            tempContent.text = text;
            var labelSize = style.CalcSize(tempContent);

            var labelRect = new Rect(
                rect.xMax - labelSize.x - settings.ListViewRightMargin,
                rect.y,
                labelSize.x,
                rect.height
            );

            if (settings.UseOutline)
            {
                DrawOutline(labelRect, text, style, data.TitleColor, settings, true);
            }
            else
            {
                style.normal.textColor = data.TitleColor;
                GUI.Label(labelRect, text, style);
            }
        }

        #endregion

        #region Icon View

        private static void DrawIconViewLabel(FolderCommentData data, Rect rect, FolderCommentSettings settings)
        {
            var style = GetLabelStyle(data.TitleColor, false);
            var text = CropText(style, data.Title, rect.width);

            tempContent.text = text;
            var labelSize = style.CalcSize(tempContent);

            var labelRect = new Rect(
                rect.x + (rect.width - labelSize.x) * 0.5f,
                rect.yMax + settings.IconViewVerticalOffset,
                labelSize.x,
                labelSize.y
            );

            if (settings.UseOutline)
            {
                DrawOutline(labelRect, text, style, data.TitleColor, settings, false);
            }
            else
            {
                style.normal.textColor = data.TitleColor;
                GUI.Label(labelRect, text, style);
            }
        }

        #endregion

        #region Outline

        private static void DrawOutline(Rect rect, string text, GUIStyle baseStyle, Color textColor,
            FolderCommentSettings settings, bool isListView)
        {
            var outlineStyle = GetOutlineStyle(settings.OutlineColor, isListView);

            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0)
                    {
                        continue;
                    }

                    var outlineRect = new Rect(rect.x + x, rect.y + y, rect.width, rect.height);
                    GUI.Label(outlineRect, text, outlineStyle);
                }
            }

            baseStyle.normal.textColor = textColor;
            GUI.Label(rect, text, baseStyle);
        }

        #endregion

        #region Style Cache

        private static GUIStyle GetLabelStyle(Color color, bool isListView)
        {
            var cache = isListView ? listStyleCache : iconStyleCache;

            if (!cache.TryGetValue(color, out var style))
            {
                var baseStyle = isListView
                    ? FolderCommentStyles.ListViewLabelStyle
                    : FolderCommentStyles.IconViewLabelStyle;

                style = new GUIStyle(baseStyle)
                {
                    normal = { textColor = color }
                };

                cache[color] = style;
            }

            return style;
        }

        private static GUIStyle GetOutlineStyle(Color color, bool isListView)
        {
            if (!outlineStyleCache.TryGetValue(color, out var style))
            {
                var baseStyle = isListView
                    ? FolderCommentStyles.ListViewLabelStyle
                    : FolderCommentStyles.IconViewLabelStyle;

                style = new GUIStyle(baseStyle)
                {
                    normal = { textColor = color }
                };

                outlineStyleCache[color] = style;
            }

            return style;
        }

        private static void ClearStyleCache()
        {
            listStyleCache.Clear();
            iconStyleCache.Clear();
            outlineStyleCache.Clear();
        }

        #endregion

        #region Utilities

        private static bool IsListView(Rect rect)
        {
            return rect.height <= 21f;
        }

        private static string CropText(GUIStyle style, string text, float maxWidth)
        {
            tempContent.text = text;
            var textWidth = style.CalcSize(tempContent).x;

            if (textWidth <= maxWidth)
            {
                return text;
            }

            var charCount = EstimateCharCount(style, text, maxWidth);

            if (charCount <= 0)
            {
                return string.Empty;
            }

            return text[..charCount] + "…";
        }

        private static int EstimateCharCount(GUIStyle style, string text, float maxWidth)
        {
            // リフレクションで内部メソッドを使用（利用可能な場合）
            if (!reflectionAttempted)
            {
                reflectionAttempted = true;

                try
                {
                    getNumCharsFitMethod = typeof(GUIStyle).GetMethod(
                        "GetNumCharactersThatFitWithinWidth",
                        BindingFlags.NonPublic | BindingFlags.Instance
                    );
                }
                catch
                {
                    getNumCharsFitMethod = null;
                }
            }

            if (getNumCharsFitMethod != null)
            {
                try
                {
                    var result = getNumCharsFitMethod.Invoke(style, new object[] { text, maxWidth });
                    return (int)result;
                }
                catch
                {
                    getNumCharsFitMethod = null;
                }
            }

            // フォールバック: 二分探索
            var low = 0;
            var high = text.Length;

            while (low < high)
            {
                var mid = (low + high + 1) / 2;
                tempContent.text = text[..mid];

                if (style.CalcSize(tempContent).x <= maxWidth)
                {
                    low = mid;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return low;
        }

        #endregion
    }
}
