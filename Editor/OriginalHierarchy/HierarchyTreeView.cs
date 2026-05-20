using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEditor;

using IsuzuUtilityTools.Shared.DragAndDrop;
using IsuzuUtilityTools.Shared.Keyboard;
using IsuzuUtilityTools.Shared.Rename;
using IsuzuUtilityTools.Shared.Selection;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Persistable IMGUI tree state for <see cref="HierarchyTreeView"/>. Survives
    /// domain reload via <c>[SerializeField]</c> on the owning window.
    /// </summary>
    [Serializable]
    internal sealed class HierarchyTreeViewState
    {
        [SerializeField] private List<int> expandedIds = new();
        [SerializeField] private List<int> selectedIds = new();
        [SerializeField] private int lastClickedId;
        [SerializeField] private Vector2 scrollPos;
        [SerializeField] private string searchString = string.Empty;
        [SerializeField] private List<int> cutIds = new();

        public List<int> ExpandedIDs => this.expandedIds;
        public List<int> SelectedIDs => this.selectedIds;
        public int LastClickedID
        {
            get => this.lastClickedId;
            set => this.lastClickedId = value;
        }
        public Vector2 ScrollPos
        {
            get => this.scrollPos;
            set => this.scrollPos = value;
        }
        public string SearchString
        {
            get => this.searchString ?? string.Empty;
            set => this.searchString = value ?? string.Empty;
        }
        public List<int> CutIDs => this.cutIds;
    }

    /// <summary>
    /// IMGUI tree view used by the Original Hierarchy window. Stateless renderer:
    /// owns no scene data of its own, every frame consumes
    /// <see cref="HierarchyDatabase.RootNodes"/> through the supplied
    /// <c>rootsProvider</c>.
    /// </summary>
    internal sealed class HierarchyTreeView
    {
        public const float RowHeight = OriginalHierarchyStyles.RowHeight;
        private const float IndentWidth = OriginalHierarchyStyles.IndentWidth;
        private const float IndentBase = OriginalHierarchyStyles.IndentBase;
        private const float FoldoutWidth = OriginalHierarchyStyles.ChevronWidth;
        private const float IconWidth = OriginalHierarchyStyles.IconWidth;
        private const float IconPadding = OriginalHierarchyStyles.IconPadding;
        private const float EyeColumnWidth = OriginalHierarchyStyles.EyeColumnWidth;
        private const float TypeColumnWidth = OriginalHierarchyStyles.TypeColumnWidth;
        private const int InvalidId = 0;

        private int hoveredRowId = InvalidId;

        // Slow-double-click rename: when the same row is clicked twice with
        // at least this many seconds between clicks, treat the second click as
        // a rename request (Unity Hierarchy parity).
        private const double SlowClickRenameMinDelay = 0.4;
        private const double SlowClickRenameMaxDelay = 1.2;
        private int lastClickedRowForRename = InvalidId;
        private double lastClickedRowTime;

        private readonly HierarchyTreeViewState state;
        private readonly Func<IReadOnlyList<HierarchyNode>> rootsProvider;
        private readonly IsuzuRenameOverlay<int> renameOverlay = new();
        private readonly HierarchyRenameAdapter renameAdapter = new();
        private readonly List<Row> visibleRows = new(256);
        private readonly List<int> visibleOrder = new(256);
        private readonly HashSet<int> selectedSet = new();
        private readonly HashSet<int> expandedSet = new();
        private readonly HashSet<int> cutSet = new();

        private bool rowsDirty = true;
        private int lastBuildFrame;
        private HierarchyDragAndDrop dragAndDrop;

        /// <summary>Renamed instance id, for label hiding while editing.</summary>
        public int RenamingInstanceId => this.renameOverlay.IsRenaming ? this.renameOverlay.UserData : InvalidId;

        /// <summary>True while the inline rename overlay is open.</summary>
        public bool IsRenaming => this.renameOverlay.IsRenaming;

        /// <summary>Raised after a click / arrow-key changes the selection set.</summary>
        public event Action SelectionChanged;

        /// <summary>Raised after a row is double-clicked (Frame on Scene View).</summary>
        public event Action<int> DoubleClicked;

        /// <summary>Raised after a row's foldout toggled.</summary>
        public event Action ExpandedChanged;

        /// <summary>Raised when a context menu is requested.</summary>
        public event Action<int> ContextClicked;

        /// <summary>Raised when a rename was committed (id, new name) — for adapter completion hand-off.</summary>
        public event Action<int, string> RenameCommitted;

        public HierarchyTreeView(HierarchyTreeViewState state, Func<IReadOnlyList<HierarchyNode>> rootsProvider)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.rootsProvider = rootsProvider ?? throw new ArgumentNullException(nameof(rootsProvider));
            this.SyncSetsFromState();
        }

        /// <summary>Attaches a drag-and-drop controller used for per-row drag handling.</summary>
        public void SetDragAndDrop(HierarchyDragAndDrop dragAndDrop)
        {
            this.dragAndDrop = dragAndDrop;
        }

        /// <summary>The visible-order instance ids (depth-first, after collapse/filter).</summary>
        public IReadOnlyList<int> VisibleOrder
        {
            get
            {
                this.EnsureRows();
                return this.visibleOrder;
            }
        }

        /// <summary>Current selection ids in insertion order.</summary>
        public IReadOnlyList<int> SelectedIDs => this.state.SelectedIDs;

        /// <summary>Active / focused id (anchor of last click).</summary>
        public int ActiveID => this.state.LastClickedID;

        /// <summary>Mark the rows dirty so the next OnGUI rebuilds the visible list.</summary>
        public void Invalidate()
        {
            this.rowsDirty = true;
        }

        /// <summary>Re-syncs the internal hash sets from the serialized state.</summary>
        public void SyncSetsFromState()
        {
            this.selectedSet.Clear();
            foreach (var id in this.state.SelectedIDs)
            {
                this.selectedSet.Add(id);
            }
            this.expandedSet.Clear();
            foreach (var id in this.state.ExpandedIDs)
            {
                this.expandedSet.Add(id);
            }
            this.cutSet.Clear();
            foreach (var id in this.state.CutIDs)
            {
                this.cutSet.Add(id);
            }
        }

        /// <summary>Sets the cut id set used to render a faded row appearance.</summary>
        public void MarkCut(IEnumerable<int> ids)
        {
            this.state.CutIDs.Clear();
            this.cutSet.Clear();
            if (ids != null)
            {
                foreach (var id in ids)
                {
                    if (this.cutSet.Add(id))
                    {
                        this.state.CutIDs.Add(id);
                    }
                }
            }
        }

        /// <summary>Clears all cut markers.</summary>
        public void ClearCut()
        {
            this.state.CutIDs.Clear();
            this.cutSet.Clear();
        }

        /// <summary>True when <paramref name="id"/> is currently marked as cut.</summary>
        public bool IsCut(int id) => this.cutSet.Contains(id);

        /// <summary>Expands every visible row that has children.</summary>
        public void ExpandAll()
        {
            this.EnsureRows();
            foreach (var row in this.visibleRows)
            {
                if (row.HasChildren && this.expandedSet.Add(row.Id))
                {
                    this.state.ExpandedIDs.Add(row.Id);
                }
            }
            this.rowsDirty = true;
        }

        /// <summary>Collapses every row.</summary>
        public void CollapseAll()
        {
            this.state.ExpandedIDs.Clear();
            this.expandedSet.Clear();
            this.rowsDirty = true;
        }

        /// <summary>Programmatically begins an inline rename of <paramref name="id"/>.</summary>
        public bool BeginRename(int id)
        {
            if (id == InvalidId)
            {
                return false;
            }
            if (!this.renameAdapter.CanRename(id))
            {
                return false;
            }
            return this.renameOverlay.BeginRename(id, this.renameAdapter.GetCurrentName(id));
        }

        /// <summary>Cancels any in-flight rename session.</summary>
        public void CancelRename()
        {
            if (this.renameOverlay.IsRenaming)
            {
                this.renameOverlay.EndRename(false);
                this.renameOverlay.Clear();
            }
        }

        /// <summary>Force-completes any in-flight rename session (Enter equivalent).</summary>
        public void CommitRename()
        {
            if (this.renameOverlay.IsRenaming)
            {
                this.renameOverlay.EndRename(true);
            }
        }

        /// <summary>
        /// Main draw entry. <paramref name="rect"/> defines the viewport.
        /// </summary>
        public void OnGUI(Rect rect)
        {
            if (this.renameOverlay.IsRenaming)
            {
                this.renameOverlay.OnEvent();
            }

            this.EnsureRows();

            this.HandleKeyboard();
            this.DrawRows(rect);
            // HandleRenameOverlayFinish is intentionally called from inside
            // DrawRows (within BeginScrollView/EndScrollView) so the inline
            // TextField rect matches the scrolled row coordinates.
        }

        /// <summary>Reveals (expands and scrolls to) <paramref name="id"/>.</summary>
        public void FrameId(int id)
        {
            if (id == InvalidId)
            {
                return;
            }

            // Ensure all ancestors are expanded.
            var roots = this.rootsProvider.Invoke();
            if (TryFindNode(roots, id, out var path))
            {
                for (var i = 0; i < path.Count - 1; i++)
                {
                    var parentId = path[i].GameObject != null
                        ? path[i].GameObject.GetInstanceID()
                        : path[i].Scene.handle;
                    if (this.expandedSet.Add(parentId))
                    {
                        this.state.ExpandedIDs.Add(parentId);
                    }
                }
            }
            this.rowsDirty = true;
            this.EnsureRows();

            var idx = this.visibleOrder.IndexOf(id);
            if (idx < 0)
            {
                return;
            }
            var rowY = idx * RowHeight;
            this.state.ScrollPos = new Vector2(this.state.ScrollPos.x, Mathf.Max(0f, rowY - RowHeight));
        }

        /// <summary>Replaces the selection set and updates the active id.</summary>
        public void SetSelection(IReadOnlyList<int> ids, int activeId)
        {
            this.state.SelectedIDs.Clear();
            this.selectedSet.Clear();
            if (ids != null)
            {
                foreach (var id in ids)
                {
                    if (this.selectedSet.Add(id))
                    {
                        this.state.SelectedIDs.Add(id);
                    }
                }
            }
            this.state.LastClickedID = activeId;
        }

        /// <summary>
        /// Expand or collapse <paramref name="row"/> together with every descendant
        /// it knows about. Mirrors Unity Hierarchy's Alt+click foldout behaviour.
        /// </summary>
        private void SetExpandedRecursive(Row row, bool expand)
        {
            if (row.Node == null)
            {
                return;
            }
            this.SetExpandedRecursiveNode(row.Node, expand);
            this.rowsDirty = true;
            this.ExpandedChanged?.Invoke();
        }

        private void SetExpandedRecursiveNode(HierarchyNode node, bool expand)
        {
            if (node == null)
            {
                return;
            }
            var id = ResolveId(node);
            if (id != InvalidId && node.Kind != NodeKind.Scene)
            {
                if (expand)
                {
                    if (this.expandedSet.Add(id))
                    {
                        this.state.ExpandedIDs.Add(id);
                    }
                }
                else
                {
                    if (this.expandedSet.Remove(id))
                    {
                        this.state.ExpandedIDs.Remove(id);
                    }
                }
            }
            if (node.Children == null)
            {
                return;
            }
            foreach (var child in node.Children)
            {
                this.SetExpandedRecursiveNode(child, expand);
            }
        }

        /// <summary>Expand the row identified by <paramref name="id"/> if currently collapsed.</summary>
        public void SetExpanded(int id, bool expand)
        {
            if (id == InvalidId)
            {
                return;
            }
            if (expand)
            {
                if (this.expandedSet.Add(id))
                {
                    this.state.ExpandedIDs.Add(id);
                    this.rowsDirty = true;
                    this.ExpandedChanged?.Invoke();
                }
            }
            else
            {
                if (this.expandedSet.Remove(id))
                {
                    this.state.ExpandedIDs.Remove(id);
                    this.rowsDirty = true;
                    this.ExpandedChanged?.Invoke();
                }
            }
        }

        /// <summary>Toggle expanded state for <paramref name="id"/>.</summary>
        public void ToggleExpanded(int id)
        {
            if (this.expandedSet.Contains(id))
            {
                this.expandedSet.Remove(id);
                this.state.ExpandedIDs.Remove(id);
            }
            else if (this.expandedSet.Add(id))
            {
                this.state.ExpandedIDs.Add(id);
            }
            this.rowsDirty = true;
            this.ExpandedChanged?.Invoke();
        }

        private void EnsureRows()
        {
            if (!this.rowsDirty)
            {
                return;
            }
            this.RebuildRows();
            this.rowsDirty = false;
            this.lastBuildFrame++;
        }

        private void RebuildRows()
        {
            this.visibleRows.Clear();
            this.visibleOrder.Clear();

            var roots = this.rootsProvider.Invoke();
            if (roots == null)
            {
                return;
            }

            foreach (var root in roots)
            {
                this.AppendRowsRecursive(root, 0);
            }
        }

        private void AppendRowsRecursive(HierarchyNode node, int depth)
        {
            if (node == null)
            {
                return;
            }

            var id = ResolveId(node);
            var hasChildren = node.Children != null && node.Children.Count > 0;
            this.visibleRows.Add(new Row(id, depth, node, hasChildren));
            if (id != InvalidId)
            {
                this.visibleOrder.Add(id);
            }

            if (!hasChildren)
            {
                return;
            }

            // Scene rows are always considered expanded (Unity behaviour).
            var isExpanded = node.Kind == NodeKind.Scene || this.expandedSet.Contains(id);
            if (!isExpanded)
            {
                return;
            }
            foreach (var child in node.Children)
            {
                this.AppendRowsRecursive(child, depth + 1);
            }
        }

        private static int ResolveId(HierarchyNode node)
        {
            if (node.GameObject != null)
            {
                return node.GameObject.GetInstanceID();
            }
            if (node.Kind == NodeKind.Scene && node.Scene.IsValid())
            {
                return node.Scene.handle;
            }
            return InvalidId;
        }

        private void HandleKeyboard()
        {
            var evt = Event.current;
            if (evt.type != EventType.KeyDown || this.renameOverlay.IsRenaming)
            {
                return;
            }

            // Left / Right collapses / expands the active row when foldable.
            if (evt.keyCode == KeyCode.LeftArrow || evt.keyCode == KeyCode.RightArrow)
            {
                var activeRow = this.FindRowById(this.state.LastClickedID);
                if (activeRow.Id != InvalidId && activeRow.HasChildren)
                {
                    var expand = evt.keyCode == KeyCode.RightArrow;
                    var isExpanded = this.expandedSet.Contains(activeRow.Id);
                    if (expand != isExpanded)
                    {
                        this.ToggleExpanded(activeRow.Id);
                    }
                    evt.Use();
                    return;
                }
            }

            var rowsPerPage = Mathf.Max(1, Mathf.FloorToInt(Screen.height / RowHeight));
            var nextId = ListKeyboardNavigator.HandleKey(evt, this.visibleOrder, this.state.LastClickedID, rowsPerPage);
            if (nextId == null)
            {
                return;
            }

            var mod = ResolveModifier(evt);
            var (newSel, newActive, newAnchor) = SelectionAlgorithm.ComputeNewSelection(
                this.visibleOrder,
                this.state.SelectedIDs,
                this.state.LastClickedID,
                this.state.LastClickedID,
                nextId.Value,
                mod,
                usingArrowKeys: true);
            this.ApplySelection(newSel, newActive, newAnchor);
            evt.Use();
        }

        private static SelectionAlgorithm.Modifier ResolveModifier(Event evt)
        {
            var action = evt.command || evt.control;
            if (evt.shift && action)
            {
                return SelectionAlgorithm.Modifier.ShiftAction;
            }
            if (evt.shift)
            {
                return SelectionAlgorithm.Modifier.Shift;
            }
            if (action)
            {
                return SelectionAlgorithm.Modifier.Action;
            }
            return SelectionAlgorithm.Modifier.None;
        }

        private void ApplySelection(int[] newSel, int newActive, int newAnchor)
        {
            this.state.SelectedIDs.Clear();
            this.selectedSet.Clear();
            foreach (var id in newSel)
            {
                if (this.selectedSet.Add(id))
                {
                    this.state.SelectedIDs.Add(id);
                }
            }
            this.state.LastClickedID = newActive;
            _ = newAnchor;
            this.SelectionChanged?.Invoke();
        }

        private void DrawRows(Rect rect)
        {
            // 1) Paint the viewport background BEFORE the scroll view so empty areas
            // adopt the UE5 dark color.
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, OriginalHierarchyStyles.BackgroundDark);
            }

            var totalHeight = this.visibleRows.Count * RowHeight;
            var contentRect = new Rect(0, 0, rect.width - 16f, totalHeight);
            this.state.ScrollPos = GUI.BeginScrollView(rect, this.state.ScrollPos, contentRect);

            // Update hover row for repaint-time tinting.
            this.hoveredRowId = InvalidId;
            if (Event.current.type == EventType.MouseMove || Event.current.type == EventType.Repaint)
            {
                var mouse = Event.current.mousePosition;
                var hoverIdx = Mathf.FloorToInt(mouse.y / RowHeight);
                if (hoverIdx >= 0 && hoverIdx < this.visibleRows.Count)
                {
                    this.hoveredRowId = this.visibleRows[hoverIdx].Id;
                }
            }

            var firstVisible = Mathf.Max(0, Mathf.FloorToInt(this.state.ScrollPos.y / RowHeight));
            var lastVisible = Mathf.Min(this.visibleRows.Count - 1,
                Mathf.CeilToInt((this.state.ScrollPos.y + rect.height) / RowHeight));

            for (var i = firstVisible; i <= lastVisible; i++)
            {
                var row = this.visibleRows[i];
                var rowRect = new Rect(0, i * RowHeight, contentRect.width, RowHeight);
                this.DrawRow(rowRect, row);
            }

            // Empty area: left-click clears selection, right-click opens a
            // "no selection" context menu (Unity Hierarchy parity). Drops onto
            // the empty area are accepted as root-level instantiations so the
            // user can drag a Prefab/Model/Scene from the Project window without
            // hitting a specific row.
            var emptyArea = new Rect(0, totalHeight, contentRect.width, Mathf.Max(0, rect.height - totalHeight));
            var evtScroll = Event.current;
            if (evtScroll.type == EventType.MouseDown && emptyArea.Contains(evtScroll.mousePosition))
            {
                if (evtScroll.button == 0)
                {
                    this.ApplySelection(Array.Empty<int>(), InvalidId, InvalidId);
                    evtScroll.Use();
                }
                else if (evtScroll.button == 1)
                {
                    this.ApplySelection(Array.Empty<int>(), InvalidId, InvalidId);
                    this.ContextClicked?.Invoke(InvalidId);
                    evtScroll.Use();
                }
            }
            else if (this.dragAndDrop != null && emptyArea.Contains(evtScroll.mousePosition))
            {
                switch (evtScroll.type)
                {
                    case EventType.DragUpdated:
                        // Allow drops onto empty space (Project → Hierarchy root).
                        if (DragAndDrop.GetGenericData("IsuzuTools/OriginalHierarchy/Source") == null
                            && DragAndDrop.paths != null && DragAndDrop.paths.Length > 0)
                        {
                            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                            evtScroll.Use();
                        }
                        break;
                    case EventType.DragPerform:
                        this.dragAndDrop.PerformDropAtRoot();
                        evtScroll.Use();
                        break;
                }
            }

            // Render the inline rename overlay before closing the scroll view
            // so the TextField rect matches the scrolled row coordinates.
            this.HandleRenameOverlayFinish();

            // Drop-between insertion line (Unity Hierarchy parity — uses the
            // built-in "TV Insertion" GUIStyle, same as TreeViewGUI.cs:313).
            this.DrawDropInsertionMarker(contentRect.width);

            GUI.EndScrollView();
        }

        private void DrawDropInsertionMarker(float contentWidth)
        {
            if (this.dragAndDrop == null || !this.dragAndDrop.HasInsertionMarker)
            {
                return;
            }
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            var style = OriginalHierarchyStyles.InsertionMarker;
            var lineHeight = style.fixedHeight > 0 ? style.fixedHeight : 2f;
            var xPos = this.dragAndDrop.InsertionMarkerIndent;
            var yPos = this.dragAndDrop.InsertionMarkerY - lineHeight * 0.5f;
            var rect = new Rect(xPos, yPos, Mathf.Max(0f, contentWidth - xPos), lineHeight);
            style.Draw(rect, false, false, false, false);
        }

        private void DrawRow(Rect rowRect, Row row)
        {
            var evt = Event.current;
            var isSelected = this.selectedSet.Contains(row.Id);
            var isHovered = this.hoveredRowId == row.Id && !isSelected;
            var isCut = this.cutSet.Contains(row.Id);
            var indent = OriginalHierarchyStyles.IndentBase + (row.Depth * IndentWidth);
            var go = row.Node.GameObject;
            var isScene = row.Node.Kind == NodeKind.Scene;

            // ---- Background (selection / hover / scene-header) ----
            if (evt.type == EventType.Repaint)
            {
                if (isSelected)
                {
                    EditorGUI.DrawRect(rowRect, OriginalHierarchyStyles.Selection);
                }
                else if (isScene)
                {
                    EditorGUI.DrawRect(rowRect, OriginalHierarchyStyles.BackgroundHeader);
                }
                else if (isHovered)
                {
                    EditorGUI.DrawRect(rowRect, OriginalHierarchyStyles.Hover);
                }
            }

            // ---- [Eye column] visibility toggle ----
            var eyeRect = new Rect(rowRect.x, rowRect.y, EyeColumnWidth, rowRect.height);
            if (!isScene && go != null && evt.type == EventType.Repaint)
            {
                var isVisible = !SceneVisibilityManager.instance.IsHidden(go, false);
                var eyeIcon = isVisible
                    ? (Texture2D)EditorGUIUtility.IconContent("scenevis_visible_hover").image
                    : (Texture2D)EditorGUIUtility.IconContent("scenevis_hidden_hover").image;
                if (eyeIcon != null)
                {
                    var iconSize = 13f;
                    var ir = new Rect(eyeRect.x + (eyeRect.width - iconSize) * 0.5f,
                        eyeRect.y + (eyeRect.height - iconSize) * 0.5f, iconSize, iconSize);
                    var prevColor = GUI.color;
                    GUI.color = isVisible
                        ? (isHovered || isSelected ? OriginalHierarchyStyles.ForegroundIconHover : OriginalHierarchyStyles.ForegroundIcon)
                        : OriginalHierarchyStyles.ForegroundIconHover;
                    GUI.DrawTexture(ir, eyeIcon, ScaleMode.ScaleToFit, true, 0f);
                    GUI.color = prevColor;
                }
            }
            if (!isScene && go != null && evt.type == EventType.MouseDown && evt.button == 0
                && eyeRect.Contains(evt.mousePosition))
            {
                var hidden = SceneVisibilityManager.instance.IsHidden(go, false);
                if (hidden)
                {
                    SceneVisibilityManager.instance.Show(go, evt.alt);
                }
                else
                {
                    SceneVisibilityManager.instance.Hide(go, evt.alt);
                }
                evt.Use();
                return;
            }

            // ---- [Name column] chevron + icon + label ----
            var nameColumnX = rowRect.x + EyeColumnWidth;
            var typeColumnX = rowRect.xMax - TypeColumnWidth;
            var nameWidth = Mathf.Max(40f, typeColumnX - nameColumnX);

            // Chevron (foldout) — only if the row has children and is not a scene header
            var chevronRect = new Rect(nameColumnX + indent, rowRect.y, FoldoutWidth, rowRect.height);
            if (row.HasChildren && !isScene)
            {
                var isExpanded = this.expandedSet.Contains(row.Id);
                // Alt-click toggles the entire descendant tree (Unity Hierarchy parity).
                // We intercept MouseDown before GUI.Toggle so that the alt branch can
                // recursively expand/collapse without the toggle eating the event first.
                if (evt.type == EventType.MouseDown && evt.button == 0 && evt.alt
                    && chevronRect.Contains(evt.mousePosition))
                {
                    var nextExpanded = !isExpanded;
                    this.SetExpandedRecursive(row, nextExpanded);
                    evt.Use();
                }
                else
                {
                    EditorGUI.BeginChangeCheck();
                    var next = GUI.Toggle(chevronRect, isExpanded, GUIContent.none, EditorStyles.foldout);
                    if (EditorGUI.EndChangeCheck() && next != isExpanded)
                    {
                        this.ToggleExpanded(row.Id);
                    }
                }
            }
            else if (isScene && evt.type == EventType.Repaint)
            {
                // Scene rows still draw a down-chevron glyph as a visual hint (always-expanded).
                EditorStyles.foldout.Draw(chevronRect, GUIContent.none, false, false, true, false);
            }

            // Icon — colored by component type (UE5 outliner accent palette)
            var iconRect = new Rect(chevronRect.xMax + IconPadding, rowRect.y + (rowRect.height - IconWidth) * 0.5f,
                IconWidth, IconWidth);
            if (evt.type == EventType.Repaint)
            {
                var iconTex = isScene
                    ? (Texture2D)EditorGUIUtility.IconContent("SceneAsset Icon").image
                    : OriginalHierarchyStyles.GetIconForGameObject(go);
                if (iconTex != null)
                {
                    var prevColor = GUI.color;
                    // Render the icon at its native colour — no UE5 accent tint
                    // — so Unity-shipped component icons (Light bulb / Audio
                    // speaker / Prefab cube etc.) look the same as in the
                    // standard Hierarchy. Only the dim states (cut / unloaded
                    // / inactive) reduce the alpha (matches
                    // GameObjectTreeViewGUI.cs:763-764: Color(1, 1, 1, 0.5)).
                    var dim = isCut
                        || (isScene && row.Node.Scene.IsValid() && !row.Node.Scene.isLoaded)
                        || (!isScene && go != null && !go.activeInHierarchy);
                    GUI.color = dim ? new Color(1f, 1f, 1f, 0.5f) : Color.white;
                    GUI.DrawTexture(iconRect, iconTex, ScaleMode.ScaleToFit, true, 0f);
                    GUI.color = prevColor;
                }
            }

            // Label
            var labelX = iconRect.xMax + IconPadding;
            var labelRect = new Rect(labelX, rowRect.y, Mathf.Max(20f, typeColumnX - labelX - 4f), rowRect.height);
            if (row.Id == this.RenamingInstanceId)
            {
                // Update the rename overlay rect on every frame (including layout)
                // so the inline TextField receives a valid hitbox immediately.
                // Shrink the rect to match the 18 px caret + remove the label
                // padding so the TextField sits vertically centred inside the
                // 22 px row (otherwise EditorStyles.textField overflows upward
                // due to its default 4 px top padding).
                const float fieldHeight = 18f;
                var renameRect = new Rect(
                    labelRect.x - 2f,
                    labelRect.y + (labelRect.height - fieldHeight) * 0.5f,
                    labelRect.width + 2f,
                    fieldHeight);
                this.renameOverlay.EditFieldRect = renameRect;
            }
            else if (evt.type == EventType.Repaint)
            {
                var label = row.Node.Name ?? string.Empty;
                var prevColor = GUI.color;
                if (isCut)
                {
                    GUI.color = new Color(prevColor.r, prevColor.g, prevColor.b, prevColor.a * 0.5f);
                }
                var sceneUnloaded = isScene && row.Node.Scene.IsValid() && !row.Node.Scene.isLoaded;
                var style = isScene
                    ? (sceneUnloaded ? OriginalHierarchyStyles.RowLabelDim : OriginalHierarchyStyles.RowLabelSelected)
                    : (isSelected ? OriginalHierarchyStyles.RowLabelSelected : OriginalHierarchyStyles.RowLabel);
                if (!isScene && go != null && !go.activeInHierarchy)
                {
                    style = OriginalHierarchyStyles.RowLabelDim;
                }
                // Pass on=false / hasKeyboardFocus=false so GUIStyle.Draw never
                // pulls Unity's built-in selection-blue tint from onNormal /
                // onFocused. Row colour is entirely driven by the explicit
                // style chosen above.
                style.Draw(labelRect, label, false, false, false, false);
                GUI.color = prevColor;
            }

            // ---- [Type column] component label ----
            var typeRect = new Rect(typeColumnX, rowRect.y, TypeColumnWidth, rowRect.height);
            if (evt.type == EventType.Repaint)
            {
                var typeText = isScene ? "Scene" : OriginalHierarchyStyles.GetTypeLabel(go);
                var dimType = (!isScene && go != null && !go.activeInHierarchy)
                    || (isScene && row.Node.Scene.IsValid() && !row.Node.Scene.isLoaded);
                if (dimType)
                {
                    var prev = GUI.color;
                    GUI.color = new Color(prev.r, prev.g, prev.b, prev.a * 0.5f);
                    OriginalHierarchyStyles.TypeLabel.Draw(typeRect, typeText, false, false, false, false);
                    GUI.color = prev;
                }
                else
                {
                    OriginalHierarchyStyles.TypeLabel.Draw(typeRect, typeText, false, false, false, false);
                }
            }

            // ---- Drag-and-drop hand-off ----
            if (this.dragAndDrop != null && row.Id != InvalidId)
            {
                var canBeParent = go != null;
                this.dragAndDrop.HandleRowEvent(rowRect, row.Id, canBeParent, go);
            }

            // ---- Click handling ----
            if (evt.type == EventType.MouseDown && rowRect.Contains(evt.mousePosition))
            {
                if (evt.button == 0)
                {
                    if (evt.clickCount == 2)
                    {
                        this.DoubleClicked?.Invoke(row.Id);
                        this.lastClickedRowForRename = InvalidId;
                    }
                    else
                    {
                        // Slow-double-click rename detection (Unity Hierarchy parity):
                        // if the same row is clicked again after the slow-click window,
                        // open the inline rename overlay instead of selecting again.
                        var now = EditorApplication.timeSinceStartup;
                        var alreadySelected = isSelected && this.state.SelectedIDs.Count == 1;
                        var slowRepeatClick = alreadySelected
                            && this.lastClickedRowForRename == row.Id
                            && now - this.lastClickedRowTime >= SlowClickRenameMinDelay
                            && now - this.lastClickedRowTime <= SlowClickRenameMaxDelay
                            && labelRect.Contains(evt.mousePosition);
                        if (slowRepeatClick && !isScene)
                        {
                            this.BeginRename(row.Id);
                        }
                        else
                        {
                            this.ProcessRowClick(row, evt);
                        }
                        this.lastClickedRowForRename = row.Id;
                        this.lastClickedRowTime = now;
                    }
                    evt.Use();
                }
                else if (evt.button == 1)
                {
                    if (!isSelected)
                    {
                        this.ApplySelection(new[] { row.Id }, row.Id, row.Id);
                    }
                    this.ContextClicked?.Invoke(row.Id);
                    evt.Use();
                }
                else if (evt.button == 2 && !isScene && go != null)
                {
                    // Middle-click toggles SetActive on the clicked row. When
                    // the row is part of the current selection, the toggle is
                    // applied to every selected GameObject so users can flip
                    // a multi-selection in one click.
                    this.ToggleActiveByMiddleClick(row.Id, isSelected);
                    evt.Use();
                }
            }
        }

        private void ToggleActiveByMiddleClick(int rowId, bool isRowInSelection)
        {
            var targets = new List<GameObject>();
            if (isRowInSelection && this.state.SelectedIDs.Count > 0)
            {
                foreach (var id in this.state.SelectedIDs)
                {
                    if (EditorUtility.InstanceIDToObject(id) is GameObject g)
                    {
                        targets.Add(g);
                    }
                }
            }
            else if (EditorUtility.InstanceIDToObject(rowId) is GameObject g)
            {
                targets.Add(g);
            }
            if (targets.Count == 0)
            {
                return;
            }
            var nextActive = !targets[0].activeSelf;
            Undo.RecordObjects(targets.ToArray(), "Toggle Active");
            foreach (var go in targets)
            {
                go.SetActive(nextActive);
                if (go.scene.IsValid())
                {
                    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
                }
            }
        }

        private void ProcessRowClick(Row row, Event evt)
        {
            var mod = ResolveModifier(evt);
            var (newSel, newActive, newAnchor) = SelectionAlgorithm.ComputeNewSelection(
                this.visibleOrder,
                this.state.SelectedIDs,
                this.state.LastClickedID,
                this.state.LastClickedID,
                row.Id,
                mod,
                usingArrowKeys: false);
            this.ApplySelection(newSel, newActive, newAnchor);
        }

        private void HandleRenameOverlayFinish()
        {
            if (!this.renameOverlay.IsRenaming)
            {
                return;
            }

            var stillRenaming = this.renameOverlay.OnGUI(OriginalHierarchyStyles.InlineRenameField);
            if (stillRenaming)
            {
                return;
            }

            var id = this.renameOverlay.UserData;
            var accepted = this.renameOverlay.UserAcceptedRename;
            var newName = this.renameOverlay.Name;

            if (this.renameAdapter.RenameEnded(id, newName, accepted))
            {
                this.RenameCommitted?.Invoke(id, newName);
            }
            this.renameOverlay.Clear();
        }

        private Row FindRowById(int id)
        {
            foreach (var row in this.visibleRows)
            {
                if (row.Id == id)
                {
                    return row;
                }
            }
            return default;
        }

        private static bool TryFindNode(IReadOnlyList<HierarchyNode> roots, int id, out List<HierarchyNode> path)
        {
            path = new List<HierarchyNode>();
            if (roots == null)
            {
                return false;
            }
            foreach (var root in roots)
            {
                if (Walk(root, id, path))
                {
                    return true;
                }
            }
            path = null;
            return false;
        }

        private static bool Walk(HierarchyNode node, int id, List<HierarchyNode> path)
        {
            if (node == null)
            {
                return false;
            }
            path.Add(node);
            if (node.GameObject != null && node.GameObject.GetInstanceID() == id)
            {
                return true;
            }
            if (node.Kind == NodeKind.Scene && node.Scene.IsValid() && node.Scene.handle == id)
            {
                return true;
            }
            foreach (var child in node.Children)
            {
                if (Walk(child, id, path))
                {
                    return true;
                }
            }
            path.RemoveAt(path.Count - 1);
            return false;
        }

        /// <summary>Lightweight visible-row record.</summary>
        private readonly struct Row
        {
            public readonly int Id;
            public readonly int Depth;
            public readonly HierarchyNode Node;
            public readonly bool HasChildren;

            public Row(int id, int depth, HierarchyNode node, bool hasChildren)
            {
                this.Id = id;
                this.Depth = depth;
                this.Node = node;
                this.HasChildren = hasChildren;
            }
        }
    }
}
