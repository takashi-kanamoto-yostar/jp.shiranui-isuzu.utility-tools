using System;
using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.HierarchyFavorites
{
    [Serializable]
    internal sealed class HierarchyFavoritesSettings
    {
        private static HierarchyFavoritesSettings instance;
        private static readonly string SettingsPath = Path.Combine("ProjectSettings", "HierarchyFavoritesSettings.json");

        internal static event Action OnSettingsChanged;

        internal static HierarchyFavoritesSettings Instance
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

        [SerializeField] private bool showUnloadedScenes = false;
        [SerializeField] private float panelHeight = 200f;

        internal bool ShowUnloadedScenes => this.showUnloadedScenes;

        internal float PanelHeight
        {
            get => this.panelHeight;
            set => this.panelHeight = value;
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
                Debug.LogError($"[HierarchyFavorites] Failed to save settings: {e.Message}");
            }
        }

        private static HierarchyFavoritesSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var settings = new HierarchyFavoritesSettings();
                    JsonUtility.FromJsonOverwrite(json, settings);
                    return settings;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[HierarchyFavorites] Failed to load settings: {e.Message}");
            }

            return new HierarchyFavoritesSettings();
        }

        private static void NotifySettingsChanged()
        {
            HierarchyFavoritesStyles.ClearCache();
            OnSettingsChanged?.Invoke();
        }

        #region SettingsProvider

        [SettingsProvider]
        private static SettingsProvider CreateSettingsProvider()
        {
            return new SettingsProvider("Project/Isuzu Utility Tools/Hierarchy Favorites", SettingsScope.Project)
            {
                label = "Hierarchy Favorites",
                guiHandler = _ => DrawSettingsGUI(),
                keywords = new[] { "Hierarchy", "Favorites", "Bookmark" }
            };
        }

        private static void DrawSettingsGUI()
        {
            var settings = Instance;

            EditorGUI.BeginChangeCheck();

            settings.showUnloadedScenes = EditorGUILayout.Toggle("未ロードシーンを表示", settings.showUnloadedScenes);
            settings.panelHeight = EditorGUILayout.Slider("パネル高さ", settings.panelHeight, 60f, 600f);

            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
                NotifySettingsChanged();
            }

            EditorGUILayout.Space(20);

            if (GUILayout.Button("設定をリセット"))
            {
                instance = new HierarchyFavoritesSettings();
                instance.Save();
                NotifySettingsChanged();
            }
        }

        #endregion
    }
}
