using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// Well-known full type names used by the FiltersPanel chips (UI only). Filtering
    /// itself is delegated to <see cref="AssetDatabase.FindAssets(string, string[])"/>.
    /// </summary>
    internal static class CommonAssetTypes
    {
        public const string Texture = "UnityEngine.Texture2D";
        public const string Material = "UnityEngine.Material";
        public const string Prefab = "UnityEngine.GameObject";
        public const string Scene = "UnityEditor.SceneAsset";
        public const string Script = "UnityEditor.MonoScript";
        public const string Audio = "UnityEngine.AudioClip";
        public const string Animation = "UnityEngine.AnimationClip";
        public const string ScriptableObject = "UnityEngine.ScriptableObject";
        public const string Folder = "UnityEditor.DefaultAsset";
    }

    /// <summary>
    /// Inputs for a filter pass. Filtering is now delegated to
    /// <see cref="AssetDatabase.FindAssets(string, string[])"/>, so this struct just
    /// bundles the raw text + type-chip set + the search-root folders.
    /// </summary>
    internal sealed class FilterCriteria
    {
        public string SearchText;
        public List<string> ActiveTypeFilters;
        public List<string> SearchInFolders;
        public int Generation;

        internal FilterCriteria()
        {
            this.SearchText = string.Empty;
            this.ActiveTypeFilters = new List<string>();
            this.SearchInFolders = new List<string>();
        }
    }

    /// <summary>
    /// Bridges the legacy <c>IAssetFilter</c> interface to the new
    /// <c>AssetDatabase.FindAssets</c>-backed implementation. The legacy in-memory token
    /// parser and BinaryFormatter-based Saved Search Filter are intentionally removed.
    /// </summary>
    internal interface IAssetFilter
    {
        IEnumerable<AssetEntry> Apply(IEnumerable<AssetEntry> source, FilterCriteria criteria);
    }

    /// <summary>
    /// Default filter implementation: builds the query string for
    /// <see cref="AssetDatabase.FindAssets(string, string[])"/> by concatenating the
    /// user text with <c>t:&lt;type&gt;</c> tokens for each active type chip. The supplied
    /// <c>source</c> is intersected against the FindAssets result so callers can keep
    /// using the pre-loaded entry list and avoid an extra GUIDToAssetPath round trip.
    /// </summary>
    internal sealed class BasicFilter : IAssetFilter
    {
        public IEnumerable<AssetEntry> Apply(IEnumerable<AssetEntry> source, FilterCriteria criteria)
        {
            if (source == null || criteria == null)
            {
                yield break;
            }

            var query = BuildQuery(criteria);

            // 空クエリ (テキストもタイプフィルタも無し) は全件通過 — caller 側が SetEntries の前に
            // 弾く運用 (ProjectBrowserWindow.RefreshAssetView) だが、念のため二重防御。
            if (string.IsNullOrWhiteSpace(query))
            {
                foreach (var entry in source)
                {
                    if (entry != null)
                    {
                        yield return entry;
                    }
                }
                yield break;
            }

            HashSet<string> matched;
            try
            {
                var folders = (criteria.SearchInFolders != null && criteria.SearchInFolders.Count > 0)
                    ? criteria.SearchInFolders.ToArray()
                    : null;
                var hits = folders != null
                    ? AssetDatabase.FindAssets(query, folders)
                    : AssetDatabase.FindAssets(query);
                matched = new HashSet<string>(hits ?? Array.Empty<string>(), StringComparer.Ordinal);
            }
            catch
            {
                yield break;
            }

            foreach (var entry in source)
            {
                if (entry == null)
                {
                    continue;
                }
                if (matched.Contains(entry.Guid))
                {
                    yield return entry;
                }
            }
        }

        /// <summary>
        /// Builds the query string fed to <c>AssetDatabase.FindAssets</c>. Type chips are
        /// converted to <c>t:&lt;ShortTypeName&gt;</c> tokens; the user search text is
        /// passed through as-is so Unity's native DSL (<c>l:</c>, <c>b:</c>, <c>ref:</c>,
        /// quoted phrases, etc.) keeps working.
        /// </summary>
        internal static string BuildQuery(FilterCriteria criteria)
        {
            if (criteria == null)
            {
                return string.Empty;
            }

            var parts = new List<string>(8);
            if (!string.IsNullOrWhiteSpace(criteria.SearchText))
            {
                parts.Add(criteria.SearchText.Trim());
            }
            if (criteria.ActiveTypeFilters != null)
            {
                foreach (var typeName in criteria.ActiveTypeFilters)
                {
                    var shortName = ShortType(typeName);
                    if (string.IsNullOrEmpty(shortName))
                    {
                        continue;
                    }
                    parts.Add($"t:{shortName}");
                }
            }
            return string.Join(" ", parts);
        }

        private static string ShortType(string fullTypeName)
        {
            if (string.IsNullOrEmpty(fullTypeName))
            {
                return string.Empty;
            }
            var lastDot = fullTypeName.LastIndexOf('.');
            return lastDot < 0 ? fullTypeName : fullTypeName.Substring(lastDot + 1);
        }
    }

    /// <summary>
    /// Asset-type assignability matcher used by FiltersPanel chip dropdowns. Kept for
    /// the chip UI only; runtime filtering goes through FindAssets.
    /// </summary>
    internal static class TypeMatcher
    {
        private static readonly Dictionary<string, Type> TypeCache = new();
        private static readonly Dictionary<(string, string), bool> MatchCache = new();

        internal static Type Resolve(string fullTypeName)
        {
            if (string.IsNullOrEmpty(fullTypeName))
            {
                return null;
            }

            if (TypeCache.TryGetValue(fullTypeName, out var cached))
            {
                return cached;
            }

            var resolved = Type.GetType($"{fullTypeName}, UnityEngine")
                           ?? Type.GetType($"{fullTypeName}, UnityEditor")
                           ?? Type.GetType(fullTypeName);

            if (resolved == null)
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    resolved = asm.GetType(fullTypeName);
                    if (resolved != null)
                    {
                        break;
                    }
                }
            }

            TypeCache[fullTypeName] = resolved;
            return resolved;
        }

        internal static bool Matches(string entryTypeName, string filterTypeName)
        {
            if (string.IsNullOrEmpty(entryTypeName) || string.IsNullOrEmpty(filterTypeName))
            {
                return false;
            }

            if (entryTypeName == filterTypeName)
            {
                return true;
            }

            var key = (entryTypeName, filterTypeName);
            if (MatchCache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var entryType = Resolve(entryTypeName);
            var filterType = Resolve(filterTypeName);

            var result = entryType != null && filterType != null && filterType.IsAssignableFrom(entryType);
            MatchCache[key] = result;
            return result;
        }
    }

    /// <summary>
    /// Generation counter used by callers to detect superseded asynchronous evaluations.
    /// Synchronous in the new implementation (FindAssets is already fast), but the
    /// generation handshake API is preserved for source compatibility.
    /// </summary>
    internal static class FilterEngine
    {
        private static int currentGeneration;

        internal static int BeginEvaluation()
        {
            currentGeneration++;
            return currentGeneration;
        }

        internal static bool IsCurrent(int generation)
        {
            return generation == currentGeneration;
        }

        /// <summary>
        /// Synchronous coroutine-shaped evaluator for source compatibility with the old
        /// async API. Internally just runs the filter once and yields the result via
        /// <paramref name="onComplete"/>. Returns an IEnumerator that completes in a
        /// single MoveNext step.
        /// </summary>
        internal static IEnumerator EvaluateAsync(
            IEnumerable<AssetEntry> source,
            FilterCriteria criteria,
            IAssetFilter filter,
            Action<List<AssetEntry>> onComplete)
        {
            if (source == null || criteria == null || filter == null)
            {
                onComplete?.Invoke(new List<AssetEntry>());
                yield break;
            }

            var generation = criteria.Generation;
            var result = filter.Apply(source, criteria).ToList();
            if (IsCurrent(generation))
            {
                onComplete?.Invoke(result);
            }
        }
    }
}
