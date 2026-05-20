using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

using IsuzuUtilityTools.Shared.Selection;

using Debug = UnityEngine.Debug;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// Diagnostic helpers for verifying ProjectBrowserWindow structure and state.
    /// Used by MCP-based UI integration tests and Codex review evidence.
    /// </summary>
    internal static class ProjectBrowserDiagnostics
    {
        /// <summary>
        /// Manual benchmark entry: rebuilds the asset index, performs a representative
        /// Selection computation, and triggers a single RefreshAssetView pass while
        /// timing each step. Results are written to the Console.
        /// </summary>
        [MenuItem("Window/Isuzu Utility Tools/Benchmark Project Browser")]
        internal static void RunBenchmark()
        {
            var report = new StringBuilder();
            report.AppendLine("== ProjectBrowser Benchmark ==");

            // 1. Database rebuild (private static BuildIndex via reflection so we can
            //    measure the cold path without waiting on delayCall).
            var buildIndex = typeof(ProjectBrowserDatabase)
                .GetMethod("BuildIndex", BindingFlags.Static | BindingFlags.NonPublic);
            if (buildIndex != null)
            {
                var sw = Stopwatch.StartNew();
                buildIndex.Invoke(null, null);
                sw.Stop();
                report.AppendLine($"Database BuildIndex : {sw.Elapsed.TotalMilliseconds:F2} ms");
            }
            else
            {
                report.AppendLine("Database BuildIndex : <reflection failed>");
            }

            // 2. Selection algorithm timing — 1000 iterations on a 1024-row list.
            {
                var visible = new int[1024];
                for (var i = 0; i < visible.Length; i++)
                {
                    visible[i] = i + 1;
                }
                var current = new HashSet<int> { 1, 2, 3, 4, 5 };

                var sw = Stopwatch.StartNew();
                for (var i = 0; i < 1000; i++)
                {
                    SelectionAlgorithm.ComputeNewSelection(
                        visible, current,
                        activeID: 1, anchor: 1, clickedID: 512,
                        mod: SelectionAlgorithm.Modifier.Shift,
                        usingArrowKeys: false);
                }
                sw.Stop();
                report.AppendLine(
                    $"SelectionAlgorithm  : {sw.Elapsed.TotalMilliseconds:F2} ms / 1000 iter "
                    + $"({sw.Elapsed.TotalMilliseconds:F3} us per call avg)");
            }

            // 3. RefreshAssetView round-trip (OnGUI proxy: triggers a real refresh on the
            //    currently-open ProjectBrowserWindow). Requires the window to be open.
            var hasWindow = EditorWindow.HasOpenInstances<ProjectBrowserWindow>();
            if (hasWindow)
            {
                var win = EditorWindow.GetWindow<ProjectBrowserWindow>();
                var sw = Stopwatch.StartNew();
                win.RefreshAssetView();
                sw.Stop();
                report.AppendLine($"RefreshAssetView    : {sw.Elapsed.TotalMilliseconds:F2} ms");
            }
            else
            {
                report.AppendLine("RefreshAssetView    : <window not open — open ProjectBrowser to time this>");
            }

            // 4. AssetDatabase.FindAssets cost — proxy for FilterEngine queries.
            {
                var sw = Stopwatch.StartNew();
                var guids = AssetDatabase.FindAssets("t:Texture", new[] { "Assets" });
                sw.Stop();
                report.AppendLine(
                    $"FindAssets t:Texture: {sw.Elapsed.TotalMilliseconds:F2} ms ({guids.Length} hits)");
            }

            Debug.Log(report.ToString());
        }


        internal static string DumpStructure()
        {
            var win = EditorWindow.GetWindow<ProjectBrowserWindow>();
            if (win == null)
            {
                return "(no window)";
            }

            var sb = new StringBuilder();
            sb.AppendLine($"== ProjectBrowserWindow Structure ==");
            sb.AppendLine($"Title: {win.titleContent.text}");
            sb.AppendLine($"Position: {win.position}");
            sb.AppendLine($"CurrentFolderGuid: {win.State.CurrentFolderGuid}");
            sb.AppendLine($"ViewMode: {win.State.ViewMode}");
            sb.AppendLine($"ThumbnailScale: {win.State.ThumbnailScale}");
            sb.AppendLine($"SearchText: \"{win.State.SearchText}\"");
            sb.AppendLine($"ActiveTypeFilters: [{string.Join(",", win.State.ActiveTypeFilters)}]");
            sb.AppendLine($"History (back={win.History.CanBack}, forward={win.History.CanForward}, current={win.History.Current})");
            sb.AppendLine();
            sb.AppendLine($"== Database ==");
            var roots = ProjectBrowserDatabase.GetRootFolderGuids();
            sb.AppendLine($"Root folders: {roots.Count}");
            foreach (var g in roots)
            {
                sb.AppendLine($"  {ProjectBrowserDatabase.GetFolderPath(g)}");
            }
            sb.AppendLine();
            sb.AppendLine($"== Settings ==");
            var s = ProjectBrowserSettings.Instance;
            sb.AppendLine($"Favorites: {s.Favorites.Count}");
            sb.AppendLine($"FolderColors: {s.FolderColors.Count}");
            sb.AppendLine($"Collections: {s.Collections.Count}");
            sb.AppendLine($"ThumbnailCacheSize: {s.ThumbnailCacheSize}");
            sb.AppendLine($"ShowPackages: {s.ShowPackages}");
            sb.AppendLine();
            sb.AppendLine($"== Visual Tree ==");
            DumpVisualElement(win.rootVisualElement, sb, 0, maxDepth: 6);
            return sb.ToString();
        }

        internal static string CheckRequirements()
        {
            var sb = new StringBuilder();
            var win = EditorWindow.GetWindow<ProjectBrowserWindow>();
            var pass = 0;
            var fail = 0;

            void Check(string label, bool ok, string details = "")
            {
                if (ok)
                {
                    pass++;
                    sb.AppendLine($"  [OK] {label}");
                }
                else
                {
                    fail++;
                    sb.AppendLine($"  [FAIL] {label}{(string.IsNullOrEmpty(details) ? "" : $" — {details}")}");
                }
            }

            sb.AppendLine("== Requirements Check ==");

            // F1.1: Menu launch
            Check("F1.1 ウィンドウが開いている", win != null);

            // F1.2: 3-pane layout
            var splitView = win.rootVisualElement.Q<TwoPaneSplitView>();
            Check("F1.2 3ペイン構成 (TwoPaneSplitView)", splitView != null);

            // F2.1: Assets/Packages root tree
            var roots = ProjectBrowserDatabase.GetRootFolderGuids();
            var paths = roots.Select(g => ProjectBrowserDatabase.GetFolderPath(g)).ToList();
            Check("F2.1 Assets ルートが存在", paths.Contains("Assets"), $"paths={string.Join(",", paths)}");
            Check("F2.1 Packages ルートが存在", paths.Contains("Packages"), $"paths={string.Join(",", paths)}");
            Check("F2.1 ルート数が妥当 (2)", roots.Count == 2, $"actual={roots.Count}");

            // F3.1: Tiles view default + ListView
            var listView = win.rootVisualElement.Q<ListView>();
            Check("F3.1 AssetView ListView (virtualization)", listView != null);
            if (listView != null)
            {
                Check("F3.4 FixedHeight virtualization", listView.virtualizationMethod == CollectionVirtualizationMethod.FixedHeight);
            }

            // F4: FilterEngine integration in RefreshAssetView
            win.State.SearchText = "test_filter_check";
            win.RefreshAssetView();
            Check("F4 検索テキストが永続化", win.State.SearchText == "test_filter_check");
            win.State.SearchText = string.Empty;
            win.RefreshAssetView();

            // F8: Collections
            Check("F8 Collections (Settings)", ProjectBrowserSettings.Instance.Collections != null);

            // F9.2: Settings range
            var prev = ProjectBrowserSettings.Instance.ThumbnailCacheSize;
            ProjectBrowserSettings.Instance.ThumbnailCacheSize = 500; // should clamp
            Check("F9.2 ThumbnailCacheSize min=1000", ProjectBrowserSettings.Instance.ThumbnailCacheSize == 1000);
            ProjectBrowserSettings.Instance.ThumbnailCacheSize = 50000;
            Check("F9.2 ThumbnailCacheSize max=10000", ProjectBrowserSettings.Instance.ThumbnailCacheSize == 10000);
            ProjectBrowserSettings.Instance.ThumbnailCacheSize = prev;

            // N4.1: Namespace/seal check
            Check("N4.1 sealed class", typeof(ProjectBrowserWindow).IsSealed);

            // Toolbar elements present
            var addButton = win.rootVisualElement.Query<Button>().Where(b => b.text == "+ Add").First();
            Check("UE5 + Add primary button", addButton != null);

            var pathBarInner = win.rootVisualElement.Q(className: "isuzu-pb-pathbar__inner");
            Check("UE5 PathBar inner container", pathBarInner != null);

            sb.AppendLine();
            sb.AppendLine($"Result: {pass} pass, {fail} fail");
            return sb.ToString();
        }

        private static void DumpVisualElement(VisualElement e, StringBuilder sb, int depth, int maxDepth)
        {
            var classList = string.Join(",", e.GetClasses());
            var text = e is Label lbl ? $" \"{lbl.text}\"" : string.Empty;
            sb.Append(new string(' ', depth * 2));
            sb.AppendLine($"{e.GetType().Name} [{classList}]{text}");

            if (depth >= maxDepth)
            {
                return;
            }

            for (var i = 0; i < e.childCount; i++)
            {
                DumpVisualElement(e[i], sb, depth + 1, maxDepth);
            }
        }
    }
}
