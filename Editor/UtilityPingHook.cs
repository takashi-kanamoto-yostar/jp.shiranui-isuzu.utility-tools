using System;
using System.Reflection;
using System.Runtime.CompilerServices;

using MonoHook;
using UnityEditor;
using UnityEngine;

namespace IsuzuUtilityTools
{
    [InitializeOnLoad]
    internal static class UtilityPingHook
    {
        private const string HookTag = "IsuzuUtilityTools.UtilityPingHook";

        private static MethodHook hook;
        private static bool installAttempted;

        internal static bool IsInstalled => hook != null && hook.isHooked;

        static UtilityPingHook()
        {
            Install();
            AssemblyReloadEvents.beforeAssemblyReload -= Uninstall;
            AssemblyReloadEvents.beforeAssemblyReload += Uninstall;
            EditorApplication.quitting -= Uninstall;
            EditorApplication.quitting += Uninstall;
        }

        internal static void Install()
        {
            if (installAttempted || IsInstalled)
            {
                return;
            }

            installAttempted = true;

            try
            {
                var target = typeof(EditorGUIUtility).GetMethod(
                    nameof(EditorGUIUtility.PingObject),
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(int) },
                    null);
                var replacement = typeof(UtilityPingHook).GetMethod(
                    nameof(PingObjectReplacement),
                    BindingFlags.NonPublic | BindingFlags.Static);
                var proxy = typeof(UtilityPingHook).GetMethod(
                    nameof(PingObjectProxy),
                    BindingFlags.NonPublic | BindingFlags.Static);

                hook = new MethodHook(target, replacement, proxy, HookTag);
                hook.Install();
            }
            catch (Exception ex)
            {
                hook = null;
                Debug.LogWarning($"[IsuzuUtilityTools] Failed to hook EditorGUIUtility.PingObject: {ex}");
            }
        }

        private static void Uninstall()
        {
            try
            {
                hook?.Uninstall();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[IsuzuUtilityTools] Failed to unhook EditorGUIUtility.PingObject: {ex}");
            }
            finally
            {
                hook = null;
                installAttempted = false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PingObjectReplacement(int targetInstanceID)
        {
            PingObjectProxy(targetInstanceID);
            UtilityPing.NotifyPingObject(targetInstanceID);
        }

        [MethodImpl(MethodImplOptions.NoOptimization | MethodImplOptions.NoInlining)]
        private static void PingObjectProxy(int targetInstanceID)
        {
            if (targetInstanceID == int.MinValue)
            {
                Debug.Log(string.Empty);
            }

            EditorGUIUtility.PingObject(targetInstanceID);
        }
    }
}
