using UnityEngine;

namespace IsuzuUtilityTools.HierarchyFavorites
{
    internal static class HierarchyFavoritesStyles
    {
        private static GUIStyle sceneHeaderStyle;
        private static GUIStyle entryLabelStyle;
        private static GUIStyle entryLabelUnavailableStyle;
        private static GUIStyle entryPathStyle;
        private static GUIStyle dropAreaStyle;

        internal static GUIStyle SceneHeaderStyle
        {
            get
            {
                if (sceneHeaderStyle == null)
                {
                    sceneHeaderStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 12,
                        fontStyle = FontStyle.Bold,
                        padding = new RectOffset(4, 4, 2, 2)
                    };
                }

                return sceneHeaderStyle;
            }
        }

        internal static GUIStyle EntryLabelStyle
        {
            get
            {
                if (entryLabelStyle == null)
                {
                    entryLabelStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 11,
                        alignment = TextAnchor.MiddleLeft,
                        padding = new RectOffset(4, 4, 1, 1)
                    };
                }

                return entryLabelStyle;
            }
        }

        internal static GUIStyle EntryLabelUnavailableStyle
        {
            get
            {
                if (entryLabelUnavailableStyle == null)
                {
                    entryLabelUnavailableStyle = new GUIStyle(EntryLabelStyle)
                    {
                        fontStyle = FontStyle.Italic,
                        normal = { textColor = new Color(0.5f, 0.5f, 0.5f) }
                    };
                }

                return entryLabelUnavailableStyle;
            }
        }

        internal static GUIStyle EntryPathStyle
        {
            get
            {
                if (entryPathStyle == null)
                {
                    entryPathStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 9,
                        alignment = TextAnchor.MiddleLeft,
                        normal = { textColor = new Color(0.5f, 0.5f, 0.5f) },
                        padding = new RectOffset(4, 4, 0, 0)
                    };
                }

                return entryPathStyle;
            }
        }

        internal static GUIStyle DropAreaStyle
        {
            get
            {
                if (dropAreaStyle == null)
                {
                    dropAreaStyle = new GUIStyle(GUI.skin.box)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        fontSize = 11,
                        fontStyle = FontStyle.Italic,
                        normal = { textColor = new Color(0.6f, 0.6f, 0.6f) }
                    };
                }

                return dropAreaStyle;
            }
        }

        internal static void ClearCache()
        {
            sceneHeaderStyle = null;
            entryLabelStyle = null;
            entryLabelUnavailableStyle = null;
            entryPathStyle = null;
            dropAreaStyle = null;
        }
    }
}
