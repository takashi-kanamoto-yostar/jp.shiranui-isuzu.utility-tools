using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// Process-scoped asset database mirror for ProjectBrowser. Tracks asset entries by
    /// GUID with a path -> guid reverse index for O(1) delete lookups, and rebuilds on
    /// import / move / delete via the 5-argument <c>OnPostprocessAllAssets</c>. All
    /// callbacks coalesce into a single <c>EditorApplication.delayCall</c> flush to
    /// avoid double-reload during large imports.
    /// </summary>
    internal static class ProjectBrowserDatabase
    {
        private static readonly Dictionary<string, AssetEntry> EntriesByGuid = new();
        private static readonly Dictionary<string, string> PathToGuid = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, List<string>> ChildGuidsByFolderGuid = new();
        private static readonly List<string> RootFolderGuids = new();

        // Pending events accumulated between FlushDirty cycles.
        private static readonly List<string> PendingImported = new();
        private static readonly List<string> PendingDeleted = new();
        private static readonly List<string> PendingMoved = new();
        private static readonly List<string> PendingMovedFrom = new();
        private static bool pendingFullRebuild;
        private static bool dirtyPending;
        private static bool initialized;
        private static bool projectChangedHookInstalled;

        internal static event Action OnDataChanged;

        internal static IReadOnlyDictionary<string, AssetEntry> AllEntries => EntriesByGuid;

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            if (initialized)
            {
                return;
            }

            EnsureProjectChangedHook();
            EditorApplication.delayCall += BuildIndex;
        }

        internal static IReadOnlyList<AssetEntry> GetEntriesInFolder(string folderGuid, bool recursive)
        {
            EnsureInitialized();

            var result = new List<AssetEntry>();
            var folderKey = string.IsNullOrEmpty(folderGuid) ? string.Empty : folderGuid;

            if (!ChildGuidsByFolderGuid.TryGetValue(folderKey, out var children))
            {
                return result;
            }

            if (!recursive)
            {
                foreach (var guid in children)
                {
                    if (EntriesByGuid.TryGetValue(guid, out var entry))
                    {
                        result.Add(entry);
                    }
                }

                return result;
            }

            var stack = new Stack<string>();
            stack.Push(folderKey);

            while (stack.Count > 0)
            {
                var current = stack.Pop();
                if (!ChildGuidsByFolderGuid.TryGetValue(current, out var currentChildren))
                {
                    continue;
                }

                foreach (var guid in currentChildren)
                {
                    if (!EntriesByGuid.TryGetValue(guid, out var entry))
                    {
                        continue;
                    }

                    result.Add(entry);

                    if (entry.IsFolder)
                    {
                        stack.Push(entry.Guid);
                    }
                }
            }

            return result;
        }

        internal static AssetEntry GetEntryByGuid(string guid)
        {
            EnsureInitialized();

            if (string.IsNullOrEmpty(guid))
            {
                return null;
            }

            return EntriesByGuid.TryGetValue(guid, out var entry) ? entry : null;
        }

        internal static IReadOnlyList<string> GetSubFolderGuids(string folderGuid)
        {
            EnsureInitialized();

            var folderKey = string.IsNullOrEmpty(folderGuid) ? string.Empty : folderGuid;
            var result = new List<string>();

            if (!ChildGuidsByFolderGuid.TryGetValue(folderKey, out var children))
            {
                return result;
            }

            foreach (var guid in children)
            {
                if (EntriesByGuid.TryGetValue(guid, out var entry) && entry.IsFolder)
                {
                    result.Add(guid);
                }
            }

            return result;
        }

        internal static string GetFolderPath(string folderGuid)
        {
            EnsureInitialized();

            if (string.IsNullOrEmpty(folderGuid))
            {
                return "Assets";
            }

            return EntriesByGuid.TryGetValue(folderGuid, out var entry) ? entry.Path : string.Empty;
        }

        internal static IReadOnlyList<string> GetRootFolderGuids()
        {
            EnsureInitialized();
            return RootFolderGuids;
        }

        internal static string GetParentFolderGuid(string folderGuid)
        {
            EnsureInitialized();

            if (string.IsNullOrEmpty(folderGuid) || !EntriesByGuid.TryGetValue(folderGuid, out var entry))
            {
                return string.Empty;
            }

            var parentPath = GetParentPath(entry.Path);
            if (string.IsNullOrEmpty(parentPath))
            {
                return string.Empty;
            }

            return PathToGuid.TryGetValue(parentPath, out var parentGuid) ? parentGuid : string.Empty;
        }

        /// <summary>
        /// Lookup a guid by its current path. Returns null/empty when the path is not
        /// indexed (e.g. external files). O(1).
        /// </summary>
        internal static string GuidForPath(string path)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }
            return PathToGuid.TryGetValue(path, out var guid) ? guid : string.Empty;
        }

        private static void EnsureInitialized()
        {
            if (!initialized)
            {
                BuildIndex();
            }
        }

        private static void EnsureProjectChangedHook()
        {
            if (projectChangedHookInstalled)
            {
                return;
            }
            EditorApplication.projectChanged += OnProjectChanged;
            projectChangedHookInstalled = true;
        }

        private static void OnProjectChanged()
        {
            // 保険: OnPostprocessAllAssets を取りこぼした場合に reload を発火する。
            if (AssetDatabase.IsAssetImportWorkerProcess())
            {
                return;
            }

            // OnPostprocessAllAssets は projectChanged より先に走り、拾った変更を dirty として
            // 積む。既に積まれているならその増分更新に任せる。ここで無条件に全再構築へ格上げすると
            // 増分の実装が一度も使われず、アセット1個の変更でも毎回インデックス全走査になる。
            if (dirtyPending)
            {
                return;
            }

            ScheduleFullRebuild();
        }

        private static void ScheduleFullRebuild()
        {
            pendingFullRebuild = true;
            if (dirtyPending)
            {
                return;
            }
            dirtyPending = true;
            EditorApplication.delayCall += FlushDirty;
        }

        private static void BuildIndex()
        {
            EntriesByGuid.Clear();
            PathToGuid.Clear();
            ChildGuidsByFolderGuid.Clear();
            RootFolderGuids.Clear();

            ChildGuidsByFolderGuid[string.Empty] = new List<string>();

            string[] guids;
            try
            {
                guids = AssetDatabase.FindAssets(string.Empty, new[] { "Assets", "Packages" });
            }
            catch (Exception e)
            {
                Debug.LogError($"[IsuzuProjectBrowser] Failed to enumerate assets: {e.Message}");
                initialized = true;
                return;
            }

            // FindAssets はルートフォルダ (Assets / Packages) 自体を返さないので明示的に注入する。
            RegisterRootFolder("Assets");
            if (AssetDatabase.IsValidFolder("Packages"))
            {
                RegisterRootFolder("Packages");
            }

            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                var isFolder = AssetDatabase.IsValidFolder(path);
                var typeName = isFolder
                    ? "UnityEditor.DefaultAsset"
                    : AssetDatabase.GetMainAssetTypeAtPath(path)?.FullName ?? string.Empty;

                var entry = new AssetEntry(guid, path, typeName, isFolder);
                UpdateFileMetadata(entry, path);

                EntriesByGuid[guid] = entry;
                PathToGuid[path] = guid;

                if (isFolder)
                {
                    ChildGuidsByFolderGuid[guid] = new List<string>();
                }
            }

            EnsureIntermediateFolders();

            // 親子リンクを構築 (ルート以外)。
            var snapshot = EntriesByGuid.Values.ToList();
            foreach (var entry in snapshot)
            {
                if (RootFolderGuids.Contains(entry.Guid))
                {
                    continue;
                }

                var parentPath = GetParentPath(entry.Path);

                if (!string.IsNullOrEmpty(parentPath) && PathToGuid.TryGetValue(parentPath, out var parentGuid))
                {
                    AppendChild(parentGuid, entry.Guid);
                    continue;
                }

                // 親未解決 → Assets / Packages 直下にぶら下げる。
                if (!ChildGuidsByFolderGuid[string.Empty].Contains(entry.Guid))
                {
                    ChildGuidsByFolderGuid[string.Empty].Add(entry.Guid);
                }

                if (entry.IsFolder && !RootFolderGuids.Contains(entry.Guid))
                {
                    RootFolderGuids.Add(entry.Guid);
                }
            }

            initialized = true;
            OnDataChanged?.Invoke();
        }

        private static void EnsureIntermediateFolders()
        {
            // 親パスのうち PathToGuid に存在しないものを仮想フォルダとして補完。
            // Package root (Packages/com.unity.foo) のような中間階層が抜けないようにする。
            var missing = new HashSet<string>();
            foreach (var entry in EntriesByGuid.Values)
            {
                var parent = GetParentPath(entry.Path);
                while (!string.IsNullOrEmpty(parent) && !PathToGuid.ContainsKey(parent) && !missing.Contains(parent))
                {
                    missing.Add(parent);
                    parent = GetParentPath(parent);
                }
            }

            var sorted = missing.OrderBy(p => p.Length).ToList();
            foreach (var path in sorted)
            {
                var guid = AssetDatabase.AssetPathToGUID(path);
                if (string.IsNullOrEmpty(guid))
                {
                    guid = $"__isuzu_virtual_{path.GetHashCode()}";
                }

                if (EntriesByGuid.ContainsKey(guid))
                {
                    PathToGuid[path] = guid;
                    continue;
                }

                var entry = new AssetEntry(guid, path, "UnityEditor.DefaultAsset", true);
                EntriesByGuid[guid] = entry;
                ChildGuidsByFolderGuid[guid] = new List<string>();
                PathToGuid[path] = guid;
            }
        }

        private static void RegisterRootFolder(string path)
        {
            var guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid))
            {
                guid = $"__isuzu_root_{path.GetHashCode()}";
            }

            if (EntriesByGuid.ContainsKey(guid))
            {
                return;
            }

            var entry = new AssetEntry(guid, path, "UnityEditor.DefaultAsset", true);
            EntriesByGuid[guid] = entry;
            PathToGuid[path] = guid;
            ChildGuidsByFolderGuid[guid] = new List<string>();
            RootFolderGuids.Add(guid);
            ChildGuidsByFolderGuid[string.Empty].Add(guid);
        }

        private static void AppendChild(string parentGuid, string childGuid)
        {
            if (!ChildGuidsByFolderGuid.TryGetValue(parentGuid, out var siblings))
            {
                siblings = new List<string>();
                ChildGuidsByFolderGuid[parentGuid] = siblings;
            }
            if (!siblings.Contains(childGuid))
            {
                siblings.Add(childGuid);
            }
        }

        private static void UpdateFileMetadata(AssetEntry entry, string path)
        {
            var size = 0L;
            var lastModifiedTicks = 0L;
            var createdTicks = 0L;

            try
            {
                if (entry.IsFolder)
                {
                    var info = new DirectoryInfo(path);
                    if (info.Exists)
                    {
                        lastModifiedTicks = info.LastWriteTimeUtc.Ticks;
                        createdTicks = info.CreationTimeUtc.Ticks;
                    }
                }
                else
                {
                    var info = new FileInfo(path);
                    if (info.Exists)
                    {
                        size = info.Length;
                        lastModifiedTicks = info.LastWriteTimeUtc.Ticks;
                        createdTicks = info.CreationTimeUtc.Ticks;
                    }
                }
            }
            catch
            {
                // ignore metadata failures
            }

            entry.UpdateFileMetadata(size, lastModifiedTicks, createdTicks);
        }

        internal static void EnsureRichMetadata(AssetEntry entry)
        {
            if (entry == null || entry.RichMetadataLoaded)
            {
                return;
            }

            if (entry.IsFolder)
            {
                entry.MarkRichMetadataLoaded();
                return;
            }

            var path = entry.Path;
            if (string.IsNullOrEmpty(path))
            {
                entry.MarkRichMetadataLoaded();
                return;
            }

            var size = entry.Size;
            var lastModifiedTicks = entry.LastModifiedTicks;
            var createdTicks = entry.CreatedTicks;
            var resolution = string.Empty;
            var format = string.Empty;
            var colorSpace = string.Empty;
            var durationSeconds = 0f;
            var frameRate = 0f;
            var channels = 0;
            var sampleRate = 0;
            var shaderName = string.Empty;
            var renderQueue = 0;
            var vertexCount = 0;
            var triangleCount = 0;
            var objectCount = 0;
            var componentCount = 0;
            var scriptClass = string.Empty;

            var mainAsset = LoadMainAsset(path);
            ApplyTypeSpecificMetadata(
                path,
                mainAsset,
                ref resolution,
                ref format,
                ref colorSpace,
                ref durationSeconds,
                ref frameRate,
                ref channels,
                ref sampleRate,
                ref shaderName,
                ref renderQueue,
                ref vertexCount,
                ref triangleCount,
                ref objectCount,
                ref componentCount,
                ref scriptClass);

            entry.UpdateRichMetadata(
                size,
                lastModifiedTicks,
                createdTicks,
                GetAssetLabels(mainAsset),
                GetAssetBundleName(path),
                resolution,
                format,
                colorSpace,
                durationSeconds,
                frameRate,
                channels,
                sampleRate,
                shaderName,
                renderQueue,
                vertexCount,
                triangleCount,
                objectCount,
                componentCount,
                scriptClass);
        }

        private static void ApplyTypeSpecificMetadata(
            string path,
            UnityEngine.Object mainAsset,
            ref string resolution,
            ref string format,
            ref string colorSpace,
            ref float durationSeconds,
            ref float frameRate,
            ref int channels,
            ref int sampleRate,
            ref string shaderName,
            ref int renderQueue,
            ref int vertexCount,
            ref int triangleCount,
            ref int objectCount,
            ref int componentCount,
            ref string scriptClass)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                var importer = AssetImporter.GetAtPath(path);
                if (importer is TextureImporter textureImporter)
                {
                    var texture = mainAsset as Texture2D ?? AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (texture != null)
                    {
                        resolution = $"{texture.width} x {texture.height}";
                        format = texture.format.ToString();
                    }

                    colorSpace = textureImporter.sRGBTexture ? "sRGB" : "Linear";
                    return;
                }

                if (importer is AudioImporter audioImporter)
                {
                    var clip = mainAsset as AudioClip ?? AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip != null)
                    {
                        durationSeconds = clip.length;
                        channels = clip.channels;
                        sampleRate = clip.frequency;
                    }

                    format = audioImporter.defaultSampleSettings.compressionFormat.ToString();
                }

                if (mainAsset is AnimationClip animationClip)
                {
                    durationSeconds = animationClip.length;
                    frameRate = animationClip.frameRate;
                    format = animationClip.legacy ? "Legacy" : "Mecanim";
                }

                if (mainAsset is Material material)
                {
                    shaderName = material.shader != null ? material.shader.name : string.Empty;
                    renderQueue = material.renderQueue;
                }
                else if (mainAsset is Shader shader)
                {
                    shaderName = shader.name;
                    format = shader.isSupported ? "Supported" : "Unsupported";
                }

                if (mainAsset is MonoScript monoScript)
                {
                    var type = monoScript.GetClass();
                    scriptClass = type != null ? type.FullName : string.Empty;
                }

                if (mainAsset is GameObject gameObject)
                {
                    objectCount = gameObject.GetComponentsInChildren<Transform>(true).Length;
                    componentCount = gameObject.GetComponentsInChildren<Component>(true).Length;
                }

                if (mainAsset is Mesh || mainAsset is GameObject || importer is ModelImporter)
                {
                    if (importer is ModelImporter modelImporter && string.IsNullOrEmpty(format))
                    {
                        format = modelImporter.meshCompression.ToString();
                    }

                    ApplyMeshMetadata(path, mainAsset, ref vertexCount, ref triangleCount);
                }

                ApplyVideoMetadata(mainAsset, ref resolution, ref durationSeconds, ref frameRate);
            }
            catch
            {
                // Asset-specific metadata is best-effort only.
            }
        }

        private static UnityEngine.Object LoadMainAsset(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            try
            {
                return AssetDatabase.LoadMainAssetAtPath(path);
            }
            catch
            {
                return null;
            }
        }

        private static void ApplyMeshMetadata(string path, UnityEngine.Object mainAsset, ref int vertexCount, ref int triangleCount)
        {
            var vertices = 0L;
            var triangles = 0L;

            try
            {
                var meshes = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>();
                foreach (var mesh in meshes)
                {
                    if (mesh == null)
                    {
                        continue;
                    }

                    vertices += mesh.vertexCount;
                    for (var i = 0; i < mesh.subMeshCount; i++)
                    {
                        triangles += CountTriangles(mesh, i);
                    }
                }
            }
            catch
            {
                if (mainAsset is Mesh mesh)
                {
                    vertices = mesh.vertexCount;
                    triangles = 0L;
                    for (var i = 0; i < mesh.subMeshCount; i++)
                    {
                        triangles += CountTriangles(mesh, i);
                    }
                }
            }

            vertexCount = ClampToInt(vertices);
            triangleCount = ClampToInt(triangles);
        }

        private static long CountTriangles(Mesh mesh, int subMeshIndex)
        {
            var indexCount = (long)mesh.GetIndexCount(subMeshIndex);
            return mesh.GetTopology(subMeshIndex) switch
            {
                MeshTopology.Triangles => indexCount / 3L,
                MeshTopology.Quads => (indexCount / 4L) * 2L,
                _ => 0L,
            };
        }

        private static void ApplyVideoMetadata(UnityEngine.Object mainAsset, ref string resolution, ref float durationSeconds, ref float frameRate)
        {
            if (mainAsset == null || mainAsset.GetType().FullName != "UnityEngine.Video.VideoClip")
            {
                return;
            }

            try
            {
                var type = mainAsset.GetType();
                var width = Convert.ToInt32(type.GetProperty("width")?.GetValue(mainAsset, null) ?? 0);
                var height = Convert.ToInt32(type.GetProperty("height")?.GetValue(mainAsset, null) ?? 0);
                var length = Convert.ToDouble(type.GetProperty("length")?.GetValue(mainAsset, null) ?? 0d);
                var fps = Convert.ToDouble(type.GetProperty("frameRate")?.GetValue(mainAsset, null) ?? 0d);

                if (width > 0 && height > 0)
                {
                    resolution = $"{width} x {height}";
                }

                durationSeconds = (float)length;
                frameRate = (float)fps;
            }
            catch
            {
                // ignore video reflection failures
            }
        }

        private static int ClampToInt(long value)
        {
            if (value <= 0L)
            {
                return 0;
            }

            return value > int.MaxValue ? int.MaxValue : (int)value;
        }

        private static string GetAssetLabels(UnityEngine.Object obj)
        {
            if (obj == null)
            {
                return string.Empty;
            }

            try
            {
                var labels = AssetDatabase.GetLabels(obj);
                return labels == null || labels.Length == 0
                    ? string.Empty
                    : string.Join(", ", labels);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string GetAssetBundleName(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            try
            {
                var importer = AssetImporter.GetAtPath(path);
                if (importer == null)
                {
                    return string.Empty;
                }

                var bundleName = importer.assetBundleName ?? string.Empty;
                var variant = importer.assetBundleVariant ?? string.Empty;

                if (string.IsNullOrEmpty(bundleName))
                {
                    return variant;
                }

                return string.IsNullOrEmpty(variant) ? bundleName : $"{bundleName}.{variant}";
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string GetParentPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            var lastSlash = path.LastIndexOf('/');
            return lastSlash < 0 ? string.Empty : path.Substring(0, lastSlash);
        }

        private static void RemoveEntryByPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            // O(1) reverse lookup via PathToGuid.
            if (!PathToGuid.TryGetValue(path, out var guid))
            {
                return;
            }
            RemoveEntryByGuid(guid);
        }

        private static void RemoveEntryByGuid(string guid)
        {
            if (!EntriesByGuid.TryGetValue(guid, out var entry))
            {
                return;
            }

            var parentPath = GetParentPath(entry.Path);
            var parentGuid = string.IsNullOrEmpty(parentPath)
                ? string.Empty
                : (PathToGuid.TryGetValue(parentPath, out var pg) ? pg : string.Empty);

            if (ChildGuidsByFolderGuid.TryGetValue(parentGuid, out var siblings))
            {
                siblings.Remove(guid);
            }

            if (entry.IsFolder)
            {
                ChildGuidsByFolderGuid.Remove(guid);
                RootFolderGuids.Remove(guid);
            }

            PathToGuid.Remove(entry.Path);
            EntriesByGuid.Remove(guid);
        }

        private static void AddOrUpdateEntry(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            var guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            var isFolder = AssetDatabase.IsValidFolder(path);
            var typeName = isFolder
                ? "UnityEditor.DefaultAsset"
                : AssetDatabase.GetMainAssetTypeAtPath(path)?.FullName ?? string.Empty;

            if (EntriesByGuid.TryGetValue(guid, out var existing))
            {
                // 既存エントリのパス更新 (リネーム結果が import イベント経由で来た場合)
                if (!string.Equals(existing.Path, path, StringComparison.Ordinal))
                {
                    PathToGuid.Remove(existing.Path);
                    existing.UpdatePath(path);
                    PathToGuid[path] = guid;
                }
                UpdateFileMetadata(existing, path);
                return;
            }

            var entry = new AssetEntry(guid, path, typeName, isFolder);
            UpdateFileMetadata(entry, path);
            EntriesByGuid[guid] = entry;
            PathToGuid[path] = guid;

            if (isFolder && !ChildGuidsByFolderGuid.ContainsKey(guid))
            {
                ChildGuidsByFolderGuid[guid] = new List<string>();
            }

            var parentPath = GetParentPath(path);
            var parentGuid = string.IsNullOrEmpty(parentPath)
                ? string.Empty
                : (PathToGuid.TryGetValue(parentPath, out var pg) ? pg : string.Empty);
            var parentKey = parentGuid ?? string.Empty;

            AppendChild(parentKey, guid);

            if (isFolder && string.IsNullOrEmpty(parentKey))
            {
                if (!RootFolderGuids.Contains(guid))
                {
                    RootFolderGuids.Add(guid);
                }
            }
        }

        private static void MoveEntry(string fromPath, string toPath)
        {
            if (string.IsNullOrEmpty(fromPath) || string.IsNullOrEmpty(toPath))
            {
                return;
            }

            var guid = AssetDatabase.AssetPathToGUID(toPath);
            if (string.IsNullOrEmpty(guid) || !EntriesByGuid.TryGetValue(guid, out var entry))
            {
                AddOrUpdateEntry(toPath);
                return;
            }

            var oldParentPath = GetParentPath(fromPath);
            var newParentPath = GetParentPath(toPath);

            PathToGuid.Remove(fromPath);
            entry.UpdatePath(toPath);
            PathToGuid[toPath] = guid;

            if (oldParentPath != newParentPath)
            {
                var oldParentGuid = string.IsNullOrEmpty(oldParentPath)
                    ? string.Empty
                    : (PathToGuid.TryGetValue(oldParentPath, out var op) ? op : string.Empty);
                var newParentGuid = string.IsNullOrEmpty(newParentPath)
                    ? string.Empty
                    : (PathToGuid.TryGetValue(newParentPath, out var np) ? np : string.Empty);

                if (ChildGuidsByFolderGuid.TryGetValue(oldParentGuid ?? string.Empty, out var oldSiblings))
                {
                    oldSiblings.Remove(guid);
                }

                AppendChild(newParentGuid ?? string.Empty, guid);
            }
        }

        private static void FlushDirty()
        {
            dirtyPending = false;

            if (pendingFullRebuild || !initialized)
            {
                pendingFullRebuild = false;
                PendingImported.Clear();
                PendingDeleted.Clear();
                PendingMoved.Clear();
                PendingMovedFrom.Clear();
                BuildIndex();
                return;
            }

            // 削除→移動→追加の順で処理 (削除されたパスが import 側にも現れる順序差異を吸収)。
            foreach (var path in PendingDeleted)
            {
                RemoveEntryByPath(path);
            }

            var moveCount = Math.Min(PendingMoved.Count, PendingMovedFrom.Count);
            for (var i = 0; i < moveCount; i++)
            {
                MoveEntry(PendingMovedFrom[i], PendingMoved[i]);
            }

            foreach (var path in PendingImported)
            {
                AddOrUpdateEntry(path);
            }

            PendingImported.Clear();
            PendingDeleted.Clear();
            PendingMoved.Clear();
            PendingMovedFrom.Clear();

            EnsureIntermediateFolders();
            OnDataChanged?.Invoke();
        }

        private sealed class PostProcessor : AssetPostprocessor
        {
            // 5-argument signature provides didDomainReload + (in 2020.2+) the moved-from
            // parallel array. We must early-return inside the AssetImportWorker process,
            // otherwise the Database mutates partial state during sub-import.
            private static void OnPostprocessAllAssets(
                string[] importedAssets,
                string[] deletedAssets,
                string[] movedAssets,
                string[] movedFromAssetPaths,
                bool didDomainReload)
            {
                if (AssetDatabase.IsAssetImportWorkerProcess())
                {
                    return;
                }

                if (didDomainReload || !initialized)
                {
                    ScheduleFullRebuild();
                    return;
                }

                var changed = false;

                if (deletedAssets != null && deletedAssets.Length > 0)
                {
                    PendingDeleted.AddRange(deletedAssets);
                    changed = true;
                }

                if (movedAssets != null && movedFromAssetPaths != null)
                {
                    var moveCount = Math.Min(movedAssets.Length, movedFromAssetPaths.Length);
                    for (var i = 0; i < moveCount; i++)
                    {
                        PendingMoved.Add(movedAssets[i]);
                        PendingMovedFrom.Add(movedFromAssetPaths[i]);
                    }
                    if (moveCount > 0)
                    {
                        changed = true;
                    }
                }

                if (importedAssets != null && importedAssets.Length > 0)
                {
                    PendingImported.AddRange(importedAssets);
                    changed = true;
                }

                if (!changed)
                {
                    return;
                }

                if (dirtyPending)
                {
                    return;
                }
                dirtyPending = true;
                EditorApplication.delayCall += FlushDirty;
            }
        }
    }
}
