using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

using UnityEditor;
using UnityEngine;

namespace IsuzuUtilityTools.Shared.Clipboard
{
    /// <summary>
    /// Cut / Copy / Paste state holder for Project Browser assets. Mirrors Unity's
    /// internal <c>AssetClipboardUtility</c>: Cut performs a Move + clears state,
    /// Copy keeps state so it can be pasted repeatedly.
    /// </summary>
    /// <remarks>
    /// State is static (process-scoped) — Domain Reload wipes it, which matches Unity's
    /// own behavior. Immutable packages and project roots are excluded from all
    /// operations.
    /// </remarks>
    public static class IsuzuAssetClipboard
    {
        /// <summary>The latest clipboard operation.</summary>
        public enum Op
        {
            None,
            Cut,
            Copy,
        }

        private static readonly HashSet<string> Stored = new();

        private static readonly MethodInfo RegisterAssetsMoveUndoMethod =
            typeof(Undo).GetMethod(
                "RegisterAssetsMoveUndo",
                BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(string[]) },
                modifiers: null);

        /// <summary>Current clipboard mode.</summary>
        public static Op State { get; private set; } = Op.None;

        /// <summary>Asset paths currently sitting on the clipboard.</summary>
        public static IReadOnlyCollection<string> Paths => Stored;

        /// <summary>Marks <paramref name="paths"/> as Copy targets.</summary>
        public static void CopyAssets(IEnumerable<string> paths)
            => Replace(paths, Op.Copy);

        /// <summary>Marks <paramref name="paths"/> as Cut targets.</summary>
        public static void CutAssets(IEnumerable<string> paths)
            => Replace(paths, Op.Cut);

        /// <summary>True when <paramref name="path"/> is currently in the Cut set.</summary>
        public static bool IsCut(string path)
            => State == Op.Cut && !string.IsNullOrEmpty(path) && Stored.Contains(path);

        /// <summary>Clears clipboard state.</summary>
        public static void Clear()
        {
            Stored.Clear();
            State = Op.None;
        }

        /// <summary>
        /// Pastes the clipboard contents into <paramref name="destFolder"/>. For Cut this
        /// is a Move (and clears state); for Copy it is a Copy (state preserved). Returns
        /// the new asset paths produced (empty array on failure / nothing pasted).
        /// </summary>
        /// <remarks>
        /// FR-8.3: a null/empty destination defaults to the <c>Assets</c> root, which is a
        /// valid paste target. Only Immutable Packages are rejected as destinations.
        /// </remarks>
        public static IReadOnlyList<string> PasteToFolder(string destFolder)
        {
            if (State == Op.None || Stored.Count == 0)
            {
                return Array.Empty<string>();
            }
            if (string.IsNullOrEmpty(destFolder))
            {
                destFolder = "Assets";
            }
            if (!AssetDatabase.IsValidFolder(destFolder))
            {
                Debug.LogWarning($"[IsuzuAssetClipboard] Invalid destination folder: '{destFolder}'.");
                return Array.Empty<string>();
            }
            if (IsImmutablePackage(destFolder))
            {
                Debug.LogWarning($"[IsuzuAssetClipboard] Destination is an immutable package: '{destFolder}'.");
                return Array.Empty<string>();
            }

            var sources = Stored.Where(IsEligibleSource).ToArray();
            if (sources.Length == 0)
            {
                return Array.Empty<string>();
            }

            return State == Op.Cut ? PasteAsMove(sources, destFolder) : PasteAsCopy(sources, destFolder);
        }

        private static IReadOnlyList<string> PasteAsMove(string[] sources, string destFolder)
        {
            // Undo registration must happen BEFORE the MoveAsset calls (matches AssetClipboardUtility.cs:182).
            TryRegisterAssetsMoveUndo(sources);

            var results = new List<string>(sources.Length);
            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var src in sources)
                {
                    var fileName = Path.GetFileName(src);
                    var rawDest = $"{destFolder}/{fileName}";
                    var dest = AssetDatabase.GenerateUniqueAssetPath(rawDest);

                    var error = AssetDatabase.ValidateMoveAsset(src, dest);
                    if (!string.IsNullOrEmpty(error))
                    {
                        Debug.LogError($"[IsuzuAssetClipboard] Cannot move '{src}' -> '{dest}': {error}");
                        continue;
                    }

                    var moveError = AssetDatabase.MoveAsset(src, dest);
                    if (!string.IsNullOrEmpty(moveError))
                    {
                        Debug.LogError($"[IsuzuAssetClipboard] MoveAsset failed for '{src}': {moveError}");
                        continue;
                    }
                    results.Add(dest);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            Clear();
            return results;
        }

        private static IReadOnlyList<string> PasteAsCopy(string[] sources, string destFolder)
        {
            var results = new List<string>(sources.Length);
            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var src in sources)
                {
                    var fileName = Path.GetFileName(src);
                    var rawDest = $"{destFolder}/{fileName}";
                    var dest = AssetDatabase.GenerateUniqueAssetPath(rawDest);

                    if (AssetDatabase.CopyAsset(src, dest))
                    {
                        results.Add(dest);
                    }
                    else
                    {
                        Debug.LogError($"[IsuzuAssetClipboard] CopyAsset failed for '{src}'.");
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            // Copy intentionally keeps state for repeated pastes.
            return results;
        }

        private static void Replace(IEnumerable<string> paths, Op op)
        {
            Stored.Clear();
            if (paths != null)
            {
                foreach (var p in paths)
                {
                    if (string.IsNullOrEmpty(p))
                    {
                        continue;
                    }
                    if (IsRootOrImmutable(p))
                    {
                        continue;
                    }
                    Stored.Add(p);
                }
            }
            State = Stored.Count == 0 ? Op.None : op;
        }

        private static bool IsEligibleSource(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            if (AssetDatabase.GetMainAssetTypeAtPath(path) == null)
            {
                return false;
            }
            return !IsRootOrImmutable(path);
        }

        /// <summary>
        /// True when <paramref name="path"/> is an invalid Cut/Copy/Delete/Duplicate
        /// <b>source</b>: project roots (<c>Assets</c>, package roots) and Immutable
        /// Packages. Exposed publicly so destructive callers (Delete / Duplicate) can
        /// share the same filter (FR-8.7).
        /// </summary>
        public static bool IsRootOrImmutable(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return true;
            }
            if (string.Equals(path, "Assets", StringComparison.Ordinal))
            {
                return true;
            }

            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
            if (info == null)
            {
                return false;
            }
            if (info.assetPath == path)
            {
                // The package root itself.
                return true;
            }
            return info.source != UnityEditor.PackageManager.PackageSource.Embedded
                && info.source != UnityEditor.PackageManager.PackageSource.Local;
        }

        /// <summary>
        /// True when <paramref name="path"/> is an invalid Paste <b>destination</b>:
        /// Immutable Packages only. <c>Assets</c> root is allowed as a destination
        /// per FR-8.3.
        /// </summary>
        private static bool IsImmutablePackage(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
            if (info == null)
            {
                return false;
            }
            return info.source != UnityEditor.PackageManager.PackageSource.Embedded
                && info.source != UnityEditor.PackageManager.PackageSource.Local;
        }

        /// <summary>
        /// Invokes the internal <c>Undo.RegisterAssetsMoveUndo(string[])</c> via Reflection
        /// so callers can make <c>AssetDatabase.MoveAsset</c> Undoable. Must be called
        /// <b>before</b> the actual MoveAsset call (mirroring Unity's
        /// <c>AssetClipboardUtility.PasteCutAssets</c> ordering).
        /// </summary>
        /// <returns><c>true</c> on success, <c>false</c> when the internal method is
        /// unavailable or the invocation throws.</returns>
        public static bool TryRegisterAssetsMoveUndo(string[] sources)
        {
            if (sources == null || sources.Length == 0)
            {
                return false;
            }
            if (RegisterAssetsMoveUndoMethod == null)
            {
                Debug.LogWarning(
                    "[IsuzuAssetClipboard] Undo.RegisterAssetsMoveUndo not found via reflection; Move will not be undoable.");
                return false;
            }
            try
            {
                RegisterAssetsMoveUndoMethod.Invoke(null, new object[] { sources });
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning(
                    $"[IsuzuAssetClipboard] Failed to invoke Undo.RegisterAssetsMoveUndo: {e.Message}");
                return false;
            }
        }
    }
}
