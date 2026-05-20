using System.Collections.Generic;
using System.IO;
using System.Linq;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;
using UnityEditor.ShortcutManagement;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal sealed class ProjectBrowserWindow : EditorWindow, IHasCustomMenu
    {
        private const string WindowTitle = "Project Browser";

        private static readonly List<ProjectBrowserWindow> Instances = new();

        [SerializeField] private ViewState transientState = new();

        private readonly NavigationHistory history = new();
        private readonly AssetRenameAdapter renameAdapter = new();
        private ProjectBrowserShortcutContext shortcutContext;

        private TwoPaneSplitView splitView;
        private VisualElement toolbarContainer;
        private VisualElement pathBarContainer;
        private VisualElement filterChipRowContainer;
        private VisualElement statusBarContainer;
        private Label statusLabel;
        private SourcesPanel sourcesPanel;
        private AssetView assetView;
        private FiltersPanel filtersPanel;
        private ProjectBrowserToolbar toolbar;
        private DragAndDropController dragAndDrop;
        private LocalStaticCollection activeCollection;
        [SerializeField] private bool isLocked;
        private bool suppressUnitySelectionSync;
        private bool guiInitialized;

        internal ViewState State => this.transientState;
        internal NavigationHistory History => this.history;
        internal AssetView AssetView => this.assetView;
        internal AssetRenameAdapter RenameAdapter => this.renameAdapter;
        internal SourcesPanel SourcesPanel => this.sourcesPanel;
        internal VisualElement ToolbarContainer => this.toolbarContainer;
        internal VisualElement PathBarContainer => this.pathBarContainer;
        internal VisualElement FilterChipRowContainer => this.filterChipRowContainer;
        internal LocalStaticCollection ActiveCollection => this.activeCollection;
        internal bool IsLocked => this.isLocked;

        internal static ProjectBrowserWindow OpenWindow()
        {
            var window = CreateWindow<ProjectBrowserWindow>(WindowTitle);
            window.titleContent = new GUIContent(WindowTitle, ProjectBrowserStyles.FolderIcon.image);
            window.minSize = new Vector2(560, 320);
            window.Show();
            return window;
        }

        private void OnEnable()
        {
            // タイトルは必ず設定 (GetWindow 経由で開かれた場合も含む)
            this.titleContent = new GUIContent(WindowTitle, ProjectBrowserStyles.FolderIcon.image);
            this.minSize = new Vector2(560, 320);

            if (this.transientState == null)
            {
                this.transientState = ProjectBrowserSettings.Instance.DefaultViewState.Clone();
            }
            else if (this.transientState.SourcesPanelWidth <= 0f)
            {
                // 新規ウィンドウ判定: SerializeField の初期値で SourcesPanelWidth が default ならテンプレートから複製
                this.transientState = ProjectBrowserSettings.Instance.DefaultViewState.Clone();
            }

            this.history.RestoreFrom(this.transientState);

            if (!Instances.Contains(this))
            {
                Instances.Add(this);
            }

            ProjectBrowserSettings.OnSettingsChanged += this.HandleSettingsChanged;
            ProjectBrowserDatabase.OnDataChanged += this.HandleDataChanged;
            Selection.selectionChanged += this.HandleUnitySelectionChanged;

            // Shortcut Manager 統合: コンテキストインスタンスを登録 (focusedWindow == this で active)
            this.shortcutContext = new ProjectBrowserShortcutContext(this);
            ShortcutManager.RegisterContext(this.shortcutContext);
        }

        private void OnDisable()
        {
            if (this.shortcutContext != null)
            {
                ShortcutManager.UnregisterContext(this.shortcutContext);
                this.shortcutContext = null;
            }

            ProjectBrowserSettings.OnSettingsChanged -= this.HandleSettingsChanged;
            ProjectBrowserDatabase.OnDataChanged -= this.HandleDataChanged;
            Selection.selectionChanged -= this.HandleUnitySelectionChanged;

            // 既存仕様: NavigationHistory の永続化を維持
            this.history.SaveTo(this.transientState);

            Instances.Remove(this);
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

        private void SetLocked(bool value)
        {
            if (this.isLocked == value)
            {
                return;
            }

            this.isLocked = value;
            this.toolbar?.Refresh();
            this.RefreshAssetView();
            this.Repaint();
        }

        private void HandleUnitySelectionChanged()
        {
            // FR-1.9: PushSelection が走っている間は再入させない。
            if (IsuzuUtilityTools.Shared.Selection.SelectionSync.IsSuppressed)
            {
                return;
            }

            if (this.suppressUnitySelectionSync || this.isLocked || !this.guiInitialized || this.assetView == null)
            {
                return;
            }

            if (EditorWindow.focusedWindow == this)
            {
                return;
            }

            var selectedObject = Selection.activeObject;
            if (selectedObject == null || !EditorUtility.IsPersistent(selectedObject))
            {
                return;
            }

            var assetPath = AssetDatabase.GetAssetPath(selectedObject);
            if (string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            var selectedGuid = AssetDatabase.AssetPathToGUID(assetPath);
            var folderPath = GetContainingFolderPath(assetPath);
            var folderGuid = AssetDatabase.AssetPathToGUID(folderPath);
            if (string.IsNullOrEmpty(folderGuid))
            {
                return;
            }

            this.suppressUnitySelectionSync = true;
            try
            {
                if (this.activeCollection != null || this.transientState.CurrentFolderGuid != folderGuid)
                {
                    this.NavigateToFolder(folderGuid);
                }

                if (!string.IsNullOrEmpty(selectedGuid) && assetPath != "Assets")
                {
                    this.assetView.SetSelectionByGuid(selectedGuid, false);
                }
            }
            finally
            {
                this.suppressUnitySelectionSync = false;
            }
        }

        internal static void PingOpenWindows(UnityEngine.Object target)
        {
            if (target == null)
            {
                return;
            }

            foreach (var window in Resources.FindObjectsOfTypeAll<ProjectBrowserWindow>())
            {
                window?.PingObject(target);
            }
        }

        private void PingObject(UnityEngine.Object target)
        {
            if (!this.guiInitialized || this.assetView == null || target == null)
            {
                return;
            }

            var assetPath = AssetDatabase.GetAssetPath(target);
            if (string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            if (!this.isLocked)
            {
                var folderPath = GetContainingFolderPath(assetPath);
                var folderGuid = AssetDatabase.AssetPathToGUID(folderPath);
                if (!string.IsNullOrEmpty(folderGuid)
                    && (this.activeCollection != null || this.transientState.CurrentFolderGuid != folderGuid))
                {
                    this.NavigateToFolder(folderGuid);
                }
            }

            if (!this.assetView.PingGuid(guid) && !this.isLocked)
            {
                if (!string.IsNullOrEmpty(this.transientState.SearchText) || this.transientState.ActiveTypeFilters.Count > 0)
                {
                    this.transientState.SearchText = string.Empty;
                    this.transientState.ActiveTypeFilters.Clear();
                    this.RefreshAssetView();
                    this.toolbar?.Refresh();
                    this.filtersPanel?.Refresh();
                    this.assetView.PingGuid(guid);
                }
            }

            this.Repaint();
        }

        private static string GetContainingFolderPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || assetPath == "Assets")
            {
                return "Assets";
            }

            if (AssetDatabase.IsValidFolder(assetPath))
            {
                var parent = Path.GetDirectoryName(assetPath);
                return string.IsNullOrEmpty(parent) ? "Assets" : parent.Replace('\\', '/');
            }

            var folder = Path.GetDirectoryName(assetPath);
            return string.IsNullOrEmpty(folder) ? "Assets" : folder.Replace('\\', '/');
        }

        private void CreateGUI()
        {
            this.rootVisualElement.Clear();
            this.rootVisualElement.AddToClassList("isuzu-project-browser");
            this.rootVisualElement.style.flexGrow = 1;

            var styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(ProjectBrowserStyles.UssPath);
            if (styleSheet != null)
            {
                this.rootVisualElement.styleSheets.Add(styleSheet);
            }

            // Toolbar コンテナ (T10 で中身を埋める)
            this.toolbarContainer = new VisualElement();
            this.toolbarContainer.AddToClassList("isuzu-pb-toolbar");
            this.rootVisualElement.Add(this.toolbarContainer);

            // 中央: 左右分割 (SourcesPanelWidth は ウィンドウ幅の 45% を超えないようクランプ)
            var availableWidth = this.position.width > 0 ? this.position.width : 800f;
            var maxInitial = Mathf.Max(120f, availableWidth * 0.45f);
            var splitWidth = Mathf.Clamp(this.transientState.SourcesPanelWidth, 120f, maxInitial);
            this.splitView = new TwoPaneSplitView(0, splitWidth, TwoPaneSplitViewOrientation.Horizontal);
            this.splitView.style.flexGrow = 1;
            this.splitView.style.minWidth = 0;
            this.rootVisualElement.Add(this.splitView);

            // 左ペイン: SourcesPanel
            this.sourcesPanel = new SourcesPanel(this);
            this.sourcesPanel.AddToClassList("isuzu-pb-sources");
            this.sourcesPanel.style.minWidth = 120;
            this.splitView.Add(this.sourcesPanel);

            // 中央ペイン (Filters カラム + Main): 縦カラム構造
            var rightPane = new VisualElement();
            rightPane.style.flexDirection = FlexDirection.Column;
            rightPane.style.flexGrow = 1;

            this.pathBarContainer = new VisualElement();
            this.pathBarContainer.AddToClassList("isuzu-pb-pathbar");
            rightPane.Add(this.pathBarContainer);

            this.filterChipRowContainer = new VisualElement();
            this.filterChipRowContainer.AddToClassList("isuzu-pb-filter-chip-row");
            this.filterChipRowContainer.style.display = DisplayStyle.None;
            rightPane.Add(this.filterChipRowContainer);

            // Filters カラム + AssetView を横並びで配置 (UE5 風)
            var midSplit = new VisualElement();
            midSplit.style.flexDirection = FlexDirection.Row;
            midSplit.style.flexGrow = 1;
            rightPane.Add(midSplit);

            this.filtersPanel = new FiltersPanel(this);
            this.filtersPanel.style.width = 110;
            this.filtersPanel.style.minWidth = 90;
            this.filtersPanel.style.flexShrink = 0;
            this.filtersPanel.OnFiltersChanged += this.HandleFiltersChanged;
            midSplit.Add(this.filtersPanel);

            this.assetView = new AssetView(this);
            this.assetView.AddToClassList("isuzu-pb-asset-view");
            this.assetView.style.flexGrow = 1;
            this.assetView.style.minWidth = 0;
            midSplit.Add(this.assetView);

            this.splitView.Add(rightPane);

            // StatusBar
            this.statusBarContainer = new VisualElement();
            this.statusBarContainer.AddToClassList("isuzu-pb-statusbar");
            this.statusLabel = new Label("0 items, 0 selected");
            this.statusLabel.AddToClassList("isuzu-pb-statusbar__label");
            this.statusBarContainer.Add(this.statusLabel);
            this.rootVisualElement.Add(this.statusBarContainer);

            // SourcesPanel 幅の永続化
            this.sourcesPanel.RegisterCallback<GeometryChangedEvent>(this.HandleSourcesGeometryChanged);

            // SourcesPanel からのフォルダ選択
            this.sourcesPanel.OnFolderSelected += this.HandleSourceFolderSelected;

            // AssetView 選択変化 → StatusBar 更新
            this.assetView.OnSelectionChanged += this.HandleAssetSelectionChanged;

            // SourcesPanel からのコレクション選択
            this.sourcesPanel.OnCollectionSelected += this.HandleCollectionSelected;

            this.guiInitialized = true;

            // 初期表示
            var initialGuid = string.IsNullOrEmpty(this.history.Current)
                ? AssetDatabase.AssetPathToGUID("Assets")
                : this.history.Current;

            if (string.IsNullOrEmpty(this.history.Current))
            {
                this.history.Initialize(initialGuid);
                this.transientState.CurrentFolderGuid = initialGuid;
            }

            this.RefreshAssetView();
            this.SyncSourcesPanelSelection();

            // Toolbar / D&D 組込 (T10 / T11)
            this.toolbar = new ProjectBrowserToolbar(this);
            this.toolbar.Mount();
            this.toolbar.Refresh();

            this.dragAndDrop = new DragAndDropController(this);
            this.dragAndDrop.AttachToAssetView(this.assetView);
            this.dragAndDrop.AttachToFolderTreeView(this.sourcesPanel.FolderTree, this.rootVisualElement);

            // 狭いウィンドウへの自動適応
            this.rootVisualElement.RegisterCallback<GeometryChangedEvent>(this.HandleRootGeometryChanged);

            // Undo / Redo ショートカット (Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z)
            this.rootVisualElement.RegisterCallback<KeyDownEvent>(this.HandleUndoRedoKey, TrickleDown.TrickleDown);
            this.rootVisualElement.RegisterCallback<KeyDownEvent>(this.HandleProjectCommandKeyDown, TrickleDown.TrickleDown);
            this.rootVisualElement.RegisterCallback<ValidateCommandEvent>(this.HandleValidateCommand, TrickleDown.TrickleDown);
            this.rootVisualElement.RegisterCallback<ExecuteCommandEvent>(this.HandleExecuteCommand, TrickleDown.TrickleDown);
        }

        private void HandleUndoRedoKey(KeyDownEvent evt)
        {
            if (!(evt.ctrlKey || evt.commandKey))
            {
                return;
            }

            if (evt.keyCode == KeyCode.Z && !evt.shiftKey)
            {
                if (ProjectBrowserUndo.PerformUndo())
                {
                    evt.StopPropagation();
                    this.Repaint();
                }
            }
            else if (evt.keyCode == KeyCode.Y || (evt.keyCode == KeyCode.Z && evt.shiftKey))
            {
                if (ProjectBrowserUndo.PerformRedo())
                {
                    evt.StopPropagation();
                    this.Repaint();
                }
            }
        }

        // FR-2.5 / 設計 §4.4: コマンド処理は ProjectBrowserExecuteCommands に一本化する。
        // KeyDown / ValidateCommand / ExecuteCommand のいずれも単一の Handle() メソッドに委譲し、
        // AssetView 側に重複した経路を持たない。
        private void HandleProjectCommandKeyDown(KeyDownEvent evt)
        {
            ProjectBrowserExecuteCommands.Handle(evt, this);
        }

        private void HandleValidateCommand(ValidateCommandEvent evt)
        {
            ProjectBrowserExecuteCommands.Handle(evt, this);
        }

        private void HandleExecuteCommand(ExecuteCommandEvent evt)
        {
            ProjectBrowserExecuteCommands.Handle(evt, this);
        }

        private void HandleRootGeometryChanged(GeometryChangedEvent evt)
        {
            var width = this.rootVisualElement.resolvedStyle.width;
            if (width <= 0f || this.filtersPanel == null)
            {
                return;
            }

            // 幅 480px 未満では Filters カラムを自動的に折りたたむ
            var collapseFilters = width < 480f;
            this.filtersPanel.style.display = collapseFilters ? DisplayStyle.None : DisplayStyle.Flex;

            // SourcesPanel が画面の半分を超えるなら縮める
            if (this.sourcesPanel != null)
            {
                var maxSourceWidth = Mathf.Max(120f, width * 0.45f);
                if (this.transientState.SourcesPanelWidth > maxSourceWidth)
                {
                    this.transientState.SourcesPanelWidth = maxSourceWidth;
                    if (this.splitView != null)
                    {
                        this.splitView.fixedPaneInitialDimension = maxSourceWidth;
                    }
                }
            }
        }

        /// <summary>True while the inline rename overlay is editing a row in this window.</summary>
        internal bool IsRenaming => this.renameAdapter.IsActive;

        /// <summary>
        /// Routes the <c>IsuzuTools/ProjectBrowser/Rename</c> shortcut into the active
        /// AssetView. Requires exactly one selection.
        /// </summary>
        internal void BeginRenameActiveItem()
        {
            this.assetView?.BeginRenameActiveItem();
        }

        /// <summary>
        /// Opens the active asset (folder = navigate, file = AssetDatabase.OpenAsset).
        /// </summary>
        internal void OpenActiveItem()
        {
            if (this.assetView == null)
            {
                return;
            }
            var guid = this.assetView.ActiveGuid;
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }
            var entry = ProjectBrowserDatabase.GetEntryByGuid(guid);
            if (entry == null)
            {
                return;
            }
            if (entry.IsFolder)
            {
                this.NavigateToFolder(guid);
                return;
            }
            var obj = AssetDatabase.LoadMainAssetAtPath(entry.Path);
            if (obj != null)
            {
                AssetDatabase.OpenAsset(obj);
            }
        }

        /// <summary>Scrolls the active row into view and pings it.</summary>
        internal void FrameActiveItem()
        {
            this.assetView?.FrameActive();
        }

        /// <summary>
        /// Navigates to the parent folder of the current folder (Backspace shortcut on
        /// Windows / Linux, Cmd+Up on macOS).
        /// </summary>
        internal void NavigateToParent()
        {
            var current = this.transientState.CurrentFolderGuid;
            if (string.IsNullOrEmpty(current))
            {
                return;
            }
            var parent = ProjectBrowserDatabase.GetParentFolderGuid(current);
            if (string.IsNullOrEmpty(parent))
            {
                return;
            }
            this.NavigateToFolder(parent);
        }

        /// <summary>Creates a new folder under the current folder using AssetCreator.</summary>
        internal void CreateNewFolder()
        {
            var parent = AssetCreator.EnsureFolder(this.transientState.CurrentFolderGuid);
            var newFolder = AssetDatabase.GenerateUniqueAssetPath($"{parent}/New Folder");
            var guid = AssetDatabase.CreateFolder(parent, Path.GetFileName(newFolder));
            if (!string.IsNullOrEmpty(guid))
            {
                this.RefreshAssetView();
                this.assetView?.SetSelectionByGuid(guid);
                this.renameAdapter.BeginRename(this, guid, this.RefreshAssetView, g => this.assetView?.SetSelectionByGuid(g));
            }
        }

        /// <summary>Moves keyboard focus into the toolbar search field.</summary>
        internal void FocusSearchBox()
        {
            this.toolbar?.FocusSearch();
        }

        /// <summary>
        /// Shortcut-facing delete entry point. <paramref name="confirm"/> = false maps to
        /// SoftDelete (no dialog, MoveAssetsToTrash); true maps to Delete (with dialog).
        /// Either way assets go to the OS trash — never permanent delete (FR-8.6 / FR-8.7).
        /// </summary>
        internal void DeleteSelected(bool confirm)
        {
            if (this.assetView == null)
            {
                return;
            }
            var guids = this.assetView.SelectedGuids;
            if (guids == null || guids.Count == 0)
            {
                return;
            }
            ProjectBrowserAssetOperations.Delete(guids.ToList(), this.RefreshAssetView, confirm);
        }

        /// <summary>
        /// Shortcut-facing duplicate entry point. Runs through
        /// <see cref="ProjectBrowserAssetOperations.Duplicate"/> so root / immutable
        /// package guards apply (FR-8.7).
        /// </summary>
        internal void DuplicateSelected()
        {
            if (this.assetView == null)
            {
                return;
            }
            var guids = this.assetView.SelectedGuids;
            if (guids == null || guids.Count == 0)
            {
                return;
            }
            ProjectBrowserAssetOperations.Duplicate(
                guids.ToList(),
                this.RefreshAssetView,
                pasted => this.assetView?.SetSelectionByGuids(pasted));
        }

        internal void NavigateToFolder(string folderGuid)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return;
            }

            this.activeCollection = null;
            this.history.Push(folderGuid);
            this.transientState.CurrentFolderGuid = folderGuid;
            this.RefreshAssetView();
            this.SyncSourcesPanelSelection();
            this.toolbar?.Refresh();
        }

        internal void NavigateBack()
        {
            if (!this.history.CanBack)
            {
                return;
            }

            this.activeCollection = null;
            var target = this.history.Back();
            this.transientState.CurrentFolderGuid = target;
            this.RefreshAssetView();
            this.SyncSourcesPanelSelection();
            this.toolbar?.Refresh();
        }

        internal void NavigateForward()
        {
            if (!this.history.CanForward)
            {
                return;
            }

            this.activeCollection = null;
            var target = this.history.Forward();
            this.transientState.CurrentFolderGuid = target;
            this.RefreshAssetView();
            this.SyncSourcesPanelSelection();
            this.toolbar?.Refresh();
        }

        internal void ViewCollection(LocalStaticCollection collection)
        {
            if (collection == null || !this.guiInitialized || this.assetView == null)
            {
                return;
            }

            this.activeCollection = collection;

            var entries = collection.AssetGuids
                .Select(g => ProjectBrowserDatabase.GetEntryByGuid(g))
                .Where(e => e != null)
                .ToList();

            this.assetView.SetEntries(entries);
            this.UpdateStatusBar(entries.Count, 0);

            // PathBar 表示: Collection: 名前
            this.UpdatePathBarForCollection(collection);
        }

        internal void RefreshAssetView()
        {
            if (!this.guiInitialized || this.assetView == null)
            {
                return;
            }

            if (this.activeCollection != null)
            {
                this.ViewCollection(this.activeCollection);
                return;
            }

            var folderGuid = this.transientState.CurrentFolderGuid;
            var entries = ProjectBrowserDatabase.GetEntriesInFolder(folderGuid, false);

            // F4: 検索 / タイプフィルタを必ず適用 (ナビゲーション・データ変更・設定変更時も維持)
            var searchText = this.transientState.SearchText ?? string.Empty;
            var typeFilters = this.transientState.ActiveTypeFilters ?? new List<string>();
            var hasFilter = !string.IsNullOrEmpty(searchText) || typeFilters.Count > 0;

            List<AssetEntry> displayed;
            if (hasFilter)
            {
                var folderPath = ProjectBrowserDatabase.GetFolderPath(folderGuid);
                var criteria = new FilterCriteria
                {
                    SearchText = searchText,
                    ActiveTypeFilters = new List<string>(typeFilters),
                    Generation = FilterEngine.BeginEvaluation(),
                };
                if (!string.IsNullOrEmpty(folderPath))
                {
                    criteria.SearchInFolders.Add(folderPath);
                }

                var filter = new BasicFilter();
                displayed = filter.Apply(entries, criteria).ToList();
            }
            else
            {
                displayed = new List<AssetEntry>(entries);
            }

            // 並べ替え適用
            AssetSorter.Sort(displayed, (AssetSortMode)this.transientState.SortMode);

            this.assetView.SetEntries(displayed);
            this.UpdateStatusBar(displayed.Count, 0);
        }

        private void UpdatePathBarForCollection(LocalStaticCollection collection)
        {
            if (this.pathBarContainer == null)
            {
                return;
            }

            this.pathBarContainer.Clear();

            var inner = new VisualElement();
            inner.AddToClassList("isuzu-pb-pathbar__inner");
            this.pathBarContainer.Add(inner);

            var label = new Label($"Collection: {collection.Name}");
            label.AddToClassList("isuzu-pb-pathbar__segment");
            label.style.color = ProjectBrowserStyles.Accent;
            inner.Add(label);
        }

        private void HandleCollectionSelected(LocalStaticCollection collection)
        {
            this.ViewCollection(collection);
        }

        private void SyncSourcesPanelSelection()
        {
            if (this.activeCollection != null)
            {
                return;
            }

            this.sourcesPanel?.SelectFolder(this.transientState.CurrentFolderGuid);
        }

        private void HandleSourceFolderSelected(string folderGuid)
        {
            this.NavigateToFolder(folderGuid);
        }

        private void HandleAssetSelectionChanged(List<string> selectedGuids)
        {
            var totalCount = 0;
            if (this.assetView != null)
            {
                totalCount = this.assetView.EntryCount;
            }

            var selectedCount = selectedGuids == null ? 0 : selectedGuids.Count;
            this.UpdateStatusBar(totalCount, selectedCount);
        }

        private void UpdateStatusBar(int total, int selected)
        {
            if (this.statusLabel == null)
            {
                return;
            }

            this.statusLabel.text = this.isLocked
                ? $"{total} items, {selected} selected, locked"
                : $"{total} items, {selected} selected";
        }

        private void HandleSourcesGeometryChanged(GeometryChangedEvent evt)
        {
            if (this.sourcesPanel == null)
            {
                return;
            }

            var newWidth = this.sourcesPanel.resolvedStyle.width;
            if (newWidth > 0f && !Mathf.Approximately(newWidth, this.transientState.SourcesPanelWidth))
            {
                this.transientState.SourcesPanelWidth = newWidth;
            }
        }

        private void HandleSettingsChanged()
        {
            if (this.sourcesPanel != null)
            {
                this.sourcesPanel.Rebuild();
            }

            this.RefreshAssetView();
            this.toolbar?.Refresh();
            this.filtersPanel?.Refresh();
            this.Repaint();
        }

        private void HandleFiltersChanged()
        {
            this.RefreshAssetView();
            this.toolbar?.Refresh();
        }

        private void HandleDataChanged()
        {
            if (this.sourcesPanel != null)
            {
                this.sourcesPanel.Rebuild();
            }

            this.RefreshAssetView();
            this.toolbar?.Refresh();
        }
    }
}
