using System;
using System.Collections.Generic;
using System.IO;

using UnityEngine;

namespace IsuzuUtilityTools.FolderComment
{
    [Serializable]
    internal sealed class FolderCommentDatabase
    {
        private const string FileName = "FolderComments.json";
        private static readonly string FilePath = Path.Combine("ProjectSettings", FileName);

        [SerializeField] private List<FolderCommentData> comments = new();

        [NonSerialized] private Dictionary<string, FolderCommentData> lookup = new();

        internal IReadOnlyList<FolderCommentData> Comments => this.comments;

        internal FolderCommentData GetComment(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return null;
            }

            this.lookup.TryGetValue(guid, out var data);
            return data;
        }

        internal void SetComment(FolderCommentData data)
        {
            if (data == null || string.IsNullOrEmpty(data.Guid))
            {
                return;
            }

            if (this.lookup.TryGetValue(data.Guid, out var existing))
            {
                var index = this.comments.IndexOf(existing);
                this.comments[index] = data;
            }
            else
            {
                this.comments.Add(data);
            }

            this.lookup[data.Guid] = data;
        }

        internal bool RemoveComment(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }

            if (!this.lookup.TryGetValue(guid, out var existing))
            {
                return false;
            }

            this.comments.Remove(existing);
            this.lookup.Remove(guid);
            return true;
        }

        internal void ClearAll()
        {
            this.comments.Clear();
            this.lookup.Clear();
        }

        internal bool Load()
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
                Debug.LogError($"[FolderComment] Failed to load database: {e.Message}");
                return false;
            }
        }

        internal bool Save()
        {
            try
            {
                var json = JsonUtility.ToJson(this, true);
                File.WriteAllText(FilePath, json);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[FolderComment] Failed to save database: {e.Message}");
                return false;
            }
        }

        private void RebuildLookup()
        {
            this.lookup = new Dictionary<string, FolderCommentData>(this.comments.Count);

            foreach (var data in this.comments)
            {
                if (!string.IsNullOrEmpty(data.Guid))
                {
                    this.lookup[data.Guid] = data;
                }
            }
        }
    }
}
