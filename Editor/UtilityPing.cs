using UnityEditor;
using UnityEngine;

namespace IsuzuUtilityTools
{
    internal static class UtilityPing
    {
        internal static void Ping(Object target)
        {
            if (target == null)
            {
                return;
            }

            EditorGUIUtility.PingObject(target);

            if (!UtilityPingHook.IsInstalled)
            {
                NotifyPingObject(target);
            }
        }

        internal static void NotifyPingObject(int targetInstanceID)
        {
            if (targetInstanceID == 0)
            {
                return;
            }

            NotifyPingObject(EditorUtility.InstanceIDToObject(targetInstanceID));
        }

        internal static void NotifyPingObject(Object target)
        {
            if (target == null)
            {
                return;
            }

            try
            {
                ProjectBrowser.ProjectBrowserWindow.PingOpenWindows(target);
                OriginalHierarchy.OriginalHierarchyWindow.PingOpenWindows(target);
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
            }
        }
    }
}
