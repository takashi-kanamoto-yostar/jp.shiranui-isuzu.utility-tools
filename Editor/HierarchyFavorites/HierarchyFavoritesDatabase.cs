using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using UnityEngine;

namespace IsuzuUtilityTools.HierarchyFavorites
{
    [Serializable]
    internal sealed class HierarchyFavoritesDatabase
    {
        private const string FileName = "HierarchyFavorites.json";
        private static readonly string FilePath = Path.Combine("ProjectSettings", FileName);

        private static HierarchyFavoritesDatabase instance;

        internal static HierarchyFavoritesDatabase Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new HierarchyFavoritesDatabase();
                    instance.Load();
                }

                return instance;
            }
        }

        [SerializeField] private List<HierarchyFavoriteEntry> entries = new();

        [NonSerialized] private Dictionary<string, HierarchyFavoriteEntry> lookup = new();

        internal IReadOnlyList<HierarchyFavoriteEntry> Entries => this.entries;

        internal HierarchyFavoriteEntry GetEntry(string globalObjectId)
        {
            if (string.IsNullOrEmpty(globalObjectId))
            {
                return null;
            }

            this.lookup.TryGetValue(globalObjectId, out var entry);
            return entry;
        }

        internal bool HasEntry(string globalObjectId)
        {
            return !string.IsNullOrEmpty(globalObjectId) && this.lookup.ContainsKey(globalObjectId);
        }

        internal List<HierarchyFavoriteEntry> GetEntriesByScene(string sceneGuid)
        {
            if (string.IsNullOrEmpty(sceneGuid))
            {
                return new List<HierarchyFavoriteEntry>();
            }

            return this.entries
                .Where(e => e.SceneGuid == sceneGuid)
                .OrderBy(e => e.SortOrder)
                .ToList();
        }

        internal void AddEntry(HierarchyFavoriteEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.GlobalObjectId))
            {
                return;
            }

            if (this.lookup.ContainsKey(entry.GlobalObjectId))
            {
                return;
            }

            this.entries.Add(entry);
            this.lookup[entry.GlobalObjectId] = entry;
            this.Save();
        }

        internal bool RemoveEntry(string globalObjectId)
        {
            if (string.IsNullOrEmpty(globalObjectId))
            {
                return false;
            }

            if (!this.lookup.TryGetValue(globalObjectId, out var existing))
            {
                return false;
            }

            this.entries.Remove(existing);
            this.lookup.Remove(globalObjectId);
            this.Save();
            return true;
        }

        internal void ClearAll()
        {
            this.entries.Clear();
            this.lookup.Clear();
            this.Save();
        }

        internal void ClearByScene(string sceneGuid)
        {
            this.entries.RemoveAll(e => e.SceneGuid == sceneGuid);
            this.RebuildLookup();
            this.Save();
        }

        internal int GetNextSortOrder(string sceneGuid)
        {
            var sceneEntries = this.entries.Where(e => e.SceneGuid == sceneGuid);
            return sceneEntries.Any() ? sceneEntries.Max(e => e.SortOrder) + 1 : 0;
        }

        internal void SwapSortOrder(HierarchyFavoriteEntry a, HierarchyFavoriteEntry b)
        {
            (a.SortOrder, b.SortOrder) = (b.SortOrder, a.SortOrder);
            this.Save();
        }

        /// <summary>
        /// リストの現在の順序に基づいてsortOrderを再割り当てして保存する。
        /// ReorderableListのドラッグ並び替え後に呼び出す。
        /// </summary>
        internal void ReorderSortOrders(List<HierarchyFavoriteEntry> orderedEntries)
        {
            for (var i = 0; i < orderedEntries.Count; i++)
            {
                orderedEntries[i].SortOrder = i;
            }

            this.Save();
        }

        private bool Load()
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    return false;
                }

                var json = File.ReadAllText(FilePath);
                JsonUtility.FromJsonOverwrite(json, this);
                this.RebuildLookup();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[HierarchyFavorites] Failed to load database: {e.Message}");
                return false;
            }
        }

        private bool Save()
        {
            try
            {
                var json = JsonUtility.ToJson(this, true);
                File.WriteAllText(FilePath, json);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[HierarchyFavorites] Failed to save database: {e.Message}");
                return false;
            }
        }

        private void RebuildLookup()
        {
            this.lookup = new Dictionary<string, HierarchyFavoriteEntry>(this.entries.Count);

            foreach (var entry in this.entries)
            {
                if (!string.IsNullOrEmpty(entry.GlobalObjectId))
                {
                    this.lookup[entry.GlobalObjectId] = entry;
                }
            }
        }
    }
}
