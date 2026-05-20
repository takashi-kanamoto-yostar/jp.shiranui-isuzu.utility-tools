using System;
using System.Collections.Generic;
using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    [Serializable]
    internal sealed class ProjectBrowserSettings
    {
        private static ProjectBrowserSettings instance;
        private static readonly string SettingsPath = Path.Combine("ProjectSettings", "IsuzuProjectBrowser.json");
        private static readonly string LegacyFolderCommentsPath = Path.Combine("ProjectSettings", "FolderComments.json");

        internal static event Action OnSettingsChanged;

        internal static ProjectBrowserSettings Instance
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

        [SerializeField] private List<FavoriteEntry> favorites = new();
        [SerializeField] private List<FolderColorEntry> folderColors = new();
        [SerializeField] private List<FolderCommentEntry> folderComments = new();
        [SerializeField] private List<LocalStaticCollection> collections = new();
        [SerializeField] private ViewState defaultViewState = new();
        [SerializeField] private int thumbnailCacheSize = 2048;
        [SerializeField] private bool showPackages = true;
        [SerializeField] private bool showHiddenFolders;

        internal List<FavoriteEntry> Favorites => this.favorites;
        internal List<FolderColorEntry> FolderColors => this.folderColors;
        internal List<FolderCommentEntry> FolderComments => this.folderComments;
        internal List<LocalStaticCollection> Collections => this.collections;
        internal ViewState DefaultViewState => this.defaultViewState;

        internal int ThumbnailCacheSize
        {
            get => this.thumbnailCacheSize;
            set => this.thumbnailCacheSize = Mathf.Clamp(value, 1000, 10000);
        }

        internal bool ShowPackages
        {
            get => this.showPackages;
            set => this.showPackages = value;
        }

        internal bool ShowHiddenFolders
        {
            get => this.showHiddenFolders;
            set => this.showHiddenFolders = value;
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
                Debug.LogError($"[IsuzuProjectBrowser] Failed to save settings: {e.Message}");
            }
        }

        internal void NotifyChanged()
        {
            this.Save();
            OnSettingsChanged?.Invoke();
        }

        internal bool IsFavorite(string folderGuid)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return false;
            }

            return this.favorites.Exists(f => f.Guid == folderGuid);
        }

        internal void AddFavorite(string folderGuid)
        {
            if (string.IsNullOrEmpty(folderGuid) || this.IsFavorite(folderGuid))
            {
                return;
            }

            this.favorites.Add(new FavoriteEntry(folderGuid, this.favorites.Count));
            this.NotifyChanged();
        }

        internal void RemoveFavorite(string folderGuid)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return;
            }

            var index = this.favorites.FindIndex(f => f.Guid == folderGuid);
            if (index >= 0)
            {
                this.favorites.RemoveAt(index);
                this.NotifyChanged();
            }
        }

        internal Color? GetFolderColor(string folderGuid)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return null;
            }

            var entry = this.folderColors.Find(e => e.Guid == folderGuid);
            return entry?.Color;
        }

        internal void SetFolderColor(string folderGuid, Color? color)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return;
            }

            var index = this.folderColors.FindIndex(e => e.Guid == folderGuid);

            if (color == null)
            {
                if (index >= 0)
                {
                    this.folderColors.RemoveAt(index);
                    this.NotifyChanged();
                }
                return;
            }

            if (index >= 0)
            {
                this.folderColors[index].Color = color.Value;
            }
            else
            {
                this.folderColors.Add(new FolderColorEntry(folderGuid, color.Value));
            }

            this.NotifyChanged();
        }

        internal FolderCommentEntry GetFolderComment(string folderGuid)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return null;
            }

            var entry = this.folderComments.Find(e => e.Guid == folderGuid);
            return entry != null && entry.HasContent ? entry : null;
        }

        internal void SetFolderComment(string folderGuid, string title, string comment, Color? color = null)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return;
            }

            var hasContent = !string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(comment);
            var index = this.folderComments.FindIndex(e => e.Guid == folderGuid);

            if (!hasContent)
            {
                if (index >= 0)
                {
                    this.folderComments.RemoveAt(index);
                    this.NotifyChanged();
                }
                return;
            }

            if (index >= 0)
            {
                this.folderComments[index].Update(title, comment, color);
            }
            else
            {
                this.folderComments.Add(new FolderCommentEntry(folderGuid, title, comment, color));
            }

            this.NotifyChanged();
        }

        internal void RemoveFolderComment(string folderGuid)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return;
            }

            var index = this.folderComments.FindIndex(e => e.Guid == folderGuid);
            if (index >= 0)
            {
                this.folderComments.RemoveAt(index);
                this.NotifyChanged();
            }
        }

        internal LocalStaticCollection CreateCollection(string name)
        {
            var collection = new LocalStaticCollection(Guid.NewGuid().ToString("N"), name);
            this.collections.Add(collection);
            this.NotifyChanged();
            return collection;
        }

        internal void RemoveCollection(string id)
        {
            var index = this.collections.FindIndex(c => c.Id == id);
            if (index >= 0)
            {
                this.collections.RemoveAt(index);
                this.NotifyChanged();
            }
        }

        private static ProjectBrowserSettings Load()
        {
            var settings = new ProjectBrowserSettings();

            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    JsonUtility.FromJsonOverwrite(json, settings);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[IsuzuProjectBrowser] Failed to load settings: {e.Message}");
            }

            settings.ImportLegacyFolderCommentsIfNeeded();
            return settings;
        }

        private void ImportLegacyFolderCommentsIfNeeded()
        {
            if (!File.Exists(LegacyFolderCommentsPath))
            {
                return;
            }

            try
            {
                var json = File.ReadAllText(LegacyFolderCommentsPath);
                var legacy = new LegacyFolderCommentDatabase();
                JsonUtility.FromJsonOverwrite(json, legacy);

                if (legacy.comments == null || legacy.comments.Count == 0)
                {
                    return;
                }

                var changed = false;
                foreach (var comment in legacy.comments)
                {
                    if (comment == null || string.IsNullOrEmpty(comment.guid))
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(comment.title) && string.IsNullOrWhiteSpace(comment.comment))
                    {
                        continue;
                    }

                    if (this.folderComments.Exists(e => e.Guid == comment.guid))
                    {
                        continue;
                    }

                    this.folderComments.Add(new FolderCommentEntry(
                        comment.guid,
                        comment.title,
                        comment.comment,
                        comment.titleColor,
                        comment.createdTimeStamp,
                        comment.modifiedTimeStamp));
                    changed = true;
                }

                if (changed)
                {
                    this.Save();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[IsuzuProjectBrowser] Failed to import legacy folder comments: {e.Message}");
            }
        }

        [SettingsProvider]
        private static SettingsProvider CreateSettingsProvider()
        {
            return new SettingsProvider("Project/Isuzu Utility Tools/Project Browser", SettingsScope.Project)
            {
                label = "Project Browser",
                guiHandler = _ => DrawSettingsGUI(),
                keywords = new[] { "Project", "Browser", "Asset", "Isuzu" }
            };
        }

        private static void DrawSettingsGUI()
        {
            var settings = Instance;

            EditorGUI.BeginChangeCheck();

            EditorGUILayout.LabelField("Display", EditorStyles.boldLabel);
            settings.showPackages = EditorGUILayout.Toggle("Show Packages", settings.showPackages);
            settings.showHiddenFolders = EditorGUILayout.Toggle("Show Hidden Folders", settings.showHiddenFolders);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Performance", EditorStyles.boldLabel);
            settings.thumbnailCacheSize = EditorGUILayout.IntSlider(
                "Thumbnail Cache Size", settings.thumbnailCacheSize, 1000, 10000);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Default View State", EditorStyles.boldLabel);
            settings.defaultViewState.ThumbnailScale = EditorGUILayout.Slider(
                "Thumbnail Scale", settings.defaultViewState.ThumbnailScale, 32f, 128f);
            settings.defaultViewState.ViewMode = EditorGUILayout.Popup(
                "View Mode", settings.defaultViewState.ViewMode, new[] { "Grid", "List", "Details" });
            settings.defaultViewState.SourcesPanelWidth = EditorGUILayout.Slider(
                "Sources Panel Width", settings.defaultViewState.SourcesPanelWidth, 120f, 480f);

            if (EditorGUI.EndChangeCheck())
            {
                settings.NotifyChanged();
            }

            EditorGUILayout.Space(20);

            if (GUILayout.Button("Reset to Defaults"))
            {
                instance = new ProjectBrowserSettings();
                instance.NotifyChanged();
            }
        }

        [Serializable]
        private sealed class LegacyFolderCommentDatabase
        {
            public List<LegacyFolderCommentEntry> comments = new();
        }

        [Serializable]
        private sealed class LegacyFolderCommentEntry
        {
            public string guid;
            public string title;
            public string comment;
            public Color titleColor = new(0.4f, 0.8f, 1f);
            public long createdTimeStamp;
            public long modifiedTimeStamp;
        }
    }
}
