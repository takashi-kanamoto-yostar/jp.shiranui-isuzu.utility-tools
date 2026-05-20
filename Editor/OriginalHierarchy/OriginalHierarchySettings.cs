using System;
using System.IO;

using UnityEngine;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    internal static class OriginalHierarchySettings
    {
        private static readonly string SettingsPath = Path.Combine("ProjectSettings", "IsuzuOriginalHierarchy.json");

        private static OriginalHierarchyData data;

        internal static OriginalHierarchyData Data
        {
            get
            {
                if (data == null)
                {
                    data = Load();
                }

                return data;
            }
        }

        internal static void Save()
        {
            try
            {
                var json = JsonUtility.ToJson(Data, true);
                File.WriteAllText(SettingsPath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[IsuzuOriginalHierarchy] Failed to save settings: {e.Message}");
            }
        }

        internal static void Reload()
        {
            data = Load();
        }

        private static OriginalHierarchyData Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var loaded = new OriginalHierarchyData();
                    JsonUtility.FromJsonOverwrite(json, loaded);
                    return loaded;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[IsuzuOriginalHierarchy] Failed to load settings, falling back to defaults: {e.Message}");
            }

            return new OriginalHierarchyData();
        }
    }
}
