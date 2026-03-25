using System;
using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    [Serializable]
    internal sealed class HierarchyEnhancerSettings
    {
        private static HierarchyEnhancerSettings instance;
        private static readonly string SettingsPath = Path.Combine("ProjectSettings", "HierarchyEnhancerSettings.json");

        internal static event Action OnSettingsChanged;

        internal static HierarchyEnhancerSettings Instance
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

        [SerializeField] private bool enableSeparator = true;
        [SerializeField] private bool enableActiveToggle = true;
        [SerializeField] private bool enableStripedRows = true;
        [SerializeField] private bool enableFavoriteColors = true;
        [SerializeField] private bool enableMemo = true;
        [SerializeField] private Color separatorLineColor = new(0.5f, 0.5f, 0.5f, 0.5f);
        [SerializeField] private Color headerTextColor = new(0.8f, 0.8f, 0.8f, 1f);

        internal bool EnableSeparator => this.enableSeparator;
        internal bool EnableActiveToggle => this.enableActiveToggle;
        internal bool EnableStripedRows => this.enableStripedRows;
        internal bool EnableFavoriteColors => this.enableFavoriteColors;
        internal bool EnableMemo => this.enableMemo;
        internal Color SeparatorLineColor => this.separatorLineColor;
        internal Color HeaderTextColor => this.headerTextColor;

        internal void Save()
        {
            try
            {
                var json = JsonUtility.ToJson(this, true);
                File.WriteAllText(SettingsPath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[HierarchyEnhancer] Failed to save settings: {e.Message}");
            }
        }

        private static HierarchyEnhancerSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var settings = new HierarchyEnhancerSettings();
                    JsonUtility.FromJsonOverwrite(json, settings);
                    return settings;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[HierarchyEnhancer] Failed to load settings: {e.Message}");
            }

            return new HierarchyEnhancerSettings();
        }

        private static void NotifySettingsChanged()
        {
            HierarchyEnhancerStyles.ClearCache();
            OnSettingsChanged?.Invoke();
            EditorApplication.RepaintHierarchyWindow();
        }

        #region SettingsProvider

        [SettingsProvider]
        private static SettingsProvider CreateSettingsProvider()
        {
            return new SettingsProvider("Project/Isuzu Utility Tools/Hierarchy Enhancer", SettingsScope.Project)
            {
                label = "Hierarchy Enhancer",
                guiHandler = _ => DrawSettingsGUI(),
                keywords = new[] { "Hierarchy", "Enhancer", "Separator", "Toggle", "Memo" }
            };
        }

        private static void DrawSettingsGUI()
        {
            var settings = Instance;

            EditorGUI.BeginChangeCheck();

            EditorGUILayout.LabelField("機能トグル", EditorStyles.boldLabel);
            settings.enableSeparator = EditorGUILayout.Toggle("セパレーター/ヘッダー", settings.enableSeparator);
            settings.enableActiveToggle = EditorGUILayout.Toggle("Activeトグル", settings.enableActiveToggle);
            settings.enableStripedRows = EditorGUILayout.Toggle("ストライプ行", settings.enableStripedRows);
            settings.enableFavoriteColors = EditorGUILayout.Toggle("お気に入りカラー", settings.enableFavoriteColors);
            settings.enableMemo = EditorGUILayout.Toggle("メモ", settings.enableMemo);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("セパレーター", EditorStyles.boldLabel);
            settings.separatorLineColor = EditorGUILayout.ColorField("線の色", settings.separatorLineColor);
            settings.headerTextColor = EditorGUILayout.ColorField("ヘッダーテキスト色", settings.headerTextColor);

            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
                NotifySettingsChanged();
            }

            EditorGUILayout.Space(20);

            if (GUILayout.Button("設定をリセット"))
            {
                instance = new HierarchyEnhancerSettings();
                instance.Save();
                NotifySettingsChanged();
            }
        }

        #endregion
    }
}
