using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal static class ProjectBrowserMenus
    {
        private const string MenuPath = "Window/Isuzu Utility Tools/Project Browser";

        [MenuItem(MenuPath, false, 100)]
        private static void OpenProjectBrowser()
        {
            ProjectBrowserWindow.OpenWindow();
        }
    }
}
