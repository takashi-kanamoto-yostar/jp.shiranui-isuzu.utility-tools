using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal static class ProjectBrowserStyles
    {
        internal const string UssPath = "Packages/jp.shiranui-isuzu.utility-tools/Editor/ProjectBrowser/ProjectBrowserUSS.uss";

        internal static readonly Color BackgroundDark = new(0.169f, 0.169f, 0.169f);
        internal static readonly Color BackgroundAlt = new(0.207f, 0.207f, 0.207f);
        internal static readonly Color Foreground = new(0.831f, 0.831f, 0.831f);
        internal static readonly Color ForegroundDim = new(0.604f, 0.604f, 0.604f);
        internal static readonly Color Selection = new(0.173f, 0.365f, 0.529f);
        internal static readonly Color SelectionBorder = new(0.302f, 0.557f, 0.796f);
        internal static readonly Color Hover = new(0.227f, 0.227f, 0.227f);
        internal static readonly Color Accent = new(0.306f, 0.788f, 0.690f);

        internal static readonly Color[] FolderColorPresets =
        {
            new(0.95f, 0.30f, 0.30f),
            new(0.95f, 0.55f, 0.20f),
            new(0.95f, 0.85f, 0.25f),
            new(0.40f, 0.85f, 0.40f),
            new(0.25f, 0.75f, 0.85f),
            new(0.40f, 0.55f, 0.95f),
            new(0.70f, 0.45f, 0.90f),
            new(0.85f, 0.50f, 0.80f),
        };

        private static GUIContent backIcon;
        private static GUIContent forwardIcon;
        private static GUIContent upIcon;
        private static GUIContent settingsIcon;
        private static GUIContent searchIcon;
        private static GUIContent folderIcon;
        private static GUIContent favoriteIcon;
        private static GUIContent favoriteOnIcon;
        private static GUIContent tilesIcon;
        private static GUIContent listIcon;

        internal static GUIContent BackIcon => backIcon ??= EditorGUIUtility.IconContent("d_back@2x", "Back (Alt+←)");
        internal static GUIContent ForwardIcon => forwardIcon ??= EditorGUIUtility.IconContent("d_forward@2x", "Forward (Alt+→)");
        internal static GUIContent UpIcon => upIcon ??= EditorGUIUtility.IconContent("d_FolderOpened Icon", "Up to parent folder");
        internal static GUIContent SettingsIcon => settingsIcon ??= EditorGUIUtility.IconContent("d_Settings", "Settings");
        internal static GUIContent SearchIcon => searchIcon ??= EditorGUIUtility.IconContent("d_Search Icon", "Search");
        internal static GUIContent FolderIcon => folderIcon ??= EditorGUIUtility.IconContent("d_Folder Icon");
        internal static GUIContent FavoriteIcon => favoriteIcon ??= EditorGUIUtility.IconContent("d_Favorite Icon");
        internal static GUIContent FavoriteOnIcon => favoriteOnIcon ??= EditorGUIUtility.IconContent("d_Favorite On Icon");
        internal static GUIContent TilesIcon => tilesIcon ??= EditorGUIUtility.IconContent("d_GridLayoutGroup Icon", "Tiles view");
        internal static GUIContent ListIcon => listIcon ??= EditorGUIUtility.IconContent("d_VerticalLayoutGroup Icon", "List view");

        internal static void ClearCache()
        {
            backIcon = null;
            forwardIcon = null;
            upIcon = null;
            settingsIcon = null;
            searchIcon = null;
            folderIcon = null;
            favoriteIcon = null;
            favoriteOnIcon = null;
            tilesIcon = null;
            listIcon = null;
        }
    }
}
