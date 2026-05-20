# Unity 6.1 独自Hierarchy 技術スタック調査

## MVP採用技術スタック

| 用途 | 採用API |
|------|---------|
| ビュー | `MultiColumnTreeView` (UI Toolkit) — 列: 可視/ロック/アイコン/名前/タグ |
| 階層取得 | `SceneManager.sceneCount` + `GetSceneAt(i).GetRootGameObjects()` (マルチシーン対応) |
| 変更検知 | `EditorApplication.hierarchyChanged` (debounce 50ms) |
| シーンライフ | `EditorSceneManager.sceneOpened / sceneClosed / activeSceneChangedInEditMode / newSceneCreated` |
| Undo | `Undo.undoRedoPerformed` + `Undo.postprocessModifications` |
| 仮想フォルダID | `GlobalObjectId.GetGlobalObjectIdSlow()` (HierarchyFavoritesData.cs参考) |
| 永続化 | `ProjectSettings/IsuzuOriginalHierarchy.json` (JsonUtility) |
| Visibility | `SceneVisibilityManager.instance.Hide() / Show() / IsHidden()` |
| Lock | `SceneVisibilityManager.instance.DisablePicking() / IsPickingDisabled()` |
| D&D | TreeView `reorderable=true` + `DragAndDrop.objectReferences` |
| 検索 | `UnityEditor.Search.QueryEngine<GameObject>` |

## MultiColumnTreeView の注意点

- 10万アイテム級だと `Rebuild()` コスト大 → `RefreshItem(id)` を使う
- `SetRootItems<T>` → 列ごとに `makeCell/bindCell` を登録
- `reorderable=true` でD&D並び替え組み込み対応

## 仮想フォルダ永続化制約

- **シーン保存前**: `assetGUID=null` → 未保存シーンはInstanceIDフォールバック、保存時にGlobalObjectIdへ昇格
- **シーンアンロード中**: 解決不可 → `sceneGuid`を別保持、該当シーンロード時に遅延解決
- **Play Mode/Build**: 使用不可 → Editor専用なので問題なし
- **Prefab Stage**: `PrefabStageUtility.GetCurrentPrefabStage()` で別管理

## データ構造案

```json
{
  "folders": [
    {
      "folderId": "guid-xxx",
      "name": "Enemies",
      "parentId": null,
      "sceneGuid": "scene-guid-xxx",
      "expanded": true,
      "color": null,
      "members": ["globalObjectId-1", "globalObjectId-2"]
    }
  ]
}
```

## 検索クエリ実装例

```csharp
var qe = new QueryEngine<GameObject>();
qe.AddFilter("t", go => go.GetComponents<Component>().Select(c => c.GetType().Name));
qe.AddFilter("tag", go => go.tag);
qe.AddFilter("l", go => LayerMask.LayerToName(go.layer));
var query = qe.ParseQuery("t:Light l:Default fire");
var hits = query.Apply(allGameObjects);
```

## 既存参考実装

- `Editor/HierarchyFavorites/HierarchyFavoritesData.cs` — GlobalObjectId+JSON永続化のリファレンス実装
- `Editor/ProjectBrowser/` — MultiColumnListView/TreeViewの利用例、USS+C#スタイル分離

## 参考

- https://docs.unity3d.com/6000.0/Documentation/Manual/UIE-uxml-element-MultiColumnTreeView.html
- https://docs.unity3d.com/ScriptReference/GlobalObjectId.html
- https://docs.unity3d.com/ScriptReference/SceneVisibilityManager.html
- https://docs.unity3d.com/6000.1/Documentation/ScriptReference/Search.QueryEngine_1.ParseQuery.html
