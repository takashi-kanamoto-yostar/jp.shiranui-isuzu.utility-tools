using System.Collections.Generic;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// IMGUI editor window that hosts the Original Hierarchy view. Composed of an
    /// in-process toolbar, an <see cref="HierarchyTreeView"/>, and a thin status
    /// strip. Owns one instance of every collaborator and tears them down
    /// symmetrically in <see cref="OnDisable"/>.
    /// </summary>
    internal sealed class OriginalHierarchyWindow : EditorWindow, IHasCustomMenu
    {
        private const string WindowTitle = "Original Hierarchy";
        private const float StatusBarHeight = 18f;
        private const float ColumnHeaderHeight = OriginalHierarchyStyles.ColumnHeaderHeight;
        private const float MinWindowWidth = 320f;
        private const float MinWindowHeight = 200f;

        private static readonly List<OriginalHierarchyWindow> Instances = new();

        [SerializeField] private HierarchyTreeViewState treeViewState = new();
        [SerializeField] private bool isLocked;

        private HierarchyStageBridge stageBridge;
        private HierarchyDatabase database;
        private HierarchyTreeView treeView;
        private OriginalHierarchyToolbar toolbar;
        private HierarchyFilterEngine filter;
        private HierarchyVisibilityController visibility;
        private HierarchySelectionSync selectionSync;
        private HierarchyDragAndDrop dragDrop;
        private HierarchyContextMenu contextMenu;
        private OriginalHierarchyShortcutContext shortcutContext;

        private IReadOnlyList<HierarchyNode> displayedRoots = new List<HierarchyNode>();
        private string unsavedSceneSignature = string.Empty;
        private string statusText = "0 items";

        /// <summary>True while inline rename is active (gates Shortcut Manager).</summary>
        public bool IsRenaming => this.treeView != null && this.treeView.IsRenaming;

        /// <summary>The currently selected GameObject instance ids.</summary>
        public IReadOnlyList<int> SelectedInstanceIDs => this.treeViewState.SelectedIDs;

        /// <summary>Opens (or focuses) the Original Hierarchy window.</summary>
        [MenuItem("Window/Isuzu Utility Tools/Original Hierarchy", false, 101)]
        public static void Open()
        {
            var window = GetWindow<OriginalHierarchyWindow>(WindowTitle);
            window.Show();
        }

        /// <summary>Notifies every open window to ping <paramref name="target"/>.</summary>
        public static void PingOpenWindows(Object target)
        {
            if (target == null)
            {
                return;
            }
            foreach (var window in Instances)
            {
                window?.PingObject(target);
            }
        }

        private void OnEnable()
        {
            if (!Instances.Contains(this))
            {
                Instances.Add(this);
            }

            this.titleContent = new GUIContent(WindowTitle);
            this.minSize = new Vector2(MinWindowWidth, MinWindowHeight);
            this.wantsMouseMove = true;
            this.treeViewState ??= new HierarchyTreeViewState();

            this.stageBridge = new HierarchyStageBridge();
            this.stageBridge.OnEnable();
            this.stageBridge.StageChanged += this.OnStageChanged;

            this.database = new HierarchyDatabase(this.stageBridge);
            this.database.Changed += this.OnDatabaseChanged;

            this.filter = new HierarchyFilterEngine();
            this.filter.SetQuery(this.treeViewState.SearchString);

            this.visibility = new HierarchyVisibilityController();
            this.visibility.VisibilityChanged += this.OnVisibilityChanged;
            this.visibility.Initialize();

            this.treeView = new HierarchyTreeView(this.treeViewState, () => this.displayedRoots);
            this.treeView.SelectionChanged += this.OnTreeSelectionChanged;
            this.treeView.DoubleClicked += this.OnTreeDoubleClicked;
            this.treeView.ContextClicked += this.OnContextClicked;

            this.toolbar = new OriginalHierarchyToolbar();
            this.toolbar.SearchChanged += this.OnSearchChanged;
            this.toolbar.CreateEmptyClicked += this.OnCreateEmptyClicked;
            this.toolbar.CreateFolderClicked += this.OnCreateFolderClicked;
            this.toolbar.RefreshClicked += this.RequestRefresh;

            this.selectionSync = new HierarchySelectionSync(
                () => this.treeViewState.SelectedIDs,
                () => this.treeViewState.LastClickedID,
                this.OnExternalSelectionChanged);
            this.selectionSync.Locked = this.isLocked;
            this.selectionSync.Initialize();

            this.dragDrop = new HierarchyDragAndDrop(this.treeView);
            this.dragDrop.Initialize();
            this.treeView.SetDragAndDrop(this.dragDrop);

            this.contextMenu = new HierarchyContextMenu(this);

            this.shortcutContext = new OriginalHierarchyShortcutContext(this);
            ShortcutManager.RegisterContext(this.shortcutContext);

            EditorApplication.update += this.OnEditorUpdate;
            this.unsavedSceneSignature = BuildUnsavedSceneSignature();

            this.database.Initialize();
        }

        private void OnDisable()
        {
            EditorApplication.update -= this.OnEditorUpdate;

            if (this.shortcutContext != null)
            {
                ShortcutManager.UnregisterContext(this.shortcutContext);
                this.shortcutContext = null;
            }

            if (this.toolbar != null)
            {
                this.toolbar.SearchChanged -= this.OnSearchChanged;
                this.toolbar.CreateEmptyClicked -= this.OnCreateEmptyClicked;
                this.toolbar.CreateFolderClicked -= this.OnCreateFolderClicked;
                this.toolbar.RefreshClicked -= this.RequestRefresh;
                this.toolbar = null;
            }

            if (this.treeView != null)
            {
                this.treeView.SelectionChanged -= this.OnTreeSelectionChanged;
                this.treeView.DoubleClicked -= this.OnTreeDoubleClicked;
                this.treeView.ContextClicked -= this.OnContextClicked;
                this.treeView = null;
            }

            this.dragDrop?.Dispose();
            this.dragDrop = null;

            this.selectionSync?.Dispose();
            this.selectionSync = null;

            if (this.visibility != null)
            {
                this.visibility.VisibilityChanged -= this.OnVisibilityChanged;
                this.visibility.Dispose();
                this.visibility = null;
            }

            if (this.database != null)
            {
                this.database.Changed -= this.OnDatabaseChanged;
                this.database.Dispose();
                this.database = null;
            }

            if (this.stageBridge != null)
            {
                this.stageBridge.StageChanged -= this.OnStageChanged;
                this.stageBridge.OnDisable();
                this.stageBridge = null;
            }

            this.contextMenu = null;
            Instances.Remove(this);

            OriginalHierarchySettings.Save();
        }

        private void OnDestroy()
        {
            OriginalHierarchySettings.Save();
        }

        public void AddItemsToMenu(GenericMenu menu)
        {
            menu.AddItem(new GUIContent("Lock"), this.isLocked, () => this.SetLocked(!this.isLocked));
        }

        private void ShowButton(Rect rect)
        {
            var next = GUI.Toggle(rect, this.isLocked, GUIContent.none, "IN LockButton");
            if (next != this.isLocked)
            {
                this.SetLocked(next);
            }
        }

        private void OnGUI()
        {
            // 0) Repaint window-wide background once per frame so empty space takes the UE5 tone.
            var fullRect = new Rect(0, 0, this.position.width, this.position.height);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(fullRect, OriginalHierarchyStyles.BackgroundDark);
            }

            // Repaint on MouseMove so hover highlight tracks the cursor.
            if (Event.current.type == EventType.MouseMove)
            {
                this.Repaint();
            }

            // 1) ExecuteCommand / ValidateCommand — intercept first so command-key
            // events do not bubble into the controls below.
            HierarchyExecuteCommands.Handle(Event.current, this);

            // 2) Toolbar
            var toolbarRect = new Rect(0, 0, this.position.width, this.toolbar.Height);
            this.toolbar.Draw(toolbarRect, this.treeViewState.SearchString);

            // 3) Column header (UE5 outliner reference: eye / label / type)
            var columnHeaderRect = new Rect(0, toolbarRect.yMax, this.position.width, ColumnHeaderHeight);
            this.DrawColumnHeader(columnHeaderRect);

            // 4) TreeView
            var treeRect = new Rect(0, columnHeaderRect.yMax,
                this.position.width,
                this.position.height - toolbarRect.height - ColumnHeaderHeight - StatusBarHeight);
            this.treeView?.OnGUI(treeRect);

            // 5) Status bar
            var statusRect = new Rect(0, treeRect.yMax, this.position.width, StatusBarHeight);
            this.DrawStatusBar(statusRect);
        }

        private void DrawColumnHeader(Rect rect)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }
            EditorGUI.DrawRect(rect, OriginalHierarchyStyles.BackgroundHeader);
            var bottomBorder = new Rect(rect.x, rect.yMax - 1f, rect.width, 1f);
            EditorGUI.DrawRect(bottomBorder, OriginalHierarchyStyles.BorderWeak);

            // Eye column header (icon centred in 28px)
            var eyeRect = new Rect(rect.x, rect.y, OriginalHierarchyStyles.EyeColumnWidth, rect.height);
            var eyeIcon = EditorGUIUtility.IconContent("scenevis_visible_hover").image as Texture2D;
            if (eyeIcon != null)
            {
                var iconSize = 13f;
                var ir = new Rect(eyeRect.x + (eyeRect.width - iconSize) * 0.5f,
                    eyeRect.y + (eyeRect.height - iconSize) * 0.5f, iconSize, iconSize);
                var prevColor = GUI.color;
                GUI.color = OriginalHierarchyStyles.ForegroundIcon;
                GUI.DrawTexture(ir, eyeIcon, ScaleMode.ScaleToFit, true, 0f);
                GUI.color = prevColor;
            }

            // Label column
            var labelRect = new Rect(eyeRect.xMax, rect.y,
                rect.width - OriginalHierarchyStyles.EyeColumnWidth - OriginalHierarchyStyles.TypeColumnWidth,
                rect.height);
            OriginalHierarchyStyles.ColumnHeaderLabel.Draw(labelRect, "Label", false, false, false, false);

            // Type column
            var typeRect = new Rect(labelRect.xMax, rect.y, OriginalHierarchyStyles.TypeColumnWidth, rect.height);
            OriginalHierarchyStyles.ColumnHeaderLabel.Draw(typeRect, "Type", false, false, false, false);

            // Vertical separator between label and type
            var sepRect = new Rect(typeRect.x, rect.y + 4f, 1f, rect.height - 8f);
            EditorGUI.DrawRect(sepRect, OriginalHierarchyStyles.BorderWeak);
        }

        private void DrawStatusBar(Rect rect)
        {
            EditorGUI.DrawRect(rect, OriginalHierarchyStyles.BackgroundHeader);
            var topBorder = new Rect(rect.x, rect.y, rect.width, 1f);
            EditorGUI.DrawRect(topBorder, OriginalHierarchyStyles.BorderStrong);
            var labelRect = new Rect(rect.x + 6f, rect.y, rect.width - 12f, rect.height);
            GUI.Label(labelRect, this.statusText, EditorStyles.miniLabel);
        }

        private void SetLocked(bool value)
        {
            if (this.isLocked == value)
            {
                return;
            }
            this.isLocked = value;
            if (this.selectionSync != null)
            {
                this.selectionSync.Locked = value;
            }
            this.Repaint();
        }

        // -------- Public command surface (called by HierarchyExecuteCommands / Shortcuts) --------

        public void BeginRenameActiveItem()
        {
            var id = this.treeViewState.LastClickedID;
            if (id == 0 || this.treeView == null)
            {
                return;
            }
            this.treeView.BeginRename(id);
        }

        public void FrameActiveItem()
        {
            if (this.treeView == null)
            {
                return;
            }
            this.treeView.FrameId(this.treeViewState.LastClickedID);
            this.Repaint();
        }

        public void ExpandAll()
        {
            this.treeView?.ExpandAll();
            this.Repaint();
        }

        public void CollapseAll()
        {
            this.treeView?.CollapseAll();
            this.Repaint();
        }

        public void SetActiveAsDefaultParent()
        {
            var id = this.treeViewState.LastClickedID;
            if (id == 0)
            {
                return;
            }
            var go = EditorUtility.InstanceIDToObject(id) as GameObject;
            if (go == null || HierarchyPrefabGuard.IsInnerPrefabChild(go))
            {
                return;
            }
            EditorUtility.SetDefaultParentObject(go);
        }

        public void ToggleActiveOnSelection()
        {
            if (this.treeViewState.SelectedIDs.Count == 0)
            {
                return;
            }

            var gos = new List<GameObject>(this.treeViewState.SelectedIDs.Count);
            foreach (var id in this.treeViewState.SelectedIDs)
            {
                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (go != null)
                {
                    gos.Add(go);
                }
            }
            if (gos.Count == 0)
            {
                return;
            }

            var nextActive = !gos[0].activeSelf;
            Undo.RecordObjects(gos.ToArray(), "Toggle Active");
            foreach (var go in gos)
            {
                go.SetActive(nextActive);
                if (go.scene.IsValid())
                {
                    EditorSceneManager.MarkSceneDirty(go.scene);
                }
            }
            this.Repaint();
        }

        public void FocusSearch()
        {
            this.toolbar?.FocusSearch();
            this.Repaint();
        }

        public void DeleteSelection()
        {
            var ids = this.treeViewState.SelectedIDs;
            if (ids.Count == 0)
            {
                return;
            }
            foreach (var id in ids)
            {
                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (go != null && HierarchyPrefabGuard.CanDelete(go))
                {
                    Undo.DestroyObjectImmediate(go);
                }
            }
            this.RequestRefresh();
        }

        public void SelectAllVisible()
        {
            if (this.treeView == null)
            {
                return;
            }
            var visible = this.treeView.VisibleOrder;
            var ids = new int[visible.Count];
            for (var i = 0; i < visible.Count; i++)
            {
                ids[i] = visible[i];
            }
            this.treeView.SetSelection(ids, ids.Length > 0 ? ids[^1] : 0);
            this.selectionSync?.PushFromTreeView();
            this.Repaint();
        }

        public void DeselectAll()
        {
            this.treeView?.SetSelection(System.Array.Empty<int>(), 0);
            this.selectionSync?.PushFromTreeView();
            this.Repaint();
        }

        public void InvertSelection()
        {
            if (this.treeView == null)
            {
                return;
            }
            var visible = this.treeView.VisibleOrder;
            var current = new HashSet<int>(this.treeViewState.SelectedIDs);
            var inverted = new List<int>(visible.Count);
            foreach (var id in visible)
            {
                if (!current.Contains(id))
                {
                    inverted.Add(id);
                }
            }
            this.treeView.SetSelection(inverted, inverted.Count > 0 ? inverted[^1] : 0);
            this.selectionSync?.PushFromTreeView();
            this.Repaint();
        }

        public void SelectChildrenOfSelection()
        {
            if (this.treeView == null)
            {
                return;
            }
            var result = new List<int>();
            foreach (var id in this.treeViewState.SelectedIDs)
            {
                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (go == null)
                {
                    continue;
                }
                AppendDescendants(go.transform, result);
            }
            if (result.Count == 0)
            {
                return;
            }
            this.treeView.SetSelection(result, result[^1]);
            this.selectionSync?.PushFromTreeView();
            this.Repaint();
        }

        public void MarkAsCut(IReadOnlyList<int> ids)
        {
            this.treeView?.MarkCut(ids);
            this.Repaint();
        }

        public void ClearCutState()
        {
            this.treeView?.ClearCut();
            this.Repaint();
        }

        public void ConsumeCutAfterPaste()
        {
            if (this.treeView == null)
            {
                return;
            }
            var cuts = new List<int>(this.treeViewState.CutIDs);
            this.treeView.ClearCut();
            foreach (var id in cuts)
            {
                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (go != null && HierarchyPrefabGuard.CanDelete(go))
                {
                    Undo.DestroyObjectImmediate(go);
                }
            }
            this.RequestRefresh();
        }

        public void RequestRefresh()
        {
            this.database?.Refresh();
        }

        // -------- Internal event handlers --------

        private void OnDatabaseChanged()
        {
            if (this.treeView == null)
            {
                return;
            }
            var roots = this.database.RootNodes;
            this.displayedRoots = this.filter != null
                ? this.filter.Apply(roots)
                : roots;
            this.treeView.Invalidate();
            this.UpdateStatusText();
            this.Repaint();
        }

        private void OnTreeSelectionChanged()
        {
            this.selectionSync?.PushFromTreeView();
            this.Repaint();
        }

        private void OnTreeDoubleClicked(int id)
        {
            var go = EditorUtility.InstanceIDToObject(id) as GameObject;
            if (go != null)
            {
                Selection.activeGameObject = go;
                SceneView.lastActiveSceneView?.FrameSelected();
            }
        }

        private void OnContextClicked(int rowId)
        {
            this.contextMenu?.Show(rowId);
        }

        private void OnSearchChanged(string text)
        {
            this.treeViewState.SearchString = text ?? string.Empty;
            this.filter?.SetQuery(this.treeViewState.SearchString);
            this.OnDatabaseChanged();
        }

        private void OnCreateEmptyClicked()
        {
            var scene = SceneManager.GetActiveScene();
            var go = new GameObject("GameObject");
            Undo.RegisterCreatedObjectUndo(go, "Create Empty");
            if (scene.IsValid() && go.scene != scene)
            {
                Undo.MoveGameObjectToScene(go, scene, "Create Empty");
            }
            if (scene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(scene);
            }
            Selection.activeGameObject = go;
            this.RequestRefresh();
        }

        private void OnCreateFolderClicked()
        {
            var scene = SceneManager.GetActiveScene();
            var header = new GameObject(HierarchyHeaderUtility.EnsureHeaderName("New Header"));
            Undo.RegisterCreatedObjectUndo(header, "Create Header");
            if (scene.IsValid() && header.scene != scene)
            {
                Undo.MoveGameObjectToScene(header, scene, "Create Header");
            }
            if (scene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(scene);
            }
            Selection.activeGameObject = header;
            this.RequestRefresh();
        }

        private void OnExternalSelectionChanged()
        {
            if (this.treeView == null)
            {
                return;
            }
            var external = Selection.instanceIDs;
            this.treeView.SetSelection(external, Selection.activeInstanceID);
            this.Repaint();
        }

        private void OnVisibilityChanged()
        {
            this.treeView?.Invalidate();
            this.UpdateStatusText();
            this.Repaint();
        }

        private void OnStageChanged()
        {
            this.database?.Refresh();
            this.Repaint();
        }

        private void OnEditorUpdate()
        {
            var nextSignature = BuildUnsavedSceneSignature();
            if (nextSignature == this.unsavedSceneSignature)
            {
                return;
            }
            this.unsavedSceneSignature = nextSignature;
            this.Repaint();
        }

        private void PingObject(Object target)
        {
            if (target == null || this.treeView == null)
            {
                return;
            }
            int id;
            if (target is GameObject go)
            {
                id = go.GetInstanceID();
            }
            else if (target is Component component && component.gameObject != null)
            {
                id = component.gameObject.GetInstanceID();
            }
            else
            {
                return;
            }
            this.treeView.FrameId(id);
            this.Repaint();
        }

        private void UpdateStatusText()
        {
            var count = this.treeView?.VisibleOrder?.Count ?? 0;
            this.statusText = this.isLocked ? $"{count} items (locked)" : $"{count} items";
        }

        private static string BuildUnsavedSceneSignature()
        {
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid())
                {
                    continue;
                }
                sb.Append(scene.handle).Append(':').Append(scene.isDirty).Append('|');
            }
            return sb.ToString();
        }

        private static void AppendDescendants(Transform t, List<int> output)
        {
            if (t == null)
            {
                return;
            }
            var count = t.childCount;
            for (var i = 0; i < count; i++)
            {
                var child = t.GetChild(i);
                if (child == null)
                {
                    continue;
                }
                output.Add(child.gameObject.GetInstanceID());
                AppendDescendants(child, output);
            }
        }
    }
}
