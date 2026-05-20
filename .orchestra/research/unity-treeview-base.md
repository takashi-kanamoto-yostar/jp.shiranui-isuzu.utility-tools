# Unity 公式 TreeViewController 基盤ノート

調査対象: `H:/Unity Projects/UnitySource/Editor/Mono/GUI/TreeView/*`
対象バージョン: Unity 6.x 系 Editor ソース (`UnityEditor.IMGUI.Controls`)

参照表記: `ファイル名:行番号`。ファイル名は `TreeView/` 配下を相対表記。

---

## 1. SelectionClick の全分岐

### 1-1. 入口

- `TreeViewController.SelectionClick(item, keepMultiSelection)` … `TreeViewController.cs:1292`
- `TreeViewController.SelectionByKey(item)` … キーボードからの単発移動用 `TreeViewController.cs:1286`
- `TreeViewController.HandleUnusedMouseEventsForItem(...)` … マウスイベント中継 `TreeViewController.cs:388`

```csharp
// TreeViewController.cs:1292
public void SelectionClick(TreeViewItem item, bool keepMultiSelection)
{
    var newSelection = GetNewSelection(item, keepMultiSelection, /*useShiftAsActionKey*/ false);
    NewSelectionFromUserInteraction(newSelection, item != null ? item.id : default);
}
```

`SelectionByKey` は `GetNewSelection(item, keepMultiSelection: false, useShiftAsActionKey: true)` で呼ぶことで、
キーボード移動時に Shift 同等の連続選択を再現する `TreeViewController.cs:1286-1290`。

### 1-2. GetNewSelection → DataSource 経由で `InternalEditorUtility.GetNewSelection`

- `TreeViewController.GetNewSelection(...)` は `data.GetNewSelection(clickedItem, selectState)` に委譲 `TreeViewController.cs:1271-1284`
- 既定実装 `TreeViewDataSource.GetNewSelection(...)` … `TreeViewDataSource.cs:355-374`
- 実体は `InternalEditorUtility.GetNewSelection(...)` … `InternalEditorUtility.cs:295`

修飾キー判定 (`InternalEditorUtility.cs:215, 291, 297-300`):

```csharp
// 呼び出し側で Event.current.shift, EditorGUI.actionKey を取得し渡す
bool useShift     = shiftKeyIsDown || (actionKeyIsDown && useShiftAsActionKey);
bool useActionKey = actionKeyIsDown && !useShiftAsActionKey;
if (!allowMultiSelection) useShift = useActionKey = false;
```

`EditorGUI.actionKey` = mac: ⌘ / win: Ctrl をフレームワーク側で正規化したフラグ。

### 1-3. Ctrl/Cmd (actionKey) 分岐 — 擬似コード `InternalEditorUtility.cs:305-319`

```text
if (useActionKey && !useShift):
    newSelection = copy(selectedIDs)
    if newSelection.Contains(clickedID):
        if (!keepMultiSelection): newSelection.Remove(clickedID)   // トグル外し
    else:
        newSelection.Add(clickedID)                                // トグル追加
    return newSelection
```

`keepMultiSelection=true` (右クリックや D&D 開始時) では「既に選択済みなら何もしない」になる。

### 1-4. Shift 分岐 — 擬似コード `InternalEditorUtility.cs:321-456`

```text
if (useShift):
    if (clickedID == lastClickedID): return copy(selectedIDs)

    // 1. 現在の選択範囲の先頭/末尾インデックス firstIndex/lastIndex を allIDs 内で求める
    if (!GetFirstAndLastSelected(allIDs, selectedIDs, out firstIndex, out lastIndex)):
        return [clickedID]   // 既選択なし

    // 2. clickedID の newIndex と lastClickedID の prevIndex を allIDs 内で取得
    dir = sign(newIndex - prevIndex)

    // 3. ギャップ・複数選択・矢印キー操作などを考慮して from..to を決める
    //    (clickedInTheMiddle, noGapsInSelection, isInSelection の組み合わせ判定)
    //    arrow keys (Up/Down) では addExisting=false を強制し、firstIndex..newIndex で塗り潰す

    // 4. from..to を allIDs[from..to] にマッピングし、addExisting が true なら既存選択にユニオン
    return rangeIDs (+ optional union with existingSelection)
```

主要トポロジ条件:

- `clickedInTheMiddle = lastIndex > newIndex && firstIndex < newIndex` (`InternalEditorUtility.cs:377`)
- `noGapsInSelection` … 選択範囲が連続しているか (`InternalEditorUtility.cs:382`)
- `usingArrowKeys` … KeyDown が ↑/↓ のとき addExisting を無視して塗り直し (`InternalEditorUtility.cs:376, 431`)

### 1-5. None (修飾なし) 分岐

- `useActionKey=false`, `useShift=false` の場合は上記 if/else if のいずれにも入らず、
  関数末尾の単独選択フォールバックに落ちる (`InternalEditorUtility.cs:458 以降`)。
- 結果として `newSelection = [clickedID]`。

### 1-6. lastClickedID 更新と OnSelectionChanged 発火

`NewSelectionFromUserInteraction` … `TreeViewController.cs:1298-1309`:

```csharp
state.lastClickedID = itemID;                       // 常に更新
if (!state.selectedIDs.SequenceEqual(newSelection)) // 変化があったときだけ
{
    state.selectedIDs = newSelection;
    NotifyListenersThatSelectionChanged();          // → selectionChangedCallback
    Repaint();
}
```

ポイント:

- `lastClickedID` は **選択が変わらなくても更新**。Shift 範囲選択のアンカーが「最後にクリックした要素」になる。
- `selectionChangedCallback(IList<TIdentifier> selectedIDs)` がフックポイント `TreeViewController.cs` (controller の delegate)
- 公開 `TreeView<T>` ラッパでは `SelectionChanged(IList<TIdentifier>)` を override する `TreeViewControl/TreeViewControl.cs:530`

### 1-7. マウス側分岐 (HandleUnusedMouseEventsForItem) — `TreeViewController.cs:388-499`

- 左クリック単発 (`button==0, clickCount==1`):
  - まず `GetNewSelection(item, keepMultiSelection:true, useShiftAsActionKey:false)` でドラッグ用候補を計算 `:415`
  - `dragging.CanStartDrag` が真ならドラッグ予約 (選択はマウスアップまで遅延) `:418-425`
  - 不可なら即 `SelectionClick(item, keepMultiSelection:false)` `:435`
- 右クリック (`button==1`): `SelectionClick(item, keepMultiSelection:true)` `:450` → 既選択なら維持しコンテキストメニューへ
- ダブルクリック: `itemDoubleClickedCallback` のみ呼ぶ (選択は更新しない) `:407-411`
- マウスアップ:
  - 単独選択中の行で `renameActivationRect.Contains` かつ修飾キー無しなら `BeginNameEditing(0.5f)` でリネーム遅延起動 `:485-488`
  - そうでなければ `SelectionClick(item, false)` `:491`
- 範囲外左クリック (`HandleUnusedEvents`): `deselectOnUnhandledMouseDown` が真なら `SetSelection(empty)` で全解除 `:967-970`

---

## 2. KeyboardGUI

定義: `TreeViewController.KeyboardGUI()` … `TreeViewController.cs:1140-1234`

呼び出し: `OnGUI` 内 `:739`、`m_KeyboardControlID != GUIUtility.keyboardControl` ならスキップ `:1142`。
クライアント拡張は `keyboardInputCallback` (有効/無効問わず先に呼ばれる) `:1146-1147`。
本体実行は `m_ConsumeKeyDownEvents` が真の場合のみ `:1149`。

| キー | 処理 | 行 |
|------|------|----|
| `LeftArrow` | `ChangeFolding(selectedIDs, expand:false)` → 折り畳み | `TreeViewController.cs:1157-1160` |
| `RightArrow` | `ChangeFolding(selectedIDs, expand:true)` → 展開 | `TreeViewController.cs:1163-1166` |
| `UpArrow` | `OffsetSelection(-1)` | `TreeViewController.cs:1168-1171` |
| `DownArrow` | `OffsetSelection(+1)` | `TreeViewController.cs:1174-1177` |
| `Home` | `OffsetSelection(-1000000)` (先頭にクランプ) | `TreeViewController.cs:1179-1182` |
| `End` | `OffsetSelection(+1000000)` (末尾にクランプ) | `TreeViewController.cs:1184-1187` |
| `PageUp` | `gui.GetNumRowsOnPageUpDown(lastClickedItem, true, totalRect.height)` 行ぶん上 | `TreeViewController.cs:1189-1199` |
| `PageDown` | 同上、下方向 | `TreeViewController.cs:1201-1211` |
| `Return`/`KeypadEnter` | macOS のみ `BeginNameEditing(0)` | `TreeViewController.cs:1213-1218` |
| `F2` | Win/Linux のみ `BeginNameEditing(0)` | `TreeViewController.cs:1220-1224` |

### 2-1. Shift 拡張選択の仕組み

`KeyboardGUI` 内で Shift は明示的に見ない。代わりに `OffsetSelection → SelectionByKey` が
`GetNewSelection(item, false, useShiftAsActionKey:true)` を呼ぶ `:1286-1290`。
`InternalEditorUtility.GetNewSelection` 内で `useShift = shiftKeyIsDown || (actionKeyIsDown && useShiftAsActionKey)` となるため、
`Event.current.shift` が立っていれば自然に範囲拡張、無ければ単独選択になる `InternalEditorUtility.cs:297`。
さらに ↑/↓ では `usingArrowKeys` 経路 (`InternalEditorUtility.cs:376, 431`) でアンカーから塗り直しが行われる。

### 2-2. OffsetSelection 本体

`TreeViewController.cs:1253-1266`:

```csharp
public void OffsetSelection(int offset)
{
    expansionAnimator.SkipAnimating();
    var visibleRows = data.GetRows();
    if (visibleRows.Count == 0) return;
    Event.current?.Use();
    int index = GetIndexOfID(visibleRows, state.lastClickedID);
    int newIndex = Mathf.Clamp(index + offset, 0, visibleRows.Count - 1);
    EnsureRowIsVisible(newIndex, false);
    SelectionByKey(visibleRows[newIndex]);
}
```

`Home`/`End` 用に `±1000000` を渡して `Mathf.Clamp` で潰している点に注意。

### 2-3. Left/Right の動作

`ChangeFolding(...)` → 展開状態を切り替える際に `HandleFastExpand/HandleFastCollapse` を呼び、
折り畳みで子孫がカレント行から消える場合は親へ選択を逃がす `:1031-1102`。

---

## 3. RenameOverlay

### 3-1. State 上での所有

- `TreeViewState<T>` に `[SerializeField] RenameOverlay<T> m_RenameOverlay` … `TreeViewController.cs:46`
  → ドメインリロード/Serializeに耐える
- Controller からは `state.renameOverlay` で参照 `TreeViewController.cs:33, 986`

### 3-2. ライフサイクル

| メソッド | 役割 | 行 |
|----------|------|----|
| `TreeViewController.OnEvent()` | `state.renameOverlay.OnEvent()` を駆動 (毎フレーム手前で呼ぶ) | `TreeViewController.cs:984-987` |
| `TreeViewController.BeginNameEditing(delay)` | 単独可視選択を検証 → `gui.BeginRename(item, delay)` | `TreeViewController.cs:989-1011` |
| `TreeViewController.EndNameEditing(accept)` | `renameOverlay.EndRename` → `gui.EndRename` | `TreeViewController.cs:1014-1020` |
| `TreeViewGUI.BeginRename(item, delay)` | `GetRenameOverlay().BeginRename(displayName, id, delay)` | `TreeViewGUI.cs:603-607` |
| `TreeViewGUI.EndRename()` | キーボードフォーカスを TreeView に戻し `RenameEnded()` 仮想呼び出し | `TreeViewGUI.cs:609-617` |
| `TreeViewGUI.DoRenameOverlay()` | `IsRenaming()` なら `OnGUI(renameStyle)` を回し、終了なら `EndRename()` | `TreeViewGUI.cs:621-626` |
| `TreeViewGUI.ClearRenameAndNewItemState()` | `data.RemoveFakeItem()` + `overlay.Clear()` | `TreeViewGUI.cs:631-635` |

### 3-3. 利用パターン (起動契機)

1. マウス：単独選択行で MouseUp 中に rename rect を踏み、修飾キー無し → `BeginNameEditing(0.5f)` `TreeViewController.cs:485-488`
2. キーボード：`F2`(Win) / `Return`(Mac) で `BeginNameEditing(0f)` `:1216, 1222`
3. プログラム的：公開 API `TreeView<T>.BeginRename(item, delay)` `TreeViewControl/TreeViewControl.cs:401-409`

`MouseDown` 時に「単独選択で同じアイテムが再クリックされたか」を保持する `m_AllowRenameOnMouseUp` フラグが事前条件 (`TreeViewController.cs:432-433`)。
最初のクリックで開始しないようにし、2 回目以降で発火させるための仕掛け。

### 3-4. DoRenameOverlay の呼び出し場所

`TreeViewGUI.cs:300, 335` で `BeginRowGUI` / `EndRowGUI` の前後に挟まれる二回呼び。
これにより rename テキストフィールドが行と同じピクセルにオーバーレイ描画される。

---

## 4. ExpandedState

### 4-1. 永続化方法

- 実体: `TreeViewState<TIdentifier>.m_ExpandedIDs : List<TIdentifier>` (`[SerializeField]`) `TreeViewController.cs:43`
- 検索は `BinarySearch` できるよう `SetExpandedIDs` で常に `Sort()` 済み `TreeViewDataSource.cs:261-266`
- API:
  - `GetExpandedIDs()/SetExpandedIDs(ids)` … `TreeViewDataSource.cs:256-266`
  - `IsExpanded(id)` … `TreeViewDataSource.cs:269-272`
  - `SetExpanded(id, expand)` … `TreeViewDataSource.cs:274-294` (Sort 保持 + `OnExpandedStateChanged()` 通知)
  - `SetExpandedWithChildren(id, expand)` … `TreeViewDataSource.cs:296-322` (HashSet 経由でバルク更新後 SetExpandedIDs)
- ライセンスフック: `OnExpandedStateChanged → m_TreeView.expandedStateChanged` `TreeViewDataSource.cs:376-380`

`TreeViewState<T>` 自体がシリアライズ可能 (`[Serializable]` クラスを `EditorWindow` 側で `[SerializeField]` 保持) のため、
**Domain Reload / アセンブリ再生成 / ProjectSettings JSON シリアライズ** の三方法で復元できる。

### 4-2. 復元時の流れ

`SetSelection(selectedIDs, revealSelectionAndFrameLastSelected)` `TreeViewController.cs:301-340`:

1. `data.RevealItems(selectedIDs)` で親階層を展開しつつ
2. `state.lastClickedID` を末尾 ID に再設定
3. `Frame(state.lastClickedID, ...)` でスクロール位置も再現

`LazyTreeViewDataSource.RevealItem` は親 ID を `expandedIDs` に追加してから `SetExpandedIDs` で一括再構築 `LazyTreeViewDataSource.cs:48-65`。

---

## 5. ItemHeight / GetCustomItemHeight

### 5-1. 固定行高 (デフォルト)

- `TreeViewGUI.k_LineHeight` プロパティで行高を取得 `TreeViewGUI.cs:28`
- `GetTotalSize` = `rowCount * k_LineHeight + topRowMargin + bottomRowMargin` `:218`
- `GetRowRect(row, w) = (0, row * k_LineHeight + topRowMargin, w, k_LineHeight)` `:447-450`
- `GetFirstAndLastRowVisible` は `topPixel / k_LineHeight` で計算 `:272-273`
- ピン位置調整: `customFoldoutYOffset` で foldout の Y オフセットだけ調整可 `:47, 460`

### 5-2. 可変行高

専用 GUI 基底クラスがある: `TreeViewGUIWithCustomItemsHeights` (`TreeViewGUIWithCustomItemHeights.cs`)。

- `m_RowRects : List<Rect>` を保持し `CalculateRowRects()` で都度再計算 `:18, 64-84`
- サブクラスは `protected virtual Vector2 GetSizeOfRow(TreeViewItem item)` をオーバーライド (デフォルト 16px) `:59-62`
- `AddSpaceBefore(item)` で行の上に余白を挿入可能 `:54-57`
- `GetRowRect(row, w)` は `m_RowRects[row]` を返すだけ `:31-40`
- `GetFirstAndLastRowVisible` は `m_RowRects` を線形走査 (`:108-120`)
- 注意: `GetNumRowsOnPageUpDown` は未実装 (PageUp/Down は要オーバーライド) `:95-99`

### 5-3. どちらを継承するか

- 全行同じ高さ → `TreeViewGUI` を継承
- 行ごとにヘッダー/セパレータなど高さが異なる → `TreeViewGUIWithCustomItemsHeights` を継承

公開 API `UnityEditor.IMGUI.Controls.TreeView<T>` は **固定行高のみ** を内部実装している (TreeViewControlGUI 経由)。
可変行高は internal 実装にフックする必要がある。

---

## 6. PingItem (フォーカス/フラッシュ演出)

### 6-1. データフロー

- `TreeViewGUI.m_Ping : PingData` フィールド `TreeViewGUI.cs:12`
- 行描画ごとに `HandlePing()` を呼んで `m_Ping.HandlePing()` で時間遷移 `:338, 582-587`
- `isPinging` 中は `m_TreeView.Repaint()` を強制 `:586-587`

### 6-2. 起動 API

`TreeViewController.Frame(id, frame, ping, animated)` … `TreeViewController.cs:1370 付近`:

```csharp
if (ping) {
    int row = data.GetRow(id);
    if (row >= 0 && row < data.rowCount) {
        var item = data.GetRows()[row];
        float scrollBarOffset = (GetContentSize().y > m_TotalRect.height) ? -kSpaceForScrollBar : 0f;
        gui.BeginPingItem(item, topPixelOfRow, m_TotalRect.width + scrollBarOffset);
    }
}
```

(`TreeViewController.cs:1391-1407`)

- `BeginPingItem` で `PingData.isPinging = true` + content rect/style を設定 `TreeViewGUI.cs:543-571`
- 描画は `OnContentGUI(rect, row, item, label, selected, focused, useBoldFont, isPinging)` の `isPinging` 引数で分岐 `:496-501`
- `EndPing()` で `EndPingItem()` → `isPinging=false` `TreeViewController.cs:1410-1413`, `TreeViewGUI.cs:577-580`

### 6-3. 注意

`PingData` 本体は public ではないが、公開 `TreeView<T>.FrameItem(id)` `TreeViewControl/TreeViewControl.cs:417` を呼ぶと
内部で `Frame(id, true, true, false)` を発行し ping が動く。Project / Hierarchy で「アセットを Ping する」あの黄色フラッシュは
これと同じ仕組み。

---

## 7. 公開 API `UnityEditor.IMGUI.Controls.TreeView<T>`

`TreeViewControl/TreeViewControl.cs` は internal `TreeViewController<T>` + 3 インターフェース実装をラップした **public abstract class**。

主要 protected/public メソッド (`TreeViewControl/TreeViewControl.cs`):

| メソッド | 行 | 用途 |
|----------|----|------|
| `BuildRoot()` | `:92` (abstract) | ルートツリー構築 |
| `BuildRows(root)` | `:96` (virtual) | フラットな可視行リスト構築 (検索フィルタ等もここ) |
| `OnGUI(rect)` | `:438` | 描画エントリ |
| `Reload()` | `:111` | データソース再構築 |
| `SetSelection(ids, options)` | `:350` | 選択・スクロール・Frame 制御 |
| `BeginRename(item, delay)` | `:406` | リネーム開始 |
| `EndRename()` | `:411` | リネーム終了 |
| `FrameItem(id)` | `:417` | 可視化 + Ping |
| `SetExpanded(ids)` / `SetExpandedRecursive` / `ExpandAll`/`CollapseAll` | `:292-322` | 展開状態 API |
| `SelectionClick(item, keepMultiSelection)` | `:395` (protected) | 派生から再選択を発火 |
| `RowGUI(args)` | `:655` (virtual) | 1 行描画オーバーライド |
| `CanRename` / `RenameEnded(args)` | `:601/608` | リネーム可否と確定処理 |
| `CanStartDrag` / `SetupDragAndDrop` / `HandleDragAndDrop` | `:613-625` | DnD 三段フック |
| `DoesItemMatchSearch(item, search)` | `:647` | 検索一致 |

公開フック (`Init()` で配線、`TreeViewControl/TreeViewControl.cs:70-77`):

- `SelectionChanged` / `SingleClickedItem` / `DoubleClickedItem` / `ContextClickedItem` / `ContextClicked` /
  `ExpandedStateChanged` / `SearchChanged` / `KeyEvent`

---

## 8. 推奨: Isuzu 共通基盤の方針

### 8-1. 結論

**`UnityEditor.IMGUI.Controls.TreeView<int>` (公開 API) を直接継承する** のが第一選択。
理由:

- Unity 6.1 でも publicly accessible (`namespace UnityEditor.IMGUI.Controls`, `public abstract class TreeView<TIdentifier>`)
- ProjectBrowser/SceneHierarchy と同じ挙動 (Ctrl/Shift, F2/Enter, Home/End, PageUp/Down, ping, rename overlay) が
  そのまま手に入る — 自作で再現すると `InternalEditorUtility.GetNewSelection` 相当の Shift 範囲アルゴリズムを丸ごと再実装することになる
- `TreeViewState<T>` が `[Serializable]` なのでウィンドウ復元・ProjectSettings JSON 直列化に乗せやすい
- リネーム (`RenameOverlay`)・展開アニメ (`TreeViewItemExpansionAnimator`)・ping (`PingData`) はすべて internal 配管のため
  自作で再現するコストが高い

ただし以下は公開 API の制約。Isuzu の用途と照らして判断:

| 機能 | 公開 API | 自作要否 |
|------|----------|----------|
| 固定行高 | OK (`rowHeight` プロパティ) | 不要 |
| 可変行高 | NG (internal `TreeViewGUIWithCustomItemsHeights` のみ) | 必要なら自作 or リフレクション |
| `int` 以外の ID | OK (`TreeView<TIdentifier>`) | 不要 |
| UI Toolkit との混在 | 不可 (IMGUI 専用) | UI Toolkit が必要なら `MultiColumnTreeView` を選ぶ |
| カスタムフォアグラウンド色 / アイコン重ね | `RowGUI` でフル制御 | 不要 |
| 仮想フォルダ的「フォルダ内に擬似アイテム」 | `BuildRows` で作る | 不要 |
| `UnityEditor.IMGUI.Controls` API のみで OS ネイティブ DnD | OK | 不要 |

### 8-2. 完全自作する場合に最低限実装すべきメソッド一覧

公式の internal 構造をなぞる場合の必須面:

```
TreeViewState<TId>
  └─ List<TId> selectedIDs, expandedIDs;  TId lastClickedID;  string searchString;  Vector2 scrollPos
  └─ RenameOverlay<TId> renameOverlay  ([SerializeField])

ITreeViewDataSource<TId>
  ├─ ReloadData() / InitIfNeeded()
  ├─ IList<TreeViewItem<TId>> GetRows();  int rowCount;  TreeViewItem<TId> FindItem(id);  int GetRow(id)
  ├─ Expand: GetExpandedIDs/SetExpandedIDs/IsExpanded/SetExpanded/SetExpandedWithChildren
  ├─ Reveal: IsRevealed/RevealItem/RevealItems
  └─ GetNewSelection(clickedItem, selectState)   ← Ctrl/Shift ロジックの中核 (1-3, 1-4)

ITreeViewGUI<TId>
  ├─ GetRowRect/GetTotalSize/GetFirstAndLastRowVisible/GetNumRowsOnPageUpDown
  ├─ OnRowGUI / BeginRowGUI / EndRowGUI
  ├─ BeginPingItem / EndPingItem
  └─ BeginRename / EndRename / GetRenameRect

Controller (TreeViewController 相当)
  ├─ OnGUI(rect)
  ├─ HandleUnusedMouseEventsForItem  (mouse selection + drag delay + rename mouseUp)
  ├─ KeyboardGUI  (Up/Down/Left/Right/Home/End/PageUp/PageDown/F2/Enter)
  ├─ OffsetSelection / SelectionByKey / SelectionClick / NewSelectionFromUserInteraction
  ├─ BeginNameEditing / EndNameEditing
  ├─ Frame(id, frame, ping, animated)
  ├─ SetSelection(ids, revealAndFrame)
  └─ events: selectionChanged / itemSingleClicked / itemDoubleClicked / contextClick* / expandedStateChanged / keyboardInputCallback
```

最も時間がかかるのは **Shift 範囲選択** (`InternalEditorUtility.GetNewSelection` の 100 行ほど) と
**RenameOverlay** (EditText との Focus 取り合いを毎フレーム解決する OnEvent ループ) の二箇所。

### 8-3. 共通化して `Editor/Shared/` に置くべきヘルパ

自作・公開 API どちらを選んでも繰り返し書きたくなる薄ラッパ:

1. **`Editor/Shared/TreeView/IsuzuTreeViewBase.cs`**
   - `UnityEditor.IMGUI.Controls.TreeView<int>` を継承
   - `ProjectSettings/<ToolName>.json` への `TreeViewState` 保存/復元 (`JsonUtility` + `EditorJsonUtility`)
   - `OnSelectionChanged(IList<int>)` を `UnityEditor.Selection.objects` と双方向同期 (現状 `HierarchySelectionSync.cs` にあるロジックの抽象化)
2. **`Editor/Shared/TreeView/TreeViewSelectionUtility.cs`**
   - `EditorGUI.actionKey` 判定 + Shift 判定をまとめた `GetNewSelectionWithModifiers(...)` ラッパ (`InternalEditorUtility.GetNewSelection` がプライベートな環境で代替)
3. **`Editor/Shared/TreeView/TreeViewRenameRouter.cs`**
   - リネーム終了時に `AssetDatabase.RenameAsset` / `GameObject.name` 差分を吸収するフック
4. **`Editor/Shared/TreeView/TreeViewKeyboardShortcuts.cs`**
   - F2/Enter のプラットフォーム分岐定数 (`Application.platform == OSXEditor ? KeyCode.Return : KeyCode.F2`)
5. **`Editor/Shared/TreeView/TreeViewPersistence.cs`**
   - `expandedIDs` を `ProjectSettings/` の JSON へ Up/Down マイグレーション付きで保存

注: 既存 `Editor/OriginalHierarchy/HierarchyTreeView.cs` と `Editor/ProjectBrowser/FolderTreeView.cs` が
おそらく同じ問題を二重に解いている状態 (Selection 同期, 永続化など)。次の段で共通基盤に寄せると重複が消える。

### 8-4. 移行戦略

1. まず `Editor/Shared/TreeView/IsuzuTreeViewBase.cs` を作って `UnityEditor.IMGUI.Controls.TreeView<int>` を継承
2. `HierarchyTreeView` / `FolderTreeView` を順に IsuzuTreeViewBase 継承へ書き換え
3. 可変行高が必要になった時点で初めて internal `TreeViewGUIWithCustomItemsHeights` 相当の自作 GUI に切り替える検討を開始
4. UI Toolkit 化が必要になったら `MultiColumnTreeView` への移行 (別タスク・現行 IMGUI 基盤は据え置き)

---

## 参考: 主要ファイル/行リファレンス一覧

- 選択ロジック中核: `TreeViewController.cs:1271-1309`, `InternalEditorUtility.cs:213-460`
- マウス入力: `TreeViewController.cs:388-499`
- キーボード入力: `TreeViewController.cs:1140-1234, 1253-1266`
- リネーム: `TreeViewController.cs:984-1020`, `TreeViewGUI.cs:593-635`
- 展開状態: `TreeViewDataSource.cs:31-34, 256-322, 376-380`, `LazyTreeViewDataSource.cs:48-65`
- Item 高さ (固定): `TreeViewGUI.cs:28, 218, 272-273, 444-460`
- Item 高さ (可変): `TreeViewGUIWithCustomItemHeights.cs:18-92`
- Ping: `TreeViewGUI.cs:12, 338, 543-587`, `TreeViewController.cs:1391-1413`
- 公開 API: `TreeViewControl/TreeViewControl.cs:1-660`
- インターフェース: `ITreeViewDataSource.cs`, `ITreeViewGUI.cs`, `ITreeViewDragging.cs`
- State シリアライズ: `TreeViewController.cs:28-49`
