using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

using IsuzuUtilityTools.Shared.Clipboard;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// UI Toolkit drag &amp; drop controller. Owns:
    /// <list type="bullet">
    /// <item>Press-and-move tracking on the AssetView (uses Unity's 6 px drag threshold).</item>
    /// <item>Source-marker stamping via <c>DragAndDrop.SetGenericData</c> for self-vs-foreign detection.</item>
    /// <item>Visual-mode resolution (Move vs Copy on Alt) plus Immutable-Package rejection.</item>
    /// <item>Drop dispatch: internal Move/Copy via AssetDatabase + external import via <c>AssetDatabase.ImportAsset</c>.</item>
    /// </list>
    /// </summary>
    internal sealed class DragAndDropController
    {
        /// <summary>Unity's standard drag-start threshold in pixels.</summary>
        private const float DragOffset = 6f;
        private const string DragTitle = "Isuzu Project Browser";
        private const string SourceMarker = "IsuzuTools/ProjectBrowser";

        private readonly ProjectBrowserWindow window;

        private Vector2 mouseDownPosition;
        private bool mouseDownTracked;
        private List<string> pendingDragGuids;
        private FolderTreeView folderTree;

        internal DragAndDropController(ProjectBrowserWindow window)
        {
            this.window = window;
        }

        internal void AttachToAssetView(AssetView view)
        {
            if (view == null)
            {
                return;
            }

            view.RegisterCallback<PointerDownEvent>(this.HandleAssetViewPointerDown, TrickleDown.TrickleDown);
            view.RegisterCallback<PointerMoveEvent>(this.HandleAssetViewPointerMove, TrickleDown.TrickleDown);
            view.RegisterCallback<PointerUpEvent>(this.HandleAssetViewPointerUp, TrickleDown.TrickleDown);
        }

        internal void AttachToFolderTreeView(FolderTreeView treeView, VisualElement rootElement)
        {
            if (treeView == null)
            {
                return;
            }
            this.folderTree = treeView;

            // TreeView 内部 ListView/ScrollView が DragUpdated イベントを横取りするため、
            // EditorWindow ルートで全 Drag イベントを受け取り hit test で TreeView 内の行を解決する。
            var root = rootElement ?? treeView;
            root.RegisterCallback<DragUpdatedEvent>(this.HandleRootDragUpdated, TrickleDown.TrickleDown);
            root.RegisterCallback<DragPerformEvent>(this.HandleRootDragPerform, TrickleDown.TrickleDown);
            root.RegisterCallback<DragExitedEvent>(this.HandleDragExited, TrickleDown.TrickleDown);
        }

        private void HandleAssetViewPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0)
            {
                return;
            }

            // ターゲット要素から AssetTile (Grid) または cell userData=GUID (List/Detail) を探す
            string targetGuid = null;
            var onRow = false;
            var current = evt.target as VisualElement;
            while (current != null)
            {
                if (current is AssetTile tile && !string.IsNullOrEmpty(tile.CurrentGuid))
                {
                    targetGuid = tile.CurrentGuid;
                    onRow = true;
                    break;
                }
                if (string.IsNullOrEmpty(targetGuid) && current.userData is string ud
                    && !string.IsNullOrEmpty(ud) && ProjectBrowserDatabase.GetEntryByGuid(ud) != null)
                {
                    targetGuid = ud;
                    onRow = true;
                }
                if (current.ClassListContains("unity-list-view__item")
                    || current.ClassListContains("unity-collection-view__item"))
                {
                    onRow = true;
                }
                current = current.parent;
            }

            var selected = this.window.AssetView?.SelectedGuids;
            var hasSelectionModifier = evt.shiftKey || evt.ctrlKey || evt.commandKey;

            if (string.IsNullOrEmpty(targetGuid) && onRow)
            {
                targetGuid = this.window.AssetView?.HitTestRowAt(evt.position);
            }

            this.mouseDownTracked = true;
            this.mouseDownPosition = evt.position;

            if (!string.IsNullOrEmpty(targetGuid))
            {
                if (hasSelectionModifier)
                {
                    // 修飾子クリックは AssetView の選択解決後に確定するため後で再評価
                    this.pendingDragGuids = null;
                }
                else if (selected != null && selected.Contains(targetGuid))
                {
                    this.pendingDragGuids = selected.ToList();
                }
                else
                {
                    this.pendingDragGuids = new List<string> { targetGuid };
                }
            }
            else if (onRow && selected != null && selected.Count > 0)
            {
                this.pendingDragGuids = hasSelectionModifier ? null : selected.ToList();
            }
            else
            {
                // 真の空エリア
                this.window.AssetView?.ClearSelection();
                this.mouseDownTracked = false;
                this.pendingDragGuids = null;
            }
        }

        private void HandleAssetViewPointerMove(PointerMoveEvent evt)
        {
            if (!this.mouseDownTracked)
            {
                return;
            }
            if ((evt.pressedButtons & 1) == 0)
            {
                this.ResetMouseTracking();
                return;
            }

            // PointerDown 時に未確定だった場合 PointerMove 時に AssetView selectedGuids を再取得
            if (this.pendingDragGuids == null || this.pendingDragGuids.Count == 0)
            {
                var selected = this.window.AssetView?.SelectedGuids;
                if (selected != null && selected.Count > 0)
                {
                    this.pendingDragGuids = selected.ToList();
                }
            }
            if (this.pendingDragGuids == null || this.pendingDragGuids.Count == 0)
            {
                return;
            }

            // 内部 ListView dragger が pointer capture を奪う前に PointerMove を抑制
            evt.StopImmediatePropagation();

            // 6 px 閾値 (Unity 公式 DragAndDropDelay 互換)
            if (Vector2.Distance(evt.position, this.mouseDownPosition) <= DragOffset)
            {
                return;
            }

            // Immutable Package の中身は CanStartDrag で弾く: ソース GUID のうち一つでも
            // Immutable Package 配下なら開始しない (Cut 操作のみ許可、D&D は不可)。
            var filtered = this.FilterMovableSources(this.pendingDragGuids);
            if (filtered.Count == 0)
            {
                this.ResetMouseTracking();
                return;
            }

            this.StartDrag(filtered);
            this.ResetMouseTracking();
        }

        private void HandleAssetViewPointerUp(PointerUpEvent evt)
        {
            this.ResetMouseTracking();
        }

        private void ResetMouseTracking()
        {
            this.mouseDownTracked = false;
            this.pendingDragGuids = null;
        }

        private List<string> FilterMovableSources(List<string> guids)
        {
            var result = new List<string>(guids.Count);
            foreach (var g in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(g);
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }
                if (IsImmutableSource(path))
                {
                    continue;
                }
                result.Add(g);
            }
            return result;
        }

        private static bool IsImmutableSource(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return true;
            }
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
            if (info == null)
            {
                return false;
            }
            return info.source != UnityEditor.PackageManager.PackageSource.Embedded
                && info.source != UnityEditor.PackageManager.PackageSource.Local;
        }

        private static bool IsImmutableTarget(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return true;
            }
            if (path == "Packages")
            {
                // Packages ルート直下にはアセットを追加できない
                return true;
            }
            return IsImmutableSource(path);
        }

        private void StartDrag(List<string> guids)
        {
            DragAndDrop.PrepareStartDrag();

            var paths = guids
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToArray();

            var objects = paths
                .Select(AssetDatabase.LoadAssetAtPath<UnityEngine.Object>)
                .Where(o => o != null)
                .ToArray();

            DragAndDrop.objectReferences = objects;
            DragAndDrop.paths = paths;
            // ソースマーカー: 自分発のドラッグを判別する
            DragAndDrop.SetGenericData(SourceMarker, guids.ToArray());

            try
            {
                DragAndDrop.StartDrag(DragTitle);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[IsuzuProjectBrowser] StartDrag failed: {ex.Message}");
            }
        }

        private void HandleRootDragUpdated(DragUpdatedEvent evt)
        {
            var worldPos = evt.mousePosition;
            var targetPath = this.ResolveDropTargetPath(worldPos);

            if (string.IsNullOrEmpty(targetPath))
            {
                return;
            }

            if (IsImmutableTarget(targetPath))
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Rejected;
                evt.StopPropagation();
                return;
            }

            var external = this.HasExternalFiles();
            var altPressed = (evt.modifiers & EventModifiers.Alt) != 0;
            DragAndDrop.visualMode = (external || altPressed)
                ? DragAndDropVisualMode.Copy
                : DragAndDropVisualMode.Move;
            evt.StopPropagation();
        }

        private void HandleRootDragPerform(DragPerformEvent evt)
        {
            var worldPos = evt.mousePosition;
            var targetPath = this.ResolveDropTargetPath(worldPos);
            if (string.IsNullOrEmpty(targetPath))
            {
                return;
            }
            if (IsImmutableTarget(targetPath))
            {
                return;
            }

            var altPressed = (evt.modifiers & EventModifiers.Alt) != 0;

            DragAndDrop.AcceptDrag();
            this.PerformDrop(targetPath, altPressed);
            evt.StopPropagation();
        }

        private void HandleDragExited(DragExitedEvent evt)
        {
            DragAndDrop.objectReferences = Array.Empty<UnityEngine.Object>();
            DragAndDrop.paths = Array.Empty<string>();
            this.ResetMouseTracking();
        }

        private string ResolveDropTargetPath(Vector2 worldPos)
        {
            var targetGuid = this.FindFolderRowAt(worldPos);
            if (!string.IsNullOrEmpty(targetGuid))
            {
                return ProjectBrowserDatabase.GetFolderPath(targetGuid);
            }
            if (this.window?.AssetView != null && this.window.AssetView.worldBound.Contains(worldPos))
            {
                return ProjectBrowserDatabase.GetFolderPath(this.window.State.CurrentFolderGuid);
            }
            return null;
        }

        private string FindFolderRowAt(Vector2 worldPos)
        {
            if (this.folderTree == null)
            {
                return null;
            }

            var panel = this.folderTree.panel;
            if (panel != null)
            {
                var picked = panel.Pick(worldPos);
                var current = picked;
                while (current != null)
                {
                    if (current.userData is string guid && !string.IsNullOrEmpty(guid))
                    {
                        var entry = ProjectBrowserDatabase.GetEntryByGuid(guid);
                        if (entry != null && entry.IsFolder)
                        {
                            return guid;
                        }
                    }
                    current = current.parent;
                }
            }

            return FindFolderRowByBound(this.folderTree, worldPos);
        }

        private static string FindFolderRowByBound(VisualElement parent, Vector2 worldPos)
        {
            if (parent.ClassListContains("isuzu-pb-tree-folder-row")
                && parent.worldBound.Contains(worldPos)
                && parent.userData is string guid)
            {
                var entry = ProjectBrowserDatabase.GetEntryByGuid(guid);
                if (entry != null && entry.IsFolder)
                {
                    return guid;
                }
            }

            for (var i = 0; i < parent.childCount; i++)
            {
                var result = FindFolderRowByBound(parent[i], worldPos);
                if (!string.IsNullOrEmpty(result))
                {
                    return result;
                }
            }

            return null;
        }

        private bool HasExternalFiles()
        {
            var paths = DragAndDrop.paths;
            if (paths == null || paths.Length == 0)
            {
                return false;
            }
            for (var i = 0; i < paths.Length; i++)
            {
                var p = paths[i];
                if (string.IsNullOrEmpty(p))
                {
                    continue;
                }
                if (!p.StartsWith("Assets") && !p.StartsWith("Packages"))
                {
                    return true;
                }
            }
            return false;
        }

        private void PerformDrop(string targetFolderPath, bool forceCopy)
        {
            var paths = DragAndDrop.paths;
            if (paths == null || paths.Length == 0)
            {
                return;
            }

            targetFolderPath = AssetCreator.NormalizeWritable(targetFolderPath);
            var movedAny = false;

            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var sourcePath in paths)
                {
                    if (string.IsNullOrEmpty(sourcePath))
                    {
                        continue;
                    }
                    try
                    {
                        if (sourcePath.StartsWith("Assets") || sourcePath.StartsWith("Packages"))
                        {
                            if (this.MoveOrCopyInternal(sourcePath, targetFolderPath, forceCopy))
                            {
                                movedAny = true;
                            }
                        }
                        else
                        {
                            // 外部ファイル: コピーして AssetDatabase.ImportAsset
                            var fileName = Path.GetFileName(sourcePath);
                            var destPath = $"{targetFolderPath}/{fileName}";
                            var uniqueDest = AssetDatabase.GenerateUniqueAssetPath(destPath);
                            File.Copy(sourcePath, uniqueDest, false);
                            AssetDatabase.ImportAsset(uniqueDest);
                            movedAny = true;
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[IsuzuProjectBrowser] Drop failed for {sourcePath}: {e.Message}");
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            if (movedAny)
            {
                AssetDatabase.Refresh();
                // ドロップ後、Unity が標準 Project Window へフォーカスを奪うのを防ぐ
                this.window?.Focus();
            }
        }

        private bool MoveOrCopyInternal(string sourcePath, string targetFolderPath, bool forceCopy)
        {
            var fileName = Path.GetFileName(sourcePath);
            var destPath = $"{targetFolderPath}/{fileName}";

            if (string.Equals(destPath, sourcePath, StringComparison.Ordinal))
            {
                return false;
            }
            var uniqueDest = AssetDatabase.GenerateUniqueAssetPath(destPath);

            if (forceCopy)
            {
                if (AssetDatabase.CopyAsset(sourcePath, uniqueDest))
                {
                    return true;
                }
                Debug.LogWarning($"[IsuzuProjectBrowser] CopyAsset failed: {sourcePath}");
                return false;
            }

            // Undo はネイティブ側で MoveAsset の "前" に登録する必要がある (公式 AssetClipboardUtility 準拠)。
            // 失敗しても Move 自体は試みる: Reflection が壊れていても Move は実行可。
            IsuzuAssetClipboard.TryRegisterAssetsMoveUndo(new[] { sourcePath });
            var error = AssetDatabase.MoveAsset(sourcePath, uniqueDest);
            if (string.IsNullOrEmpty(error))
            {
                return true;
            }
            Debug.LogWarning($"[IsuzuProjectBrowser] MoveAsset failed: {error}");
            return false;
        }
    }
}
