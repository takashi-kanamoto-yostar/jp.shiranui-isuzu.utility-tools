# Design: オリジナルHierarchyウィンドウ

## アーキテクチャ概要

ProjectBrowserの責務分割を踏襲する。UI Toolkit (`MultiColumnTreeView`) ベース、Editor専用。

```
Editor/OriginalHierarchy/
├── OriginalHierarchyWindow.cs        # EditorWindow本体 (レイアウト統合)
├── OriginalHierarchyData.cs          # データモデル (Node, Folder, ColumnState)
├── OriginalHierarchyDatabase.cs      # シーン階層スキャン + 仮想フォルダ統合
├── OriginalHierarchySettings.cs      # 永続化 (ProjectSettings/JSON)
├── OriginalHierarchyStyles.cs        # 色定数 (USS変数とミラー)
├── OriginalHierarchyUSS.uss          # UI Toolkit スタイル
├── OriginalHierarchyToolbar.cs       # 検索バー + 設定ボタン
├── HierarchyTreeView.cs              # MultiColumnTreeView ラッパ (列定義、bindCell)
├── VirtualFolderManager.cs           # 仮想フォルダ CRUD + GlobalObjectId解決
├── HierarchyFilterEngine.cs          # QueryEngine + 検索適用
├── HierarchySelectionSync.cs         # Selection 双方向同期
├── HierarchyVisibilityController.cs  # SceneVisibilityManager ラッパ + フォルダ伝播
├── HierarchyDragAndDrop.cs           # D&D ハンドラ (TreeView + SceneView)
└── HierarchyContextMenu.cs           # 右クリックメニュー
```

合計14ファイル目標。各ファイル400行以下を目安。

## データモデル

### NodeKind

```csharp
public enum NodeKind { Scene, Folder, GameObject }
```

### HierarchyNode (ランタイム表現、TreeViewに渡す)

```csharp
public sealed class HierarchyNode
{
    public NodeKind Kind;
    public string Id;              // SceneGuid / FolderId(GUID) / GlobalObjectIdString
    public string Name;
    public GameObject GameObject;  // Kind==GameObject の場合のみ
    public Scene Scene;            // Kind==Scene の場合のみ
    public string FolderId;        // 所属フォルダ (任意)
    public List<HierarchyNode> Children = new();
    public HierarchyNode Parent;
}
```

### VirtualFolder (永続化対象)

```csharp
[Serializable]
public sealed class VirtualFolder
{
    public string FolderId;        // GUID
    public string Name;
    public string ParentFolderId;  // null=ルート
    public string SceneGuid;       // 所属シーン
    public bool Expanded;
    public List<string> Members;   // GlobalObjectId文字列 or "instanceid:NNN"
}
```

### ColumnState (永続化対象)

```csharp
[Serializable]
public sealed class ColumnState
{
    public string Key;             // "visibility" | "lock" | "name" | "tag" | "layer"
    public bool Visible;
    public float Width;
}
```

### OriginalHierarchyData (永続化ルート)

```csharp
[Serializable]
public sealed class OriginalHierarchyData
{
    public List<VirtualFolder> Folders = new();
    public List<ColumnState> Columns = new();
    public float ToolbarSearchHistorySize = 0;  // reserved
}
```

## 保存先

`ProjectSettings/IsuzuOriginalHierarchy.json`、`JsonUtility.ToJson(data, prettyPrint:true)`。

## 主要コンポーネント設計

### OriginalHierarchyWindow

- メニュー `Window/Isuzu/Hierarchy` で開く
- `CreateGUI()`:
  - Toolbar (`OriginalHierarchyToolbar`) を上に
  - `HierarchyTreeView` を中央に
  - StatusBar (Label) を下に
- イベント購読:
  - `EditorApplication.hierarchyChanged` → debounce 50ms → `Database.Refresh()` → `TreeView` 差分更新
  - `EditorSceneManager.sceneOpened/sceneClosed/newSceneCreated/sceneSaved` → 同上
  - `EditorSceneManager.activeSceneChangedInEditMode` → 同上 (アクティブシーン切替時の再構築)
  - `Selection.selectionChanged` → `SelectionSync.OnUnitySelectionChanged()`
  - `Undo.undoRedoPerformed` → 同上
- `OnDisable()` で全購読解除 + Settings.Save()

### OriginalHierarchyDatabase

- `Refresh()`:
  1. 全Sceneをスキャン (`SceneManager.sceneCount` → `GetSceneAt(i)`)
  2. 各シーンをルートNode化
  3. `Scene.GetRootGameObjects()` → 再帰でNodeツリー構築
  4. `VirtualFolderManager` から該当シーンのフォルダ群を取得
  5. フォルダ所属GameObjectをフォルダノード配下に移動 (元の親Transformからは外さない、表示上だけ)
- 結果は `RootNodes: List<HierarchyNode>` として保持

### VirtualFolderManager

- `CreateFolder(string sceneGuid, string parentFolderId, string name) → folderId`
- `DeleteFolder(folderId, bool recursive = false)`:
  - `recursive=false` (デフォルト): 子フォルダ・メンバーを **削除対象フォルダの親フォルダに昇格** (親がnullならルート)
  - `recursive=true`: 子フォルダ・孫フォルダも全て削除。GameObjectメンバーはルートへ戻る (GameObject自体は削除しない)
  - これにより要件M4「中身は削除しない=ルートに戻る」とネスト時の挙動が一意に決まる
- `MoveMember(globalObjectId, fromFolderId, toFolderId)`
- `ResolveMember(string memberId) → GameObject` — GlobalObjectId / instanceid: のどちらも対応
- `PromoteInstanceIdToGlobalObjectId()` — シーン保存時に呼ぶ
- データ読み書きは `OriginalHierarchySettings` 経由

### GlobalObjectId 運用

- **シーン保存済み**: `GlobalObjectId.GetGlobalObjectIdSlow(go).ToString()`
- **シーン未保存**: `"instanceid:" + go.GetInstanceID().ToString()` でフォールバック
- シーン保存時 (`EditorSceneManager.sceneSaved`): 全 instanceid: メンバーを GlobalObjectId へ書き換え
- シーンアンロード中: メンバーIDは残し、シーンロード時に `GlobalObjectId.GlobalObjectIdentifierToObjectSlow()` で復元

### HierarchyTreeView (MultiColumnTreeView ラッパ)

- 列定義 (`Columns`):
  - `visibility` (24px, アイコン) — makeCell: VisualElement w/ Image, bindCell: VisibilityController から状態取得
  - `lock` (24px, アイコン)
  - `name` (Stretch) — Foldout含む。アイコン+名前
  - `tag` (80px)
  - `layer` (80px)
- `SetRootItems(database.RootNodes)`
- `reorderable = true`
- D&Dは `HierarchyDragAndDrop` に委譲

### HierarchyFilterEngine

- `QueryEngine<GameObject>` を初期化:
  - `t:` (or `type:`) → `go.GetComponents<Component>().Select(c => c.GetType().Name)`
  - `tag:` → `go.tag`
  - `l:` (or `layer:`) → `LayerMask.LayerToName(go.layer)`
  - Search text (フィルタなし) → 部分一致
- `ApplyFilter(query string) → HashSet<int> matchedInstanceIds`
- **データレベルでフィルタ**: Database が `RootNodesFiltered` を構築 (一致ノード + その祖先のみ含む新ツリー) して TreeView.SetRootItems に渡し直す。`display:none` による仮想化干渉を回避。
- 空クエリは全件含むツリーを返す

### HierarchyVisibilityController

- `ToggleVisibility(HierarchyNode node)`:
  - GameObject → `SceneVisibilityManager.instance.ToggleVisibility(go, true)`
  - Folder → 配下全GameObjectに伝播
  - Scene → 配下全GameObjectに伝播 (実質Scene全体)
- `ToggleLock(HierarchyNode node)`:
  - GameObject → `DisablePicking(go, true)` トグル
  - Folder/Scene → 配下伝播
- `IsHidden/IsLocked` はSceneVisibilityManagerに委譲

### HierarchySelectionSync

- TreeView selection change → `Selection.objects = nodes.Where(n => n.Kind==GameObject).Select(n => n.GameObject)`
- `Selection.selectionChanged` → TreeView.SetSelection(対応する node.Id 群)
- 循環防止フラグ `_suppressSync`

### HierarchyDragAndDrop

- `TreeView.canStartDrag` → Node が GameObject か Folder のみ許可
- `setupDragAndDrop` → `DragAndDrop.objectReferences = goList`、`SetGenericData("IsuzuHierarchyNodes", nodeIds)`
- `dragAndDropUpdate` → `DragAndDropVisualMode.Move`
- `handleDrop`:
  - ドロップ先が GameObject (子化) → `Undo.SetTransformParent(child, newParent, "Reparent")`
  - ドロップ先が同一親の sibling 間 (Between Items) → `Undo.RegisterCompleteObjectUndo(transform, "Reorder")` → `transform.SetSiblingIndex(newIndex)` (同一親内の並び替え)
  - 親変更を伴う sibling 間ドロップ → SetTransformParent → SetSiblingIndex の順
  - ドロップ先が Folder → `VirtualFolderManager.MoveMember(globalId, oldFolderId, newFolderId)`
  - ドロップ先が Scene Root → 親解除 + `SceneManager.MoveGameObjectToScene`
- TreeView の drop hint position (Inside / Before / After) を判定して上記を分岐

### HierarchyContextMenu

- TreeView の `EventBase` ContextualMenuPopulateEvent を購読
- メニュー:
  - Rename (F2 ショートカット)
  - Delete
  - Duplicate
  - Create Empty Child
  - Create Folder Here
  - Move to Folder ▸ (サブメニュー、全フォルダ列挙)
  - Frame in SceneView (F)
  - Cut / Copy / Paste (Unity標準コマンド呼び出し)

## イベント・フロー図

```
[hierarchyChanged] -> Database.Refresh() -> TreeView.Rebuild()
[sceneSaved] -> VirtualFolderManager.PromoteInstanceIds()
[Toolbar 検索] -> FilterEngine.Apply() -> TreeView.RefreshItems()
[TreeView行クリック (Visibility)] -> VisibilityController.Toggle() -> RefreshItem
[TreeView行D&D] -> DragAndDrop.HandleDrop() -> Database.Refresh() -> Rebuild
[Selection.changed] -> SelectionSync.OnUnitySelectionChanged() -> TreeView.SetSelection
```

## スタイル方針

- `OriginalHierarchyUSS.uss` で USS 変数定義 (ProjectBrowserUSS と同じ `--isuzu-*` 接頭辞)
- `OriginalHierarchyStyles.cs` に C# 側 Color 定数を保持 (USS と値を一致させる)
- 既存ProjectBrowserStylesと**色を統一**

## エラーハンドリング

- GlobalObjectId 解決失敗 (シーンアンロード等) → メンバーIDは残す、UIで表示しない
- 永続化JSON破損 → catch して空データで起動、ログにWarning
- 仮想フォルダの循環参照 → CreateFolder/Move時にチェック、拒否

## テスト戦略

- MVPでは EditMode テストは省略 (時間制約)
- 手動テスト項目:
  1. 新規シーンでウィンドウを開く → ツリー表示
  2. フォルダ作成 → D&Dで GameObject 投入 → シーン保存 → 再オープン → 維持確認
  3. `t:Light` 検索 → Light所持GO のみ表示
  4. フォルダのVisibilityトグル → 配下全GO が非表示化
  5. Hierarchyで選択 → Inspector更新
  6. Undo/Redo: GameObject親変更、フォルダ作成 (Phase 2)

## 既知の制約 (MVP)

- Prefab Stage非対応 (Phase 2)
- フォルダのUndoはPhase 2
- パフォーマンス: 10,000オブジェクト想定。100,000はPhase 2でバーチャライズ最適化
- 検索: ANDのみ。OR/() はPhase 2

## パフォーマンス戦略 (M2 補足)

- **差分更新優先**: `hierarchyChanged` 発火時、新旧Nodeツリーを比較し、変更のあったサブツリーのみ TreeView.RefreshItems に渡す。フル `Rebuild()` はシーンロード時とフィルタ変更時のみ。
- **debounce 50ms**: 連続変更を集約
- **Lazy expand**: シーンノードは初期折りたたみ。10K GO シーンでも初回描画は数百行程度に抑える
- **キャッシュ**: GameObject の Tag/Layer 値はバインド時に取得 (毎フレーム評価不要、`RefreshItem` 時のみ再評価)
- ベンチマーク基準: 10K GameObject、シーン1個、フォルダ50個で 60fps 維持を目標
