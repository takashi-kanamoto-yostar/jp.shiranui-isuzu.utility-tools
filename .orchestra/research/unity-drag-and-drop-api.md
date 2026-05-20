# Unity DragAndDrop 完全 API

調査対象: Unity 6.1 (UnitySource)
主参照: `Editor/Mono/DragAndDrop.bindings.cs`, `Editor/Mono/GUI/TreeView/*`, `Editor/Mono/ProjectBrowser/ProjectWindowUtil.cs`, `Editor/Mono/Prefabs/PrefabUtility.cs`, `Editor/Mono/Prefabs/PrefabReplaceUtility.cs`

---

## 1. API 一覧

すべて `UnityEditor.DragAndDrop` (static class)。Native bindings 経由で IMGUI/OS のドラッグセッションを操作する。

| Member | 型 | 用途 |
| --- | --- | --- |
| `PrepareStartDrag()` | static void | ドラッグデータ全消去 (`paths=null`, `objectReferences=空`, `visualMode=None`, `s_GenericData=null`)。MouseDown 直後・StartDrag 直前に必ず呼ぶ。`DragUpdated/DragPerform/DragExited` イベント中に呼ぶと `LogError`。`DragAndDrop.bindings.cs:204-222` |
| `StartDrag(string title)` | static void | OS にドラッグセッション開始を通知。`MouseDown`/`MouseDrag` 以外で呼ぶと `LogError`。`title` は OSX のみカーソル横に表示。`DragAndDrop.bindings.cs:225-235` |
| `AcceptDrag()` | static extern void | `DragPerform` 受信側がドロップを「受理」したと宣言。これを呼ばないと visualMode を返してもドロップ完了扱いにならない。`DragAndDrop.bindings.cs:264` |
| `objectReferences` | static `Object[]` get/set | ドラッグ中の Object 配列 (主データ)。`DragAndDrop.bindings.cs:259` |
| `paths` | static `string[]` get/set | ドラッグ中のファイルパス配列 (Asset path もしくは OS のフルパス)。`DragAndDrop.bindings.cs:260` |
| `visualMode` | static `DragAndDropVisualMode` get/set | 現在のカーソル表示モード。`None`(=未処理)、`Copy`、`Link`、`Move`、`Generic`、`Rejected`。`DragAndDropVisualMode` 定義: `DragAndDrop.bindings.cs:14-22` |
| `activeControlID` | static int get/set | フィールド (ObjectField 等) が「自分がドラッグ受信中」を視覚的に示すための ID。`GUI.ObjectField.cs:263-267` 参照 |
| `SetGenericData(string type, object data)` | static void | 型タグ付きの任意データを Hashtable に格納。`DragAndDrop.bindings.cs:252-257` |
| `GetGenericData(string type)` | static object | 上記の取得。無ければ `null`。`DragAndDrop.bindings.cs:244-249` |
| `HasGenericDragData()` | private (`[RequiredByNativeCode]`) | ネイティブ判定用。s_GenericData の有無を返す。`DragAndDrop.bindings.cs:238-241` |
| `AddDropHandler(...)` / `RemoveDropHandler(...)` | static | 4 種 (`ProjectBrowserDropHandler`, `SceneDropHandler`, `HierarchyDropHandler`, `InspectorDropHandler`) の delegate を window 単位で追加・除去。`DragAndDrop.bindings.cs:272-329` |
| `HandleDelayedDrag(Rect, int id, Object)` | internal static bool | MouseDown→閾値超過 MouseDrag で `PrepareStartDrag+StartDrag` を自動実行する汎用ヘルパ。`DragAndDrop.bindings.cs:167-201` |
| `DragAndDropDelay` | internal class (`ProjectWindowUtil.cs:27-35`) | `mouseDownPosition` を保持し `CanStartDrag()` がマウス移動 >6 px で true |
| `HierarchyDropFlags` | `[Flags] enum` | `None / DropUpon / DropBetween / DropAfterParent / SearchActive / DropAbove`。`DragAndDrop.bindings.cs:24-33` |
| `DragAndDropWindowTarget` | struct (定数) | `projectBrowser` / `sceneView` / `hierarchy` / `inspector` の `int` ハンドラ ID (string ハッシュ)。`DragAndDrop.bindings.cs:35-41` |

**重要な内部メソッド (パブリック化されていない)**

| Method | 用途 |
| --- | --- |
| `DropOnProjectBrowserWindow(int, string, bool)` | `Drop(projectBrowser, ...)` を呼ぶ薄ラッパ。Tree view の `DoDrag` から委譲される。`DragAndDrop.bindings.cs:99-102` |
| `DropOnHierarchyWindow(int dropTargetID, HierarchyDropFlags, Transform parent, bool perform)` | 上記 Hierarchy 版。`DragAndDrop.bindings.cs:114-117` |
| `DropOnSceneWindow(Object, Vector3 world, Vector2 viewport, Transform, bool)` | SceneView 版。`DragAndDrop.bindings.cs:104-107` |
| `DropOnInspectorWindow(Object[], bool)` | Inspector 版 |
| `Drop(int dropDstId, params object[])` | 全 Drop の中継。登録された handler を **後から登録した順 (`i = Count-1; i--`)** で呼び、最初に `None` 以外を返したものを採用。`DragAndDrop.bindings.cs:119-141` |

**Default handler** (`m_DropHandlers` 初期化時に自動登録):
- `DefaultProjectBrowserDropHandler` → `DefaultProjectBrowserDropHandlerImpl` → `InternalEditorUtility.ProjectWindowDrag` (native)。`DragAndDrop.bindings.cs:51, 143-164`
- `DefaultInspectorDropHandler` → `InternalEditorUtility.InspectorWindowDrag`
- `DefaultHierarchyDropHandler` → `InternalEditorUtility.HierarchyWindowDragByID` (native)。`InternalEditorUtility.bindings.cs:288-295`

`AddDropHandler` で追加した custom handler は **後勝ち** (default より先に走り、Non-None を返せば default はスキップされる)。

---

## 2. DragAndDropDelay (遅延起動)

### 仕組み

`DragAndDropDelay` (`ProjectWindowUtil.cs:27-35`) は `mouseDownPosition` を持つ単純なクラスで、`CanStartDrag()` は `Vector2.Distance(mouseDownPosition, Event.current.mousePosition) > 6` を返す。**6 ピクセル** が閾値。

これを `GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID)` で controlID ごとに保持し、`MouseDown` で位置を記録、`MouseDrag` で `CanStartDrag()` を判定する。

### 標準実装パターン (PrepareStartDrag + StartDrag を遅延)

```
case EventType.MouseDown:
    if (rect.Contains(evt.mousePosition) && evt.button == 0)
    {
        GUIUtility.hotControl = controlID;
        var delay = (DragAndDropDelay)GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID);
        delay.mouseDownPosition = evt.mousePosition;
        evt.Use();
    }
    break;
case EventType.MouseDrag:
    if (GUIUtility.hotControl == controlID)
    {
        var delay = (DragAndDropDelay)GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID);
        if (delay.CanStartDrag())
        {
            StartDrag(...);          // PrepareStartDrag + objectReferences/paths/SetGenericData + DragAndDrop.StartDrag
            GUIUtility.hotControl = 0;
        }
        evt.Use();
    }
    break;
```

### 実装箇所

| ファイル:行 | 用途 |
| --- | --- |
| `DragAndDrop.bindings.cs:167-201` | `DragAndDrop.HandleDelayedDrag(Rect, int id, Object)` — Object 1 件をドラッグする「ワンライナ」版。MouseDown と MouseDrag を 1 関数で処理 |
| `ObjectListLocalGroup.cs:332-400` | ProjectBrowser アイコン表示の D&D。MouseDown で `delay.mouseDownPosition`、MouseDrag で `delay.CanStartDrag()` → `StartDrag(...)` |
| `ObjectListLocalGroup.cs:359, 391` | `GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID)` 経由で生成 |
| `EditorGUI.cs:2325` | NumberField の値ドラッグでは `(Event.current.mousePosition - s_DragStartPos).sqrMagnitude > kDragDeadzone` という別判定 (D&D 自体ではないが類似) |

**TreeView 系は `DragAndDropDelay` を直接持たない**。代わりに `TreeViewController` 側が MouseDown→MouseDrag の距離を内部判定し、`TreeViewDragging.CanStartDrag()` (上書き可) を呼んでから `StartDrag()` する。Project/Hierarchy も TreeView 経由のため delay は TreeViewController に隠蔽されている。**自作の IMGUI ベース UI を書く時のみ自分で `DragAndDropDelay` を使う。**

---

## 3. Drop position 判定

### 定義

```
TreeViewDragging<TIdentifier>.DropPosition { Upon = 0, Below = 1, Above = 2 }
```
`TreeViewDragging.cs:44-49`

### アルゴリズム (`TreeViewDragging.TryGetDropPosition`, `TreeViewDragging.cs:207-261`)

```csharp
float halfBetween = item.CanBeParent ? gui.halfDropBetweenHeight : itemRect.height * 0.5f;
if (itemRect.Contains(mouse))
{
    if (mouse.y >= itemRect.yMax - halfBetween) return Below;
    if (mouse.y <= itemRect.yMin + halfBetween) return Above;
    return Upon;
}
// itemRect の外側 (隙間) でも、次行の上半分 / 先頭行の上 4px を吸収
```

- **`halfDropBetweenHeight = 4f`** (`TreeViewGUI.cs:46, 51`)。すなわち **「行の上下 4px が Above/Below 帯、中央が Upon」**。
- ただし「親になれないアイテム」(`CanBeParent == false`、例: Scene Header 上のシーンアセットなど非フォルダ) は `Upon` を消し、行全体が Above/Below に分割される (`half = height * 0.5`)。
- 行間の隙間に入った場合は次行 Top 半分を Below 扱いし、先頭行の 4px 上方も Above として吸収する。

### Indent (depth) 推定

`TreeViewDragging.HandleSiblingInsertionAtAvailableDepthsAndChangeTargetIfNeeded` (`TreeViewDragging.cs:151-205`)

- `getIndentLevelForMouseCursor` delegate (オーナーが供給する `int Function()`) に **マウス X 座標 → 親候補 depth** を聞き、`cursorDepth >= maxDepth` かどうかで `targetItem` を祖先側へ昇格させる。
- `maxDepth = prevItem.depth + (expanded parent && hovering between parent and 1st child ? 1 : 0)`
- `minDepth = nextItem.depth` (次行の深さ)
- これにより「展開済み親の直下と、その親の隣の depth に同時にカーソルがある」ような曖昧な行間でも、X 座標で depth を決定できる。
- 標準実装 (`AssetOrGameObjectTreeViewDragging`) は `getIndentLevelForMouseCursor` を未設定。SceneHierarchy 等は自前で実装。

### Auto-expand (folder 上ホバーで展開)

`TreeViewDragging.HandleAutoExpansion` (`TreeViewDragging.cs:429-463`)

- `k_DropExpandTimeout = 0.7` 秒 (`TreeViewDragging.cs:52`)
- 同じ controlID 上に **0.7 秒静止** したら `m_TreeView.data.SetExpanded(targetItem, true)`
- 元の展開状態を `m_DropData.expandedArrayBeforeDrag` に保存し、`DragCleanup(revertExpanded:true)` で復元する (ドロップ非受理時のみ)。

### マーカー描画

- `Upon`: `m_DropData.dropTargetControlID = TreeViewController.GetItemControlID(target)` を立てて GUI 側がハイライト
- `Above/Below`: `m_DropData.insertionMarkerYPosition` + `drawRowMarkerAbove` を設定、GUI が横棒ラインを描く
- `didChangeTargetToAncestor` の場合は `ancestorControlID` を別途設定して、祖先側にもインジケータを出す

---

## 4. GenericData の慣習

`DragAndDrop.SetGenericData(string key, object value)` は **「自分が始めたドラッグかどうかを判別する」「OS の paths/objectReferences では表現できない補足情報を運ぶ」** ために使う。

### 公式に使われている key

| Key (定数) | 値 | 設定者 | 参照者 | 用途 |
| --- | --- | --- | --- | --- |
| `"DraggingFavorite"` (`ProjectWindowUtil.k_DraggingFavoriteGenericData`) | `int` (instanceID) | `ProjectWindowUtil.StartDrag`:773 | `ProjectBrowserColumnOneTreeViewDragging.DoDrag`:501 | SavedSearchFilter (お気に入り) のドラッグ判別 |
| `"IsFolder"` (`ProjectWindowUtil.k_IsFolderGenericData`) | `"isFolder"` / `""` | `ProjectWindowUtil.StartDrag`:780 | `ProjectBrowserColumnOneTreeViewDragging.DoDrag`:526 | フォルダだけを「フィルタ化」できるよう判別 |
| `"SceneHeaderList"` (`kSceneHeaderDragString`) | `List<Scene>` | `GameObjectsTreeViewDragging.StartDrag`:102 | `GameObjectsTreeViewDragging.DoDragScenes`:374 | Scene Header のドラッグ並び替え vs 新規 Scene 追加の区別 |
| `"BuildPlayerSceneTreeViewItem"` | `List<int>` | `BuildPlayerSceneTreeView.SetupDragAndDrop`:284 | 同 GetDragAndDropOnItem:171 | Build Settings 内部並び替え判別 |
| `"CustomDragData"` / `"CustomDragID"` | 任意 | `ColumnView.cs:286`, `ListViewShared.cs:450` | 同ファイル内 | 各種カスタム IMGUI 制御 |
| `"DraggingPreset"` | int | `PresetLibraryEditor.cs:528` | | プリセットライブラリ |
| `k_DraggingModeKey` | enum | `EditorDragging.cs` (Inspector) | | Inspector 内コンポーネント並び替え |

### 慣習パターン

```csharp
// StartDrag 側
DragAndDrop.PrepareStartDrag();
DragAndDrop.objectReferences = ...;
DragAndDrop.SetGenericData("MyToolDragKind", new MyDragPayload(...));
DragAndDrop.StartDrag(title);

// DoDrag 側
var payload = DragAndDrop.GetGenericData("MyToolDragKind") as MyDragPayload;
if (payload == null)
    return DragAndDropVisualMode.None; // 外部由来 → 無視
// 自分が始めたドラッグなので並び替えロジックを実行
```

`null` が返ってきたら「他人 (Project Browser・OS など) が始めたドラッグ」と判別できる。
DragCleanup 時には `SetGenericData(key, null)` で明示的にクリアする慣例あり (`AssetOrGameObjectTreeViewDragging.cs:346-351`)。

---

## 5. 外部ドロップ (OS → Editor)

### 経路

- OS からファイルをドロップすると **`DragAndDrop.paths`** に OS の絶対パス配列が入る。`objectReferences` は空のまま。
- ProjectBrowser に対しては native (`InternalEditorUtility.ProjectWindowDrag`) が `DragAndDrop.paths` を受け取り、`AssetDatabase` の自動インポート (Move/Copy + Refresh) を実行する。これは `DragAndDrop.bindings.cs:99-164` の `DefaultProjectBrowserDropHandlerImpl` → native `ProjectWindowDrag` (`InternalEditorUtility.bindings.cs:285`) に委譲される。
- Asset の内部移動 (Project 内 → Project 内別フォルダ) も同じ `paths` 経路で `ProjectWindowDrag` が処理する。同一ルート判定はネイティブ側。

### 参照実装

| ファイル:行 | 内容 |
| --- | --- |
| `DragAndDrop.bindings.cs:143-164` | `DefaultProjectBrowserDropHandlerImpl` — `HierarchyProperty.Find` でターゲット解決後、Package 内なら `PackageManager.PackageInfo.FindForAssetPath` で再検索 |
| `BuildPlayerSceneTreeView.cs:210-247` | `DragAndDrop.paths` から `SceneAsset` のみフィルタして Build Settings に追加 (外部ドロップ受理の好例) |
| `Sprites/SpriteUtility.cs:50` | `HandleSpriteSceneDrag(..., DragAndDrop.objectReferences, DragAndDrop.paths, ...)` — SceneView へのスプライト/画像ドロップで paths 経由 |
| `AudioContainerListDragAndDropManipulator.cs:40` | `foreach (var path in DragAndDrop.paths)` — 外部音声ファイルを取り込む |

### 受理時の作法

```csharp
case EventType.DragUpdated:
    bool acceptable = DragAndDrop.paths.Any(p => HasMyExtension(p));
    DragAndDrop.visualMode = acceptable ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
    evt.Use();
    break;
case EventType.DragPerform:
    if (validPaths) {
        DragAndDrop.AcceptDrag();
        ImportPaths(DragAndDrop.paths);  // 自分で AssetDatabase.ImportAsset 等を呼ぶ
    }
    evt.Use();
    break;
```

`AcceptDrag()` を呼ばないと OS 側のドラッグ完了扱いにならず、複数ハンドラがある場合に次のハンドラへ伝播してしまう (`ObjectListLocalGroup.cs:412-414` 参照)。

---

## 6. Hierarchy ⇔ Project の双方向 D&D

### Project → Hierarchy (Prefab Instantiate)

#### 経路 1: Hierarchy へドロップ

1. `GameObjectsTreeViewDragging.DoDrag` (`AssetOrGameObjectTreeViewDragging.cs:135-227`)
2. `PrefabReplaceUtility.GetDragVisualModeAndShowMenuWithReplaceMenuItemsWhenNeeded` をまず呼び、Prefab 置換メニューを出すか判定 (`PrefabReplaceUtility.cs:145-200`)
   - `EditorGUI.actionKey` (Ctrl/Cmd) または `!draggingUpon` で「置換メニュー」モード
   - メニュー: `MenuActionForConvertAndReplacePrefabInstance` (置換) / `MenuActionForInstantiateDraggedPrefabAsChild` (子として追加) / Cancel
3. メニュー無しの通常パス: `DragAndDrop.DropOnHierarchyWindow(targetInstanceID, HierarchyDropFlags, parent, perform)` → native `HierarchyWindowDragByID` (`InternalEditorUtility.bindings.cs:291-295`) が **`PrefabUtility.InstantiatePrefab`** を内部で実行 (native コード側)。
4. C# 側で明示的 Instantiate が必要なケースは `PrefabUtility.InstantiateDraggedPrefabUpon(droppedUponGameObject, prefabAssetRoot)` (`PrefabUtility.cs:2597-2600`)。

#### 経路 2: SceneView へドロップ

`GameObjectInspector.OnSceneDragInternal` (`Inspector/GameObjectInspector.cs:1289-1416`)
- `DragUpdated` で `PrefabUtility.InstantiatePrefab(prefabAssetRoot, destinationScene)` を **プレビュー用に即実行**、`HideFlags.HideInHierarchy` を付けて表示は伏せる。
- `HandleUtility.PlaceObject(mousePosition, out point, out normal)` (`HandleUtility.cs:1782`) でレイキャストして配置位置を毎フレーム更新。
- `DragPerform` で `DragPerform(sceneView, m_DragObject, go)` (`GameObjectInspector.cs:1418-1459`): hideFlags を 0 に戻し `Undo.RegisterCreatedObjectUndo` + **`DragAndDrop.AcceptDrag()`**。
- `DragExited` で未完了プレビュー (`m_DragObject`) を破棄。

`PrefabUtility.InstantiatePrefab` のオーバーロード: `PrefabUtility.cs:2324-2338` (parent 指定 / Scene 指定あり)。

### Hierarchy → Project (Prefab 化 / 並び替え)

- 同様に `GameObjectsTreeViewDragging.StartDrag` (`AssetOrGameObjectTreeViewDragging.cs:78-131`) で `DragAndDrop.objectReferences = GetDragAndDropObjects(...)` をセットして StartDrag。
- ProjectBrowser へドロップされると **default handler の native `ProjectWindowDrag`** が `objectReferences` 中の `GameObject` が **シーン内のオブジェクト** (= Persistent でない) と判定し、`PrefabUtility.SaveAsPrefabAssetAndConnect` (`PrefabUtility.cs:2247-2299`) 相当を内部実行して新規 Prefab Asset を作る。これは native 側ロジック。
- C# 側で明示的に同じことをするには `PrefabUtility.SaveAsPrefabAssetAndConnect(instanceRoot, assetPath, InteractionMode.UserAction)`。

### 順序まとめ

```
Project drag start → ProjectWindowUtil.StartDrag()
                         ├ DragAndDrop.PrepareStartDrag()
                         ├ DragAndDrop.objectReferences = [...prefab asset...]
                         ├ DragAndDrop.paths           = [...asset path...]
                         ├ DragAndDrop.SetGenericData("IsFolder", ...)
                         └ DragAndDrop.StartDrag(title)
                              ↓
Hierarchy hover/drop → GameObjectsTreeViewDragging.DoDrag()
                         ├ DropPosition 判定
                         ├ PrefabReplaceUtility.GetDragVisualMode... (置換メニュー判定)
                         └ DragAndDrop.DropOnHierarchyWindow(...)
                              └ native: PrefabUtility.InstantiatePrefab in scene
                                   └ DragAndDrop.AcceptDrag (in FinalizeDragPerformed → TreeViewDragging.cs:397-427)
```

---

## 7. Move vs Copy / Alt 修飾子

### Hierarchy 内並び替え

- 同一 Scene 内: `DragAndDropVisualMode.Move` (デフォルト) — `GameObjectsTreeViewDragging.DoDrag` 経由 native 判定
- 異なる Scene 間: 同上 Move
- `Event.current.alt` が押されていると **「Additive を non-loading で開く」「コピー」** の指示 (`AssetOrGameObjectTreeViewDragging.cs:408-410` の Scene 追加例)。

### Project 内アセット移動

- `Ctrl/Cmd` 押下時、`GetDragAndDropPaths` が「自分以外の選択 + ドラッグ対象」を含めるよう拡張 (`ProjectWindowUtil.cs:797-799, 839-843`)
- 移動 vs コピーは native の `ProjectWindowDrag` が判定 — 同一プロジェクト内は Move、外部 OS 由来は Copy

### Project → Hierarchy

- 通常: `Copy` (= Instantiate)
- `Ctrl/Cmd` (= `EditorGUI.actionKey`): `PrefabReplaceUtility` の置換メニューを発火 (`PrefabReplaceUtility.cs:156`)
- Variant 置換: メニュー経由でユーザ選択

### Selection への取り込み

`GameObjectsTreeViewDragging.StartDrag` (`AssetOrGameObjectTreeViewDragging.cs:82-85`): `Event.current.control || Event.current.command` 時、現在 hover している項目を選択に追加してドラッグ対象を膨らませる。

---

## 8. Immutable / Read-only 拒否

### Folder の Immutable Package 判定

`AssetsTreeViewDragging.CanStartDrag` (`AssetOrGameObjectTreeViewDragging.cs:27-38`):

```csharp
foreach (var draggedItemID in draggedItemIDs)
{
    var path = AssetDatabase.GetAssetPath(draggedItemID);
    if (AssetDatabase.IsValidFolder(path) &&
        !AssetDatabase.TryGetAssetFolderInfo(path, out _, out _))
        return false;
}
```
`TryGetAssetFolderInfo` が false を返すフォルダ (= ルート Package フォルダなど immutable) は **ドラッグ開始自体を拒否**。

### Hierarchy 上のオブジェクト modifiable 判定

`GameObjectsTreeViewDragging.IsDropTargetUserModifiable` (`AssetOrGameObjectTreeViewDragging.cs:317-339`):
- `HideFlags.NotEditable` が立っていれば `Rejected`
- 未ロード Scene Header はドロップ不可

### VCS の Checkout 状態

`AssetDatabase.IsOpenForEdit(path)` (`AssetDatabase.cs:89-105`) で確認。ドロップ前ではなく書き込み直前 (`MakeEditable`) で扱うのが慣例 (`FileUtil.cs:332-387`, `Editor.cs:1437`)。

### Subscene の cyclic 防止

`GameObjectsTreeViewDragging.IsValidSubSceneDropTarget` (`AssetOrGameObjectTreeViewDragging.cs:251-276`): 親子関係が cyclic にならないかチェック。Reject すれば cursor が「禁止」表示になる。

---

## 9. Isuzu 実装プロトコル

### A. Hierarchy 用 OnSetupDragAndDrop / OnDragAndDrop (擬似コード)

```csharp
// 自作ツール (例: HierarchyFavorites) の Tree view が継承する TreeView<int> 内

private const string k_IsuzuDragKind = "IsuzuFavoritesDrag";

protected override bool CanStartDrag(CanStartDragArgs args)
{
    // ロックされた項目はドラッグ禁止
    return !args.draggedItemIDs.Any(id => _store.IsLocked(id));
}

protected override void SetupDragAndDrop(SetupDragAndDropArgs args)
{
    DragAndDrop.PrepareStartDrag();
    var objs = args.draggedItemIDs
        .Select(id => EditorUtility.InstanceIDToObject(id))
        .Where(o => o != null).ToArray();
    DragAndDrop.objectReferences = objs;
    DragAndDrop.SetGenericData(k_IsuzuDragKind, new IsuzuDragPayload(args.draggedItemIDs.ToArray()));
    string title = objs.Length > 1 ? "<Multiple>" : ObjectNames.GetDragAndDropTitle(objs[0]);
    DragAndDrop.StartDrag(title);
}

protected override DragAndDropVisualMode HandleDragAndDrop(DragAndDropArgs args)
{
    var payload = DragAndDrop.GetGenericData(k_IsuzuDragKind) as IsuzuDragPayload;

    // 自前ドラッグ → 並び替え
    if (payload != null)
    {
        if (args.performDrop) Reorder(payload.ids, args.parentItem.id, args.insertAtIndex);
        return DragAndDropVisualMode.Move;
    }

    // 外部 (Project Browser) からの GameObject/Prefab → Instantiate を委譲
    if (DragAndDrop.objectReferences.OfType<GameObject>().Any(g => EditorUtility.IsPersistent(g)))
    {
        if (args.performDrop)
        {
            foreach (var prefab in DragAndDrop.objectReferences.OfType<GameObject>())
                PrefabUtility.InstantiatePrefab(prefab);
            DragAndDrop.AcceptDrag();
        }
        return DragAndDropVisualMode.Copy;
    }

    // 外部 OS ファイル
    if (DragAndDrop.paths != null && DragAndDrop.paths.Length > 0 &&
        DragAndDrop.paths.Any(p => p.EndsWith(".prefab")))
    {
        // ProjectBrowser 経路に任せる
        return DragAndDropVisualMode.None;
    }

    return DragAndDropVisualMode.Rejected;
}
```

### B. ProjectBrowser 用 OnSetupDragAndDrop / DoDrag (擬似コード)

```csharp
// ProjectBrowser 拡張 (例: FolderComment が独自の TreeView を持つ場合)

private const string k_IsuzuProjectDragKind = "IsuzuFolderCommentDrag";

public override bool CanStartDrag(TreeViewItem item, List<int> ids, Vector2 mouseDownPos)
{
    // Immutable package を弾く (Unity 標準と同じ規約)
    foreach (var id in ids)
    {
        var path = AssetDatabase.GetAssetPath(id);
        if (AssetDatabase.IsValidFolder(path) &&
            !AssetDatabase.TryGetAssetFolderInfo(path, out _, out _))
            return false;
    }
    return true;
}

public override void StartDrag(TreeViewItem item, List<int> ids)
{
    // 標準と同じ流儀: ProjectWindowUtil.StartDrag に委譲
    ProjectWindowUtil.StartDrag(item.id, ids);
    // 追加で自分専用の payload を載せる (DragAndDrop はキー単位なのでこれは併存可)
    DragAndDrop.SetGenericData(k_IsuzuProjectDragKind, new MyPayload(ids));
}

public override DragAndDropVisualMode DoDrag(TreeViewItem parent, TreeViewItem target,
                                              bool perform, DropPosition pos)
{
    // 自分の特殊機能を先に処理
    var myPayload = DragAndDrop.GetGenericData(k_IsuzuProjectDragKind) as MyPayload;
    if (myPayload != null && target is FolderCommentItem fc)
    {
        if (perform) AttachComment(fc, myPayload);
        return DragAndDropVisualMode.Link;
    }

    // 残りは Unity 標準に委譲 (DropOnProjectBrowserWindow)
    var dragToId = parent?.id ?? 0;
    return DragAndDrop.DropOnProjectBrowserWindow(dragToId, AssetDatabase.GetAssetPath(dragToId), perform);
}
```

### C. `DragAndDropDelay` を必ず使うべき箇所

`UnityEditor.IMGUI.Controls.TreeView<T>` 派生で UI を作っているなら **delay は TreeViewController が裏で処理しているので自分では書かない**。

**自分で `DragAndDropDelay` を実装すべきケース**:

1. **完全に独自の IMGUI Rect 上で D&D を始める時** (例: HierarchyEnhancer のメモアイコン領域を独立してドラッグ可能にする)。
2. **OverlayDrawer 系で Rect 単位の hit test しか持たない時** (例: GitStatusOverlay のステータスアイコンを Project Browser 内でドラッグ起点にする)。
3. **EditorWindow の任意領域でカスタム D&D 起点を作る時**。

雛形:

```csharp
int controlID = GUIUtility.GetControlID(FocusType.Passive, rect);
Event evt = Event.current;
switch (evt.GetTypeForControl(controlID))
{
    case EventType.MouseDown:
        if (rect.Contains(evt.mousePosition) && evt.button == 0)
        {
            GUIUtility.hotControl = controlID;
            var delay = (DragAndDropDelay)GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID);
            delay.mouseDownPosition = evt.mousePosition;
            evt.Use();
        }
        break;
    case EventType.MouseDrag:
        if (GUIUtility.hotControl == controlID)
        {
            var delay = (DragAndDropDelay)GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID);
            if (delay.CanStartDrag())  // 6 px 超過
            {
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.objectReferences = new[] { myObject };
                DragAndDrop.SetGenericData("IsuzuDragKind", payload);
                DragAndDrop.StartDrag(title);
                GUIUtility.hotControl = 0;
                evt.Use();
            }
        }
        break;
    case EventType.MouseUp:
        if (GUIUtility.hotControl == controlID)
        {
            GUIUtility.hotControl = 0;
            evt.Use();
        }
        break;
}
```

または **`DragAndDrop.HandleDelayedDrag(rect, controlID, objectToDrag)`** を直接使えば 1 行で済む (`DragAndDrop.bindings.cs:167-201`)。Object 1 件で固定タイトルなら最短。

### D. 共通チェックリスト

- [ ] `PrepareStartDrag()` を必ず `StartDrag()` の直前に呼ぶ (前回データの残骸防止)
- [ ] `StartDrag()` は MouseDown / MouseDrag 以外で呼ばない
- [ ] DragPerform 受理時に `DragAndDrop.AcceptDrag()` を呼ぶ
- [ ] 自前ドラッグ判別は `SetGenericData(k_MyKey, payload)` + 受信側 `GetGenericData(k_MyKey) != null`
- [ ] 受信側 `visualMode` を常にセットし、未対応は `None` で next handler に委譲、明示拒否は `Rejected`
- [ ] Immutable Package には `AssetDatabase.TryGetAssetFolderInfo` で事前判定
- [ ] `HideFlags.NotEditable` のオブジェクトはターゲット拒否
- [ ] DragCleanup 時に `SetGenericData(key, null)` でクリア
- [ ] AddDropHandler 登録時は対応する `RemoveDropHandler` をアセンブリリロード/Window 破棄で必ず呼ぶ (handler list は static)
- [ ] 標準動作 (Prefab Instantiate / Hierarchy 並び替え / Project ファイル取込) には触らず、自前機能は **Genericデータがあれば自分で処理 → 無ければ `None` 返却** という方針で default handler を温存する
