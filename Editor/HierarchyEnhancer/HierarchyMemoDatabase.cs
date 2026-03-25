using System;
using System.Collections.Generic;
using System.IO;

using UnityEngine;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    [Serializable]
    internal sealed class HierarchyMemoDatabase
    {
        private const string FileName = "HierarchyMemos.json";
        private static readonly string FilePath = Path.Combine("ProjectSettings", FileName);

        private static HierarchyMemoDatabase instance;

        internal static HierarchyMemoDatabase Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new HierarchyMemoDatabase();
                    instance.Load();
                }

                return instance;
            }
        }

        [SerializeField] private List<HierarchyMemoData> memos = new();

        [NonSerialized] private Dictionary<string, HierarchyMemoData> lookup = new();

        internal HierarchyMemoData GetMemo(string globalObjectId)
        {
            if (string.IsNullOrEmpty(globalObjectId))
            {
                return null;
            }

            this.lookup.TryGetValue(globalObjectId, out var data);
            return data;
        }

        internal bool HasMemo(string globalObjectId)
        {
            return !string.IsNullOrEmpty(globalObjectId) && this.lookup.ContainsKey(globalObjectId);
        }

        internal void SetMemo(HierarchyMemoData data)
        {
            if (data == null || string.IsNullOrEmpty(data.GlobalObjectId))
            {
                return;
            }

            if (this.lookup.TryGetValue(data.GlobalObjectId, out var existing))
            {
                var index = this.memos.IndexOf(existing);
                this.memos[index] = data;
            }
            else
            {
                this.memos.Add(data);
            }

            this.lookup[data.GlobalObjectId] = data;
            this.Save();
        }

        internal bool RemoveMemo(string globalObjectId)
        {
            if (string.IsNullOrEmpty(globalObjectId))
            {
                return false;
            }

            if (!this.lookup.TryGetValue(globalObjectId, out var existing))
            {
                return false;
            }

            this.memos.Remove(existing);
            this.lookup.Remove(globalObjectId);
            this.Save();
            return true;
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
                Debug.LogError($"[HierarchyMemo] Failed to load database: {e.Message}");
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
                Debug.LogError($"[HierarchyMemo] Failed to save database: {e.Message}");
                return false;
            }
        }

        private void RebuildLookup()
        {
            this.lookup = new Dictionary<string, HierarchyMemoData>(this.memos.Count);

            foreach (var data in this.memos)
            {
                if (!string.IsNullOrEmpty(data.GlobalObjectId))
                {
                    this.lookup[data.GlobalObjectId] = data;
                }
            }
        }
    }
}
