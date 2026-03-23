using System;
using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.FolderComment
{
    [Serializable]
    internal sealed class FolderCommentSettings
    {
        private static FolderCommentSettings instance;
        private static readonly string SettingsPath = Path.Combine("ProjectSettings", "FolderCommentSettings.json");

        internal static event Action OnSettingsChanged;

        internal static FolderCommentSettings Instance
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

        [SerializeField] private bool enableFolderComment = true;
        [SerializeField] private int listViewFontSize = 11;
        [SerializeField] private int iconViewFontSize = 11;
        [SerializeField] private bool useBoldFont = true;
        [SerializeField] private bool useOutline;
        [SerializeField] private Color outlineColor = new(0f, 0f, 0f, 0.5f);
        [SerializeField] private float listViewRightMargin = 8f;
        [SerializeField] private float iconViewVerticalOffset = 2f;

        internal bool EnableFolderComment => this.enableFolderComment;
        internal int ListViewFontSize => this.listViewFontSize;
        internal int IconViewFontSize => this.iconViewFontSize;
        internal bool UseBoldFont => this.useBoldFont;
        internal bool UseOutline => this.useOutline;
        internal Color OutlineColor => this.outlineColor;
        internal float ListViewRightMargin => this.listViewRightMargin;
        internal float IconViewVerticalOffset => this.iconViewVerticalOffset;

        internal void Save()
        {
            try
            {
                var json = JsonUtility.ToJson(this, true);
                File.WriteAllText(SettingsPath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[FolderComment] Failed to save settings: {e.Message}");
            }
        }

        private static FolderCommentSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var settings = new FolderCommentSettings();
                    JsonUtility.FromJsonOverwrite(json, settings);
                    return settings;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[FolderComment] Failed to load settings: {e.Message}");
            }

            return new FolderCommentSettings();
        }

        private static void NotifySettingsChanged()
        {
            FolderCommentStyles.ClearCache();
            OnSettingsChanged?.Invoke();
            EditorApplication.RepaintProjectWindow();
        }

        #region SettingsProvider

        [SettingsProvider]
        private static SettingsProvider CreateSettingsProvider()
        {
            return new SettingsProvider("Project/Isuzu Utility Tools/Folder Comment", SettingsScope.Project)
            {
                label = "Folder Comment",
                guiHandler = _ => DrawSettingsGUI(),
                keywords = new[] { "Folder", "Comment", "Label" }
            };
        }

        private static void DrawSettingsGUI()
        {
            var settings = Instance;

            EditorGUI.BeginChangeCheck();

            settings.enableFolderComment = EditorGUILayout.Toggle("有効", settings.enableFolderComment);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("リスト表示", EditorStyles.boldLabel);
            settings.listViewFontSize = EditorGUILayout.IntSlider("フォントサイズ", settings.listViewFontSize, 8, 20);
            settings.listViewRightMargin = EditorGUILayout.Slider("右マージン", settings.listViewRightMargin, 0f, 50f);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("アイコン表示", EditorStyles.boldLabel);
            settings.iconViewFontSize = EditorGUILayout.IntSlider("フォントサイズ", settings.iconViewFontSize, 8, 20);
            settings.iconViewVerticalOffset = EditorGUILayout.Slider("垂直オフセット", settings.iconViewVerticalOffset, -10f, 20f);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("スタイル", EditorStyles.boldLabel);
            settings.useBoldFont = EditorGUILayout.Toggle("太字", settings.useBoldFont);
            settings.useOutline = EditorGUILayout.Toggle("アウトライン", settings.useOutline);

            if (settings.useOutline)
            {
                settings.outlineColor = EditorGUILayout.ColorField("アウトライン色", settings.outlineColor);
            }

            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
                NotifySettingsChanged();
            }

            EditorGUILayout.Space(20);

            if (GUILayout.Button("設定をリセット"))
            {
                instance = new FolderCommentSettings();
                instance.Save();
                NotifySettingsChanged();
            }
        }

        #endregion
    }
}
