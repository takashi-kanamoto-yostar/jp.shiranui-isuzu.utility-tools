using System;
using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.SceneThumbnail
{
    [Serializable]
    internal sealed class SceneThumbnailSettings
    {
        private static SceneThumbnailSettings instance;
        private static readonly string SettingsPath = Path.Combine("ProjectSettings", "SceneThumbnailSettings.json");

        internal static event Action OnSettingsChanged;

        internal static SceneThumbnailSettings Instance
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

        [SerializeField] private bool enableProjectOverlay = true;
        [SerializeField] private int thumbnailResolution = 256;
        [SerializeField] private bool showStaleIndicator = true;

        internal bool EnableProjectOverlay => this.enableProjectOverlay;
        internal int ThumbnailResolution => this.thumbnailResolution;
        internal bool ShowStaleIndicator => this.showStaleIndicator;

        internal void Save()
        {
            try
            {
                var json = JsonUtility.ToJson(this, true);
                File.WriteAllText(SettingsPath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SceneThumbnail] Failed to save settings: {e.Message}");
            }
        }

        private static SceneThumbnailSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var settings = new SceneThumbnailSettings();
                    JsonUtility.FromJsonOverwrite(json, settings);
                    return settings;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[SceneThumbnail] Failed to load settings: {e.Message}");
            }

            return new SceneThumbnailSettings();
        }

        private static void NotifySettingsChanged()
        {
            OnSettingsChanged?.Invoke();
            EditorApplication.RepaintProjectWindow();
        }

        #region SettingsProvider

        [SettingsProvider]
        private static SettingsProvider CreateSettingsProvider()
        {
            return new SettingsProvider("Project/Isuzu Utility Tools/Scene Thumbnail", SettingsScope.Project)
            {
                label = "Scene Thumbnail",
                guiHandler = _ => DrawSettingsGUI(),
                keywords = new[] { "Scene", "Thumbnail", "Preview" }
            };
        }

        private static void DrawSettingsGUI()
        {
            var settings = Instance;

            EditorGUI.BeginChangeCheck();

            settings.enableProjectOverlay = EditorGUILayout.Toggle("Projectウィンドウに表示", settings.enableProjectOverlay);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("キャプチャ設定", EditorStyles.boldLabel);

            settings.thumbnailResolution = EditorGUILayout.IntPopup(
                "サムネイル解像度",
                settings.thumbnailResolution,
                new[] { "128", "256", "512" },
                new[] { 128, 256, 512 }
            );

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("表示設定", EditorStyles.boldLabel);

            settings.showStaleIndicator = EditorGUILayout.Toggle("陳腐化インジケータ", settings.showStaleIndicator);

            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
                NotifySettingsChanged();
            }

            EditorGUILayout.Space(20);

            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("設定をリセット"))
            {
                instance = new SceneThumbnailSettings();
                instance.Save();
                NotifySettingsChanged();
            }

            if (GUILayout.Button("キャッシュをクリア"))
            {
                if (EditorUtility.DisplayDialog(
                    "キャッシュクリア",
                    "すべてのサムネイルキャッシュを削除しますか？",
                    "削除",
                    "キャンセル"))
                {
                    SceneThumbnailCache.Instance.ClearAll();
                    NotifySettingsChanged();
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        #endregion
    }
}
