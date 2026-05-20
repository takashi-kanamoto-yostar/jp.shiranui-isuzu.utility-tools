# Tasks: オリジナルHierarchyウィンドウ

実装タスク分解。各タスクは依存関係付き、推定行数付き。実装は Agent Teams 並列。

## T1. データモデル + Settings 永続化 (Foundation)

**依存**: なし
**ファイル**:
- `Editor/OriginalHierarchy/OriginalHierarchyData.cs` (~150行)
- `Editor/OriginalHierarchy/OriginalHierarchySettings.cs` (~200行)

**内容**:
- `NodeKind`, `HierarchyNode`, `VirtualFolder`, `ColumnState`, `OriginalHierarchyData` を定義
- `OriginalHierarchySettings` は static クラス、`ProjectSettings/IsuzuOriginalHierarchy.json` 読み書き
- `Load()`, `Save()`, `Get<T>()`, `Set()` を提供
- 起動時にJSON破損ならcatch + 空データで継続

**検収**: コンパイル通る、JSON保存/復元のラウンドトリップが動く。

## T2. Styles + USS (Foundation)

**依存**: なし
**ファイル**:
- `Editor/OriginalHierarchy/OriginalHierarchyStyles.cs` (~80行)
- `Editor/OriginalHierarchy/OriginalHierarchyUSS.uss` (~200行)

**内容**:
- ProjectBrowserStyles の色定数を全コピー (BackgroundDark, Selection, Hover, Accent等)
- USS変数 `--isuzu-bg-dark` 等を定義し、TreeView/Toolbar/Row 用クラスを定義
- アイコン用クラス: `.hierarchy-icon-visibility`, `.hierarchy-icon-lock`
- 選択/ホバー/foldout マーカーのスタイル

**検収**: USSが読み込まれ、デバッグウィンドウで色が確認できる。

## T3. VirtualFolderManager + GlobalObjectId運用 (Core)

**依存**: T1
**ファイル**:
- `Editor/OriginalHierarchy/VirtualFolderManager.cs` (~300行)

**内容**:
- `CreateFolder`, `DeleteFolder`, `RenameFolder`, `MoveMember`, `MoveFolder` (親変更)
- `ResolveMember(string memberId) → GameObject`:
  - `"instanceid:NNN"` → `EditorUtility.InstanceIDToObject`
  - GlobalObjectId文字列 → `GlobalObjectId.TryParse` → `GlobalObjectIdentifierToObjectSlow`
- `PromoteInstanceIdToGlobalObjectId(Scene scene)` — シーン保存後に呼ぶ
- `EditorSceneManager.sceneSaved` 購読、promote 実行
- 循環参照チェック (MoveFolder時)
- 内部データは `OriginalHierarchySettings` 経由で永続化

**検収**: フォルダ作成・移動・削除がJSONに反映、シーン保存前後でID形式が遷移する。

## T4. Database — シーン階層スキャン (Core)

**依存**: T1, T3
**ファイル**:
- `Editor/OriginalHierarchy/OriginalHierarchyDatabase.cs` (~250行)

**内容**:
- `Refresh()`: 全シーンスキャン → Node ツリー構築
- `BuildSceneNode(Scene scene) → HierarchyNode`
- `BuildGameObjectNode(Transform t) → HierarchyNode` (再帰)
- `IntegrateVirtualFolders(sceneNode)`: 該当シーンのフォルダ群をシーンノード配下に追加、所属GameObjectをフォルダ配下に再配置
- イベント `event Action Changed`
- `EditorApplication.hierarchyChanged` を購読、debounce 50ms で Refresh→Changed発火

**検収**: マルチシーンで各シーンがルート、配下にGameObjectツリー、フォルダがあれば仮想階層として表示される。

## T5. HierarchyTreeView — MultiColumnTreeView 構築 (UI)

**依存**: T2, T4
**ファイル**:
- `Editor/OriginalHierarchy/HierarchyTreeView.cs` (~400行)

**内容**:
- `MultiColumnTreeView` を生成
- 列定義: visibility(24px) / lock(24px) / name(stretch) / tag(80px) / layer(80px)
- `makeCell` / `bindCell` を各列ごとに実装
- データソース変換: `HierarchyNode` → `TreeViewItemData<HierarchyNode>` 再帰
- `SetRootItems()`、`Rebuild()` を公開
- `RefreshItem(id)` で個別更新
- カラム表示状態を `ColumnState` から読み込み・反映
- ヘッダー右クリックで列表示トグル

**検収**: ウィンドウに5列のツリーが表示、列リサイズ・並び替え動作、データ更新で再描画。

## T6. Toolbar — 検索 + ボタン (UI)

**依存**: T2
**ファイル**:
- `Editor/OriginalHierarchy/OriginalHierarchyToolbar.cs` (~200行)

**内容**:
- `ToolbarSearchField` (検索)
- `ToolbarButton`: Create Folder / Refresh / Settings
- `event Action<string> SearchChanged`
- `event Action CreateFolderClicked / RefreshClicked`
- USSクラス適用

**検収**: ツールバーが表示、検索ボックスに入力するとイベント発火。

## T7. FilterEngine — QueryEngine統合 (Core)

**依存**: T4
**ファイル**:
- `Editor/OriginalHierarchy/HierarchyFilterEngine.cs` (~200行)

**内容**:
- `UnityEditor.Search.QueryEngine<GameObject>` 初期化
- フィルタ追加: `t:` / `type:` / `tag:` / `l:` / `layer:`
- `Apply(string queryText, IEnumerable<GameObject> all) → HashSet<int> matchedInstanceIds`
- 空クエリ → 全件マッチ
- TreeView側は matchedInstanceIds に含まれないGameObject行を `display:none` で隠す（祖先・フォルダは祖先パスにマッチがあれば表示）

**検収**: `t:Light` 入力でLight所持GOのみ表示、`tag:Player`, `l:Default` も動作。

## T8. VisibilityController (Core)

**依存**: T4
**ファイル**:
- `Editor/OriginalHierarchy/HierarchyVisibilityController.cs` (~180行)

**内容**:
- `ToggleVisibility(HierarchyNode)`, `ToggleLock(HierarchyNode)`
- フォルダ/シーンノードは配下GO全てに伝播
- `IsHidden(HierarchyNode)`, `IsLocked(HierarchyNode)` — GO は SceneVisibilityManager に委譲、フォルダは全配下が hidden なら true 等
- `SceneVisibilityManager.visibilityChanged` 購読 → イベント発火

**検収**: 行クリックでアイコン切替、Scene Viewでも実際に非表示/ロック化される。フォルダトグルで配下伝播。

## T9. SelectionSync (Core)

**依存**: T5
**ファイル**:
- `Editor/OriginalHierarchy/HierarchySelectionSync.cs` (~120行)

**内容**:
- TreeView `selectionChanged` → `Selection.objects = ...` (GameObjectノードのみ)
- `Selection.selectionChanged` → TreeView.SetSelection(対応するnodeId群)
- `_suppressSync` フラグで循環防止

**検収**: 双方向選択同期、Inspectorが更新される。

## T10. DragAndDrop (UX)

**依存**: T5, T3
**ファイル**:
- `Editor/OriginalHierarchy/HierarchyDragAndDrop.cs` (~250行)

**内容**:
- TreeView の D&D コールバック実装
- `canStartDrag`: GameObject/Folder のみ許可、Scene不可
- `setupDragAndDrop`: `DragAndDrop.objectReferences = goList`、`SetGenericData("IsuzuHierarchyNodes", nodeIds)`
- `dragAndDropUpdate`: Move
- `handleDrop`:
  - GameObject onto GameObject → `Undo.SetTransformParent`
  - GameObject onto Folder → `VirtualFolderManager.MoveMember`
  - Folder onto Folder → `VirtualFolderManager.MoveFolder` (循環チェック)
  - Drop on Scene root → 親解除 + `SceneManager.MoveGameObjectToScene`
- SceneView へのドロップは `DragAndDrop.objectReferences` で自動的に動作

**検収**: ツリー内D&Dで親変更・フォルダ移動、SceneViewへドロップでGameObject選択。

## T11. ContextMenu (UX)

**依存**: T5, T3, T8
**ファイル**:
- `Editor/OriginalHierarchy/HierarchyContextMenu.cs` (~200行)

**内容**:
- TreeView 行で `ContextualMenuPopulateEvent` 購読
- メニュー:
  - Rename / Delete / Duplicate (Unity標準MenuCommand `Edit/Rename`等を `EditorApplication.ExecuteMenuItem`)
  - Create Empty Child
  - Create Folder Here
  - Move to Folder ▸ (全フォルダ列挙、フラットメニュー)
  - Frame in SceneView (`SceneView.FrameLastActiveSceneView`)
  - Cut/Copy/Paste

**検収**: 右クリックでメニュー表示、各項目で操作が反映される。

## T12. Window 統合 + メニュー登録 (Integration)

**依存**: T5, T6, T7, T8, T9, T10, T11
**ファイル**:
- `Editor/OriginalHierarchy/OriginalHierarchyWindow.cs` (~350行)

**内容**:
- `EditorWindow` 派生、`[MenuItem("Window/Isuzu/Hierarchy")]`
- `CreateGUI()`: Toolbar + TreeView + StatusBar 配置
- 全コントローラ初期化 + イベント配線
- `OnDisable()`: 購読解除 + Settings.Save()
- StatusBar: 表示Item数、Hidden数

**検収**: メニューから開く → 全機能が動作、ウィンドウ閉じ→開きで状態維持。

## 並列化計画

```
Phase A (並列): T1, T2
Phase B (並列): T3 (after T1), T6 (after T2)
Phase C (並列): T4 (after T1,T3), T7 (after T4 part)
Phase D (並列): T5 (after T2,T4), T8 (after T4)
Phase E (並列): T9 (after T5), T10 (after T5,T3), T11 (after T5,T3,T8)
Phase F: T12 (after all)
```

## チーム編成案 (Agent Teams)

| Worker | 担当 | Model |
|--------|------|-------|
| foundation | T1, T2 | opus (Lead) |
| folder-core | T3, T4 | sonnet |
| ui-view | T5, T6 | sonnet |
| ux-features | T7, T8, T9 | sonnet |
| interactions | T10, T11 | sonnet |
| integration | T12 (最後) | sonnet (Lead) |
