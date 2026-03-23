using System;
using System.Collections.Generic;
using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.SceneThumbnail
{
    [Serializable]
    internal sealed class SceneThumbnailMetadata
    {
        [Serializable]
        internal sealed class Entry
        {
            [SerializeField] private string guid;
            [SerializeField] private string scenePath;
            [SerializeField] private long capturedTicks;
            [SerializeField] private long sceneModifiedTicks;

            internal string Guid => this.guid;
            internal string ScenePath => this.scenePath;
            internal long CapturedTicks => this.capturedTicks;
            internal long SceneModifiedTicks => this.sceneModifiedTicks;

            internal Entry(string guid, string scenePath, long capturedTicks, long sceneModifiedTicks)
            {
                this.guid = guid;
                this.scenePath = scenePath;
                this.capturedTicks = capturedTicks;
                this.sceneModifiedTicks = sceneModifiedTicks;
            }
        }

        [SerializeField] private List<Entry> entries = new();

        [NonSerialized] private Dictionary<string, Entry> lookup;

        internal IReadOnlyList<Entry> Entries => this.entries;

        internal void RebuildLookup()
        {
            this.lookup = new Dictionary<string, Entry>(this.entries.Count);

            foreach (var entry in this.entries)
            {
                this.lookup[entry.Guid] = entry;
            }
        }

        internal Entry GetEntry(string guid)
        {
            if (this.lookup == null)
            {
                this.RebuildLookup();
            }

            this.lookup.TryGetValue(guid, out var entry);
            return entry;
        }

        internal void SetEntry(Entry entry)
        {
            if (this.lookup == null)
            {
                this.RebuildLookup();
            }

            if (this.lookup.TryGetValue(entry.Guid, out var existing))
            {
                var index = this.entries.IndexOf(existing);
                this.entries[index] = entry;
            }
            else
            {
                this.entries.Add(entry);
            }

            this.lookup[entry.Guid] = entry;
        }

        internal bool RemoveEntry(string guid)
        {
            if (this.lookup == null)
            {
                this.RebuildLookup();
            }

            if (!this.lookup.TryGetValue(guid, out var entry))
            {
                return false;
            }

            this.entries.Remove(entry);
            this.lookup.Remove(guid);
            return true;
        }

        internal void Clear()
        {
            this.entries.Clear();
            this.lookup?.Clear();
        }
    }

    internal sealed class SceneThumbnailCache
    {
        private const string CacheDirectory = "Library/SceneThumbnails";
        private const string MetadataFileName = "_metadata.json";

        private static SceneThumbnailCache instance;

        internal static SceneThumbnailCache Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new SceneThumbnailCache();
                    instance.LoadMetadata();
                }

                return instance;
            }
        }

        private readonly Dictionary<string, Texture2D> textureCache = new();
        private SceneThumbnailMetadata metadata = new();

        private SceneThumbnailCache()
        {
        }

        internal Texture2D GetThumbnail(string guid)
        {
            if (this.textureCache.TryGetValue(guid, out var cached))
            {
                if (cached != null)
                {
                    return cached;
                }

                this.textureCache.Remove(guid);
            }

            var path = this.GetThumbnailPath(guid);

            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                var bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.LoadImage(bytes);
                tex.hideFlags = HideFlags.HideAndDontSave;
                this.textureCache[guid] = tex;
                return tex;
            }
            catch (Exception e)
            {
                Debug.LogError($"[SceneThumbnail] Failed to load thumbnail for {guid}: {e.Message}");
                return null;
            }
        }

        internal bool HasThumbnail(string guid)
        {
            return File.Exists(this.GetThumbnailPath(guid));
        }

        internal bool IsThumbnailStale(string guid)
        {
            var entry = this.metadata.GetEntry(guid);

            if (entry == null)
            {
                return true;
            }

            var scenePath = AssetDatabase.GUIDToAssetPath(guid);

            if (string.IsNullOrEmpty(scenePath))
            {
                return true;
            }

            var fullPath = Path.GetFullPath(scenePath);

            if (!File.Exists(fullPath))
            {
                return true;
            }

            var currentTicks = File.GetLastWriteTimeUtc(fullPath).Ticks;
            return currentTicks != entry.SceneModifiedTicks;
        }

        internal void SaveThumbnail(string guid, Texture2D texture)
        {
            this.EnsureDirectory();

            var path = this.GetThumbnailPath(guid);

            try
            {
                var bytes = texture.EncodeToPNG();
                File.WriteAllBytes(path, bytes);

                var scenePath = AssetDatabase.GUIDToAssetPath(guid);
                var fullScenePath = Path.GetFullPath(scenePath);
                var sceneModifiedTicks = File.Exists(fullScenePath)
                    ? File.GetLastWriteTimeUtc(fullScenePath).Ticks
                    : 0L;

                var entry = new SceneThumbnailMetadata.Entry(
                    guid,
                    scenePath,
                    DateTime.UtcNow.Ticks,
                    sceneModifiedTicks
                );

                this.metadata.SetEntry(entry);
                this.SaveMetadata();

                // メモリキャッシュを更新
                if (this.textureCache.TryGetValue(guid, out var oldTex) && oldTex != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldTex);
                }

                var newTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                newTex.LoadImage(bytes);
                newTex.hideFlags = HideFlags.HideAndDontSave;
                this.textureCache[guid] = newTex;
            }
            catch (Exception e)
            {
                Debug.LogError($"[SceneThumbnail] Failed to save thumbnail for {guid}: {e.Message}");
            }
        }

        internal void DeleteThumbnail(string guid)
        {
            var path = this.GetThumbnailPath(guid);

            if (File.Exists(path))
            {
                File.Delete(path);
            }

            this.metadata.RemoveEntry(guid);
            this.SaveMetadata();

            if (this.textureCache.TryGetValue(guid, out var tex))
            {
                if (tex != null)
                {
                    UnityEngine.Object.DestroyImmediate(tex);
                }

                this.textureCache.Remove(guid);
            }
        }

        internal void ClearAll()
        {
            foreach (var kvp in this.textureCache)
            {
                if (kvp.Value != null)
                {
                    UnityEngine.Object.DestroyImmediate(kvp.Value);
                }
            }

            this.textureCache.Clear();
            this.metadata.Clear();

            if (Directory.Exists(CacheDirectory))
            {
                Directory.Delete(CacheDirectory, true);
            }

            this.EnsureDirectory();
            this.SaveMetadata();
        }

        internal SceneThumbnailMetadata Metadata => this.metadata;

        private void EnsureDirectory()
        {
            if (!Directory.Exists(CacheDirectory))
            {
                Directory.CreateDirectory(CacheDirectory);
            }
        }

        private string GetThumbnailPath(string guid)
        {
            return Path.Combine(CacheDirectory, $"{guid}.png");
        }

        private void LoadMetadata()
        {
            var path = Path.Combine(CacheDirectory, MetadataFileName);

            if (!File.Exists(path))
            {
                this.metadata = new SceneThumbnailMetadata();
                return;
            }

            try
            {
                var json = File.ReadAllText(path);
                this.metadata = new SceneThumbnailMetadata();
                JsonUtility.FromJsonOverwrite(json, this.metadata);
                this.metadata.RebuildLookup();
            }
            catch (Exception e)
            {
                Debug.LogError($"[SceneThumbnail] Failed to load metadata: {e.Message}");
                this.metadata = new SceneThumbnailMetadata();
            }
        }

        private void SaveMetadata()
        {
            this.EnsureDirectory();

            try
            {
                var path = Path.Combine(CacheDirectory, MetadataFileName);
                var json = JsonUtility.ToJson(this.metadata, true);
                File.WriteAllText(path, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SceneThumbnail] Failed to save metadata: {e.Message}");
            }
        }
    }
}
