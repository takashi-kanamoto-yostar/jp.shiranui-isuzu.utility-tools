using UnityEngine;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    internal static class HierarchyEnhancerStyles
    {
        private static GUIStyle headerLabelStyle;
        private static GUIStyle memoTooltipStyle;

        internal static GUIStyle HeaderLabelStyle
        {
            get
            {
                if (headerLabelStyle == null)
                {
                    var settings = HierarchyEnhancerSettings.Instance;
                    headerLabelStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 11,
                        fontStyle = FontStyle.Bold,
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = settings.HeaderTextColor }
                    };
                }

                return headerLabelStyle;
            }
        }

        internal static GUIStyle MemoTooltipStyle
        {
            get
            {
                if (memoTooltipStyle == null)
                {
                    memoTooltipStyle = new GUIStyle(GUI.skin.box)
                    {
                        fontSize = 11,
                        wordWrap = true,
                        alignment = TextAnchor.UpperLeft,
                        padding = new RectOffset(6, 6, 4, 4),
                        normal = { textColor = new Color(0.85f, 0.85f, 0.85f) }
                    };
                }

                return memoTooltipStyle;
            }
        }

        internal static void ClearCache()
        {
            headerLabelStyle = null;
            memoTooltipStyle = null;
        }
    }
}
