using System;
using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.GitStatusOverlay
{
    [Serializable]
    internal sealed class GitStatusOverlaySettings
    {
        private static GitStatusOverlaySettings instance;
        private static readonly string SettingsPath = Path.Combine("ProjectSettings", "GitStatusOverlaySettings.json");

        internal static GitStatusOverlaySettings Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Load();
                }

                return instance;
            }
        }

        [SerializeField] private bool enabled = true;
        [SerializeField] private float updateInterval = 10f;

        internal bool Enabled
        {
            get => enabled;
            set => enabled = value;
        }

        internal float UpdateInterval
        {
            get => updateInterval;
            set => updateInterval = value;
        }

        internal void Save()
        {
            try
            {
                var json = JsonUtility.ToJson(this, true);
                File.WriteAllText(SettingsPath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[GitStatusOverlay] Failed to save settings: {e.Message}");
            }
        }

        private static GitStatusOverlaySettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var settings = new GitStatusOverlaySettings();
                    JsonUtility.FromJsonOverwrite(json, settings);
                    return settings;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[GitStatusOverlay] Failed to load settings: {e.Message}");
            }

            return new GitStatusOverlaySettings();
        }

        [SettingsProvider]
        private static SettingsProvider CreateSettingsProvider()
        {
            return new SettingsProvider("Project/Isuzu Utility Tools/Git Status Overlay", SettingsScope.Project)
            {
                label = "Git Status Overlay",
                guiHandler = _ => DrawSettingsGUI(),
                keywords = new[] { "Git", "Status", "Overlay", "VCS" }
            };
        }

        private static void DrawSettingsGUI()
        {
            var settings = Instance;

            EditorGUI.BeginChangeCheck();

            settings.enabled = EditorGUILayout.Toggle("有効", settings.enabled);
            settings.updateInterval = EditorGUILayout.Slider("更新間隔（秒）", settings.updateInterval, 3f, 60f);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("ステータスアイコン", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "● Modified（青）\n＋ Added（緑）\n？ Untracked（黄）\n× Deleted（赤）\n→ Renamed（シアン）",
                MessageType.None);

            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
            }

            EditorGUILayout.Space(10);

            if (GUILayout.Button("今すぐ更新", GUILayout.Width(100)))
            {
                GitStatusCache.Refresh();
                EditorApplication.RepaintProjectWindow();
            }
        }
    }
}
