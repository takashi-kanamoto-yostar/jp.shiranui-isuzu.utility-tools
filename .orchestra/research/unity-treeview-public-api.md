# Unity 6.1 `TreeView<TIdentifier>` 公開 API 完全リファレンス

> 名前空間: `UnityEditor.IMGUI.Controls`
> 型: `public abstract partial class TreeView<TIdentifier> where TIdentifier : unmanaged, IEquatable<TIdentifier>`
> 主要ソース (すべて `H:/Unity Projects/UnitySource/` 配下):
> - `Editor/Mono/GUI/TreeView/TreeViewControl/TreeViewControl.cs` (以下 **TVC**)
> - `Editor/Mono/GUI/TreeView/TreeViewControl/TreeViewControlDataSource.cs` (以下 **TVCDS**)
> - `Editor/Mono/GUI/TreeView/TreeViewControl/TreeViewControlGUI.cs` (以下 **TVCG**)
> - `Editor/Mono/GUI/TreeView/TreeViewControl/TreeViewControlDragging.cs` (以下 **TVCD**)
> - `Editor/Mono/GUI/TreeView/TreeViewControl/TreeViewControlDefaults.cs` (以下 **TVCDef**)
> - `Editor/Mono/GUI/TreeView/TreeViewControl/TreeViewOld.cs` (以下 **TVCOld**: `[Obsolete] TreeView` の差分)
> - 補助: `TreeViewController.cs` (TVCtrl), `LazyTreeViewDataSource.cs`, `TreeViewItem.cs`, `MultiColumnHeader.cs`, `MultiColumnHeaderState.cs`

## 0. クラスの位置付け

`TreeView<TIdentifier>` は内部の `TreeViewController<TIdentifier>` + 3 つの interface (`ITreeViewDataSource` / `ITreeViewGUI` / `ITreeViewDragging`) を**1 つの抽象クラスにまとめた薄いラッパー**。利用者は派生クラスを書くだけで TreeView を構築できる (TVC:10-17 コメント)。

```csharp
public TreeView(TreeViewState<TIdentifier> state);
public TreeView(TreeViewState<TIdentifier> state, MultiColumnHeader multiColumnHeader);
```

`Init` で内部に `TreeViewControlDataSource` / `TreeViewControlGUI` / `TreeViewControlDragging` を生成し、`TreeViewController<TIdentifier>` の各コールバックを protected virtual メソッドに転送する (TVC:59-80)。

> 注: `[Obsolete] TreeView` (TVCOld) は `TreeView<int>` を継承した非ジェネリック互換層。新規実装では使用しない。

---

## 1. 全 virtual/abstract メソッド一覧

> abstract = 必須 / virtual = オプション。「既定動作」は base のみで実装される挙動を示す。

### 1.1 ライフサイクル・データ供給

| メソッド (シグネチャ) | 戻値 | 既定動作 | 推奨度 | 参照 |
|---|---|---|---|---|
| `abstract TreeViewItem<TIdentifier> BuildRoot()` | ルート | (なし。**必須**) | **必須** | TVC:92 |
| `virtual IList<TreeViewItem<TIdentifier>> BuildRows(TreeViewItem<TIdentifier> root)` | 可視行 | 全ツリー走査して expanded item のみ平坦化。検索中は `m_DataSource.SearchFullTree` を呼ぶ | 大規模/Lazy 時のみ | TVC:96-109 |
| `virtual IList<TIdentifier> GetAncestors(TIdentifier id)` | 祖先 id | `FindItem` でツリーを辿る (full tree 前提) | Lazy 時のみ | TVC:563-573 |
| `virtual IList<TIdentifier> GetDescendantsThatHaveChildren(TIdentifier id)` | 子孫 id | 同上 | Lazy 時のみ | TVC:576-582 |

`BuildRoot` の制約: `rootItem.depth == -1` (TVCDS:34-38、誤値はログ出力後に -1 に矯正)。`children == null` で `BuildRows` 未オーバライドだと `InvalidOperationException` (TVCDS:39-42)。

### 1.2 行 GUI

| メソッド | 戻値 | 既定動作 | 推奨度 | 参照 |
|---|---|---|---|---|
| `virtual void RowGUI(RowGUIArgs args)` | - | `m_GUI.DefaultRowGUI` → base.`OnContentGUI` でアイコン+ラベル描画 | **常時** (見た目を変えたい場合) | TVC:655-660 / TVCG:145-148 |
| `virtual void BeforeRowsGUI()` | - | `showAlternatingRowBackgrounds` が true なら `DrawAlternatingRowBackgrounds()` | 任意 | TVC:662-666 |
| `virtual void AfterRowsGUI()` | - | 空 | 任意 | TVC:668-670 |
| `virtual float GetCustomRowHeight(int row, TreeViewItem<TIdentifier> item)` | 行高 | `rowHeight` (固定) | 可変行高にする時のみ | TVC:679-684 |
| `virtual Rect GetRenameRect(Rect rowRect, int row, TreeViewItem<TIdentifier> item)` | リネーム矩形 | `m_GUI.DefaultRenameRect` (label の位置) | 多列でセル位置を変える時 | TVC:686-691 |
| `virtual void RefreshCustomRowHeights()` | - | `m_GUI.RefreshRowRects(GetRows())` を呼ぶ。`GetCustomRowHeight` 未オーバライドで呼ぶと `InvalidOperationException` | 行高変更後に手動で呼ぶ | TVC:672-677 |

### 1.3 入力イベント (コールバック)

すべて TVC:70-78 で `TreeViewController` のイベントから protected virtual に転送。

| メソッド | トリガ | 既定 | 参照 |
|---|---|---|---|
| `virtual void SelectionChanged(IList<TIdentifier> selectedIds)` | 選択変化 (mouse/keyboard) | 空 | TVC:530-532 |
| `virtual void SingleClickedItem(TIdentifier id)` | 単一クリック確定 | 空 | TVC:534-536 |
| `virtual void DoubleClickedItem(TIdentifier id)` | ダブルクリック | 空 | TVC:538-540 |
| `virtual void ContextClickedItem(TIdentifier id)` | 行上で右クリック | 空 | TVC:542-544 |
| `virtual void ContextClicked()` | 行外で右クリック | 空 | TVC:546-548 |
| `virtual void ExpandedStateChanged()` | 折り畳み変化 | 空 | TVC:550-552 |
| `virtual void SearchChanged(string newSearch)` | `searchString` 変更 | 空 | TVC:554-556 |
| `virtual void KeyEvent()` | TreeView に keyboardControl がある時の任意キー入力。`Event.current` 経由で処理し `Event.current.Use()` する | 空 | TVC:558-560 |

### 1.4 振る舞い判定 (述語)

| メソッド | 戻値 | 既定 | 用途 | 参照 |
|---|---|---|---|---|
| `virtual bool CanMultiSelect(TreeViewItem<TIdentifier> item)` | bool | `true` | アイテム単位で複数選択禁止 | TVC:593-598 |
| `virtual bool CanRename(TreeViewItem<TIdentifier> item)` | bool | **`false`** (利用者が明示有効化) | F2/`BeginRename` を許可 | TVC:601-606 |
| `virtual void RenameEnded(RenameEndedArgs args)` | - | 空 | リネーム結果反映 | TVC:608-610 |
| `virtual bool CanStartDrag(CanStartDragArgs args)` | bool | `false` | D&D ソース許可 | TVC:613-618 |
| `virtual void SetupDragAndDrop(SetupDragAndDropArgs args)` | - | 空 | `DragAndDrop.SetGenericData/StartDrag` を組み立てる | TVC:620-622 |
| `virtual DragAndDropVisualMode HandleDragAndDrop(DragAndDropArgs args)` | Mode | `None` | ドロップ判定/実行 | TVC:624-628 |
| `virtual bool CanBeParent(TreeViewItem<TIdentifier> item)` | bool | `true` | D&D 中に親候補にできるか | TVC:630-635 |
| `virtual bool CanChangeExpandedState(TreeViewItem<TIdentifier> item)` | bool | 検索中は `false`、それ以外は `item.hasChildren` | foldout 矢印の有効化 | TVC:637-645 |
| `virtual bool DoesItemMatchSearch(TreeViewItem<TIdentifier> item, string search)` | bool | `displayName.IndexOf(search, OrdinalIgnoreCase) >= 0` | 検索ヒット判定 | TVC:647-652 |

### 1.5 コマンド/共通

| メソッド | 戻値 | 既定 | 用途 | 参照 |
|---|---|---|---|---|
| `virtual void OnGUI(Rect rect)` | - | TreeView 描画一式 + `CommandEventHandling()` | 通常は呼ぶだけ。レイアウト追加で override 可 | TVC:438-454 |
| `virtual void CommandEventHandling()` | - | `SelectAll` (`Ctrl+A`) と `FrameSelected` (`F`) を処理 | コマンド追加時のみ override | TVC:693-723 |

### 1.6 自動検出される override (リフレクション)

`OverriddenMethods` は `BindingFlags.NonPublic | Instance` で派生クラスのメソッドを走査し、`RowGUI` / `HandleDragAndDrop` / `GetRenameRect` / `BuildRows` / `GetCustomRowHeight` / `CanRename` / `RenameEnded` / `CanStartDrag` / `SetupDragAndDrop` が override されているかフラグ化する (TVC:745-832)。

- `CanRename` ↔ `RenameEnded` の片方だけ override すると `Debug.LogError` (TVC:815-822)。
- `CanStartDrag` ↔ `SetupDragAndDrop` も同様 (TVC:824-831)。
- `OverriddenMethods` が `null` の場合は `Reload()` 時に new される (TVC:113-114)。**`Reload()` を 1 回呼ばないと検出が走らない**点に注意。

### 1.7 補助 (override 対象ではない public/protected ヘルパー)

| 種別 | メンバ | 用途 | 参照 |
|---|---|---|---|
| public | `void Reload()` | データ再構築 (BuildRoot/BuildRows 再呼出) | TVC:111-116 |
| public | `void Repaint()` | 内部 `TreeViewController.Repaint()` | TVC:118-121 |
| public | `IList<TreeViewItem<TIdentifier>> GetRows()` | 現可視行 | TVC:261 |
| public | `int treeViewControlID { get; set; }` | 外部から keyboardControl を割り当て可 | TVC:245-249 |
| public | `float totalHeight` | スクロール領域の高さ算出 | TVC:234-237 |
| public | `MultiColumnHeader multiColumnHeader { get; set; }` | あとから差し替え可能 | TVC:124 |
| public | `TreeViewState<TIdentifier> state` | 状態オブジェクト | TVC:123 |
| protected | `TreeViewItem<TIdentifier> rootItem` | `m_TreeView.data.root` | TVC:129-132 |
| protected | `TreeViewItem<TIdentifier> hoveredItem` | hover 中の item (null 可) | TVC:134-137 |
| protected | `bool enableItemHovering { get; set; }` | hover 検知 ON/OFF | TVC:139-143 |
| protected | `Rect treeViewRect { get; set; }` | レイアウト矩形 | TVC:151-155 |
| protected | `float baseIndent` | 全体インデント | TVC:157-161 |
| protected | `float depthIndentWidth` | 深さあたりのインデント | TVC:217-221 |
| protected | `float extraSpaceBeforeIconAndLabel` | アイコン手前余白 | TVC:174-178 |
| protected | `float customFoldoutYOffset` | foldout の Y オフセット | TVC:180-184 |
| protected | `float foldoutWidth` (read-only) | foldout 矢印幅 | TVC:169-172 |
| protected | `int columnIndexForTreeFoldouts { get; set; }` | foldout を表示する列 (MultiColumn 必須) | TVC:186-199 |
| protected | `bool useScrollView { get; set; }` | スクロール有効化 | TVC:201-205 |
| protected | `bool showAlternatingRowBackgrounds { get; set; }` | ストライプ背景 | TVC:223 |
| protected | `bool showBorder { get; set; }` | 外枠線 | TVC:224 |
| protected | `bool showingHorizontalScrollBar / showingVerticalScrollBar` | スクロール状態 | TVC:225-226 |
| protected | `float cellMargin { get; set; }` | セル左右マージン | TVC:228-232 |
| protected | `float rowHeight { get; set; }` | 行高 (≥ `EditorGUIUtility.singleLineHeight`) | TVC:239-243 |
| protected | `bool isDragging` | D&D 中 | TVC:251-254 |
| protected | `Rect GetRowRect(int row)` | 行矩形 | TVC:256-259 |
| protected | `IList<TreeViewItem<TIdentifier>> FindRows(IList<TIdentifier> ids)` | id→行 | TVC:271-274 |
| protected | `TreeViewItem<TIdentifier> FindItem(TIdentifier id, TreeViewItem<TIdentifier> searchFrom)` | サブツリー検索 | TVC:276-279 |
| protected | `int FindRowOfItem(TreeViewItem<TIdentifier> item)` | row index | TVC:281-284 |
| protected | `void GetFirstAndLastVisibleRows(out int, out int)` | 可視範囲 | TVC:286-289 |
| protected | `Rect GetCellRectForTreeFoldouts(Rect rowRect)` | foldout 列の cell rect (MultiColumn 必須) | TVC:207-215 |
| protected | `float GetFoldoutIndent(TreeViewItem)` / `GetContentIndent(TreeViewItem)` | 描画用ヘルパー | TVC:480-488 |
| protected | `IList<TIdentifier> SortItemIDsInRowOrder(IList<TIdentifier>)` | id を行表示順にソート | TVC:490-493 |
| protected | `void CenterRectUsingSingleLineHeight(ref Rect)` | 多行高で 1 行ラベルを縦中央寄せ | TVC:495-503 |
| protected | `void AddExpandedRows(root, IList<TreeViewItem>)` | full tree 走査ヘルパー | TVC:505-516 |
| protected | `void SelectionClick(TreeViewItem<TIdentifier>, bool keepMultiSelection)` | 任意行を選択 (D&D 開始時など) | TVC:395-398 |
| protected | `DoFoldoutCallback foldoutOverride { get; set; }` | foldout ボタン描画差し替え | TVC:46 / TVCG:355-360 |
| protected | `GetNewSelectionFunction getNewSelectionOverride { set; }` | クリック時の選択ロジック差し替え | TVC:23-26 |
| protected static | `void SetupParentsAndChildrenFromDepths(root, rows)` | 行と depth から親子設定 | TVC:725-728 |
| protected static | `void SetupDepthsFromParentsAndChildren(root)` | 親子から depth 設定 | TVC:730-733 |
| protected static | `List<TreeViewItem<TIdentifier>> CreateChildListForCollapsedParent()` | Lazy 用「畳まれた親」マーカー | TVC:735-738 |
| protected static | `bool IsChildListForACollapsedParent(IList)` | 同上判定 | TVC:740-743 |

---

## 2. `TreeViewState<TIdentifier>` フィールド

`TreeViewController.cs:27-56` で `[System.Serializable]`。EditorWindow に `[SerializeField] TreeViewState<int> m_State` と保持して再シリアライズ。

| プロパティ | 内部フィールド | Serialize | 用途 |
|---|---|---|---|
| `List<TIdentifier> selectedIDs` | `[SerializeField] m_SelectedIDs` | はい | 選択 id |
| `TIdentifier lastClickedID` | `[SerializeField] m_LastClickedID` | はい | Shift 範囲選択基準 |
| `List<TIdentifier> expandedIDs` | `[SerializeField] m_ExpandedIDs` | はい | 折り畳み状態 (id 昇順) |
| `string searchString` | `[SerializeField] m_SearchString` | はい | 検索文字列 |
| `Vector2 scrollPos` | `public Vector2 scrollPos` (フィールド) | はい | スクロール位置 |
| `RenameOverlay<TIdentifier> renameOverlay` *(internal)* | `[SerializeField] m_RenameOverlay` | はい (内部のみ) | リネーム UI 状態 |

`OnAwake()` (TVCtrl:51-55) で `m_RenameOverlay.Clear()` が呼ばれ、レイアウト復元時のゴーストリネーム状態を消す。

**永続化の典型パターン**:
```csharp
[SerializeField] TreeViewState<int> m_TreeViewState;
[SerializeField] MultiColumnHeaderState m_HeaderState;
MyTree m_Tree;
void OnEnable() {
    m_TreeViewState ??= new TreeViewState<int>();
    var newHeader = BuildHeaderState();
    if (MultiColumnHeaderState.CanOverwriteSerializedFields(m_HeaderState, newHeader))
        MultiColumnHeaderState.OverwriteSerializedFields(m_HeaderState, newHeader);
    m_HeaderState = newHeader;
    m_Tree = new MyTree(m_TreeViewState, new MultiColumnHeader(m_HeaderState));
    m_Tree.Reload();
}
```

---

## 3. MultiColumn 設定パターン

### 3.1 状態を組み立てる (`MultiColumnHeaderState.cs`)

```csharp
static MultiColumnHeaderState BuildHeaderState() {
    var columns = new[] {
        new MultiColumnHeaderState.Column {
            headerContent = new GUIContent("Name"),
            width = 200, minWidth = 80, maxWidth = 1000,
            headerTextAlignment = TextAlignment.Left,
            canSort = true, allowToggleVisibility = false,
            autoResize = true,
        },
        new MultiColumnHeaderState.Column {
            headerContent = new GUIContent("Size"),
            width = 60, minWidth = 30,
            headerTextAlignment = TextAlignment.Right,
            sortingArrowAlignment = TextAlignment.Right,
            canSort = true, autoResize = false,
        },
    };
    return new MultiColumnHeaderState(columns);
}
```

`Column` フィールド (すべて `[SerializeField]`、MultiColumnHeaderState.cs:17-32):
`width / sortedAscending / headerContent / contextMenuText / headerTextAlignment / sortingArrowAlignment / minWidth / maxWidth / autoResize / allowToggleVisibility / canSort / userData`。`userDataObj` (`[NonSerialized]`) は任意 object 紐付け用。

### 3.2 TreeView と紐付け

```csharp
var header = new MultiColumnHeader(headerState) {
    canSort = true,
    height = MultiColumnHeader.DefaultGUI.defaultHeight, // 既定
};
header.ResizeToFit();             // 次の Repaint で実行 (MultiColumnHeader.cs:182-186)
header.sortingChanged += h => m_Tree.Reload();          // ソート再構築
header.visibleColumnsChanged += h => m_Tree.Reload();   // 列の表示/非表示
header.columnSettingsChanged += idx => { /* 列ごと */ };
header.columnsSwapped += (a, b) => { /* 並び替え */ };

m_Tree = new MyTree(m_State, header) { /* columnIndexForTreeFoldouts はコンストラクタ後に */ };
m_Tree.GetType().GetProperty("columnIndexForTreeFoldouts")?.SetValue(m_Tree, 0); // protected なので派生で設定
```

### 3.3 派生クラスでセルを描画

```csharp
protected override void RowGUI(RowGUIArgs args) {
    for (int i = 0; i < args.GetNumVisibleColumns(); ++i) {
        var cellRect = args.GetCellRect(i);
        int col = args.GetColumn(i);            // 「論理」列インデックス
        CenterRectUsingSingleLineHeight(ref cellRect);
        switch (col) {
            case 0:
                // foldout 列。default 動作 (icon+label) に任せたい場合:
                args.rowRect = cellRect;
                base.RowGUI(args); // 不可: protected internal なので派生からは呼べるが
                                   // 実際は DefaultGUI ヘルパーを使うのが推奨
                DefaultGUI.FoldoutLabel(cellRect, args.label, args.selected, args.focused);
                break;
            case 1:
                DefaultGUI.LabelRightAligned(cellRect, mySize.ToString(), args.selected, args.focused);
                break;
        }
    }
}
```

ヘルパー: `TreeView<T>.DefaultGUI.{FoldoutLabel, Label, LabelRightAligned, BoldLabel, BoldLabelRightAligned}` (TVCDef:9-37)。スタイル: `TreeView<T>.DefaultStyles.{foldoutLabel, label, labelRightAligned, boldLabel, boldLabelRightAligned, backgroundEven, backgroundOdd}` (TVCDef:45-79)。

### 3.4 ソート

`MultiColumnHeader.sortingChanged` イベントで再ソート/再ロード (MultiColumnHeader.cs:24, 321-323)。`sortedColumnIndex` は最後にクリックされた列 (MultiColumnHeaderState.cs:82-104)、`sortedColumns` は MRU 配列で最大 `maximumNumberOfSortedColumns=3`。

`Column.canSort && MultiColumnHeader.canSort` の両方で `true` の列のみソート UI が出る (MultiColumnHeader.cs:440)。

### 3.5 MultiColumn 用の foldout/インデント挙動

- TVCG:150-177: foldout 列が表示中の場合のみ foldout を描画。セル幅より foldout インデントが大きければ `GUIClip` でクリップ。
- TVCG:198-203: D&D の挿入マーカーを foldout 列の x 位置に揃える。
- TVC:191-198: `columnIndexForTreeFoldouts` セッターは `multiColumnHeader == null` で `InvalidOperationException`、範囲外で `ArgumentOutOfRangeException`。

---

## 4. 検索ボックス連携

### 4.1 `searchString` の流れ

- TVC:333-337: `public string searchString { get; set; }` は内部 `m_TreeView.searchString` を直接読み書き。
- セッター内で値が変わると `TreeViewController` が `searchChanged` を発火 → TVC:70 で `SearchChanged(newSearch)` に転送。
- 検索中 (`hasSearch == !string.IsNullOrEmpty(searchString)`) は既定の `BuildRowsInternal` が `m_DataSource.SearchFullTree(searchString, list)` を呼んで全木をフラットに走査し `EditorUtility.NaturalCompare` で `displayName` 昇順 (TVCDS:67-96)。
- 検索中は `CanChangeExpandedState` が既定で `false` を返すので foldout 矢印は出ない (TVC:642-644)。

### 4.2 検索 UI コンポーネント

`UnityEditor.IMGUI.Controls.SearchField` (`Editor/Mono/GUI/SearchField.cs`) が IMGUI 用の検索フィールド。以下を提供:
- `OnGUI(Rect, string) / OnGUI(string, params GUILayoutOption[])`
- `SetFocus() / HasFocus()`
- `downOrUpArrowKeyPressed` イベント (検索フィールドから ↓ で TreeView に focus 渡したい時)

典型結線:
```csharp
m_Search ??= new SearchField();
m_Search.downOrUpArrowKeyPressed += () => m_Tree.SetFocusAndEnsureSelectedItem();
var rect = GUILayoutUtility.GetRect(0, 22, GUILayout.ExpandWidth(true));
m_Tree.searchString = m_Search.OnGUI(rect, m_Tree.searchString);
```

(`TreeView<T>` 自体は `SearchField` を内蔵しない。`searchString` だけが連携点。)

### 4.3 検索ヒットのカスタマイズ

```csharp
protected override bool DoesItemMatchSearch(TreeViewItem<int> item, string search) {
    // 例: 部分一致 + alias 列も検索対象
    return base.DoesItemMatchSearch(item, search)
        || ((MyItem)item).alias.Contains(search, StringComparison.OrdinalIgnoreCase);
}
```

---

## 5. Ping / Frame / Set* API (アイテム操作)

### 5.1 折り畳み (Expanded)

| API | 説明 | 参照 |
|---|---|---|
| `void ExpandAll()` | rootItem 以下全展開 | TVC:292-295 |
| `void CollapseAll()` | 空配列を SetExpanded | TVC:297-300 |
| `void SetExpandedRecursive(TIdentifier id, bool expanded)` | サブツリー再帰 | TVC:302-305 |
| `bool SetExpanded(TIdentifier id, bool expanded)` | 単一 (戻り値 = 変更が起きたか) | TVC:307-310 |
| `void SetExpanded(IList<TIdentifier> ids)` | 一括上書き | TVC:312-315 |
| `IList<TIdentifier> GetExpanded()` | 現在展開中 id | TVC:317-320 |
| `bool IsExpanded(TIdentifier id)` | 判定 | TVC:322-325 |

### 5.2 選択

| API | 説明 | 参照 |
|---|---|---|
| `IList<TIdentifier> GetSelection()` | 現選択 | TVC:340-343 |
| `void SetSelection(IList<TIdentifier> ids)` | options=None | TVC:345-348 |
| `void SetSelection(IList<TIdentifier> ids, TreeViewSelectionOptions options)` | `FireSelectionChanged` / `RevealAndFrame` フラグ可 | TVC:350-359 |
| `bool IsSelected(TIdentifier id)` | 判定 | TVC:361-364 |
| `bool HasSelection()` | 何か選択あるか | TVC:366-369 |
| `void SelectAllRows()` | `CanMultiSelect` を尊重して全選択 | TVC:456-461 |

`TreeViewSelectionOptions` (TVC:924-930):
```csharp
[Flags] public enum TreeViewSelectionOptions { None=0, FireSelectionChanged=1, RevealAndFrame=2 }
```

### 5.3 フォーカス

| API | 説明 | 参照 |
|---|---|---|
| `bool HasFocus()` | TreeView がキーボードフォーカスを持つか | TVC:371-374 |
| `void SetFocus()` | `GUIUtility.keyboardControl = treeViewControlID` | TVC:376-380 |
| `void SetFocusAndEnsureSelectedItem()` | フォーカス + 必要なら 1 行目選択 + Frame | TVC:382-393 |

### 5.4 Frame / Ping

| API | 説明 | 参照 |
|---|---|---|
| `void FrameItem(TIdentifier id)` | 内部で `m_TreeView.Frame(id, frame:true, ping:false, animated:false)` | TVC:417-421 |

**重要**: TreeView ラッパーは **`Ping` を意図的に公開していない**。TVCG:84-86 のコメント:
> `// We do not support pinging in the TreeView (to simplify api)` — `OnContentGUI` で `isPinging` フラグを受け取っても即 `return` する。

下位 `TreeViewController.Frame(id, frame, ping, animated)` (TVCtrl:1369-1412) は ping 対応だが、`TreeView<T>` 経由では呼べない。リフレクション・`internal` 経由でしか到達できない。

### 5.5 リネーム

| API | 説明 | 参照 |
|---|---|---|
| `bool BeginRename(TreeViewItem<TIdentifier> item)` | delay=0 | TVC:401-404 |
| `bool BeginRename(TreeViewItem<TIdentifier> item, float delay)` | 指定 delay | TVC:406-409 |
| `void EndRename()` | リネームを終了 (確定/キャンセルは Overlay の状態次第) | TVC:411-414 |

リネーム結果は `RenameEnded(RenameEndedArgs)` に渡る (TVCG:214-225):
```csharp
struct RenameEndedArgs { bool acceptedRename; TIdentifier itemID; string originalName; string newName; }
```

---

## 6. Lazy data source パターン

### 6.1 必要なケース

- 木の総ノード数が極めて多く、`BuildRoot` で全 `TreeViewItem` を作るとコスト過大。
- アイテムの子要素を「展開された瞬間」に lazy にバックエンドから取りたい。
- 検索結果を表示する際も全件走査したくない。

### 6.2 実装の最低ライン (TVC:82-91 ドキュメントコメント準拠)

1. **`BuildRoot`** はルートだけ生成し、子は付けない (depth=-1)。
2. **`BuildRows`** を override し、現在展開されている部分のみ平坦リスト化。`GetExpanded()` を使う。
3. **`GetAncestors(id)`** を override。バックエンドから祖先 id を返す (展開復元/Reveal で必要)。
4. **`GetDescendantsThatHaveChildren(id)`** を override。子孫のうち「さらに子を持つ」id を返す (`SetExpandedRecursive` のために必要)。
5. 親アイテムの `children` に **`CreateChildListForCollapsedParent()`** の戻りリストを格納すると foldout 矢印だけ表示される (TVC:735-738、LazyTreeViewDataSource.cs:24-40 — 「null 1 つだけの List」がマーカー)。実展開時に本物の `List<TreeViewItem<T>>` に差し替える。
6. **`SetupParentsAndChildrenFromDepths(root, rows)`** または **`SetupDepthsFromParentsAndChildren(root)`** で depth/parent 整合を取る (TVC:725-733)。

```csharp
protected override IList<TreeViewItem<int>> BuildRows(TreeViewItem<int> root) {
    var rows = new List<TreeViewItem<int>>(256);
    foreach (var rootChildId in m_Backend.GetRootChildren())
        AddRow(rows, rootChildId, 0);
    return rows;
}
void AddRow(List<TreeViewItem<int>> rows, int id, int depth) {
    var node = m_Backend.Get(id);
    var item = new TreeViewItem<int>(id, depth, node.name);
    if (m_Backend.HasChildren(id)) {
        if (IsExpanded(id)) {
            item.children = new List<TreeViewItem<int>>();
            foreach (var childId in m_Backend.GetChildren(id))
                AddRow(rows, childId, depth + 1);
        } else {
            item.children = CreateChildListForCollapsedParent(); // foldout 矢印用
        }
    }
    rows.Add(item);
}
```

`BuildRows` 内で `children` を上のように埋めても、Reveal (= `FrameItem` 経由) で祖先展開を辿る際に `GetAncestors` がコールされる (TVCDS:98-102) ため、これを実装しないと検索結果からのジャンプが破綻する。

---

## 7. 公式 SceneHierarchy / ProjectBrowser が public `TreeView<T>` を使わない理由

両方とも内部で **`TreeViewController<int>` を直に new し、3 つの interface 実装を自前で差し替える** スタイル。`TreeView<T>` (public ラッパー) は経由しない。

根拠と理由は以下:

1. **`TreeView<T>` は機能を意図的に削減した「シンプル API」**。TVC:10-17 のコメント:
   > "It is intended for traditional treeviews and listviews (and supports multiple columns) … Inherit from TreeView and implement the abstract methods."
   - `TreeView<T>` は `Ping` を公開していない (TVCG:84-86 で明示的にスキップ)。SceneHierarchy/ProjectBrowser は ping (オレンジハイライトの点滅) が必須機能なので不可。
   - Hierarchy/ProjectBrowser はカスタム選択ロジック (InternalEditorUtility.GetNewSelection)、ヘッダ右クリックメニュー、Stage/Subscene 切替、prefab/scene ヘッダ描画、検索フィルタ (`SearchFilter` 型) など、`TreeView<T>` の枠を大きく超える。

2. **`TreeView<T>` のデータソースは固定で `LazyTreeViewDataSource` 派生**。TVCDS:9-19。一方:
   - `GameObjectTreeViewDataSource` (`GameObjectTreeViewDataSource.cs`) はネイティブの `GameObjectHierarchy` 経由でツリーを構築し、Stage/Prefab/SubScene の状態に依存する独自フェッチを行う。
   - `AssetsTreeViewDataSource` (`AssetsTreeViewDataSource.cs`) は `AssetDatabase` の検索フィルタ・SavedSearches・パッケージマウントに合わせて独自ロジック。
   - これらは `LazyTreeViewDataSource` を直接派生して `FetchData` を完全に上書きする必要があり、`TreeView<T>` 経由だと `BuildRoot/BuildRows` から強制される (TVCDS:45-65) のが合わない。

3. **GUI 拡張点不足**。`GameObjectTreeViewGUI` / `AssetsTreeViewGUI` は `TreeViewGUI<int>` から派生して `OnContentGUI` の前後やヘッダ描画、ドラッグ挿入マーカーなどを直接コントロールする。`TreeView<T>` は `RowGUI` だけ公開しており、`DoFoldout` / `DrawItemBackground` / `BeginRowGUI` 等は内部 `TreeViewControlGUI` がフックする一段がさらに必要。

4. **既存研究で確認済み**:
   - `unity-hierarchy.md`「内部 TreeView は `TreeViewController<TIdentifier>` (`TIdentifier = int`) であり、3 つの責務に分離される」 (Hierarchy 側)
   - `unity-project-browser.md`「m_AssetTree (PB:747-765)。データソースは `AssetsTreeViewDataSource`、GUI は `AssetsTreeViewGUI`、ドラッグは `AssetsTreeViewDragging`」「`TreeViewController.SelectionClick` (TVC:1292) → `data.GetNewSelection` (ATDS:68-110)」 (ProjectBrowser 側)

5. **TreeViewTest (Unity 自身のサンプル)** ですら `TreeViewController` を直に使用 (`TreeViewTest.cs:62-68`):
   ```csharp
   m_TreeView = new TreeViewController(m_EditorWindow, state);
   m_TreeView.Init(rect, dataSource, gui, dragging);
   ```
   `TreeView<T>` ラッパー経由ではない。

**結論**: `TreeView<T>` は「シンプルな新規 EditorWindow 用」の公開 API であって、Hierarchy/ProjectBrowser のように Stage/SubScene/Prefab/Selection の深い統合が必要な箇所では使えない。逆に言えば、自前ツールでこの統合が要らないなら `TreeView<T>` で十分。

---

## 8. 可変行高 (`GetCustomRowHeight`) の制約

TVCG:24-79、227-302。

1. **使う条件**: `GetCustomRowHeight` を override すると `OverriddenMethods.hasGetCustomRowHeight = true` になり、`FetchData` 完了時に自動で `m_GUI.RefreshRowRects(m_Rows)` が呼ばれる (TVCDS:63-64)。
2. **行 rect は `List<Rect>` でキャッシュ** (`m_RowRects`)。`m_RowRects.Count` と `m_TreeView.data.rowCount` が一致しないと `InvalidOperationException("Number of rows does not match number of row rects ... Falling back to fixed row height.")` を投げて `m_RowRects = null` にリセット (TVCG:264-272)。
3. **行高変更時は `RefreshCustomRowHeights()` を明示的に呼ぶ** (TVC:672-677)。`GetCustomRowHeight` 未 override 時にこれを呼ぶと `InvalidOperationException`。
4. **`GetRowRect(row, rowWidth)`** はキャッシュ済みの矩形を返す。`row` が範囲外なら `ArgumentOutOfRangeException` (TVCG:233-237)。
5. **可視行算出**: `GetFirstAndLastRowVisible` も row rect ベースに切り替わる (TVCG:250-302)。スクロール位置と各 rect.yMax を線形比較する **O(n)** ループ。行数が数万を超えると毎フレーム重くなる。
6. **animatingExpansion 中の高さ補正**: `customRowsTotalHeight` で `m_TreeView.expansionAnimator.deltaHeight` を引く (TVCG:71-79)。
7. **`GetRectForFraming(row)` も row rect を使う** (TVCG:244-247) → `FrameItem` がスクロール量を計算するためにも一致が必要。
8. **行高の最小値**: `rowHeight` 自体は `Mathf.Max(value, EditorGUIUtility.singleLineHeight)` で底上げされる (TVC:242)。`GetCustomRowHeight` は任意値を返せるが、`EditorGUIUtility.singleLineHeight` 未満だとアイコン/foldout が潰れる。
9. **MultiColumn と併用**: `GetTotalSize` は `multiColumnHeader.state.widthOfAllVisibleColumns` を採用 (TVCG:60-63) し、横スクロールは可変行高でも問題なし。
10. **代替手段**: 1〜2 行で済むなら `rowHeight` を上げる方が圧倒的に安い (固定行高パス: TVCG:227-232 の `base.GetRowRect`)。

---

## 9. Isuzu での採用判断 (推奨)

### 9.1 OriginalHierarchy で使えるか

**結論: 使えない (`TreeViewController` 直叩きが必要)**。

- Hierarchy は Stage/SubScene/Prefab Mode の追従、`Selection`/`SceneVisibilityManager`/`SceneCullingMasks` との結線、行内アクティブトグル/レイヤ/タグ表示、`hierarchyWindowItemOnGUI` 拡張点との互換、ping (DnD 後の点滅) など、**`TreeView<T>` が公開していない機能**が必須。
- これら全てを `RowGUI` + `OnGUI` の外側で被せても、`GameObjectTreeViewDataSource` 相当の lazy フェッチを `BuildRows` で再現することになり、結果として `TreeView<T>` のテンプレに沿うより `LazyTreeViewDataSource<int>` を直接派生したほうが筋が通る。
- ただし「軽量な Hierarchy ライク Window (Favorites/ピン留めなど) 」用途なら `TreeView<int>` で十分。

### 9.2 ProjectBrowser で使えるか

**結論: 一列モード相当の単純ツリーなら可能。完全互換は不可**。

- 検索フィルタ (`SearchFilter`) + SavedSearches、2 列モードのリスト/グリッド (`ObjectListArea`)、AssetDatabase の即時同期は `TreeView<T>` の枠外。
- Folder ツリー単体 (左ペインのみ) を作るなら `TreeView<int>` + `LazyTreeViewDataSource` 風 BuildRows で OK。検索は自前 `SearchField` を上に置き `searchString` を流す。
- ファイルプレビュー/ Inspector 連動 (Selection 同期) はコールバック側 (`SingleClickedItem` で `Selection.activeInstanceID = id`) で実装可能。

### 9.3 自作する場合の最低実装ライン

```csharp
sealed class IsuzuTree : TreeView<int> {
    readonly Backend m_Backend;
    public IsuzuTree(TreeViewState<int> state, MultiColumnHeader header, Backend backend)
        : base(state, header) {
        m_Backend = backend;
        showAlternatingRowBackgrounds = true;
        showBorder = true;
        rowHeight = 20f;
        Reload();
    }
    // === 必須 ===
    protected override TreeViewItem<int> BuildRoot() {
        var root = new TreeViewItem<int>(0, -1, "Root");
        // フルツリー (小〜中規模)
        foreach (var (id, depth, name) in m_Backend.EnumerateAll())
            root.AddChild(new TreeViewItem<int>(id, depth, name));
        SetupDepthsFromParentsAndChildren(root); // 親子からdepth (or 上の addChild で手動 depth)
        return root;
    }
    // === 推奨 ===
    protected override void RowGUI(RowGUIArgs args) { /* 列毎セル描画 */ }
    protected override void SelectionChanged(IList<int> ids) { /* Selection 反映 */ }
    protected override void DoubleClickedItem(int id) { /* 開く処理 */ }
    protected override bool CanStartDrag(CanStartDragArgs args) => true;
    protected override void SetupDragAndDrop(SetupDragAndDropArgs args) {
        DragAndDrop.PrepareStartDrag();
        DragAndDrop.objectReferences = args.draggedItemIDs.Select(LoadObj).ToArray();
        DragAndDrop.StartDrag("Isuzu");
    }
    protected override bool CanRename(TreeViewItem<int> item) => true;
    protected override void RenameEnded(RenameEndedArgs args) {
        if (args.acceptedRename) m_Backend.Rename(args.itemID, args.newName);
        Reload();
    }
}
```

EditorWindow 側:
```csharp
[SerializeField] TreeViewState<int> m_State;
[SerializeField] MultiColumnHeaderState m_HeaderState;
SearchField m_Search;
IsuzuTree m_Tree;

void OnEnable() {
    m_State ??= new TreeViewState<int>();
    var newHeader = IsuzuTree.BuildHeaderState();
    if (MultiColumnHeaderState.CanOverwriteSerializedFields(m_HeaderState, newHeader))
        MultiColumnHeaderState.OverwriteSerializedFields(m_HeaderState, newHeader);
    m_HeaderState = newHeader;
    m_Tree = new IsuzuTree(m_State, new MultiColumnHeader(m_HeaderState), m_Backend);
    m_Search = new SearchField();
    m_Search.downOrUpArrowKeyPressed += m_Tree.SetFocusAndEnsureSelectedItem;
}

void OnGUI() {
    var toolbarRect = EditorGUILayout.GetControlRect(false, 22, EditorStyles.toolbar);
    m_Tree.searchString = m_Search.OnGUI(toolbarRect, m_Tree.searchString);
    var rect = GUILayoutUtility.GetRect(0, 100000, 0, 100000);
    m_Tree.OnGUI(rect);
}
```

これだけで「検索 + ソート可能ヘッダ + 多列 + リネーム + D&D」が成立する。Stage/Selection の深い統合が要らない限り、これが推奨ライン。

---

## 付録: 主要 enum / struct 早見

```csharp
// TVC:836-887
struct RowGUIArgs {
    TreeViewItem<TIdentifier> item; string label; Rect rowRect;
    int row; bool selected; bool focused; bool isRenaming;
    int GetNumVisibleColumns();           // multiColumn 時のみ
    int GetColumn(int visibleColumnIndex);
    Rect GetCellRect(int visibleColumnIndex);
}
// TVC:889-895
struct DragAndDropArgs {
    DragAndDropPosition dragAndDropPosition; // UponItem | BetweenItems | OutsideItems
    TreeViewItem<TIdentifier> parentItem;
    int insertAtIndex;
    bool performDrop;
}
// TVC:897-906
struct SetupDragAndDropArgs { IList<TIdentifier> draggedItemIDs; }
struct CanStartDragArgs { TreeViewItem<TIdentifier> draggedItem; IList<TIdentifier> draggedItemIDs; }
// TVC:908-914
struct RenameEndedArgs { bool acceptedRename; TIdentifier itemID; string originalName; string newName; }
// TVC:916-921
enum DragAndDropPosition { UponItem, BetweenItems, OutsideItems }
// TVC:924-930
[Flags] enum TreeViewSelectionOptions { None=0, FireSelectionChanged=1, RevealAndFrame=2 }
// delegate TVC:20-21
delegate bool DoFoldoutCallback(Rect position, bool expandedState, GUIStyle style);
delegate List<TIdentifier> GetNewSelectionFunction(TreeViewItem<TIdentifier> clickedItem, bool keepMultiSelection, bool useActionKeyAsShift);
```
