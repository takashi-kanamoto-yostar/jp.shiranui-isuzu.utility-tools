# Tasks — OriginalHierarchy / ProjectBrowser 改良

実装タスクは **3 フェーズ** に分割。Phase 1 (Shared) → Phase 2 (OriginalHierarchy) と Phase 3 (ProjectBrowser) は並列実行可能。

## Phase 1: Editor/Shared/ 共通基盤 (T1.x)

### T1.1: SelectionAlgorithm 実装
- ファイル: `Editor/Shared/Selection/SelectionAlgorithm.cs` (新規)
- スコープ:
  - `enum Modifier { None, Action, Shift, ShiftAction }`
  - `(int[] newSelection, int newActive, int newAnchor) ComputeNewSelection(visibleOrder, current, activeID, anchor, clickedID, mod, usingArrowKeys, allowEmpty)`
  - 4 分岐 (None/Action/Shift/ShiftAction) を `UnitySource/Editor/Mono/InternalEditorUtility.cs:295-460` 仕様で実装
  - `noGapsInSelection`, `usingArrowKeys` の派生ロジック
- 依存: なし
- 受入: `SelectionAlgorithmTests` 30+ ケース PASS

### T1.2: SelectionSync ヘルパ
- ファイル: `Editor/Shared/Selection/SelectionSync.cs` (新規)
- スコープ:
  - `Selection.SetSelectionWithActiveInstanceID(ids, activeID)` ラッパ
  - 再入ガード (`s_Suppressed`)
  - `Selection.activeContext` は触らない
- 依存: なし
- 受入: 再入時 selectionChanged が発火しないこと

### T1.3: IsuzuRenameOverlay<T> 実装
- ファイル: `Editor/Shared/Rename/IsuzuRenameOverlay.cs`, `IRenameTarget.cs` (新規)
- スコープ:
  - state: `m_IsRenaming`, `m_UserData`, `m_OriginalName`, `m_Name`, `m_EditFieldRect`, `m_KeyboardControlID`, `m_TextFieldControlID`, `m_IsWaitingForDelay`, `m_DelayStartTime`, `m_UserAcceptedRename`
  - 公開 API: `BeginRename`, `OnEvent`, `OnGUI`, `EndRename`, `Clear`, `IsRenaming`, `UserData`
  - Enter/Esc/外部 MouseDown/Undo/Redo で自動 EndRename
  - 初回 OnGUI で `EditorGUI.FocusTextInControl(controlName)` + `m_TextFieldControlID = GUIUtility.GetControlID(...)`
- 依存: なし
- 受入: `IsuzuRenameOverlayTests` 全パス

### T1.4: DragAndDropDelay
- ファイル: `Editor/Shared/DragAndDrop/DragAndDropDelay.cs` (新規)
- スコープ:
  - `MouseDownPosition` フィールド
  - `bool CanStartDrag(Vector2 currentPos)` (6px 閾値)
  - `static DragAndDropDelay Get(int controlID)` (`GUIUtility.GetStateObject`)
- 依存: なし
- 受入: 5px=false, 6px=false (boundary), 7px=true

### T1.5: DropPositionResolver + AutoExpandTimer
- ファイル: `Editor/Shared/DragAndDrop/DropPositionResolver.cs`, `AutoExpandTimer.cs` (新規)
- スコープ:
  - `enum DropPosition { Above, Upon, Below }`
  - `DropPosition Resolve(Rect rowRect, Vector2 mousePos, bool canBeParent)` (4px Above/Below)
  - `AutoExpandTimer`: 0.7 秒ホバーで `OnExpand` 発火、移動でリセット
- 依存: なし
- 受入: 上端 4px=Above, 中央=Upon, 下端 4px=Below, canBeParent=false は Above/Below のみ

### T1.6: IsuzuAssetClipboard
- ファイル: `Editor/Shared/Clipboard/IsuzuAssetClipboard.cs` (新規)
- スコープ:
  - `enum Op { None, Cut, Copy }` + `HashSet<string> s_Paths`
  - `CopyAssets(paths)`, `CutAssets(paths)`, `PasteToFolder(destFolder)`, `Clear()`, `IsCut(path)`
  - Paste-Cut: `StartAssetEditing` → `MoveAsset` (各) → `StopAssetEditing` → Reflection で `Undo.RegisterAssetsMoveUndo`
  - Paste-Copy: `GenerateUniqueAssetPath` + `CopyAsset` (繰り返し可)
  - ルート/Immutable Package 除外
- 依存: なし
- 受入: `IsuzuAssetClipboardTests` PASS

### T1.7: IsuzuShortcutContextBase + IsuzuShortcutIds
- ファイル: `Editor/Shared/Shortcuts/IsuzuShortcutContextBase.cs`, `IsuzuShortcutIds.cs` (新規)
- スコープ:
  - `IsuzuShortcutContextBase<TWindow>` 抽象 (`active` 実装)
  - `IsuzuShortcutIds` const string 全列挙 (`OriginalHierarchy_Rename`, `ProjectBrowser_GoToParent` 等)
- 依存: なし
- 受入: ID 文字列が `"IsuzuTools/<Tool>/<Action>"` フォーマットに統一

### T1.8: ListKeyboardNavigator
- ファイル: `Editor/Shared/Keyboard/ListKeyboardNavigator.cs` (新規)
- スコープ:
  - `int? HandleKey(Event evt, IReadOnlyList<int> visibleOrder, int activeID, int rowsPerPage)`
  - Up/Down/Home/End/PageUp/PageDown のみ。Left/Right とフォルダ展開は呼び出し側で処理。
- 依存: なし
- 受入: 端境界 (activeID==first / activeID==last) で正しく循環/停止

---

## Phase 2: OriginalHierarchy (T2.x) — Phase 1 後

### T2.1: OriginalHierarchyShortcutContext + Shortcuts 登録
- ファイル: `Editor/OriginalHierarchy/OriginalHierarchyShortcutContext.cs`, `OriginalHierarchyShortcuts.cs` (新規)
- スコープ:
  - `OriginalHierarchyShortcutContext : IsuzuShortcutContextBase<OriginalHierarchyWindow>` (`IsRenaming` 実装)
  - `OriginalHierarchyShortcuts` 静的クラス: 全 ID の `[Shortcut]` 属性メソッド
- 依存: T1.7
- 受入: Shortcut Manager UI に "IsuzuTools/OriginalHierarchy/*" が表示される

### T2.2: HierarchyTreeViewState + HierarchyTreeView rewrite
- ファイル: `Editor/OriginalHierarchy/HierarchyTreeView.cs` (rewrite)
- スコープ:
  - `[Serializable] HierarchyTreeViewState` 構造
  - 表示順 `m_VisibleRows` をフィルタ/折り畳みから計算
  - OnGUI: rename → mouse → keyboard → scroll → draw
  - クリックで `SelectionAlgorithm` 呼出、Selection.SetSelectionWithActiveInstanceID
- 依存: T1.1, T1.2, T1.3, T1.8
- 受入: Hierarchy 5,000 GameObject で OnGUI < 4ms

### T2.3: HierarchyRenameAdapter + インラインリネーム統合
- ファイル: `Editor/OriginalHierarchy/HierarchyRenameAdapter.cs` (新規)
- スコープ:
  - `IRenameTarget<int>` 実装: `RenameEnded` で **`ObjectNames.SetNameSmartWithInstanceID(instanceID, newName)`** を呼ぶ (FR-3.4 準拠)。
    - 内部で `Undo.RecordObject` + `name = newName` + Undo 名生成 ("Rename GameObject") + duplicate suffix " (1)" 自動付与を一括処理する
  - 空文字/空白のみは元の名前にフォールバック
  - HierarchyTreeView から `IsuzuRenameOverlay<int>` を呼ぶ
  - F2 で active 行のリネーム開始
- 依存: T1.3, T2.1
- 受入: F2 → 行内編集 → Enter Commit (Undo スタックに "Rename GameObject" が積まれる) / Esc Cancel

### T2.4: HierarchyDragAndDrop rewrite
- ファイル: `Editor/OriginalHierarchy/HierarchyDragAndDrop.cs` (rewrite)
- スコープ:
  - `DragAndDropDelay` (6px) で StartDrag
  - `PrepareStartDrag` → `objectReferences` → `SetGenericData("IsuzuTools/Hierarchy", ...)` → `StartDrag`
  - Drop position 判定で Above/Upon/Below
  - AutoExpand 0.7 秒
  - Project → Hierarchy: Prefab Instantiate
  - Hierarchy → Project: SaveAsPrefabAssetAndConnect
- 依存: T1.4, T1.5
- 受入: 複数選択 D&D で全選択が維持される

### T2.5: HierarchyPrefabGuard
- ファイル: `Editor/OriginalHierarchy/HierarchyPrefabGuard.cs` (新規)
- スコープ:
  - `bool CanReparent(GameObject go, GameObject newParent)`
  - `bool CanDelete(GameObject go)`
  - `bool CanDuplicate(GameObject go)`
  - 拒否時はダイアログ表示
- 依存: なし
- 受入: outermost root reparent OK, 内部子 reparent REJECT, Added override OK

### T2.6: HierarchyExecuteCommands
- ファイル: `Editor/OriginalHierarchy/HierarchyExecuteCommands.cs` (新規)
- スコープ:
  - `Handle(Event, OriginalHierarchyWindow)` メソッドで全 EventCommandNames を分岐
  - Cut/Copy: 内部状態 (Hierarchy clipboard)、Paste: `Unsupported.PasteGameObjects` 相当を内製
  - Duplicate: 既存 GameObject を内部 Cut→Copy→Paste で複製
  - SoftDelete/Delete: 各 GameObject を `Undo.DestroyObjectImmediate`
  - SelectAll/DeselectAll/InvertSelection/SelectChildren/FrameSelected
- 依存: T1.6 (パターン参考), T2.5
- 受入: 全 EventCommandNames が動作、Edit メニューから呼んでも反応

### T2.7: HierarchyStageBridge
- ファイル: `Editor/OriginalHierarchy/HierarchyStageBridge.cs` (新規)
- スコープ:
  - `StageNavigationManager.instance.stageChanged` 購読
  - `EnumerateScenes()` で `currentStage.sceneCount/GetSceneAt(i)` 列挙
  - StageChanged イベント発火
- 依存: なし
- 受入: Prefab Mode 進入で `EnumerateScenes` が PreviewScene 1 つだけ返す

### T2.8: HierarchyDatabase rewrite (旧 OriginalHierarchyDatabase の改修)
- ファイル: `Editor/OriginalHierarchy/HierarchyDatabase.cs` (rename + rewrite)
- スコープ:
  - シーン列挙を `HierarchyStageBridge.EnumerateScenes` 経由に
  - `hierarchyChanged` 購読でデルタ更新
  - GameObject ID → 親 ID / 子 ID / depth のキャッシュ
- 依存: T2.7
- 受入: 5,000 GameObject Reload < 50ms

### T2.9: HierarchySelectionSync rewrite
- ファイル: `Editor/OriginalHierarchy/HierarchySelectionSync.cs` (rewrite)
- スコープ:
  - Push 経路 (TreeView → Selection): `Selection.SetSelectionWithActiveInstanceID(ids, activeID)`
  - Pull 経路 (Selection → TreeView): `selectionChanged` 購読で `m_State.SelectedIDs` を再計算
  - 再入ガード
- 依存: T1.2, T2.2
- 受入: 再入で stack overflow しない

### T2.10: HierarchyContextMenu 簡素化
- ファイル: `Editor/OriginalHierarchy/HierarchyContextMenu.cs` (simplify)
- スコープ:
  - `EditorInputDialog.ShowModalUtility` 経由のリネームを削除
  - GenericMenu で Cut/Copy/Paste/Duplicate/Delete/Rename/SelectChildren/SetAsDefaultParent
  - リネームは `OriginalHierarchyWindow.BeginRenameActiveItem()` を呼ぶだけ
- 依存: T2.3, T2.6
- 受入: 右クリック → Rename でインラインリネームが始まる

### T2.11: OriginalHierarchyWindow ライフサイクル
- ファイル: `Editor/OriginalHierarchy/OriginalHierarchyWindow.cs` (rewrite)
- スコープ:
  - `s_Instances` 静的リスト
  - OnEnable/OnDisable で全 event + ShortcutContext + Database/TreeView/StageBridge を対称に管理
  - `[SerializeField]` で TreeViewState 保持
  - `OnGUI` で ExecuteCommands → Toolbar → TreeView
- 依存: T2.1, T2.2, T2.3, T2.4, T2.6, T2.7, T2.8, T2.9
- 受入: Open → Close → Domain Reload → Open で state 復元、複数 Window 同時 OK

### T2.12: VirtualFolderManager 互換確認
- ファイル: `Editor/OriginalHierarchy/VirtualFolderManager.cs` (動作確認)
- スコープ: 新 TreeView API に合わせて変更が必要か確認、必要なら最小修正
- 依存: T2.2
- 受入: 既存仮想フォルダ機能が動く

---

## Phase 3: ProjectBrowser (T3.x) — Phase 1 後 (Phase 2 と並列可)

### T3.1: ProjectBrowserShortcutContext + Shortcuts
- ファイル: `Editor/ProjectBrowser/ProjectBrowserShortcutContext.cs`, `ProjectBrowserShortcuts.cs` (新規)
- 依存: T1.7
- 受入: Shortcut Manager に "IsuzuTools/ProjectBrowser/*" が並ぶ

### T3.2: ProjectBrowserDatabase rewrite (OnPostprocessAllAssets 5 引数 + delayCall batch)
- ファイル: `Editor/ProjectBrowser/ProjectBrowserDatabase.cs` (rewrite)
- スコープ:
  - `OnPostprocessAllAssets(imported, deleted, moved, movedFrom, didDomainReload)` 採用
  - `IsAssetImportWorkerProcess()` early return
  - `Dictionary<string, string>` path→guid 逆引き
  - `EditorApplication.delayCall` でバッチ化
  - `EditorApplication.projectChanged` 保険購読
  - `EnsureIntermediateFolders()` を毎 Reload で
- 依存: なし
- 受入: 100 ファイル一括 import で reload が 1 回しか発火しない

### T3.3: FilterEngine rewrite (AssetDatabase.FindAssets 直叩き)
- ファイル: `Editor/ProjectBrowser/FilterEngine.cs` (rewrite)
- スコープ:
  - 検索文字列をそのまま `AssetDatabase.FindAssets(query, folders)` に渡す
  - Saved Search Filter は廃止
  - chip 表示は別 (`FiltersPanel`)
- 依存: なし
- 受入: `t:Texture l:UI/Button` で正しい結果

### T3.4: FolderTreeView rewrite (TreeView<int> ベース)
- ファイル: `Editor/ProjectBrowser/FolderTreeView.cs` (rewrite)
- スコープ:
  - `UnityEditor.IMGUI.Controls.TreeView<int>` 継承
  - `BuildRoot()` / `BuildRows()` で ProjectBrowserDatabase からフォルダ階層を構築
  - `RowGUI`, `SelectionChanged`, `DoubleClickedItem`, `CanRename`, `RenameEnded`, `CanStartDrag`, `SetupDragAndDrop`, `HandleDragAndDrop`
- 依存: T3.2
- 受入: 1,000 フォルダで Reload < 100ms

### T3.5: AssetView rewrite (Tiles/List/Details)
- ファイル: `Editor/ProjectBrowser/AssetView.cs` (rewrite), `AssetTile.cs` (trim)
- スコープ:
  - 3 モード (Tiles/List/Details)
  - 選択: `SelectionAlgorithm` 利用、`lastClickedInstanceID` 永続化
  - キーボード: `ListKeyboardNavigator` + Enter (Open) / F2 (Rename) / Backspace (GoToParent)
  - サムネイル: `AssetPreview.GetAssetPreview` (非同期), Loading 中は Repaint
  - Cut フェード表示
- 依存: T1.1, T1.2, T1.3, T1.8, T3.2
- 受入: 50,000 assets で OnGUI < 8ms

### T3.6: AssetRenameAdapter + インラインリネーム
- ファイル: `Editor/ProjectBrowser/AssetRenameAdapter.cs` (新規)
- スコープ:
  - `IRenameTarget<string>` 実装: `RenameEnded` で `AssetDatabase.RenameAsset(path, newName)`
  - 失敗時は元に戻す
- 依存: T1.3, T3.5
- 受入: F2 → 行内編集 → Enter で AssetDatabase.RenameAsset

### T3.7: DragAndDropController rewrite
- ファイル: `Editor/ProjectBrowser/DragAndDropController.cs` (rewrite)
- スコープ:
  - `DragAndDropDelay` (6px)
  - Immutable Package は CanStartDrag で拒否
  - Move/Copy 判定 (Alt 修飾)
  - 外部ドロップ (`DragAndDrop.paths`) → `AssetDatabase.ImportAsset`
  - 既存の `Debug.Log` 残骸削除
- 依存: T1.4, T1.5
- 受入: Immutable Package へ Drop が Rejected

### T3.8: ProjectBrowserExecuteCommands
- ファイル: `Editor/ProjectBrowser/ProjectBrowserExecuteCommands.cs` (新規)
- スコープ:
  - Cut/Copy/Paste/Duplicate/SoftDelete/Delete/SelectAll/Find/FrameSelected
  - 内部で `IsuzuAssetClipboard` 利用
- 依存: T1.6
- 受入: Edit メニュー Cut/Copy/Paste が動作

### T3.9: ProjectBrowserAssetOperations 簡素化
- ファイル: `Editor/ProjectBrowser/ProjectBrowserAssetOperations.cs` (rewrite)
- スコープ:
  - `IsuzuAssetClipboard` を呼ぶだけのファサード
  - 自前モーダル (`EditorTextPrompt`) は新規作成のフォールバックのみ残す
- 依存: T1.6, T3.6, T3.8
- 受入: モーダル不要、全てインライン

### T3.10: NavigationHistory + Backspace 衝突解消
- ファイル: `Editor/ProjectBrowser/NavigationHistory.cs`, `Editor/Shared/EditorCommandRouter.cs` (修正)
- スコープ:
  - `EditorCommandRouter` から `Backspace → SoftDelete` を削除
  - `Backspace` をハードコードで `GoToParent` に
  - `Alt+LeftArrow/RightArrow` は `[Shortcut]` 経由
- 依存: T3.1
- 受入: Backspace で親フォルダへ移動、Delete で削除

### T3.11: ProjectBrowserWindow ライフサイクル
- ファイル: `Editor/ProjectBrowser/ProjectBrowserWindow.cs` (rewrite)
- スコープ:
  - `s_Instances` 静的リスト
  - OnEnable/OnDisable で全 event + ShortcutContext を対称に
  - `[SerializeField]` で Settings/lastClickedInstanceID 保持
  - 既存 `NavigationHistory` の OnDisable セーブを維持
- 依存: T3.1〜T3.10
- 受入: Open → Close → Domain Reload → Open で state 復元

### T3.12: ContextMenuController 整理
- ファイル: `Editor/ProjectBrowser/ContextMenuController.cs` (simplify)
- スコープ:
  - GenericMenu で Cut/Copy/Paste/Duplicate/Delete/Rename/NewFolder/Show in Explorer
  - Rename は `BeginRenameActiveItem()` を呼ぶだけ
- 依存: T3.6, T3.8
- 受入: 右クリックメニュー → Rename でインライン

---

## Phase 4: テスト & 仕上げ (T4.x)

### T4.1: SelectionAlgorithm テスト
- ファイル: `Editor/Shared/Selection/Tests/SelectionAlgorithmTests.cs` (新規)
- スコープ: 30+ ケース (None/Action/Shift/ShiftAction + 矢印 + 端境界)
- 依存: T1.1
- 受入: 全 PASS

### T4.2: RenameOverlay テスト
- ファイル: `Editor/Shared/Rename/Tests/IsuzuRenameOverlayTests.cs` (新規)
- スコープ: BeginRename → OnEvent → OnGUI → EndRename(accept/cancel) フル
- 依存: T1.3
- 受入: 全 PASS

### T4.3: DragAndDropDelay テスト
- ファイル: `Editor/Shared/DragAndDrop/Tests/DragAndDropDelayTests.cs` (新規)
- 依存: T1.4
- 受入: 5/6/7 px 境界

### T4.4: AssetClipboard テスト
- ファイル: `Editor/Shared/Clipboard/Tests/IsuzuAssetClipboardTests.cs` (新規)
- 依存: T1.6
- 受入: Move (with Undo), Copy, 衝突回避, Immutable 除外

### T4.5: HierarchyPrefabGuard テスト
- ファイル: `Editor/OriginalHierarchy/Tests/HierarchyPrefabGuardTests.cs` (新規)
- 依存: T2.5
- 受入: outermost root OK, 内部子 REJECT, Added override OK

### T4.6: HierarchyStageBridge テスト
- ファイル: `Editor/OriginalHierarchy/Tests/HierarchyStageBridgeTests.cs` (新規)
- 依存: T2.7
- 受入: Prefab Mode 進入で sceneCount=1

### T4.7: ProjectBrowserDatabase テスト
- ファイル: `Editor/ProjectBrowser/Tests/ProjectBrowserDatabaseTests.cs` (拡張)
- 依存: T3.2
- 受入: 5 引数 + WorkerProcess + delayCall バッチ

### T4.8: Smoke (Domain Reload 復元)
- ファイル: `Editor/OriginalHierarchy/Tests/SmokeTests.cs`, `Editor/ProjectBrowser/Tests/SmokeTests.cs` (新規)
- スコープ: Window Open → Close → AssetDatabase.Refresh (Domain Reload trigger) → Open → state が一致
- 依存: T2.11, T3.11
- 受入: state 完全一致

### T4.9: refactor-style 適合
- スコープ: 全新規ファイルに `/refactor-style` を実行し違反 0
- 依存: T2.x, T3.x 完了後
- 受入: 違反 0

### T4.10: 旧 EditorCommandRouter Backspace 削除確認
- ファイル: `Editor/Shared/EditorCommandRouter.cs` (修正確認)
- 依存: T3.10
- 受入: 旧 Backspace→SoftDelete マッピングが残っていないこと

### T4.11: ベンチマーク
- ファイル: `Editor/ProjectBrowser/ProjectBrowserDiagnostics.cs` (拡張)
- スコープ: Reload / OnGUI / Selection 計算の Stopwatch 採取
- 依存: 全完了後
- 受入: 設計 §8 の予算内

---

## タスク依存マトリクス

```
T1.1 SelectionAlgorithm ────┐
T1.2 SelectionSync          │
T1.3 IsuzuRenameOverlay     │
T1.4 DragAndDropDelay       │ ← Phase 1 (並列可)
T1.5 DropPositionResolver   │
T1.6 IsuzuAssetClipboard    │
T1.7 ShortcutContextBase    │
T1.8 ListKeyboardNavigator ─┘
        ↓
┌─── Phase 2 (OriginalHierarchy) ───┐    ┌─── Phase 3 (ProjectBrowser) ───┐
│ T2.1 ShortcutContext              │    │ T3.1 ShortcutContext           │
│ T2.2 TreeView                     │    │ T3.2 Database                  │
│ T2.3 RenameAdapter                │    │ T3.3 FilterEngine              │
│ T2.4 DragAndDrop                  │    │ T3.4 FolderTreeView            │
│ T2.5 PrefabGuard                  │    │ T3.5 AssetView                 │
│ T2.6 ExecuteCommands              │    │ T3.6 RenameAdapter             │
│ T2.7 StageBridge                  │    │ T3.7 DragAndDrop               │
│ T2.8 Database                     │    │ T3.8 ExecuteCommands           │
│ T2.9 SelectionSync                │    │ T3.9 AssetOperations           │
│ T2.10 ContextMenu                 │    │ T3.10 NavigationHistory + BS   │
│ T2.11 Window lifecycle ◆           │    │ T3.11 Window lifecycle ◆        │
│ T2.12 VirtualFolder                │    │ T3.12 ContextMenu              │
└─────────────────────────────────────┘    └─────────────────────────────────┘
        ↓                                                ↓
                Phase 4: テスト & 仕上げ (T4.1〜T4.11)
```

◆ = 各 Phase の最終統合タスク (他全タスク完了後)

## 推定工数

| Phase | タスク数 | 推定 |
|---|---|---|
| Phase 1 (Shared) | 8 | 中規模、共通基盤 |
| Phase 2 (OriginalHierarchy) | 12 | 大規模、書き換え多 |
| Phase 3 (ProjectBrowser) | 12 | 大規模、書き換え多 |
| Phase 4 (テスト) | 11 | 中規模 |
| 合計 | **43** | |

## チーム編成 (Agent Teams)

Phase 1 完了後、Phase 2 と Phase 3 は **2 つの並列ワーカーチーム** で進行:

- **Team A (OriginalHierarchy)**: T2.1〜T2.12 を Worker 1〜3 名で分担
- **Team B (ProjectBrowser)**: T3.1〜T3.12 を Worker 1〜3 名で分担
- **Team C (Shared)**: Phase 1 (T1.1〜T1.8) を 1 名で実装
- **Team T (テスト)**: Phase 4 を 1 名で実装

CodexCli のレビューゲートが Phase 1 完了時 / Phase 2,3 完了時 / Phase 4 完了時の 3 箇所に入る。
