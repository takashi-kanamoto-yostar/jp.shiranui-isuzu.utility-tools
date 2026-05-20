using System;
using System.Collections.Generic;
using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ColoredConsole
{
    [Serializable]
    internal sealed class ColoredConsoleSettings
    {
        private static ColoredConsoleSettings instance;
        private static readonly string SettingsPath = Path.Combine("ProjectSettings", "ColoredConsoleSettings.json");

        internal static ColoredConsoleSettings Instance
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

        [SerializeField] private List<TagColorEntry> tagColors = new()
        {
            new TagColorEntry { Tag = "AI", Color = new Color(0.3f, 0.6f, 1f) },
            new TagColorEntry { Tag = "Network", Color = new Color(1f, 0.4f, 0.4f) },
            new TagColorEntry { Tag = "Physics", Color = new Color(0.4f, 1f, 0.4f) },
            new TagColorEntry { Tag = "UI", Color = new Color(1f, 1f, 0.4f) },
            new TagColorEntry { Tag = "Audio", Color = new Color(0.8f, 0.5f, 1f) },
        };

        [SerializeField] private int maxEntries = 1000;

        internal int MaxEntries => maxEntries;

        internal Color GetTagColor(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return Color.white;

            foreach (var entry in tagColors)
            {
                if (string.Equals(entry.Tag, tag, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Color;
                }
            }

            return Color.white;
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
                Debug.LogError($"[ColoredConsole] Failed to save settings: {e.Message}");
            }
        }

        private static ColoredConsoleSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var settings = new ColoredConsoleSettings();
                    JsonUtility.FromJsonOverwrite(json, settings);
                    return settings;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[ColoredConsole] Failed to load settings: {e.Message}");
            }

            return new ColoredConsoleSettings();
        }

        [SettingsProvider]
        private static SettingsProvider CreateSettingsProvider()
        {
            return new SettingsProvider("Project/Isuzu Utility Tools/Colored Console", SettingsScope.Project)
            {
                label = "Colored Console",
                guiHandler = _ => DrawSettingsGUI(),
                keywords = new[] { "Console", "Log", "Color", "Tag" }
            };
        }

        private static void DrawSettingsGUI()
        {
            var settings = Instance;

            EditorGUI.BeginChangeCheck();

            settings.maxEntries = EditorGUILayout.IntSlider("最大ログ数", settings.maxEntries, 100, 5000);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("タグ → 色マッピング", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("ログメッセージの先頭が [タグ名] の場合に自動着色されます", MessageType.Info);

            for (var i = 0; i < settings.tagColors.Count; i++)
            {
                EditorGUILayout.BeginHorizontal();

                var entry = settings.tagColors[i];
                entry.Tag = EditorGUILayout.TextField(entry.Tag, GUILayout.Width(120));
                entry.Color = EditorGUILayout.ColorField(entry.Color);
                settings.tagColors[i] = entry;

                if (GUILayout.Button("-", GUILayout.Width(25)))
                {
                    settings.tagColors.RemoveAt(i);
                    i--;
                }

                EditorGUILayout.EndHorizontal();
            }

            if (GUILayout.Button("タグを追加", GUILayout.Width(100)))
            {
                settings.tagColors.Add(new TagColorEntry { Tag = "NewTag", Color = Color.white });
            }

            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
            }
        }

        [Serializable]
        internal struct TagColorEntry
        {
            public string Tag;
            public Color Color;
        }
    }
}
