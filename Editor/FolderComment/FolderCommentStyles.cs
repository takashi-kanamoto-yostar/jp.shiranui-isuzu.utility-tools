using UnityEngine;

namespace IsuzuUtilityTools.FolderComment
{
    internal static class FolderCommentStyles
    {
        private static GUIStyle listViewLabelStyle;
        private static GUIStyle iconViewLabelStyle;
        private static GUIStyle timeInfoStyle;
        private static GUIStyle headerLabelStyle;

        internal static GUIStyle ListViewLabelStyle
        {
            get
            {
                if (listViewLabelStyle == null)
                {
                    var settings = FolderCommentSettings.Instance;
                    listViewLabelStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = settings.ListViewFontSize,
                        fontStyle = settings.UseBoldFont ? FontStyle.Bold : FontStyle.Normal,
                        alignment = TextAnchor.MiddleRight,
                        clipping = TextClipping.Clip,
                        padding = new RectOffset(0, 4, 0, 0)
                    };
                }

                return listViewLabelStyle;
            }
        }

        internal static GUIStyle IconViewLabelStyle
        {
            get
            {
                if (iconViewLabelStyle == null)
                {
                    var settings = FolderCommentSettings.Instance;
                    iconViewLabelStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = settings.IconViewFontSize,
                        fontStyle = settings.UseBoldFont ? FontStyle.Bold : FontStyle.Normal,
                        alignment = TextAnchor.UpperCenter,
                        clipping = TextClipping.Clip,
                        wordWrap = false
                    };
                }

                return iconViewLabelStyle;
            }
        }

        internal static GUIStyle TimeInfoStyle
        {
            get
            {
                if (timeInfoStyle == null)
                {
                    timeInfoStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 10,
                        fontStyle = FontStyle.Italic,
                        normal = { textColor = new Color(0.6f, 0.6f, 0.6f) }
                    };
                }

                return timeInfoStyle;
            }
        }

        internal static GUIStyle HeaderLabelStyle
        {
            get
            {
                if (headerLabelStyle == null)
                {
                    headerLabelStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 12,
                        fontStyle = FontStyle.Bold
                    };
                }

                return headerLabelStyle;
            }
        }

        internal static void ClearCache()
        {
            listViewLabelStyle = null;
            iconViewLabelStyle = null;
            timeInfoStyle = null;
            headerLabelStyle = null;
        }
    }
}
