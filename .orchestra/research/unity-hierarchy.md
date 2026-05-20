# Unity 公式 SceneHierarchy 実装ノート

> ソース: Unity 6.1 (Editor/Mono)
> 参照パス: `H:/Unity Projects/UnitySource/Editor/Mono/...`
> `ファイル名:行` は全て上記ルート相対。

---

## 0. アーキテクチャ全体像

`SceneHierarchyWindow` (EditorWindow) は薄い殻で、実装の大半は `SceneHierarchy` に委譲される。
内部 TreeView は `TreeViewController<TIdentifier>` (`TIdentifier = int`) であり、3 つの責務に分離される。

| 役割 | 抽象 | GameObject 用実装 |
|------|------|------|
| データ | `ITreeViewDataSource<int>` / `TreeViewDataSource<int>` | `GameObjectTreeViewDataSource` |
| 描画/入力 | `ITreeViewGUI<int>` / `TreeViewGUI<int>` | `GameObjectTreeViewGUI` |
| ドラッグ | `ITreeViewDragging<int>` / `TreeViewDragging<int>` | `GameObjectsTreeViewDragging` |
| 状態 | `TreeViewState<int>` | (SerializeField で保持) |

`TreeViewController` 自身はナビゲーション、選択、ドラッグ起動、キーボード処理を担う。
本体ファイル: `GUI/TreeView/TreeViewController.cs:66` (`class TreeViewController<TIdentifier>`)。

`SceneHierarchyWindow.cs:46-49` で `m_SceneHierarchy = new SceneHierarchy()` を作り、
`SceneHierarchy.Init()` (`SceneHierarchy.cs:264-300`) で TreeView を初期化、コールバックを連結する:
- `itemDoubleClickedCallback` → `TreeViewItemDoubleClicked`
- `selectionChangedCallback` → `TreeViewSelectionChanged` (Selection 反映)
- `onGUIRowCallback` → `OnRowGUICallback` (`hierarchyWindowItemOnGUI` 拡張ポイント)
- `dragEndedCallback` → `OnDragEndedCallback`
- `contextClickItemCallback` / `contextClickOutsideItemsCallback`
- `deselectOnUnhandledMouseDown = true`

---

## 1. 選択ロジック

### 1.1 重要な型

- `TreeViewState<int>` (`TreeViewController.cs:28-56`)
  - `selectedIDs : List<int>` (m_SelectedIDs)
  - `lastClickedID : int` (m_LastClickedID) — 「直近クリック」状態
  - `expandedIDs : List<int>`
  - `renameOverlay : RenameOverlay<int>`
  - `searchString`, `scrollPos`
  - `OnAwake()` で `renameOverlay.Clear()` のみ実行 (lastClickedID/selectedIDs は保存)。

- `TreeViewSelectState<int>` (`TreeViewController.cs:58-64`): 選択計算への入力束ね
  - `selectedIDs`, `lastClickedID`, `keepMultiSelection`, `useShiftAsActionKey`。

### 1.2 マウス選択フロー

`TreeViewController.HandleUnusedMouseEventsForItem` (`TreeViewController.cs:388-519`):
1. `MouseDown` 左クリック: `GUIUtility.keyboardControl = m_KeyboardControlID;` でフォーカス奪取後、
   `GetNewSelection(item, keepMultiSelection: true, useShiftAsActionKey: false)` で
   「ドラッグ用候補リスト」を得る (`TreeViewController.cs:415`)。
2. ドラッグ可能なら `m_DragSelection.Set(...)` し選択確定は **MouseUp 待ち** (Inspector 等にドラッグできるよう遅延)。
   `DragAndDropDelay` を `GUIUtility.GetStateObject` で取得し閾値ピクセル後に StartDrag。
3. ドラッグ不可なら即時 `SelectionClick(item, keepMultiSelection: false)` で確定 (`TreeViewController.cs:435`)。
4. `MouseUp`: ドラッグが起こらず同一アイテムだけ選ばれている場合は `BeginNameEditing(0.5f)` (`TreeViewController.cs:485-488`)。
   それ以外は `SelectionClick(item, false)`。
5. 右クリック (button=1): `SelectionClick(item, keepMultiSelection: true)` (`TreeViewController.cs:446-451`)
   — 既存複数選択を維持してコンテキストメニュー対象を変えない。

`SelectionClick` (`TreeViewController.cs:1292-1296`) → `GetNewSelection(item, keepMultiSelection, useShiftAsActionKey=false)`
→ `NewSelectionFromUserInteraction(newSelection, item.id)` (`TreeViewController.cs:1298-1309`):
- **常に** `state.lastClickedID = itemID` を更新 (Shift 拡張時の基準を最新クリックに固定)。
- `selectedIDs` 変化があれば差し替え → `NotifyListenersThatSelectionChanged()` → `Repaint()`。

### 1.3 Shift / Ctrl の解釈

実体は `InternalEditorUtility.GetNewSelection` (`InternalEditorUtility.cs:295-...`)。
TreeViewDataSource からは `TreeViewDataSource.cs:355-374` で int 特化呼び出し。

`InternalEditorUtility.cs:297-298`:
```
bool useShift = shiftKeyIsDown || (actionKeyIsDown && useShiftAsActionKey);
bool useActionKey = actionKeyIsDown && !useShiftAsActionKey;
if (!allowMultiSelection) useShift = useActionKey = false;
```

- **Ctrl/Cmd トグル** (`useActionKey && !useShift`, `InternalEditorUtility.cs:305-319`):
  - 既存 `selectedInstanceIDs` をコピー
  - クリック ID が含まれていれば `keepMultiSelection==false` のときだけ Remove
    (`keepMultiSelection=true` のドラッグ起点では既選択維持)
  - 含まれていなければ Add
- **Shift 範囲選択** (`useShift`, `InternalEditorUtility.cs:321-...`):
  - `GetFirstAndLastSelected(allEntryInstanceIDs, selectedInstanceIDs, out firstIndex, out lastIndex)` で
    既選択範囲を確定
  - `lastClickedInstanceID` を基準にクリック先までの範囲を `firstIndex..lastIndex` を更新して
    返す。`Event.current.keyCode == DownArrow/UpArrow` のとき方向ヒントとして使用 (`InternalEditorUtility.cs:376`)。
  - 「中央クリック」「ギャップなし選択」「既選択を再クリック」など3パターンを判定して
    `from..to` を計算 (`InternalEditorUtility.cs:380-`)。
  - `clickedEntry.instanceID == lastClickedInstanceID` なら現選択をそのまま返す (`InternalEditorUtility.cs:323-326`)。
- **修飾なし** (素クリック): 単独選択 (`useShift=false && useActionKey=false`) ⇒ 単一 ID。

`allowMultiselection` は `data.CanBeMultiSelected(clickedItem)` (`TreeViewDataSource.cs:344-347`)。

### 1.4 キーボード移動

`TreeViewController.KeyboardGUI` (`TreeViewController.cs:1140-1234`):
- `LeftArrow` → `ChangeFolding(state.selectedIDs, false)`
- `RightArrow` → `ChangeFolding(state.selectedIDs, true)`
- `UpArrow` → `OffsetSelection(-1)` (`TreeViewController.cs:1170`)
- `DownArrow` → `OffsetSelection(+1)`
- `Home` → `OffsetSelection(-1000000)`
- `End` → `OffsetSelection(+1000000)`
- `PageUp/PageDown` → `gui.GetNumRowsOnPageUpDown(lastClickedItem, ...)` で表示行数算出後 Offset
- `Return / KeypadEnter` → OSX のみ `BeginNameEditing(0)`
- `F2` → OSX 以外で `BeginNameEditing(0)` (`TreeViewController.cs:1220-1224`)
- `Alt + Left/Right`: `Event.current.alt` のとき `ChangeFolding` 内で `SetExpandedWithChildren` 子も再帰展開
  (`TreeViewController.cs:1123-1127`)

`OffsetSelection` (`TreeViewController.cs:1253-1266`):
1. `expansionAnimator.SkipAnimating()`
2. `visibleRows = data.GetRows()`
3. `index = GetIndexOfID(visibleRows, state.lastClickedID)` ← 基準は lastClickedID
4. `newIndex = Mathf.Clamp(index + offset, 0, visibleRows.Count - 1)`
5. `EnsureRowIsVisible(newIndex, false)`
6. `SelectionByKey(visibleRows[newIndex])`

`SelectionByKey` (`TreeViewController.cs:1286-1290`):
- `GetNewSelection(itemSelected, keepMultiSelection=false, useShiftAsActionKey=true)`
  ⇒ キーボードでは Shift が Action キーとして扱われる (Ctrl と同じ拡張選択になる)。
- → `NewSelectionFromUserInteraction(newSelection, itemSelected.id)`

「キーボードでも Shift で範囲選択」が実現されるのはこの `useShiftAsActionKey=true` 経路で
`useShift = shiftKeyIsDown || (actionKey && useShiftAsActionKey)` が真になるため
(`InternalEditorUtility.cs:297-298`)。

### 1.5 Unity Selection との同期

- **TreeView → Selection**: `TreeViewSelectionChanged(int[] ids)` (`SceneHierarchy.cs:803-815`):
  ```
  int active = ids.Length > 0 ? ids[ids.Length - 1] : 0;
  Selection.SetSelectionWithActiveInstanceID(ids, active);
  ```
  → **最後にクリックされた要素が `Selection.activeGameObject`**。
- **Selection → TreeView**: `OnSelectionChange()` (`SceneHierarchy.cs:824-835`) で
  `IsTreeViewSelectionInSyncWithBackend` を比較し `selectionSyncNeeded = true`。
- `SyncIfNeeded` (`SceneHierarchy.cs:615-634`):
  - `userJustInteracted = (Time - m_LastUserInteractionTime) < 0.2`
  - `frame = (!isLocked || m_FrameOnSelectionSync || userJustInteracted) && !m_RectSelectInProgress`
  - `treeView.SetSelection(Selection.instanceIDs, frame, animatedFraming)`
- 直近ユーザ操作時刻は `DetectUserInteraction` (`SceneHierarchy.cs:636-648`) で
  Layout/Repaint 以外のイベントが来るたびに `m_LastUserInteractionTime` 更新。
- `RectSelection` (SceneView 矩形選択) 中は `m_RectSelectInProgress = true` のため
  Hierarchy 側で framing を抑制 (`SceneHierarchy.cs:602-613`)。

### 1.6 直近クリック ID の管理

| 経路 | 書き込み箇所 |
|------|------|
| マウス選択 | `NewSelectionFromUserInteraction` → `state.lastClickedID = itemID` (`TreeViewController.cs:1300`) |
| キー移動 | 同上 (SelectionByKey 経由) |
| 外部 SetSelection | `SetSelection(int[],...)` 内で `state.lastClickedID = selectedIDs.Last()` (`TreeViewController.cs:317-329`) |
| 選択解除 | `lastClickedID = default` (`TreeViewController.cs:337`) |

`IsLastClickedPartOfRows()` (`TreeViewController.cs:1244-1251`) で
表示行に lastClickedID が残っているか判定し、`SetFocusAndEnsureSelectedItem` から
「行から消えてたら先頭を選び直す」に使う (`SceneHierarchy.cs:387-404`)。

---

## 2. ショートカット

### 2.1 ベース実装方式

Unity 公式 Hierarchy のショートカットは **3 系統が混在** している。
これは `IShortcutContext` 実装ではなく、ほとんどがレガシーな
**`EditorWindow.SendEvent` 経由の CommandName** で処理される。

#### A. `[Shortcut("Hierarchy View/...")]` 属性
`SceneHierarchy.cs:1860`:
```csharp
[Shortcut("Hierarchy View/Set as Default Parent")]
private static void SetOriginShortcut() { ... }
```
Hierarchy 系で属性ベースは **Set as Default Parent のみ** (Shortcut Manager に登録される)。

#### B. `EventCommandNames` 経由 (`ExecuteCommand` / `ValidateCommand`)
`SceneHierarchy.ExecuteCommands` (`SceneHierarchy.cs:1042-1138`) が
`EventType.ExecuteCommand` / `ValidateCommand` を捕まえて分岐:

| Command | 動作 | ハンドラ |
|---------|------|---------|
| `Delete` / `SoftDelete` | `Unsupported.DeleteGameObjectSelection()` | `DeleteGO()` (`SceneHierarchy.cs:1753-1756`) |
| `Duplicate` | `ClipboardUtility.DuplicateGO(parent)` | `DuplicateGO()` (`SceneHierarchy.cs:1730-1733`) |
| `Rename` | `treeView.BeginNameEditing(0f)` | `RenameGO()` (`SceneHierarchy.cs:1735-1738`) |
| `Cut` | `ClipboardUtility.CutGO()` | |
| `Copy` | `ClipboardUtility.CopyGO()` | |
| `Paste` | `ClipboardUtility.PasteGO(parent)` | `PasteGO()` (`SceneHierarchy.cs:1725-1728`) |
| `SelectAll` | 全行 ID で `SetSelection` | (`SceneHierarchy.cs:2118-2123`) |
| `DeselectAll` | 空 ID で `SetSelection` | (`SceneHierarchy.cs:2125-2130`) |
| `InvertSelection` | `GetRowIDs().Except(GetSelection())` | (`SceneHierarchy.cs:2132-2137`) |
| `SelectChildren` | 子 Transform を再帰収集 | (`SceneHierarchy.cs:2166-2192`) |
| `SelectPrefabRoot` | `PrefabUtility.GetOutermostPrefabInstanceRoot` | (`SceneHierarchy.cs:2212-2231`) |
| `UndoRedoPerformed` | `ReloadData()` | |

各分岐の最後で `evt.Use(); GUIUtility.ExitGUI();` を呼ぶのが定型。
キーバインドは Edit メニュー側 (`Edit/Cut %X`, `Edit/Duplicate %D` 等) が定義し、
ExecuteCommand として Hierarchy に届く仕組み (Unity のメニューシステム経由)。

#### C. `SceneHierarchyWindow.ExecuteCommands` (Window 階層)
`SceneHierarchyWindow.cs:215-237` で `Find` (検索フィールド focus) と
`FrameSelected` (`FrameObject(Selection.activeInstanceID, false)`) を処理。
Find は `FocusSearchField()` を呼ぶ。

#### D. `HandleKeyboard` の生キー
`SceneHierarchy.HandleKeyboard` (`SceneHierarchy.cs:1140-1149`):
```csharp
if (evt.keyCode == KeyCode.Escape && CutBoard.CanGameObjectsBePasted())
    ClipboardUtility.ResetCutboardAndRepaintHierarchyWindows();
```
Escape は Cut 状態解除のみ。

#### E. `TreeViewController.KeyboardGUI` の生キー
矢印・Home/End/PageUp/PageDown/F2/Enter は TreeView 内で `Event.current.keyCode`
を直接見て処理 (`TreeViewController.cs:1140-1234`)。
**F2 (Win) / Enter (OSX)** がリネーム起動。これは ExecuteCommand `Rename` とは別経路。

### 2.2 個別仕様

| キー | 入口 | 実体 |
|------|------|------|
| F2 (Win) | `TreeViewController.cs:1220-1224` | `BeginNameEditing(0f)` → `gui.BeginRename` |
| Return (OSX) | `TreeViewController.cs:1213-1218` | 同上 |
| Delete / Backspace | OS が `EventCommandNames.SoftDelete/Delete` 発火 → `SceneHierarchy.cs:1057-1063` | `Unsupported.DeleteGameObjectSelection()` |
| Ctrl+D | `Edit/Duplicate` メニュー → ExecuteCommand `Duplicate` → `SceneHierarchy.cs:1064-1070` | `ClipboardUtility.DuplicateGO` |
| Ctrl+C/V/X | Edit メニュー → ExecuteCommand → `SceneHierarchy.cs:1078-1097` | `ClipboardUtility.Cut/Copy/PasteGO` |
| Ctrl+A | `EventCommandNames.SelectAll` → `SceneHierarchy.cs:1098-1104` | `SelectAll()` |
| Ctrl+Shift+A | `EventCommandNames.DeselectAll` → `SceneHierarchy.cs:1105-1110` | `DeselectAll()` |
| Ctrl+I | `EventCommandNames.InvertSelection` → `SceneHierarchy.cs:1112-1118` | `InvertSelection()` |
| F (Frame) | `SceneHierarchyWindow.cs:228-235` | `FrameObject(Selection.activeInstanceID, false)` |
| Ctrl+F | `SceneHierarchyWindow.cs:222-226` | `FocusSearchField()` |
| Alt+矢印 | `TreeViewController.cs:867 / 1123-1127` | `Event.current.alt` 時 `SetExpandedWithChildren` |
| 矢印 (Up/Down) | `TreeViewController.cs:1168-1187` | `OffsetSelection(±1)` |
| Shift+矢印 | 同上 + `SelectionByKey(useShiftAsActionKey=true)` | 範囲拡張 |
| Home/End | `TreeViewController.cs:1179-1187` | `OffsetSelection(±1000000)` |
| PageUp/PageDown | `TreeViewController.cs:1189-1211` | `gui.GetNumRowsOnPageUpDown` 行数オフセット |
| Esc | `SceneHierarchy.cs:1144-1148` | Cut クリア (Rename 中は `OnEvent` 内 RenameOverlay が捕捉) |

### 2.3 `IShortcutContext` の有無

**`SceneHierarchy` / `SceneHierarchyWindow` は `IShortcutContext` を実装していない。**
グローバル `[Shortcut]` の `Set as Default Parent` 以外は全て
- Edit メニュー (`%X` 等) → `EventCommandNames`
- TreeViewController 内の生 keyCode 処理
で実装されている。
これは「Hierarchy にフォーカスがあるかどうか」を Unity の `SendEvent` ルーティングに任せる
古典的なやり方であり、自作ウィンドウで同等を実現する場合は **`OnGUI` 内で
`EventType.ExecuteCommand` を捕捉**するのが最も互換性が高い。

---

## 3. UI / 描画

### 3.1 行高さ・インデント定数

`TreeViewGUI<TIdentifier>` (`TreeViewGUI.cs:9-`):
- `k_LineHeight`: `new SVC<float>("--treeview-line-height", 16f)` (`TreeViewGUI.cs:32-37`) — USS で上書き可
- `k_BaseIndent = 2f` (`TreeViewGUI.cs:39`)
- `k_IndentWidth = 14f` (`TreeViewGUI.cs:40`)
- `k_IconWidth = 16f`
- `k_SpaceBetweenIconAndText = 2f`
- `k_HalfDropBetweenHeight = 4f` (上下ドロップゾーン半径)

`GameObjectTreeViewGUI` コンストラクタ (`GameObjectTreeViewGUI.cs:122-127`):
- `k_TopRowMargin = 0f`
- `m_TreeView.enableItemHovering = true`

`OnInitialize` (`GameObjectTreeViewGUI.cs:129-149`):
- `k_BaseIndent = SceneVisibilityHierarchyGUI.utilityBarWidth` (左の可視化バー幅ぶん寄せる)
- シーンヘッダなし時はさらに `k_BaseIndent += indentWidth`。

### 3.2 GUIStyle 一覧

`TreeViewGUI.Styles` (`TreeViewGUI.cs:57-68`):
- `foldout = "IN Foldout"` — 折り畳み矢印
- `insertion = "TV Insertion"` — ドラッグ中の挿入線 (細い水平バー)
- `insertionRelativeToSibling = "TV InsertionRelativeToSibling"` — 祖先強調マーカー
- `ping = "TV Ping"` — Ping アニメ
- `lineStyle = "TV Line"` — 通常テキスト
- `lineBoldStyle = "TV LineBold"` — アクティブシーン / 太字
- `selectionStyle = "TV Selection"` — 選択背景

`GameObjectTreeViewGUI.GameObjectStyles` (`GameObjectTreeViewGUI.cs:30-56`):
- `disabledLabel = "PR DisabledLabel"`
- `prefabLabel = "PR PrefabLabel"`
- `disabledPrefabLabel = "PR DisabledPrefabLabel"`
- `brokenPrefabLabel = "PR BrokenPrefabLabel"`
- `disabledBrokenPrefabLabel = "PR DisabledBrokenPrefabLabel"`
- `optionsButtonStyle = "PaneOptions"`
- `sceneHeaderBg = "SceneTopBarBg"`
- `rightArrow = "ArrowNavigationRight"` — Prefab Open ボタン
- `overridesHoverHighlight = "HoverHighlight"`
- `hoveredItemBackgroundStyle = "WhiteBackground"`
- `hoveredBackgroundColor = EditorResources.GetStyle("game-object-tree-view").GetColor("-unity-object-tree-hovered-color")` — USS から色取得
- `sceneIcon = (Texture2D)EditorGUIUtility.IconContent("SceneAsset Icon").image`

### 3.3 行の描画順序

`TreeViewGUI.DoItemGUI` (`TreeViewGUI.cs:371-435`):
1. `EditorGUIUtility.SetIconSize(new Vector2(k_IconWidth, k_IconWidth))`
2. Repaint なら:
   - `DrawItemBackground(rect, ...)` — ホバー背景
   - `selected && drawSelection` なら `selectionStyle.Draw(rect, false, false, true, focused)` —
     **`isHover=false, isActive=false, on=true, hasKeyboardFocus=focused`**
     → focused (フォーカス時) でアクティブ色になる仕組み
   - ドラッグ中なら `Styles.lineStyle.Draw(GetDropTargetRect(rect), ..., on=true, hasKeyboardFocus=true)` で
     ドロップ強調 (`TreeViewGUI.cs:402-409`)
   - 祖先マーカー位置を計算
3. `OnAdditionalGUI(rect, row, item, selected, focused)` — Prefab 矢印、Scene Header オプションボタン等
4. `OnContentGUI(rect, row, item, label, ...)` — アイコン+テキスト描画 (Repaint のみ)
5. 展開可能なら `DoFoldout(rect, item, row)` — `Styles.foldout` 矢印
6. `SetIconSize(Vector2.zero)`

### 3.4 ホバー描画

`GameObjectTreeViewGUI.DrawItemBackground` (`GameObjectTreeViewGUI.cs:376-406`):
- SceneHeader: `GUI.Label(rect, GUIContent.none, sceneHeaderBg)`
- 通常行で `m_TreeView.hoveredItem == item` かつ `!isDragging` のとき:
  ```
  using (new GUI.BackgroundColorScope(hoveredBackgroundColor))
      GUI.Label(rect, GUIContent.none, hoveredItemBackgroundStyle);
  ```
- ホバー検出は `TreeViewController.IterateVisibleItems` (`TreeViewController.cs:826-832`):
  ```
  if (enableItemHovering) {
      Rect rowRect = gui.GetRowRect(row, ...);
      if (rowRect.Contains(Event.current.mousePosition) && GUIView.mouseOverView == GUIView.current)
          currentHoveredItem = data.GetItem(row);
      m_GUIView.MarkHotRegion(GUIClip.UnclipToWindow(rowRect));
  }
  ```
- `MouseLeaveWindow` で `hoveredItem = null` (`TreeViewController.cs:756-757`)。

### 3.5 アイコン / ラベル

`GameObjectTreeViewGUI.OnContentGUI` (`GameObjectTreeViewGUI.cs:679-803`):
- `EnsureLazyInitialization(goItem)` で初回だけ `SetItemIcon/SelectedIcon/OverlayIcon/PrefabModeButtonVisibility`
- アクティブシーンは bold (`lineStyle = lineBoldStyle`)
- Prefab 色分けは `colorCode & 3` で `Normal/Prefab/BrokenPrefab` を選択 (`GameObjectTreeViewGUI.cs:739-746`)
- `renderDisabled = colorCode >= 4` のとき `disabledLabel` 系
- Cut 状態の GO は `GUI.color = new Color(1,1,1,0.5f)` (`GameObjectTreeViewGUI.cs:763-764`)
- `selected && focused` ならアイコンを `EditorUtility.GetIconInActiveState` の白抜きアイコンに差し替え
  (`TreeViewGUI.cs:177-190`, `GameObjectTreeViewGUI.cs:585-595`)
- Prefab override マーカー: `PrefabUtility.IsOutermostPrefabInstanceRoot && HasNonDefaultOverrides`
  時に左端 2px 縦バーを描画 (`GameObjectTreeViewGUI.cs:440-454`)
  - 色: `selected && focused ? EditorGUI.k_OverrideMarginColorSelected : k_OverrideMarginColor`

### 3.6 折り畳み矢印

`TreeViewGUI.DoFoldout` (`TreeViewGUI.cs:463-485`):
```
indent = GetFoldoutIndent(item)  // = k_BaseIndent + item.depth * indentWidth
foldoutRect = (rect.x + indent, rect.y + customFoldoutYOffset, foldoutStyleWidth, k_LineHeight)
DoFoldoutButton → GUI.Toggle(rect, expandedState, GUIContent.none, foldoutStyle)
変化したら m_TreeView.UserInputChangedExpandedState(item, row, newExpanded)
```
`UserInputChangedExpandedState` (`TreeViewController.cs:865-900`) は
`Event.current.alt` 時に `includeChildren = true` で `SetExpandedWithChildren`、
それ以外は `ChangeExpandedState`。
`useExpansionAnimation` が true なら `TreeViewItemExpansionAnimator.BeginAnimating`
で 0〜0.07s のアニメ (高さに線形比例、`GetAnimationDuration` `TreeViewController.cs:855-863`)。

### 3.7 リネームオーバーレイ (`RenameOverlay`)

- 起点: `TreeViewGUI.BeginRename(item, delay)` → `RenameOverlay.BeginRename(displayName, id, delay)`
  (`TreeViewGUI.cs:603-607`)
- `RenameOverlay` は `TreeViewState.renameOverlay` に保持 (`TreeViewController.cs:33,46`)。
- 描画タイミング:
  - `TreeViewGUI.BeginRowGUI` で **非 Repaint** イベント時に `DoRenameOverlay()` を実行 (入力受付)
    (`TreeViewGUI.cs:298-301`)
  - `TreeViewGUI.EndRowGUI` で **Repaint** 時に再度 `DoRenameOverlay()` (`TreeViewGUI.cs:333-335`) で
    他行の上にオーバーレイ描画 (順序保証)。
- `DoRenameOverlay` (`TreeViewGUI.cs:621-626`):
  ```
  if (GetRenameOverlay().IsRenaming())
      if (!GetRenameOverlay().OnGUI(renameStyle))
          EndRename();
  ```
  `RenameOverlay.OnGUI` が false を返したら確定/キャンセル。
- `renameStyle` (`TreeViewGUI.cs:137-146`): `new GUIStyle("PR TextField") { fontSize = lineStyle.fontSize }`
- `editFieldRect` は `DoItemGUI` で毎 Repaint 更新 (`TreeViewGUI.cs:381-384`):
  ```
  GetRenameOverlay().editFieldRect = GetRenameRect(rect, row, item);
  ```
  `GetRenameRect` (`TreeViewGUI.cs:359-369`): アイコン込みインデント後の領域。
- 確定/キャンセルは `RenameOverlay.OnEvent` (`TreeViewController.OnEvent` から `SceneHierarchy.OnGUI:654` で呼ばれる)
  が `KeyCode.Return` / `KeyCode.Escape` を処理。
- 確定後の通知: `TreeViewGUI.EndRename` → `RenameEnded()` (仮想) → `GameObjectTreeViewGUI.RenameEnded`
  (`GameObjectTreeViewGUI.cs:358-365`) → `renameEnded(userAcceptedRename, instanceID, name, originalName)`
  → `SceneHierarchy.ItemRenameEnded` (`SceneHierarchy.cs:302-314`):
  ```
  ObjectNames.SetNameSmartWithInstanceID(itemID, name);
  m_IgnoreNextHierarchyChangedEvent = true;
  ReloadData();
  ```
- 失われるフォーカス対策: `TreeViewController.OnGUI` 冒頭 (`TreeViewController.cs:610-614`) で
  `GUIView.hasFocus == false && IsRenaming()` なら `EndNameEditing(acceptChanges: true)`。
- 検索フィールドクリック時も `m_SceneHierarchy.treeView.EndNameEditing(true)` (`SceneHierarchyWindow.cs:88-92`)。
- 新規 GO 自動リネーム: `SceneHierarchyWindow.s_EnterRenameModeForNewGO` が true なら
  `FrameAndRenameNewGameObject` (`SceneHierarchyWindow.cs:361-382`) が
  Native から呼ばれて `sceneHierarchy.RenameNewGO()` (`SceneHierarchy.cs:1740-1751`):
  ```
  treeView.EndNameEditing(true);
  m_EditorWindow.Focus();
  treeViewReloadNeeded = true;
  SyncIfNeeded();
  RenameGO();
  ```

### 3.8 Ping (FrameSelected) 演出

`TreeViewController.Frame(id, frame, ping, animated)` (`TreeViewController.cs:1369-1408`):
- `data.RevealItem(id)` で親階層を全展開
- `EnsureRowIsVisible(row, animated)` で `state.scrollPos.y` 調整
  - animated 時は `AnimFloat` で `speed=3f` のスムーズスクロール (`TreeViewController.cs:1355-1367`)
- `gui.BeginPingItem(item, topPixelOfRow, m_TotalRect.width)` で
  `PingData` セットアップ → `HandlePing` で背景フェードイン/アウト
  (`TreeViewGUI.cs:540-588`)
- `Mouse Down` で `treeView.EndPing()` (`SceneHierarchy.cs:644-647`)。

### 3.9 「Sticky Header」(複数シーン時のスクロール固定)

`GameObjectTreeViewGUI.DoStickySceneHeaders` (`GameObjectTreeViewGUI.cs:200-247`):
- `SceneManager.sceneCount > 1` でのみ有効
- 先頭可視行のシーンヘッダを `rect.y = scrollY` でスクロール上端に固定描画
- `BeginRowGUI` (非 Repaint) で入力処理、`EndRowGUI` (Repaint) で再描画して最前面化
- OSX は Sticky 上の右クリックを `contextClickItemCallback` で明示処理し、下層に伝播させない。

---

## 4. ドラッグ&ドロップ

### 4.1 StartDrag タイミング

`TreeViewController.HandleUnusedMouseEventsForItem` (`TreeViewController.cs:388-519`):
1. `MouseDown` 左ボタン時に **まだ StartDrag しない**:
   - `dragSelection = GetNewSelection(item, keepMultiSelection=true, useShiftAsActionKey=false)`
     (clickedItem が既選択なら現選択全体、未選択なら単一)
   - `dragging.CanStartDrag(item, dragSelection, mousePosition)` をチェック
   - 可能なら `m_DragSelection.Set(dragSelection)` し、
     `DragAndDropDelay` を `GUIUtility.GetStateObject(typeof(DragAndDropDelay), itemControlID)` で確保、
     `delay.mouseDownPosition = mousePosition;`
2. `MouseDrag` (`TreeViewController.cs:455-467`):
   - `delay.CanStartDrag()` が true (= 数ピクセル動いた) かつ `CanStartDrag` 再チェック OK で
     `dragging.StartDrag(item, m_DragSelection.Get());` → `GUIUtility.hotControl = 0`
3. `MouseUp` (`TreeViewController.cs:469-499`):
   - StartDrag 起きなかった場合、`useMouseUpSelection = m_DragSelection.HasValues()` だったら
     `SelectionClick(item, false)` を遅延実行
   - `BeginNameEditing(0.5f)` 判定もここ (詳細は 1.2)

`GameObjectsTreeViewDragging.StartDrag` (`AssetOrGameObjectTreeViewDragging.cs:78-131`):
```csharp
DragAndDrop.PrepareStartDrag();
if ((Event.current.control || Event.current.command) && !draggedItemIDs.Contains(draggedItem.id))
    draggedItemIDs.Add(draggedItem.id);   // Ctrl ドラッグで未選択 hover アイテムも追加
draggedItemIDs = m_TreeView.SortIDsInVisiblityOrder(draggedItemIDs);  // 表示順保証
DragAndDrop.objectReferences = ProjectWindowUtil.GetDragAndDropObjects(...);
// Scene を含む場合は SetGenericData("SceneHeaderList", scenes)
DragAndDrop.StartDrag(title);  // "<Multiple>" or ObjectNames.GetDragAndDropTitle(obj)
dataSource.SetupChildParentReferencesIfNeeded();
```

### 4.2 Drop position 判定

`TreeViewDragging.TryGetDropPosition` (`TreeViewDragging.cs:207-261`):
- `dropBetweenHalfHeight = data.CanBeParent(item) ? gui.halfDropBetweenHeight : itemRect.height * 0.5f`
  - 親になれない (= 子持てない) アイテムは行を上下半分で割る (Upon ゾーン消滅)
  - 親になれるアイテムは上下それぞれ 4px の細いゾーンが Above/Below、中央広域が Upon
- 判定:
  ```
  if (mouseY >= itemRect.yMax - dropBetweenHalfHeight) → Below
  else if (mouseY <= itemRect.yMin + dropBetweenHalfHeight) → Above
  else                                                       → Upon
  ```
- 行外: 次行の上半分にも判定を拡張、最初の行は上にも拡張。

### 4.3 親子付け / 兄弟挿入

`TreeViewDragging.DragElement` (`TreeViewDragging.cs:268-395`):
1. `targetItem == null` なら `DoDrag(null, null, perform, Below)` (「行外ドロップ」=末尾追加経路)
2. `TryGetDropPosition` で `dropPosition` 確定
3. Position 別:
   - **Upon**: `parentItem = dropRelativeToItem` (= ターゲット自体が親)
   - **Below/Above** (兄弟挿入):
     - `getIndentLevelForMouseCursor` (定義: `TreeViewGUI.GetIndentLevelForMouseCursor`
       `TreeViewGUI.cs:170-175`) でカーソル X 座標から深さを算出
     - `HandleSiblingInsertionAtAvailableDepthsAndChangeTargetIfNeeded`
       (`TreeViewDragging.cs:151-205`) で
       「マウスを右にずらしたら親アイテムの最後の子として挿入」「左にずらしたら祖先の兄弟」を選ぶ
     - **展開済み親の直下に Below ドロップ**は `Above + 最初の子` に変換
4. perform 時:
   - Upon: `DoDrag(target, target, true, Upon)`
   - 兄弟: `DoDrag(parentItem, dropRelativeToItem, true, dropPosition)`
   - 成功 (`mode != None`) なら `FinalizeDragPerformed(false)` → `DragAndDrop.AcceptDrag()` →
     `NotifyListenersThatDragEnded(newSelection, draggedItemsFromOwnTreeView)`

`GameObjectsTreeViewDragging.DoDrag` (`AssetOrGameObjectTreeViewDragging.cs:135-227`):
- カスタムハンドラ (`m_CustomDragHandling`) を先に呼ぶ
- `DoDragScenes` でシーンドロップ専用処理 (`AssetOrGameObjectTreeViewDragging.cs:367-463`)
- `HierarchyDropFlags` を構築:
  - `SearchActive` (検索中)
  - `DropUpon` / `DropAbove` / `DropBetween`
  - `DropAfterParent` (親の最初の子の上にドロップ = 親の直後扱い)
- 最終呼び出し: `DragAndDrop.DropOnHierarchyWindow(gameObjectOrSceneInstanceID, option, parent, perform)` —
  実際の親付け替え/兄弟挿入は Native 側 (`HierarchyDropFlags` 経由)。

### 4.4 自動展開 (Hover 0.7s)

`TreeViewDragging.HandleAutoExpansion` (`TreeViewDragging.cs:429-463`):
- `k_DropExpandTimeout = 0.7` (`TreeViewDragging.cs:52`)
- ドロップ位置が `Upon` のとき、インデント内側のホバー領域に 0.7s 留まると
  `m_TreeView.data.SetExpanded(targetItem, true)`
- ドラッグ開始時の expand 状態を `m_DropData.expandedArrayBeforeDrag` に保存し、
  キャンセル (`DragCleanup(true)`) で `RestoreExpanded` (`TreeViewDragging.cs:465-475`, `487-492`)。

### 4.5 ドラッグマーカー描画

`TreeViewGUI.DrawDraggingInsertionMarkerIfNeeded` (`TreeViewGUI.cs:303-327`):
- `dragging.insertionMarkerYPosition > 0` なら `TV Insertion` を水平線描画
- 兄弟挿入の祖先強調 (`m_DraggingAncestorMarkerRect`) は `insertionRelativeToSibling`
- `DoItemGUI` の Repaint 時に Upon マーカー: `lineStyle.Draw(GetDropTargetRect(rect), GUIContent.none, true, true, false, false)`
  ← `isHover=true, isActive=true` で青強調 (`TreeViewGUI.cs:402-409`)

### 4.6 ドラッグ終了 → 選択更新

`TreeViewController.NotifyListenersThatDragEnded` (`TreeViewController.cs:532-536`)
→ `SceneHierarchy.OnDragEndedCallback` (`SceneHierarchy.cs:726-740`):
```
if (draggedItemsFromOwnTreeView) {
    ReloadData();
    treeView.SetSelection(draggedInstanceIds, true);
    treeView.NotifyListenersThatSelectionChanged();
    GameObjectTreeViewGUI.RemoveInvalidActiveParentObjects();
    Repaint();
    GUIUtility.ExitGUI();
}
```

---

## 5. Isuzu OriginalHierarchy で再現すべき仕様 (summary)

1. **状態は1箇所に集約**: `selectedIDs`, `lastClickedID`, `expandedIDs`, `renameOverlay`, `scrollPos`, `searchString` を
   `TreeViewState<int>` 相当の `[Serializable]` クラスにまとめ、レイアウト保存可能にする。
   `OnAwake()` で `renameOverlay` だけクリア、selection 系は保持。
2. **`lastClickedID` を選択操作の唯一の基準にする**:
   - クリック / キー移動のたびに更新 (`NewSelectionFromUserInteraction`)。
   - Shift 範囲選択は **常に `lastClickedID` 起点**で計算 (`firstIndex/lastIndex` を `selectedIDs` から導出するパスは
     `InternalEditorUtility.GetNewSelection` のロジックを移植)。
   - Ctrl/Cmd トグルは `EditorGUI.actionKey` を使用 (Mac=Cmd, Win=Ctrl 自動切替)。
3. **マウス操作の遅延**:
   - 既選択アイテムへの MouseDown は **MouseUp まで `SelectionClick` を遅延** (Inspector へのドラッグを可能にする)。
   - 単独選択でクリック→マウス動かさず Up なら `BeginNameEditing(0.5f)` (delay 0.5s) で Rename。
   - 右クリックは `keepMultiSelection=true` で複数選択を壊さない。
4. **キーボード処理は2層**:
   - 矢印/Home/End/PageUp/PageDown/F2/Enter は自分の OnGUI 内で `Event.current.keyCode` 直接判定。
   - Delete/Cut/Copy/Paste/Duplicate/Rename/SelectAll/InvertSelection は
     `EventType.ExecuteCommand` の `commandName` 分岐で実装 (Edit メニューから自動配信される)。
   - Find / FrameSelected は Window 側で同じパターン。
   - 各分岐で `evt.Use(); GUIUtility.ExitGUI();` を忘れない。
5. **Unity Selection との双方向同期**:
   - TreeView → Selection: `Selection.SetSelectionWithActiveInstanceID(ids, ids.Last())` で
     最後にクリックされたものを active に。
   - Selection → TreeView: `OnSelectionChange` で sequence 比較 → 必要時のみ `SetSelection`。
   - 矩形選択中 (`RectSelection.rectSelectionStarting/Finished`) は framing を抑制。
   - 直近 0.2s 内のユーザ操作時は framing 強制 (locked でも)。
6. **リネームオーバーレイ**:
   - `RenameOverlay` 相当を持ち、入力は非 Repaint で受付、描画は Repaint で最後 (最前面化)。
   - `editFieldRect` は `DoItemGUI` 内で毎 Repaint 更新 (アイコンとインデント込みのラベル位置と一致)。
   - ウィンドウが focus を失ったら `EndNameEditing(true)` で確定保存。
   - 検索フィールドフォーカス時にも自動確定。
7. **ホバー描画**:
   - 行イテレート時に `Rect.Contains(mousePosition) && GUIView.mouseOverView == current` で
     hoveredItem を毎 OnGUI 再計算、`MouseLeaveWindow` でクリア。
   - ドラッグ中は **ホバー強調を消す** (`isDragging` チェック)。
   - 色は USS から取得するか、`static readonly Color` で集約 (Editor 最適化規約)。
8. **選択背景は `selectionStyle.Draw(rect, false, false, true, focused)`**:
   - フォーカス時はアクティブ青、非フォーカス時はグレー (Unity の組込み `TV Selection` スタイル仕様)。
   - 自前スタイルの場合は `hasKeyboardFocus` 引数で色を切り替え。
9. **折り畳み矢印**:
   - `Styles.foldout = "IN Foldout"`、矢印トグル変化で `Event.current.alt` を見て
     `SetExpandedWithChildren` (子も再帰) か `SetExpanded` を分岐。
   - 矢印キー Left/Right も同じく Alt 修飾で再帰展開/折りたたみ。
10. **ドラッグ起動の遅延**:
    - MouseDown では `DragAndDropDelay.mouseDownPosition` だけ記録、
      MouseDrag で `CanStartDrag()` が真になってから `DragAndDrop.PrepareStartDrag()` → `StartDrag(title)`。
    - StartDrag の前に `SortIDsInVisiblityOrder` で表示順に並べ替え (ドロップ後の順序保全)。
    - Ctrl/Cmd ドラッグで hover 中の未選択アイテムも追加。
11. **Drop position は3値 (Upon/Above/Below)**:
    - 親になれるアイテムは上下 4px が間挿入、中央が親化。
    - 親になれないアイテムは上下半々で間挿入のみ。
    - 行外でも次行の上 4px / 先頭行の上 4px は判定対象に。
12. **挿入位置のインデント感度**:
    - 兄弟挿入時はカーソル X 座標から `cursorDepth` を算出し、
      「右にずれたら直前要素の子末尾」「左にずれたら祖先の兄弟」を選べる。
    - 展開済み親の直下 Below は「最初の子の Above」に変換。
13. **ドロップ Hover 自動展開**:
    - Upon ホバー中 0.7s で `SetExpanded(true)`。
    - 元の展開状態を保存し、ドラッグ取消時に復元。
14. **ドラッグ完了後の選択復元**:
    - `DragAndDrop.AcceptDrag()` 後に `ReloadData()` → `SetSelection(draggedIDs, frame: true)` →
      `NotifyListenersThatSelectionChanged()` で Selection も同期。
15. **Frame / Ping**:
    - 外部からの「フォーカスして表示」は `RevealItem` (親全展開) → `EnsureRowIsVisible` で
      `scrollPos.y` 調整、必要なら `AnimFloat` で滑らかにスクロール。
    - Ping は `PingData` を持って 1〜2 秒の背景フェードを行うのが Unity 流。
    - MouseDown で Ping を即時終了。

---

## 6. 追加メモ (実装時の落とし穴)

- `EditorGUI.actionKey` を使えば Cmd/Ctrl の OS 差を吸収できる (自前判定不要)。
- `EditorGUIUtility.HasHolddownKeyModifiers(evt)` は Rename 起動条件の判定に使われている
  (`TreeViewController.cs:485`)。
- `GUIUtility.GetPermanentControlID()` で `m_TreeViewKeyboardControlID` を確保
  (`SceneHierarchy.cs:556-557`) — Domain Reload 越しに ID 安定。
- `wantsLessLayoutEvents = true; wantsMouseEnterLeaveWindow = true;`
  (`SceneHierarchyWindow.cs:65-66`) を Window で必ず立てる。
- `EditorApplication.hierarchyWindowItemOnGUI` は `OnRowGUICallback` 経由で
  全行に呼ばれる拡張点 (`SceneHierarchy.cs:721-724`, `GameObjectTreeViewGUI.cs:427-438`)。
- ContextClick 時は **選択を変えずに** `contextClickItemCallback(item.id)` を発火
  (`TreeViewController.cs:510-517`)。Mac の cmd+左クリックも ContextClick イベントを発火する点に注意。
- `deselectOnUnhandledMouseDown = true` を有効にすると、TreeView 範囲内・行外の MouseDown で
  選択がクリアされる (`TreeViewController.cs:967-971`)。Unity 公式 Hierarchy はこれを使っている。
