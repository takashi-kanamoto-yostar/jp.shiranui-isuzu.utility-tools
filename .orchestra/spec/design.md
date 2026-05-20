# Design — OriginalHierarchy / ProjectBrowser 改良

## 1. アーキテクチャ概要

```
Editor/
├── Shared/                                   [NEW] 共通基盤
│   ├── Selection/
│   │   ├── SelectionAlgorithm.cs             ★ GetNewSelection 互換 (4 トポロジ)
│   │   └── SelectionSync.cs                  ★ Selection.SetSelectionWithActiveInstanceID ラッパ
│   ├── Rename/
│   │   ├── IsuzuRenameOverlay.cs             ★ RenameOverlay 互換 (T = int instanceID or string guid)
│   │   └── IRenameTarget.cs                  ★ コミット/キャンセル コールバック interface
│   ├── DragAndDrop/
│   │   ├── DragAndDropDelay.cs               ★ 6px 閾値判定
│   │   ├── DropPositionResolver.cs           ★ 4px Above/Upon/Below
│   │   └── AutoExpandTimer.cs                ★ 0.7s hover auto-expand
│   ├── Shortcuts/
│   │   ├── IsuzuShortcutIds.cs               ★ ID 全列挙 (string const)
│   │   └── IsuzuShortcutContextBase.cs       ★ IShortcutContext 共通実装
│   ├── Clipboard/
│   │   └── IsuzuAssetClipboard.cs            ★ Cut/Copy/Paste 状態 + Move/Copy 実行
│   └── Keyboard/
│       └── ListKeyboardNavigator.cs          ★ Up/Down/Home/End/PageUp/Down + Shift 拡張
├── OriginalHierarchy/
│   ├── OriginalHierarchyWindow.cs            (rewrite) EditorWindow + lifecycle
│   ├── OriginalHierarchyShortcuts.cs         [NEW] [Shortcut] 属性集約
│   ├── OriginalHierarchyShortcutContext.cs   [NEW] IShortcutContext
│   ├── HierarchyTreeView.cs                  (rewrite) IMGUI TreeView 自前 (TreeViewController 互換)
│   ├── HierarchyDatabase.cs                  (rename from OriginalHierarchyDatabase.cs) Stage 対応
│   ├── HierarchySelectionSync.cs             (rewrite) SetSelectionWithActiveInstanceID 経路
│   ├── HierarchyDragAndDrop.cs               (rewrite) Shared/DragAndDrop 利用
│   ├── HierarchyRenameAdapter.cs             [NEW] IRenameTarget 実装 (GameObject 用)
│   ├── HierarchyExecuteCommands.cs           [NEW] EventCommandNames.* 受信
│   ├── HierarchyPrefabGuard.cs               [NEW] Prefab 内部子の親子変更ガード
│   ├── HierarchyStageBridge.cs               [NEW] StageNavigationManager 統合
│   ├── HierarchyContextMenu.cs               (simplify) GenericMenu のみ、リネームはインラインへ
│   ├── HierarchyFilterEngine.cs              (keep)
│   ├── HierarchyVisibilityController.cs      (keep) SceneVisibilityManager 統合
│   ├── OriginalHierarchyData.cs              (keep)
│   ├── OriginalHierarchySettings.cs          (keep) lastClickedID/treeViewState 追加
│   ├── OriginalHierarchyStyles.cs            (keep)
│   ├── OriginalHierarchyToolbar.cs           (keep)
│   ├── OriginalHierarchyUSS.uss              (keep)
│   └── VirtualFolderManager.cs               (keep)
└── ProjectBrowser/
    ├── ProjectBrowserWindow.cs               (rewrite) lifecycle
    ├── ProjectBrowserShortcuts.cs            [NEW] [Shortcut]
    ├── ProjectBrowserShortcutContext.cs      [NEW] IShortcutContext
    ├── FolderTreeView.cs                     (rewrite) IMGUI TreeView<T> ベース化
    ├── AssetView.cs                          (rewrite) ObjectListArea 互換 (Tiles/List/Details の 3 モード)
    ├── AssetTile.cs                          (keep but trim)
    ├── AssetColumns.cs                       (keep)
    ├── AssetSorter.cs                        (keep)
    ├── AssetEntryFormatter.cs                (keep)
    ├── AssetRenameAdapter.cs                 [NEW] IRenameTarget 実装 (Asset 用)
    ├── ProjectBrowserExecuteCommands.cs      [NEW] EventCommandNames.* 受信
    ├── ProjectBrowserAssetOperations.cs      (rewrite) Shared/Clipboard を呼ぶだけのファサード
    ├── DragAndDropController.cs              (rewrite) Shared/DragAndDrop 利用
    ├── ContextMenuController.cs              (simplify)
    ├── FilterEngine.cs                       (rewrite) AssetDatabase.FindAssets 直叩き
    ├── FiltersPanel.cs                       (keep)
    ├── FolderCommentDialog.cs                (keep)
    ├── NavigationHistory.cs                  (keep) Backspace→GoToParent 衝突解消
    ├── ProjectBrowserData.cs                 (keep)
    ├── ProjectBrowserDatabase.cs             (rewrite) OnPostprocessAllAssets 5 引数 + dirty batch
    ├── ProjectBrowserDiagnostics.cs          (keep)
    ├── ProjectBrowserMenus.cs                (keep)
    ├── ProjectBrowserSettings.cs             (keep) lastClickedInstanceID 追加
    ├── ProjectBrowserStyles.cs               (keep)
    ├── ProjectBrowserToolbar.cs              (keep)
    ├── ProjectBrowserUndo.cs                 (rewrite) Move のみ Undo 対応
    ├── SourcesPanel.cs                       (keep)
    ├── ThumbnailCache.cs                     (keep) AssetPreview 非同期確認
    └── ProjectBrowserUSS.uss                 (keep)
```

★ = 完全新規、(rewrite) = 大幅書き換え、(keep) = ほぼ変更なし、(simplify) = 縮小、(rename from ...) = ファイル名変更

## 2. 共通基盤 (Editor/Shared/) の詳細

### 2.1 SelectionAlgorithm.cs

`InternalEditorUtility.GetNewSelection` の動作を `int[]` ベースで再現。

```csharp
namespace IsuzuUtilityTools.Shared.Selection
{
    public static class SelectionAlgorithm
    {
        public enum Modifier { None, Action /* Ctrl/Cmd */, Shift, ShiftAction }

        // visibleOrder は表示順の全 ID。clickedID は今クリックされた ID。
        // current は現在の選択集合。anchor は lastClickedID (なければ activeID)。
        // usingArrowKeys=true は「矢印キーで呼ばれた経路」を意味し、Shift 拡張時の
        // noGapsInSelection 判定とアンカー更新ルールが変わる (FR-1.4)。
        public static (int[] newSelection, int newActive, int newAnchor)
            ComputeNewSelection(
                IReadOnlyList<int> visibleOrder,
                IReadOnlyCollection<int> current,
                int activeID,
                int anchor,
                int clickedID,
                Modifier mod,
                bool usingArrowKeys,
                bool allowEmpty = true);
    }
}
```

実装は 4 分岐 + arrow-key 派生:

1. **Modifier.None**: `clickedID` のみを選択。active = clicked、anchor = clicked。
2. **Modifier.Action (Ctrl/Cmd)**:
   - `usingArrowKeys = false` (マウス): clicked が current に含まれていれば除外、無ければ追加。active = clicked、anchor = clicked。
   - `usingArrowKeys = true` (Cmd/Ctrl + 矢印): active のみ移動し、選択集合は不変。anchor も不変。
3. **Modifier.Shift**:
   - `usingArrowKeys = false` (マウス Shift クリック): anchor → clicked の表示順範囲のみを選択 (current は破棄)、anchor は保持。
   - `usingArrowKeys = true` (Shift + 矢印): `noGapsInSelection(current, visibleOrder)` を確認し、true なら current ∪ {clickedID} を選択 (拡張)。false なら anchor → clicked 範囲で置換。**arrow 経由の場合 anchor は更新せず保持** (連続伸縮で同じ anchor を使うため)。マウス Shift 経由の場合は anchor を不変、active のみ clicked に更新。
4. **Modifier.ShiftAction (Ctrl/Cmd + Shift)**: usingArrowKeys 関係なく、anchor → clicked 範囲を current に union (gap 許容)。anchor は不変。

```csharp
// 擬似実装 (Unity 公式 InternalEditorUtility.cs:295-460 参考)
if (mod == Modifier.None) {
    return (new[]{clickedID}, clickedID, clickedID);
}
if (mod == Modifier.Action) {
    if (usingArrowKeys) {
        // active のみ動かす。選択集合は不変。
        var ids = current.ToArray();
        return (ids, clickedID, anchor);
    }
    var set = new HashSet<int>(current);
    if (!set.Add(clickedID)) set.Remove(clickedID);
    return (set.ToArray(), clickedID, clickedID);
}
// Shift 系
int eff_anchor = anchor != 0 ? anchor : activeID;
int anchorIdx = visibleOrder.IndexOf(eff_anchor);
int clickedIdx = visibleOrder.IndexOf(clickedID);
if (anchorIdx < 0) anchorIdx = clickedIdx;
int lo = Math.Min(anchorIdx, clickedIdx);
int hi = Math.Max(anchorIdx, clickedIdx);
var range = visibleOrder.Skip(lo).Take(hi - lo + 1).ToArray();
if (mod == Modifier.ShiftAction) {
    var union = new HashSet<int>(current); foreach (var i in range) union.Add(i);
    return (union.ToArray(), clickedID, eff_anchor);
}
// Modifier.Shift
if (usingArrowKeys && HasNoGaps(visibleOrder, current)) {
    var union = new HashSet<int>(current); foreach (var i in range) union.Add(i);
    return (union.ToArray(), clickedID, eff_anchor);  // anchor 保持
}
return (range, clickedID, eff_anchor);
```

**呼び出し側の責務**:
- マウスクリック (`HierarchyTreeView.ProcessClick` / `AssetView.HandleListMouseDown`) は `usingArrowKeys = false` で呼ぶ。
- 矢印キー (`ListKeyboardNavigator` 経由) は `usingArrowKeys = true` で呼ぶ。
- Cmd+矢印 (`Modifier.Action` + `usingArrowKeys = true`) は active のみ移動、選択集合不変。Space 押下で active を選択集合に追加。

### 2.2 IsuzuRenameOverlay<T>

`RenameOverlay.cs:1` (Unity 公式 internal) を参考に自前実装。`T` は対象識別子型 (`int` for GameObject instanceID、`string` for asset GUID)。

```csharp
namespace IsuzuUtilityTools.Shared.Rename
{
    public interface IRenameTarget<T>
    {
        bool CanRename(T id);
        string GetCurrentName(T id);
        bool RenameEnded(T id, string newName, bool accepted);
    }

    public class IsuzuRenameOverlay<T>
    {
        private T m_UserData;
        private string m_OriginalName, m_Name;
        private Rect m_EditFieldRect;
        private int m_TextFieldControlID, m_KeyboardControlID;
        private bool m_IsRenaming, m_IsWaitingForDelay, m_UserAcceptedRename;
        private float m_DelayStartTime;
        private const float k_RenameDelay = 0.18f;

        public bool IsRenaming => m_IsRenaming;
        public T UserData => m_UserData;

        public bool BeginRename(T userData, string name, float delay) { ... }
        public bool OnEvent() { /* controlID 確保, focus 予約, delay 中の Cancel 判定 */ }
        public bool OnGUI(GUIStyle style) { /* TextField 描画 + Enter/Esc 判定 */ }
        public void EndRename(bool accepted) { ... }
        public void Clear() { ... }
    }
}
```

呼び出し側 (HierarchyTreeView / AssetView) は:

1. OnGUI 冒頭で `if (renameOverlay.IsRenaming) renameOverlay.OnEvent();`
2. 行描画ループで対象行が renaming なら label を空にして editFieldRect を設定
3. 行ループ後に `if (renameOverlay.IsRenaming && !renameOverlay.OnGUI(style)) { target.RenameEnded(..., renameOverlay.UserAcceptedRename); renameOverlay.Clear(); }`
4. `OnLostFocus()` で `if (renameOverlay.IsRenaming) renameOverlay.EndRename(true);`

### 2.3 DragAndDropDelay

```csharp
public sealed class DragAndDropDelay
{
    public Vector2 MouseDownPosition;
    public const float k_DragOffset = 6f;
    public bool CanStartDrag(Vector2 currentPos)
        => Vector2.Distance(MouseDownPosition, currentPos) > k_DragOffset;
    public static DragAndDropDelay Get(int controlID)
        => (DragAndDropDelay)GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID);
}
```

### 2.4 IsuzuAssetClipboard

```csharp
public static class IsuzuAssetClipboard
{
    public enum Op { None, Cut, Copy }
    public static Op State { get; private set; }
    public static IReadOnlyCollection<string> Paths => s_Paths;
    private static readonly HashSet<string> s_Paths = new();

    public static void CopyAssets(IEnumerable<string> paths);
    public static void CutAssets(IEnumerable<string> paths);
    public static IReadOnlyList<string> PasteToFolder(string destFolder);
    public static void Clear();
    public static bool IsCut(string path) => State == Op.Cut && s_Paths.Contains(path);
}
```

`PasteToFolder` の中で:

**Cut (Move) — Undo 登録順序が重要 (公式 `AssetClipboardUtility.cs:182` 準拠):**
1. **MoveAsset を呼ぶ前に** Reflection で `Undo.RegisterAssetsMoveUndo(string[] sourcePaths)` を呼ぶ
   - internal メソッド (`UnityEditorInternal.Undo.bindings.cs:343-344`) なので `typeof(Undo).GetMethod("RegisterAssetsMoveUndo", BindingFlags.Static|BindingFlags.NonPublic)?.Invoke(null, new object[]{sourcePaths})` で呼ぶ
   - Reflection 失敗時は `Debug.LogWarning` を出して続行 (Undo 不可だが Move 自体は成功させる)
2. `AssetDatabase.StartAssetEditing()` →各 source について dest = `GenerateUniqueAssetPath(destFolder + "/" + name)` を計算 → `AssetDatabase.MoveAsset(source, dest)` → 失敗で `LogError` → `AssetDatabase.StopAssetEditing()`
3. `Clear()` で Cut 状態リセット

**Copy:** `GenerateUniqueAssetPath` + `AssetDatabase.CopyAsset` を繰り返し (Undo 不可、Cut 状態は維持で連続貼付け可)。

### 2.5 IsuzuShortcutContextBase

```csharp
public abstract class IsuzuShortcutContextBase<TWindow> : IShortcutContext
    where TWindow : EditorWindow
{
    public TWindow Window { get; }
    protected IsuzuShortcutContextBase(TWindow w) { Window = w; }
    public bool active
    {
        get
        {
            if (Window == null) return false;
            if (EditorWindow.focusedWindow != Window) return false;
            if (IsRenaming(Window)) return false;
            return true;
        }
    }
    protected abstract bool IsRenaming(TWindow w);
}
```

`[Shortcut]` 属性側は `context` 引数として **インスタンスは渡せない** ので、`typeof(IsuzuTools.OriginalHierarchyShortcutContext)` のような **型を渡す** + `ShortcutManager.RegisterContext(new ContextInstance)` で動的登録するハイブリッド方式を採る。

```csharp
[Shortcut(IsuzuShortcutIds.OriginalHierarchy_Rename, typeof(OriginalHierarchyShortcutContext), KeyCode.None)]
static void Rename(ShortcutArguments args)
{
    var ctx = (OriginalHierarchyShortcutContext)args.context;
    ctx.Window.BeginRenameActiveItem();
}
```

`args.context` は `ShortcutController` が `ContextManager` から取り出して渡してくれる。

### 2.6 ListKeyboardNavigator

```csharp
public static class ListKeyboardNavigator
{
    public static int? HandleKey(Event evt, IReadOnlyList<int> visibleOrder, int activeID, int rowsPerPage);
}
```

Up/Down (±1), Home/End (端), PageUp/PageDown (±rowsPerPage) の処理を共通化。Shift 拡張は `SelectionAlgorithm` 側で実施。

## 3. OriginalHierarchy (Editor/OriginalHierarchy/)

### 3.1 アーキテクチャ図

```
OriginalHierarchyWindow (EditorWindow)
├── HierarchyDatabase             (data layer: Stage 対応, scene 列挙, GameObject 木構造)
├── HierarchyTreeView             (rendering: IMGUI Rows, expand/scroll/keyboard)
├── HierarchySelectionSync        (Selection.* との同期)
├── HierarchyDragAndDrop          (D&D, Shared/DragAndDrop を呼ぶ)
├── HierarchyRenameAdapter        (IRenameTarget<int>, IsuzuRenameOverlay<int> 利用)
├── HierarchyContextMenu          (右クリック GenericMenu)
├── HierarchyExecuteCommands      (Cut/Copy/Paste/...)
├── HierarchyPrefabGuard          (PrefabUtility ガード)
├── HierarchyStageBridge          (StageNavigationManager 連動)
├── HierarchyVisibilityController (SceneVisibilityManager 連動)
├── HierarchyFilterEngine         (検索フィルタ)
└── VirtualFolderManager          (独自: 仮想フォルダ)

→ Editor/Shared/ の各種ユーティリティを利用
```

### 3.2 主要データ構造

```csharp
[Serializable]
public class HierarchyTreeViewState
{
    public List<int> ExpandedIDs = new();      // 常に sorted
    public List<int> SelectedIDs = new();
    public int LastClickedID;
    public Vector2 ScrollPos;
    public string SearchString;
}
```

### 3.3 HierarchyTreeView の中核ロジック

```csharp
public class HierarchyTreeView
{
    private HierarchyTreeViewState m_State;
    private IsuzuRenameOverlay<int> m_RenameOverlay = new();
    private DragAndDropDelay m_DragDelay;
    private List<HierarchyRow> m_VisibleRows = new(); // 表示順 (検索/折り畳み後)

    public void OnGUI(Rect rect)
    {
        if (m_RenameOverlay.IsRenaming) m_RenameOverlay.OnEvent();
        HandleKeyboard();
        HandleScroll();
        DrawRows();
        if (m_RenameOverlay.IsRenaming) m_RenameOverlay.OnGUI(EditorStyles.label);
        HandleMouse();
    }

    private void HandleMouse() { /* MouseDown → ProcessClick, MouseDrag → DragStart */ }

    private void ProcessClick(int clickedID, Event evt)
    {
        var mod = ResolveModifier(evt);
        var (newSel, newActive, newAnchor) = SelectionAlgorithm.ComputeNewSelection(
            m_VisibleOrder, m_State.SelectedIDs, m_State.LastClickedID, m_State.LastClickedID,
            clickedID, mod, usingArrowKeys: false);
        m_State.SelectedIDs = newSel.ToList();
        m_State.LastClickedID = newActive;
        HierarchySelectionSync.Push(newSel, newActive);
    }
}
```

### 3.4 HierarchyExecuteCommands

```csharp
public static class HierarchyExecuteCommands
{
    public static bool Handle(Event evt, OriginalHierarchyWindow window)
    {
        if (evt.type != EventType.ExecuteCommand && evt.type != EventType.ValidateCommand) return false;
        bool execute = evt.type == EventType.ExecuteCommand;
        switch (evt.commandName) {
            case "Cut":            if (execute) DoCut(window);            evt.Use(); return true;
            case "Copy":           if (execute) DoCopy(window);           evt.Use(); return true;
            case "Paste":          if (execute) DoPaste(window);          evt.Use(); return true;
            case "Duplicate":      if (execute) DoDuplicate(window);      evt.Use(); return true;
            case "SoftDelete":     if (execute) DoDelete(window);         evt.Use(); return true;
            case "Delete":         if (execute) DoDelete(window);         evt.Use(); return true;
            case "SelectAll":      if (execute) DoSelectAll(window);      evt.Use(); return true;
            case "DeselectAll":    if (execute) DoDeselectAll(window);    evt.Use(); return true;
            case "InvertSelection":if (execute) DoInvertSelection(window);evt.Use(); return true;
            case "SelectChildren": if (execute) DoSelectChildren(window); evt.Use(); return true;
            case "FrameSelected":  if (execute) window.FrameSelected();    evt.Use(); return true;
        }
        return false;
    }
}
```

OnGUI 冒頭で `HierarchyExecuteCommands.Handle(Event.current, this)` を呼ぶ。

### 3.5 HierarchyPrefabGuard

```csharp
public static class HierarchyPrefabGuard
{
    public static bool CanReparent(GameObject go, GameObject newParent)
    {
        if (PrefabUtility.IsPartOfNonAssetPrefabInstance(go)
            && !PrefabUtility.IsOutermostPrefabInstanceRoot(go)
            && !PrefabUtility.IsAddedGameObjectOverride(go))
        {
            EditorUtility.DisplayDialog("Restructure Prefab",
                "Cannot restructure prefab instance children. Open the Prefab in Prefab Mode.",
                "OK");
            return false;
        }
        return true;
    }
}
```

### 3.6 HierarchyStageBridge

```csharp
public class HierarchyStageBridge
{
    public event Action StageChanged;
    public void OnEnable()
    {
        StageNavigationManager.instance.stageChanged += OnStageChanged;
    }
    public void OnDisable()
    {
        StageNavigationManager.instance.stageChanged -= OnStageChanged;
    }
    private void OnStageChanged(Stage prev, Stage next) => StageChanged?.Invoke();

    public IEnumerable<Scene> EnumerateScenes()
    {
        var stage = StageNavigationManager.instance.currentStage;
        for (int i = 0; i < stage.sceneCount; i++) yield return stage.GetSceneAt(i);
    }
}
```

`HierarchyDatabase` は `EnumerateScenes()` を使って Stage 跨ぎ GameObject 列挙する。

## 4. ProjectBrowser (Editor/ProjectBrowser/)

### 4.1 アーキテクチャ図

```
ProjectBrowserWindow (EditorWindow)
├── ProjectBrowserDatabase            (asset DB: guid→path, folder tree, OnPostprocessAllAssets)
├── FolderTreeView                    (左ペイン: フォルダ木 + TreeView<int>)
├── AssetView                         (右ペイン: Tiles/List/Details の 3 モード)
├── ProjectBrowserAssetOperations     (Cut/Copy/Paste/Duplicate/Delete のファサード)
├── AssetRenameAdapter                (IRenameTarget<string GUID>)
├── DragAndDropController             (Shared/DragAndDrop 利用)
├── FilterEngine                      (AssetDatabase.FindAssets ラッパ)
├── FiltersPanel                      (フィルタ chip UI)
├── ContextMenuController             (右クリック GenericMenu)
├── ProjectBrowserExecuteCommands     (EventCommandNames.*)
├── NavigationHistory                 (Back/Forward 32 件)
├── SourcesPanel                      (Favorites/Recents)
├── ThumbnailCache                    (AssetPreview 非同期確認)
└── FolderCommentDialog               (独自)

→ Editor/Shared/ 利用
```

### 4.2 ProjectBrowserDatabase 改修

```csharp
private bool m_DirtyPending;

private class AssetEvents : AssetPostprocessor
{
    static void OnPostprocessAllAssets(
        string[] imported, string[] deleted, string[] moved, string[] movedFrom,
        bool didDomainReload)
    {
        if (AssetDatabase.IsAssetImportWorkerProcess()) return;
        foreach (var db in s_Instances) db.MarkDirty(imported, deleted, moved, movedFrom, didDomainReload);
    }
}

private void MarkDirty(...)
{
    m_PendingImported.AddRange(...); /* ... */
    if (!m_DirtyPending) {
        m_DirtyPending = true;
        EditorApplication.delayCall += FlushDirty;
    }
}

private void FlushDirty()
{
    m_DirtyPending = false;
    ApplyChanges(m_PendingImported, m_PendingDeleted, m_PendingMoved, m_PendingMovedFrom);
    EnsureIntermediateFolders();
    OnDatabaseChanged?.Invoke();
}
```

加えて `EditorApplication.projectChanged += () => MarkDirty(...)` も purchasing channel として購読。

### 4.3 AssetView の 3 モード

| Mode | ライアウト | 用途 |
|---|---|---|
| Tiles | グリッド (アイコン大) | 公式 ObjectListArea アイコン表示 相当 |
| List | リスト (アイコン小 + 名前) | 公式 ObjectListArea リスト表示 相当 |
| Details | テーブル (multi-column) | 独自機能: Size/Type/ModifiedDate 列を表示 |

ズームスライダで Tiles ↔ List 切替 (閾値 16px、公式準拠)。Details モードは独自。

### 4.4 ProjectBrowserExecuteCommands

```csharp
case "Cut":            if (execute) IsuzuAssetClipboard.CutAssets(SelectedPaths()); break;
case "Copy":           if (execute) IsuzuAssetClipboard.CopyAssets(SelectedPaths()); break;
case "Paste":          if (execute) IsuzuAssetClipboard.PasteToFolder(CurrentFolder()); break;
case "Duplicate":      if (execute) DuplicateSelectedAssets(); break;
case "SoftDelete":     if (execute) MoveSelectedToTrash(); break;
case "Delete":         if (execute) ConfirmAndDelete(); break;
case "SelectAll":      if (execute) SelectAll(); break;
case "Find":           if (execute) FocusSearchBox(); break;
case "FrameSelected":  if (execute) FrameSelected(); break;
```

### 4.5 NavigationHistory + Backspace 衝突解消

責務境界を統一: **全キーは `[Shortcut]` 属性で登録**。ハードコードは廃止する。

- `IsuzuTools/ProjectBrowser/GoToParent`: **デフォルトキー = `Backspace` (Win/Linux) / `Cmd+UpArrow` (macOS)** (`KeyCombination` で OS 分岐)。ユーザは Shortcut Manager UI で再割り当て可能。
- `IsuzuTools/ProjectBrowser/Delete`: デフォルトキー = `Delete` (Win/Linux) / `Cmd+Backspace` (macOS)。SoftDelete (ゴミ箱) に紐付け。
- `IsuzuTools/ProjectBrowser/DeletePermanent`: デフォルトキー = `Shift+Delete`。確認ダイアログ付き完全削除。
- `IsuzuTools/ProjectBrowser/HistoryBack`: デフォルトキー = `Alt+LeftArrow`。
- `IsuzuTools/ProjectBrowser/HistoryForward`: デフォルトキー = `Alt+RightArrow`。
- 既存 `EditorCommandRouter.cs:52` の Backspace→SoftDelete ハードコードは削除。`EditorCommandRouter` 自体を廃止する (Shortcut Manager へ完全移行)。

これにより `Backspace` は Unity 公式互換のデフォルト動作 (親フォルダへ移動) を保ちつつ、**ユーザが Shortcut Manager で自由に書き換え可能** な単一責務に統一される。

## 5. ショートカット定義 (Editor/OriginalHierarchy/OriginalHierarchyShortcuts.cs 等)

```csharp
namespace IsuzuUtilityTools.OriginalHierarchy
{
    public static class OriginalHierarchyShortcuts
    {
        [Shortcut(IsuzuShortcutIds.OriginalHierarchy_Frame,
                  typeof(OriginalHierarchyShortcutContext), KeyCode.F)]
        static void Frame(ShortcutArguments args)
            => ((OriginalHierarchyShortcutContext)args.context).Window.FrameActiveItem();

        [Shortcut(IsuzuShortcutIds.OriginalHierarchy_Rename,
                  typeof(OriginalHierarchyShortcutContext))]
        static void Rename(ShortcutArguments args)
            => ((OriginalHierarchyShortcutContext)args.context).Window.BeginRenameActiveItem();

        // ... 他 ID 全て
    }
}
```

`ShortcutController` が `ContextManager.GetContextInstanceOfType(typeof(...))` で `RegisterContext` 済みインスタンスを引いて `args.context` に渡してくれる。

## 6. ライフサイクル契約

各 EditorWindow の OnEnable / OnDisable は次のパターンに統一:

```csharp
private static readonly List<OriginalHierarchyWindow> s_Instances = new();
private OriginalHierarchyShortcutContext m_ShortcutContext;

void OnEnable()
{
    s_Instances.Add(this);
    m_State ??= new HierarchyTreeViewState();
    m_Database = new HierarchyDatabase();
    m_Database.OnDatabaseChanged += Repaint;
    m_TreeView = new HierarchyTreeView(m_State, m_Database);
    m_StageBridge.OnEnable(); m_StageBridge.StageChanged += OnStageChanged;
    Selection.selectionChanged += OnSelectionChanged;
    EditorApplication.hierarchyChanged += OnHierarchyChanged;
    Undo.undoRedoPerformed += OnUndoRedo;
    m_ShortcutContext = new OriginalHierarchyShortcutContext(this);
    ShortcutManager.instance.RegisterContext(m_ShortcutContext);
}

void OnDisable()
{
    ShortcutManager.instance.UnregisterContext(m_ShortcutContext);
    Undo.undoRedoPerformed -= OnUndoRedo;
    EditorApplication.hierarchyChanged -= OnHierarchyChanged;
    Selection.selectionChanged -= OnSelectionChanged;
    m_StageBridge.StageChanged -= OnStageChanged; m_StageBridge.OnDisable();
    m_Database?.Dispose();
    s_Instances.Remove(this);
}

void OnDestroy()
{
    SaveSettings();
}
```

ProjectBrowserWindow も同型。

## 7. テスト戦略

`Editor/ProjectBrowser/Tests/` (既存) と `Editor/OriginalHierarchy/Tests/` (新規) に Editor PlayMode テスト:

- `SelectionAlgorithmTests` — 4 トポロジ + 矢印キー + 端境界 (anchor 不在, clicked == anchor 等) の 30+ ケース
- `IsuzuRenameOverlayTests` — BeginRename → OnEvent → OnGUI → EndRename(accept) / EndRename(cancel) / OnLostFocus 全パス
- `DragAndDropDelayTests` — 5px は false, 6px ちょうど false, 7px true
- `IsuzuAssetClipboardTests` — Cut/Copy → Paste で Move/Copy が正しい、Undo 可能、衝突回避動作
- `HierarchyPrefabGuardTests` — outermost root は OK、内部子は Reject、Added override は OK
- `HierarchyStageBridgeTests` — Prefab Mode 進入で sceneCount=1 になる
- `ProjectBrowserDatabaseTests` — OnPostprocessAllAssets 5 引数 + WorkerProcess early return + delayCall バッチ化
- Smoke test: Window を Open → Close → Domain Reload → Open で state 復元

## 8. パフォーマンス予算

| 操作 | 目標 |
|---|---|
| OriginalHierarchy Reload (5,000 GO) | < 50 ms |
| OriginalHierarchy OnGUI (100 行可視) | < 4 ms |
| ProjectBrowser Reload (50,000 assets) | < 200 ms |
| ProjectBrowser OnGUI (Tiles, 200 行可視) | < 8 ms |
| Selection 4 トポロジ 1 回 | < 0.5 ms |

ベンチは `EditorApplication.update` 内で `Stopwatch` を採取し `ProjectBrowserDiagnostics` に出力。

## 9. リスク

| リスク | 影響 | 緩和 |
|---|---|---|
| `InternalEditorUtility.GetNewSelection` の再現が不完全 | Selection 挙動が公式と微妙に違う | 30+ テストケースで verify |
| `RenameOverlay` 自前実装の `EditorGUI.s_RecycledEditor` 不在 | Select All が初回フォーカスで効かない | 初回 `OnGUI` 時に `EditorGUI.FocusTextInControl` + 自前 `keyboardControl=ID` |
| `Undo.RegisterAssetsMoveUndo` が internal | Paste-Cut の Undo が動かない | Reflection で呼ぶ、失敗時は logged warning |
| Unity 6.3 で IMGUI Hierarchy 拡張停止 | 将来動作しなくなる | 描画/データ分離設計で備える |
| `[Shortcut]` 属性で `IShortcutContext` 型を渡す制約 | 動的登録と二重管理になる | `RegisterContext(instance)` 経由を明文化、複数 Window でも `instance.active` で個別判定 |

## 10. マイグレーションプラン

1. `Editor/Shared/` を新設、共通基盤を実装
2. OriginalHierarchy を共通基盤に乗せ換え (既存ファイル単位で書き換え、テスト追加)
3. ProjectBrowser を共通基盤に乗せ換え
4. 旧 `EditorCommandRouter` の Backspace→SoftDelete マッピングを削除
5. 既存 `ProjectSettings/*.json` の互換 (OnEnable で `lastClickedID` 等の新フィールドを 0 で初期化)
6. `/refactor-style` で coding standards 適合チェック
7. Editor PlayMode テスト全パス
