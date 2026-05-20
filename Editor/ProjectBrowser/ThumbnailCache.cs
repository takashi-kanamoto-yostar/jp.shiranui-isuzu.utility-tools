using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal static class ThumbnailCache
    {
        private const int MaxCacheSize = 4096;
        private const int MaxRequestsPerTick = 8;

        private static readonly LinkedList<string> LruList = new();
        private static readonly Dictionary<string, LinkedListNode<string>> LruNodes = new();
        private static readonly Dictionary<string, Texture2D> CachedPreviews = new();
        private static readonly Queue<PendingRequest> PendingQueue = new();
        private static readonly Dictionary<string, List<Action<string, Texture2D>>> PendingCallbacks = new();
        private static bool updateRegistered;

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            AssetPreview.SetPreviewTextureCacheSize(ProjectBrowserSettings.Instance.ThumbnailCacheSize);
            ProjectBrowserDatabase.OnDataChanged += OnDatabaseChanged;
        }

        internal static void RequestPreview(string guid, Action<string, Texture2D> callback)
        {
            if (string.IsNullOrEmpty(guid) || callback == null)
            {
                return;
            }

            if (CachedPreviews.TryGetValue(guid, out var cached) && cached != null)
            {
                Touch(guid);
                callback(guid, cached);
                return;
            }

            var entry = ProjectBrowserDatabase.GetEntryByGuid(guid);
            if (entry == null)
            {
                callback(guid, null);
                return;
            }

            var mini = GetMiniThumbnail(entry);
            callback(guid, mini);

            if (entry.IsFolder)
            {
                return;
            }

            if (PendingCallbacks.TryGetValue(guid, out var list))
            {
                list.Add(callback);
                return;
            }

            PendingCallbacks[guid] = new List<Action<string, Texture2D>> { callback };
            PendingQueue.Enqueue(new PendingRequest(guid, entry.Path));
            EnsureUpdate();
        }

        internal static Texture2D GetCachedOrMini(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return null;
            }

            if (CachedPreviews.TryGetValue(guid, out var cached) && cached != null)
            {
                Touch(guid);
                return cached;
            }

            var entry = ProjectBrowserDatabase.GetEntryByGuid(guid);
            return entry == null ? null : GetMiniThumbnail(entry);
        }

        internal static void Invalidate(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            CachedPreviews.Remove(guid);

            if (LruNodes.TryGetValue(guid, out var node))
            {
                LruList.Remove(node);
                LruNodes.Remove(guid);
            }

            PendingCallbacks.Remove(guid);
        }

        internal static void Clear()
        {
            CachedPreviews.Clear();
            LruList.Clear();
            LruNodes.Clear();
            PendingQueue.Clear();
            PendingCallbacks.Clear();
        }

        private static void EnsureUpdate()
        {
            if (updateRegistered)
            {
                return;
            }

            EditorApplication.update += PollPreviews;
            updateRegistered = true;
        }

        private static void DisableUpdate()
        {
            if (!updateRegistered)
            {
                return;
            }

            EditorApplication.update -= PollPreviews;
            updateRegistered = false;
        }

        private static void PollPreviews()
        {
            var processed = 0;
            var requeue = new Queue<PendingRequest>();

            while (PendingQueue.Count > 0 && processed < MaxRequestsPerTick)
            {
                var request = PendingQueue.Dequeue();

                if (!PendingCallbacks.ContainsKey(request.Guid))
                {
                    continue;
                }

                var obj = AssetDatabase.LoadMainAssetAtPath(request.Path);
                if (obj == null)
                {
                    DispatchAndRemove(request.Guid, null);
                    processed++;
                    continue;
                }

                var preview = AssetPreview.GetAssetPreview(obj);
                if (preview != null)
                {
                    Store(request.Guid, preview);
                    DispatchAndRemove(request.Guid, preview);
                    processed++;
                    continue;
                }

                if (!AssetPreview.IsLoadingAssetPreview(obj.GetInstanceID()))
                {
                    var mini = AssetPreview.GetMiniThumbnail(obj);
                    DispatchAndRemove(request.Guid, mini);
                    processed++;
                    continue;
                }

                requeue.Enqueue(request);
                processed++;
            }

            while (requeue.Count > 0)
            {
                PendingQueue.Enqueue(requeue.Dequeue());
            }

            if (PendingQueue.Count == 0)
            {
                DisableUpdate();
            }
        }

        private static void DispatchAndRemove(string guid, Texture2D texture)
        {
            if (!PendingCallbacks.TryGetValue(guid, out var callbacks))
            {
                return;
            }

            PendingCallbacks.Remove(guid);

            foreach (var cb in callbacks)
            {
                try
                {
                    cb(guid, texture);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[IsuzuProjectBrowser] Thumbnail callback failed: {e.Message}");
                }
            }
        }

        private static void Store(string guid, Texture2D texture)
        {
            if (texture == null)
            {
                return;
            }

            CachedPreviews[guid] = texture;
            Touch(guid);
        }

        private static void Touch(string guid)
        {
            if (LruNodes.TryGetValue(guid, out var existing))
            {
                LruList.Remove(existing);
                LruList.AddFirst(existing);
                return;
            }

            var node = LruList.AddFirst(guid);
            LruNodes[guid] = node;

            while (LruList.Count > MaxCacheSize)
            {
                var tail = LruList.Last;
                if (tail == null)
                {
                    break;
                }

                LruList.RemoveLast();
                LruNodes.Remove(tail.Value);
                CachedPreviews.Remove(tail.Value);
            }
        }

        private static Texture2D GetMiniThumbnail(AssetEntry entry)
        {
            if (entry == null)
            {
                return null;
            }

            // 1) AssetDatabase.GetCachedIcon: 特殊フォルダ (Editor/Plugins/Resources/Scenes 等)・
            //    Sprite/Prefab のミニアイコンを高速かつメインスレッド安全に取得
            if (!string.IsNullOrEmpty(entry.Path))
            {
                var cached = AssetDatabase.GetCachedIcon(entry.Path) as Texture2D;
                if (cached != null)
                {
                    return cached;
                }
            }

            // 2) 型ベースのミニアイコン (フォールバック)
            if (!string.IsNullOrEmpty(entry.TypeName))
            {
                var type = Type.GetType($"{entry.TypeName}, UnityEngine") ??
                           Type.GetType($"{entry.TypeName}, UnityEditor") ??
                           Type.GetType(entry.TypeName);

                if (type != null)
                {
                    var mini = AssetPreview.GetMiniTypeThumbnail(type);
                    if (mini != null)
                    {
                        return mini;
                    }
                }
            }

            // 3) 個別オブジェクトのミニアイコン (最後の手段、LoadMainAssetAtPath は高コスト)
            if (!string.IsNullOrEmpty(entry.Path))
            {
                var obj = AssetDatabase.LoadMainAssetAtPath(entry.Path);
                if (obj != null)
                {
                    return AssetPreview.GetMiniThumbnail(obj);
                }
            }

            return null;
        }

        private static void OnDatabaseChanged()
        {
            if (LruNodes.Count == 0)
            {
                return;
            }

            var toRemove = new List<string>();
            foreach (var guid in LruNodes.Keys)
            {
                if (ProjectBrowserDatabase.GetEntryByGuid(guid) == null)
                {
                    toRemove.Add(guid);
                }
            }

            foreach (var guid in toRemove)
            {
                Invalidate(guid);
            }
        }

        private readonly struct PendingRequest
        {
            internal readonly string Guid;
            internal readonly string Path;

            internal PendingRequest(string guid, string path)
            {
                this.Guid = guid;
                this.Path = path;
            }
        }
    }
}
