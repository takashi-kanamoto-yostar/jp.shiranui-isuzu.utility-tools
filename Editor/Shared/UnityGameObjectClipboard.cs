using System;
using System.Reflection;

using UnityEditor;
using UnityEngine;

namespace IsuzuUtilityTools.EditorShared
{
    internal static class UnityGameObjectClipboard
    {
        internal static bool Copy()
        {
            return InvokeUnsupportedGameObjectCommand("CopyGameObjectsToPasteboard");
        }

        internal static bool Paste()
        {
            return InvokeUnsupportedGameObjectCommand("PasteGameObjectsFromPasteboard");
        }

        internal static bool Duplicate()
        {
            return InvokeUnsupportedGameObjectCommand("DuplicateGameObjectsUsingPasteboard");
        }

        private static bool InvokeUnsupportedGameObjectCommand(string methodName)
        {
            if (string.IsNullOrEmpty(methodName))
            {
                return false;
            }

            var unsupportedType = typeof(EditorApplication).Assembly.GetType("UnityEditor.Unsupported");
            var method = unsupportedType?.GetMethod(
                methodName,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                Type.EmptyTypes,
                null);

            if (method == null)
            {
                return false;
            }

            try
            {
                method.Invoke(null, null);
                return true;
            }
            catch (TargetInvocationException ex)
            {
                Debug.LogWarning($"[IsuzuUtilityTools] Failed to execute {methodName}: {ex.InnerException?.Message ?? ex.Message}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[IsuzuUtilityTools] Failed to execute {methodName}: {ex.Message}");
            }

            return false;
        }
    }
}
