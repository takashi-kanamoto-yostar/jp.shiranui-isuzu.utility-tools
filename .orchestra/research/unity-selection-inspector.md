# Unity Selection / Inspector 同期完全仕様

調査対象 Unity バージョン: 6.1 系 (`H:\Unity Projects\UnitySource`)。

参照表記は `ファイル名:行` の形式。フルパスは末尾の「ソース一覧」を参照。

---

## 1. Selection API 全表

### 1.1 取得系 (getter のみ)

| API | 戻り型 | 内容 | 出典 |
|---|---|---|---|
| `Selection.objects` | `Object[]` | アンフィルタの選択全体。プレハブ/非編集オブジェクトも含む。 | `Selection.bindings.cs:120` |
| `Selection.instanceIDs` | `int[]` | `objects` の instanceID 版。setter あり (下記)。 | `Selection.bindings.cs:124` |
| `Selection.gameObjects` | `GameObject[]` | GameObject 限定。プレハブ含む。 | `Selection.bindings.cs:56` |
| `Selection.transforms` | `Transform[]` | TopLevel + ExcludePrefab フィルタ済み。 | `Selection.bindings.cs:40` |
| `Selection.activeObject` | `Object` | 「Inspector に出ている」オブジェクト。setter で再代入可。 | `Selection.bindings.cs:72` |
| `Selection.activeGameObject` | `GameObject` | active が GameObject の場合のショートカット。 | `Selection.bindings.cs:63` |
| `Selection.activeTransform` | `Transform` | active が GameObject なら `.transform`。 | `Selection.bindings.cs:47` |
| `Selection.activeInstanceID` | `int` | active の instanceID。setter あり。`0` でクリア。 | `Selection.bindings.cs:111` |
| `Selection.activeContext` | `Object` | DataMode / Prefab Mode 等の文脈。setter なし (public)。 | `Selection.bindings.cs:96` |
| `Selection.activeContextInstanceID` | `int` | internal getter。 | `Selection.bindings.cs:116` |
| `Selection.count` | `int` | `objects.Length`。ネイティブから直取り。 | `Selection.bindings.cs:163` |
| `Selection.assetGUIDs` | `string[]` | 選択中の Asset GUID。 | `Selection.bindings.cs:155` |
| `Selection.assetGUIDsDeepSelection` | `string[]` | フォルダ深掘り版 (internal)。 | `Selection.bindings.cs:148` |
| `Selection.dataModeHint` | `DataMode` | internal。`UpdateSelectionMetaData` で更新。 | `Selection.bindings.cs:102` |
| `Selection.GetFiltered<T>(SelectionMode)` | `T[]` | Component/GameObject/Object を SelectionMode で抽出。 | `Selection.cs:109` |
| `Selection.GetTransforms(SelectionMode)` | `Transform[]` | SelectionMode 付き。 | `Selection.bindings.cs:141` |
| `Selection.Contains(int / Object)` | `bool` | ネイティブ `IsSelected`。 | `Selection.bindings.cs:134`, `Selection.cs:62` |

### 1.2 設定系 (setter / 副作用あり)

| API | シグネチャ | 副作用 | 出典 |
|---|---|---|---|
| `Selection.objects = ...` | `set Object[]` | フル置換。active は内部で再計算。 | `Selection.bindings.cs:120` |
| `Selection.instanceIDs = ...` | `set int[]` | 同上を instanceID で。`SetInstanceIDs` 呼び出し。 | `Selection.bindings.cs:124` |
| `Selection.activeObject = obj` | `set Object` | `SetActiveObject` ネイティブ。**選択集合は引き継がず置換**。 | `Selection.bindings.cs:72` |
| `Selection.activeGameObject = go` | `set GameObject` | 同上。同じ `SetActiveObject`。 | `Selection.bindings.cs:63` |
| `Selection.activeTransform = t` | `set Transform` | 同上。同じ `SetActiveObject`。 | `Selection.bindings.cs:47` |
| `Selection.activeInstanceID = id` | `set int` | active のみ差し替え。`0` で全クリア。 | `Selection.bindings.cs:111` |
| `Selection.SetActiveObjectWithContext(obj, ctx)` | `public` | active + context を同時設定。 | `Selection.bindings.cs:137` |
| `Selection.SetSelectionWithActiveObject(arr, active)` | `internal` | 集合 + active を同時設定 (Object 版)。 | `Selection.bindings.cs:81` |
| `Selection.SetSelectionWithActiveInstanceID(ids, activeId)` | `internal` | **集合 + active を同時設定 (int 版)。Hierarchy / ProjectBrowser の正規ルート**。 | `Selection.bindings.cs:84` |
| `Selection.SetFullSelection(arr, active, ctx, dataMode)` | `internal` | 集合 + active + context + DataMode をアトミックに設定。 | `Selection.bindings.cs:87` |
| `Selection.SetFullSelectionByID(ids, activeId, ctxId, dataMode)` | `internal` | 同上 (instanceID 版)。 | `Selection.bindings.cs:90` |
| `Selection.UpdateSelectionMetaData(ctx, dataMode)` | `internal` | context / DataMode のみ更新。 | `Selection.bindings.cs:93` |
| `Selection.Add / Remove(int / Object)` | `internal` | `instanceIDs` を `List` 経由で差分編集。 | `Selection.cs:64-91` |
| `Selection.SetSelection(...)` (C# ラッパー) | `internal` | `SetFullSelection` / `SetFullSelectionByID` を呼ぶ薄ラッパ。 | `Selection.cs:49-60` |

> いずれの setter も内部的に **`Internal_CallSelectionChanged`** をネイティブ側から発火させる (`Selection.cs:43-47`)。Inspector はこのイベント経由で更新される (§4-5)。

---

## 2. `SetSelectionWithActiveInstanceID` 契約

### 2.1 シグネチャ

```csharp
[StaticAccessor("SelectionBindings", StaticAccessorType.DoubleColon)]
extern internal static void SetSelectionWithActiveInstanceID(
    [NotNull] int[] newSelection,
    int activeObject);
```
(`Selection.bindings.cs:83-84`)

`internal` だが `[assembly: InternalsVisibleTo("UnityEditor.CoreModule")]` 系で他アセンブリから可視。ユーザーパッケージから直接呼ぶには **リフレクション or `UnityEditor.dll` 参照経由** が必要。

### 2.2 効果

1. ネイティブ側で `instanceIDs` を `newSelection` に置換。
2. `activeInstanceID` を `activeObject` に置換 (`newSelection` に含まれていなくても受理されるが、通常は含めて呼ぶ)。
3. `Internal_CallSelectionChanged` をディスパッチ。
4. `ActiveEditorTracker.sharedTracker` を rebuild 対象にマーク (§5)。

### 2.3 公式呼び出し箇所 (= 公式契約の証拠)

| 呼び出し元 | active の選び方 | 出典 |
|---|---|---|
| `SceneHierarchy.TreeViewSelectionChanged` | **`ids[ids.Length - 1]` (= 最後)** | `SceneHierarchy.cs:803-815` |
| `ProjectBrowser.AssetTreeSelectionCallback` | **`ids[0]` (= 先頭)** | `ProjectBrowser.cs:1386-1403` |
| `SceneHierarchyWindow` `OpenScene` 等 | TreeView 経由で同じパス | `SceneHierarchy.cs:807` |

> Hierarchy はコメントで明示している:
> ```csharp
> // Last selected should be the active selected object
> // to reflect the behavior of the scene view selection
> int active = ids.Length > 0 ? ids[ids.Length - 1] : 0;
> Selection.SetSelectionWithActiveInstanceID(ids, active);
> ```
> (`SceneHierarchy.cs:805-807`)

> ProjectBrowser の AssetTree (1-column) は逆に `ids[0]` を active にしている。これは TreeView の `SelectedIDs` の順序 (visual order) に依存しているため、Isuzu 側でも **「直近クリックされた行」を active として明示的に渡す** のが安全。`TreeView.selectedIDs` の生順序は信用しない。

### 2.4 「クリックしたものが active」を守るために

- Shift / Ctrl で複数選択を組み立てるときも、**最後にユーザーが触った instanceID** を active として明示的に渡す。
- `Selection.objects = arr` だけだと active が「集合中の何か」になる (ネイティブ実装の都合)。Inspector に出すものを制御したいなら必ず `SetSelectionWithActiveInstanceID` か `SetActiveObjectWithContext` を使う。

---

## 3. `activeContext`

### 3.1 IShortcutContext との関係

**直接の関係はない**。`Selection.activeContext` は `UnityEngine.Object` 型であって、`ShortcutManager` の `IShortcutContext` インターフェースではない。

- `IShortcutContext` は `ShortcutManager` で `EditorWindow.focusedWindow` 系から取得される「キーボードフォーカスを持つコンテキスト」。
- `Selection.activeContext` は「**選択メタデータの一部**」で、Prefab Mode / Prefab Stage / DataMode (Authoring/Mixed/Runtime) の判定に使われる Object。

### 3.2 主な用途 (Unity 内部)

| 使用箇所 | 用途 | 出典 |
|---|---|---|
| `InspectorWindow.OnUpdateSupportedDataModes` | `Selection.activeObject + activeContext` から DataMode 候補を計算 | `InspectorWindow.cs:204` |
| `Selection.SetSelection / SetFullSelection` | 引数 `Object newActiveContext` を `activeContext` にセット | `Selection.cs:49-60` |
| `Selection.SetActiveObjectWithContext` | active + context を同時設定 (public) | `Selection.bindings.cs:137` |

### 3.3 Isuzu の Hierarchy/ProjectBrowser で必要か?

**通常は不要**。

- Hierarchy: GameObject を選択する場合は context = null (= Scene root)。Prefab Mode 内で選択するときは Prefab Stage の root を context にしないと Inspector がおかしくなる可能性があるが、**Prefab Stage に居る間は SceneHierarchy 側が暗黙にやっているので、`SetSelectionWithActiveInstanceID` だけで十分**。
- ProjectBrowser: Asset 選択時は context = null で良い (`AssetTreeSelectionCallback` も渡していない)。

`activeContext` を能動的にいじる必要があるのは「Prefab Mode 風の独自モーダル」を作る場合のみ。**Isuzu の現状スコープでは触らない**。

---

## 4. `selectionChanged` イベント

### 4.1 シグネチャ

```csharp
public static System.Action selectionChanged;
```
(`Selection.cs:14`)

`DelegateWithPerformanceTracker` でラップされ、`Internal_CallSelectionChanged` から呼ばれる:
```csharp
[UsedImplicitly, RequiredByNativeCode]
private static void Internal_CallSelectionChanged()
{
    foreach (var evt in m_SelectionChangedEvent.UpdateAndInvoke(selectionChanged))
        evt();
}
```
(`Selection.cs:42-47`)

### 4.2 発火タイミング

| トリガ | 発火するか |
|---|---|
| `Selection.objects = X` | する |
| `Selection.instanceIDs = X` | する |
| `Selection.activeObject = X` | する |
| `Selection.activeInstanceID = X` | する |
| `SetSelectionWithActiveInstanceID` | する |
| `SetActiveObjectWithContext` | する |
| `Selection.Add / Remove` (instanceIDs 経由) | する |
| 同じ集合を再代入 | **する** (ネイティブが diff を見ない場合がある。Unity 内部で重複呼出ガードしているが、`activeContext` のみ変わるケースで発火) |
| ScriptableObject インスタンス破棄で選択が空になる | する (`selectedObjectWasDestroyed` も別途発火) |

> 副作用付き API 全部が発火元なので、**自分が `Selection` を書き換える側のとき必ず再入ガードを入れる**。Isuzu の `HierarchySelectionSync.suppressSync` パターンは正しい。

### 4.3 EditorWindow.OnSelectionChange

`EditorWindow.OnSelectionChange()` は `selectionChanged` と等価。ネイティブの SceneTracker が **全 EditorWindow** に対して `OnSelectionChange` メッセージを送る (`SceneHierarchy.cs:824-835` の例)。

Isuzu Hierarchy / ProjectBrowser ウィンドウは `OnSelectionChange()` を override するか、`Selection.selectionChanged += ...` を使うかどちらでも良いが、**`OnSelectionChange()` の方が破棄/リロード耐性がある** (イベント subscribe 漏れがない)。

---

## 5. ActiveEditorTracker

### 5.1 役割

`ActiveEditorTracker` は「Inspector に並ぶ Editor (ComponentEditor / AssetImporterEditor / DefaultAssetInspector...) の配列を管理する」ネイティブオブジェクト。`Selection` の状態を読み、`Editor.CreateEditor` を内部で呼んで `activeEditors[]` を構築する。

- `ActiveEditorTracker.sharedTracker` — `InspectorWindow` がデフォルトで使う共有インスタンス (`InspectorWindow.cs:79, 283`)。
- 各 `InspectorWindow` は `m_LockTracker.tracker` 経由で参照 (`InspectorWindow.cs:113`)。
- ロックされていなければ `Selection.selectionChanged` で rebuild される (`InspectorWindow.cs:119, 182-194`)。

### 5.2 主要 API

| API | 内容 | 出典 |
|---|---|---|
| `activeEditors` | 現在の Editor 配列 | `ActiveEditorTracker.bindings.cs:54-55` |
| `isLocked` (get/set) | ロック状態 (南京錠アイコン) | `ActiveEditorTracker.bindings.cs:108-116` |
| `isDirty` / `ClearDirty()` | rebuild 必要フラグ | `ActiveEditorTracker.bindings.cs:101-106` |
| `RebuildIfNecessary()` | dirty なら rebuild | `ActiveEditorTracker.bindings.cs:160-161` |
| `RebuildAllIfNecessary()` (static, internal) | 全 tracker rebuild | `ActiveEditorTracker.bindings.cs:163-165` |
| `ForceRebuild()` | 強制 rebuild | `ActiveEditorTracker.bindings.cs:167-169` |
| `inspectorMode` (Normal / Debug / DebugInternal) | モード切替 | `ActiveEditorTracker.bindings.cs:142-150` |
| `SetObjectsLockedByThisTracker(list)` | ロック対象のオブジェクト集合を差し替え | `ActiveEditorTracker.bindings.cs:78-90` |
| `editorTrackerRebuilt` (static event) | rebuild 完了通知 | `ActiveEditorTracker.bindings.cs:22, 224-229` |

### 5.3 isLocked の意味

- `true` の間: `Selection.selectionChanged` で **Editor 配列を変えない**。`InspectorWindow.OnSelectionChanged` は `isLocked` で即 return する (`InspectorWindow.cs:184`)。
- ロックされた Inspector は `SetObjectsLockedByThisTracker` で「凍結された対象配列」を保持。
- ProjectBrowser/Hierarchy の `m_LockTracker.isLocked` は `EditorGUIUtility.EditorLockTracker` で独立した「フレーム追従ロック」(自分のウィンドウのフォーカス制御用) であり、Inspector のロックとは別物。混同しないこと。

### 5.4 Isuzu 側で `ActiveEditorTracker` を直接触る必要は?

**通常はない**。`Selection.*` を正しく更新するだけで `InspectorWindow` 側が自動的に `tracker.ForceRebuild()` / `RebuildIfNecessary()` を呼ぶ (`InspectorWindow.cs:136, 145, 312, 549, 584`)。

例外:
- Inspector を **強制リフレッシュ** したい場合: `ActiveEditorTracker.sharedTracker.ForceRebuild()` を呼ぶ。
- Inspector ロック状態を取得したい場合 (フレーミング判定): `m_LockTracker.isLocked` を参照。

---

## 6. SelectionCommands (公式実装)

`SelectionCommands.cs` は **MenuItem を `ExecuteCommandOnKeyWindow` に転送するだけ** の薄ラッパ。実体は各 Window の `ExecuteCommands()` 側にある。

### 6.1 MenuItem → CommandName 対応

| MenuItem | Shortcut | CommandName | 出典 |
|---|---|---|---|
| `Edit/Deselect All` | `Shift+D` | `EventCommandNames.DeselectAll` | `SelectionCommands.cs:11-15` |
| `Edit/Select Children` | `Shift+C` | `EventCommandNames.SelectChildren` | `SelectionCommands.cs:17-21` |
| `Edit/Select Prefab Root` | `Ctrl+Shift+R` | `EventCommandNames.SelectPrefabRoot` | `SelectionCommands.cs:23-27` |
| `Edit/Invert Selection` | `Ctrl+I` | `EventCommandNames.InvertSelection` | `SelectionCommands.cs:29-33` |
| `Edit/Delete` (Shortcut) | `Shift+Delete` | `EventCommandNames.Delete` | `SelectionCommands.cs:35-39` |
| Copy/Paste Insert | `Ctrl+Ins` / `Shift+Ins` | `EventCommandNames.Copy/Paste` | `SelectionCommands.cs:41-51` |

### 6.2 SelectAll は SelectionCommands に **無い**

`SelectAll` は Unity 標準の `Edit/Select All (Ctrl+A)` であり、`ExecuteCommandOnKeyWindow(EventCommandNames.SelectAll)` がフォーカス中の Window に直接届く。Isuzu Hierarchy/ProjectBrowser は **`ExecuteCommands()` 内で `EventCommandNames.SelectAll` を捕捉して自前実装**する必要がある。

### 6.3 公式実装の中身

#### SceneHierarchy

```csharp
// SceneHierarchy.cs:2118-2192
void SelectAll() {
    int[] ids = treeView.GetRowIDs();
    treeView.SetSelection(ids, false);
    TreeViewSelectionChanged(ids);  // → SetSelectionWithActiveInstanceID
}

void DeselectAll() {
    treeView.SetSelection(Array.Empty<int>(), false);
    TreeViewSelectionChanged(Array.Empty<int>());
}

void InvertSelection() {
    int[] ids = treeView.GetRowIDs().Except(treeView.GetSelection()).ToArray();
    treeView.SetSelection(ids, true);
    TreeViewSelectionChanged(ids);
}

void SelectChildren() {
    var ids = new List<int>(treeView.GetSelection());
    foreach (var id in treeView.GetSelection()) {
        // Scene header なら root GO 群、それ以外なら transform.GetComponentsInChildren<Transform> 全部
        ...
    }
    treeView.SetSelection(ids.Distinct().ToArray(), true);
    TreeViewSelectionChanged(...);
}
```

#### ProjectBrowser

```csharp
// ProjectBrowser.cs:1916-1939
void SelectAll() {
    if (m_ViewMode == OneColumn) {
        if (m_SearchFilter.IsSearching()) m_ListArea.SelectAll();
        else {
            int[] ids = m_AssetTree.GetRowIDs();
            m_AssetTree.SetSelection(ids, false);
            AssetTreeSelectionCallback(ids);  // → SetSelectionWithActiveInstanceID(ids, ids[0])
        }
    }
    else if (m_ViewMode == TwoColumns) {
        m_ListArea.SelectAll();
    }
}
```

> ProjectBrowser には `Invert / DeselectAll / SelectChildren` の専用実装は **なく**、`EventCommandNames.*` は捕捉されない (検索結果 `ProjectBrowser.cs:1890-1907` で `SelectAll / FrameSelected / Find` のみ)。Isuzu で Invert / DeselectAll / SelectChildren を **Project 側でも実装したい場合は Unity 標準が無い ことを意識**して自前実装する。

### 6.4 ExecuteCommands の標準パターン

```csharp
void ExecuteCommands() {
    var evt = Event.current;
    if (evt.type != EventType.ExecuteCommand && evt.type != EventType.ValidateCommand)
        return;

    var execute = evt.type == EventType.ExecuteCommand;

    if (evt.commandName == EventCommandNames.SelectAll) {
        if (execute) this.SelectAll();
        evt.Use();
        GUIUtility.ExitGUI();
    }
    // ...
}
```
(`SceneHierarchy.cs:1042-1138` 全コマンドリスト)

`ValidateCommand` でも `evt.Use()` を呼ばないとメニュー項目がグレーアウトする。

---

## 7. Folder 選択時の Inspector

### 7.1 フォルダは `DefaultAsset`

Unity でフォルダを `AssetDatabase.LoadMainAssetAtPath(folderPath)` するか `AssetDatabase.GetMainAssetOrInProgressProxyInstanceID(folderPath)` で取れる instanceID は **`DefaultAsset`** インスタンスを指す (`DefaultAsset.bindings.cs:10`)。`DefaultAsset` は `UnityEngine.Object` を継承した実 Object。

### 7.2 Folder の Inspector

`DefaultAssetInspector` (`DefaultAsset.bindings.cs:30-59`) が `[CustomEditor(typeof(DefaultAsset), isFallback = true)]` で適用。表示内容は:
- `defaultAsset.message` (空でなければ HelpBox)
- meta GUID mismatch エラーなら `Fix Now` ボタン

つまり通常のフォルダだと **Inspector はほぼ空** (フォルダのパスすら出ない)。これは Unity 仕様。

### 7.3 Folder を選択 → Inspector に出すコード

```csharp
var path = "Assets/MyFolder";
var folderObj = AssetDatabase.LoadMainAssetAtPath(path); // DefaultAsset
Selection.activeObject = folderObj;
// or
int id = AssetDatabase.GetMainAssetOrInProgressProxyInstanceID(path);
Selection.SetSelectionWithActiveInstanceID(new[] { id }, id);
```

`ProjectBrowser` の FolderTree も `SetFolderSelection` 経由で同じことをしている (`ProjectBrowser.cs:1343-1353, 1480-1521`) が、**FolderTree クリックそのものは `Selection` を直接いじらない**。フォルダクリック時の Inspector 更新は ListArea 側で別途 `Selection.instanceIDs = ids` する (`ProjectBrowser.cs:1226`)。

### 7.4 `kPackagesFolderInstanceId` (= `int.MaxValue`)

Packages 仮想ルートは `int.MaxValue` を疑似 instanceID として使う (`ProjectBrowser.cs:24`)。これは `AssetDatabase` に登録された実 Object ではないので、`Selection.activeInstanceID = kPackagesFolderInstanceId` しても Inspector には何も出ない (但しフレーミング / 表示状態の判定に使われる: `ProjectBrowser.cs:1660`)。

Isuzu で「Packages ルート」を Inspector に出す意味は無いので、選択対象から除外して問題ない。

---

## 8. Isuzu の正しい同期パターン

### 8.1 Hierarchy のクリック処理擬似コード

```csharp
// OriginalHierarchyWindow / HierarchyTreeView の MouseDown ハンドラ内
private void OnRowClicked(HierarchyNode node, Event evt)
{
    // 1. 自身の TreeView 選択を更新 (Shift/Ctrl 修飾を反映)
    this.treeView.UpdateSelection(node, evt.modifiers);

    // 2. Selection に反映するための instanceID 配列を組み立てる
    var ids = ListPool<int>.Get();
    try
    {
        foreach (var n in this.treeView.SelectedNodes)
        {
            if (n.Kind == NodeKind.GameObject && n.GameObject != null)
            {
                ids.Add(n.GameObject.GetInstanceID());
            }
        }

        // 3. 最後にクリックされた行を active として渡す (公式 SceneHierarchy と同じ契約)
        var activeId = (node.Kind == NodeKind.GameObject && node.GameObject != null)
            ? node.GameObject.GetInstanceID()
            : 0;

        // 4. 再入ガードを立てて Selection を書き換え
        this.suppressSync = true;
        try
        {
            // 公式と完全互換にしたいなら SetSelectionWithActiveInstanceID をリフレクションで呼ぶ。
            // 公開 API のみで妥協するなら以下:
            if (ids.Count == 0)
            {
                Selection.activeInstanceID = 0;
            }
            else
            {
                Selection.instanceIDs = ids.ToArray();
                Selection.activeInstanceID = activeId; // ← これで Inspector が active を最後クリックに揃える
            }
        }
        finally
        {
            this.suppressSync = false;
        }
    }
    finally
    {
        ListPool<int>.Release(ids);
    }
}

// EventCommands (Ctrl+A / Shift+D / Ctrl+I / Shift+C) を捕捉
private void ExecuteCommands()
{
    var evt = Event.current;
    if (evt.type != EventType.ExecuteCommand && evt.type != EventType.ValidateCommand) return;

    var execute = evt.type == EventType.ExecuteCommand;

    if (evt.commandName == EventCommandNames.SelectAll)
    {
        if (execute) this.SelectAll();
        evt.Use(); GUIUtility.ExitGUI();
    }
    else if (evt.commandName == EventCommandNames.DeselectAll)
    {
        if (execute) this.DeselectAll();
        evt.Use(); GUIUtility.ExitGUI();
    }
    else if (evt.commandName == EventCommandNames.InvertSelection)
    {
        if (execute) this.InvertSelection();
        evt.Use(); GUIUtility.ExitGUI();
    }
    else if (evt.commandName == EventCommandNames.SelectChildren)
    {
        if (execute) this.SelectChildren();
        evt.Use(); GUIUtility.ExitGUI();
    }
}
```

**重要**:
- `Selection.objects = arr` だけだと active が暴れる。**必ず `activeInstanceID` を後ろから上書き**する。
- `SetSelectionWithActiveInstanceID` の方が「set + active を 1 トランザクション」で行えるので望ましい (`selectionChanged` が 1 回で済む)。`Selection.instanceIDs =` の後に `Selection.activeInstanceID =` だと **2 回発火** する。気にしないなら現状ロジックで OK。

### 8.2 ProjectBrowser のクリック処理擬似コード

```csharp
// AssetView / FolderTreeView の OnRowClicked / OnTileClicked
private void OnAssetClicked(AssetEntry entry, Event evt)
{
    // 1. TreeView/Grid の選択更新
    this.view.UpdateSelection(entry, evt.modifiers);

    // 2. Selection 用 instanceID
    var ids = ListPool<int>.Get();
    try
    {
        foreach (var e in this.view.SelectedEntries)
        {
            if (e.InstanceId != 0 && e.InstanceId != ProjectBrowser.kPackagesFolderInstanceId)
            {
                ids.Add(e.InstanceId);
            }
        }

        // 3. AssetTree 互換にするなら最初の要素を active、
        //    Hierarchy 互換にするなら最後の要素を active。
        //    Isuzu 内で統一するなら「クリックされた entry」を active にするのが UX 的に正解。
        var activeId = entry.InstanceId;

        // 4. Selection 反映
        this.suppressSync = true;
        try
        {
            if (ids.Count == 0)
            {
                Selection.activeInstanceID = 0;
            }
            else
            {
                Selection.instanceIDs = ids.ToArray();
                Selection.activeInstanceID = activeId;
            }
        }
        finally
        {
            this.suppressSync = false;
        }
    }
    finally
    {
        ListPool<int>.Release(ids);
    }
}

// Folder クリック (Folder ペイン)
private void OnFolderClicked(string folderPath)
{
    // ProjectBrowser 公式は FolderTree クリックでは Selection.activeObject を **触らない** (検索フィルタ更新のみ)。
    // Isuzu でフォルダ Inspector を出したいなら明示:
    var folderObj = AssetDatabase.LoadMainAssetAtPath(folderPath);
    if (folderObj != null)
    {
        Selection.activeObject = folderObj; // DefaultAsset
    }
}

// OnSelectionChange (Unity → 自分への通知): Selection 側から来た変更を TreeView/Grid に反映
public override void OnSelectionChange()
{
    if (this.suppressSync) return;

    this.suppressSync = true;
    try
    {
        var selectedIds = Selection.instanceIDs;
        this.view.SetSelection(selectedIds, frame: !this.lockTracker.isLocked);
        this.folderTree.SetSelection(this.GetFolderIdsForSelection(selectedIds), frame: false);
    }
    finally
    {
        this.suppressSync = false;
    }
    this.Repaint();
}
```

**Asset Tree 公式が `ids[0]` を active にする理由** = TreeView の `selectedIDs` がビジュアル順 (上から下) で返るため。一方マウスクリック起点なら **「今クリックされた行」を active にするのが UX 的に正しい**。Isuzu では `entry.InstanceId` (= クリックされたもの) を active として明示的に渡せばよい。

### 8.3 `activeContext` を使うべきか

**No**。Isuzu の Hierarchy / ProjectBrowser のスコープ (Scene の GameObject + Project の Asset) では context = null で良い。Prefab Mode に対応する場合だけ将来検討。

### 8.4 SelectionCommands ハンドリングの注意

- `SelectionCommands.cs` の MenuItem は `ExecuteCommandOnKeyWindow` で **キーフォーカス中の Window** にコマンドを送る (`InternalEditorUtility.ExecuteCommandOnKeyWindow`)。
- 自前 Hierarchy ウィンドウがフォーカスを持っていれば、上記 `ExecuteCommands()` で `EventCommandNames.*` を捕捉できる。
- 捕捉漏れ (= フォーカスが Scene/Project に行っている) の場合は Unity 標準が動く ので問題なし。
- **逆に絶対やってはいけないこと**: フォーカスが自前ウィンドウに無いのに `evt.Use()` する。これは標準 Hierarchy / ProjectBrowser の動作を奪う。

### 8.5 selectionChanged の再入ガード鉄則

```csharp
private bool suppressSync;

// 自分が Selection を書く前後
this.suppressSync = true;
try { /* Selection.* = ... */ } finally { this.suppressSync = false; }

// Selection.selectionChanged ハンドラ冒頭
if (this.suppressSync) return;
```

これは `HierarchySelectionSync.cs:21, 73-172` で既に実装されている正しいパターン。同じ構造を `ProjectBrowserWindow` 側でも徹底する。

### 8.6 まとめ: Isuzu のクリック → Inspector 同期チェックリスト

1. **必ず `Selection.activeInstanceID = clickedId` で最後を上書きする** (Inspector の "active" 表示を保証)。
2. **`selectionChanged` 再入ガード** (`suppressSync`) を全 Window に入れる。
3. `Selection.objects = arr` だけで終わらせない (active が暴れる)。
4. `ActiveEditorTracker` は直接触らない。`Selection.*` を正しく書けば勝手に rebuild される。
5. `Ctrl+A / Shift+D / Ctrl+I / Shift+C` を `ExecuteCommands()` で捕捉して TreeView 側で実装、最後に `SetSelectionWithActiveInstanceID` 相当を呼ぶ。
6. フォルダを Inspector に出したい場合は `AssetDatabase.LoadMainAssetAtPath(folderPath)` → `Selection.activeObject =` で OK (中身は空 Inspector になるが、これは Unity 仕様)。
7. Packages ルート (`kPackagesFolderInstanceId = int.MaxValue`) は Selection 対象外にする。
8. `activeContext` は触らない (Prefab Mode 拡張時のみ検討)。

---

## ソース一覧 (フルパス)

- `H:\Unity Projects\UnitySource\Editor\Mono\Selection\Selection.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\Selection\Selection.bindings.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\Selection\ActiveEditorTracker.bindings.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\SelectionCommands\SelectionCommands.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\SceneHierarchy.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\ProjectBrowser\ProjectBrowser.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\Inspector\Core\InspectorWindow.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\DefaultAsset.bindings.cs`
- `H:\Unity Projects\Unity6.1-URP17-ITS2\Packages\jp.shiranui-isuzu.utility-tools\Editor\OriginalHierarchy\HierarchySelectionSync.cs` (現状の Isuzu 実装、改修参考)
