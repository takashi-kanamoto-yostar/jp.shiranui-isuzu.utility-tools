# 現行 OriginalHierarchy 現状分析

> 調査対象: `Editor/OriginalHierarchy/*` (Unity 6.1)
> 比較先: `unity-hierarchy.md`, `unity-treeview-base.md`, `unity-shortcut-manager.md`

---

## 1. アーキテクチャ概要

### 使用 UI 基盤
**UIElements 一本 (IMGUI は使用していない)**

- ルート: `EditorWindow.rootVisualElement` に Toolbar / TreeView / StatusBar を縦並べ (`OriginalHierarchyWindow.cs:210-249`)
- 中核ツリー: **`UnityEngine.UIElements.MultiColumnTreeView`** (`HierarchyTreeView.cs:32, 136-147`)
  - `virtualizationMethod = FixedHeight` / `fixedItemHeight = 22f` / `selectionType = SelectionType.Multiple`
  - 公式 `TreeView<int>` (IMGUI) も `UnityEditor.IMGUI.Controls.TreeView<int>` (IMGUI) も使用していない
- スタイル: `OriginalHierarchyUSS.uss` を `AddToClassList("hierarchy-treeview")` で結合 (`HierarchyTreeView.cs:127-132`)
- IMGUI は `ShowButton(Rect)` のロックボタン (`OriginalHierarchyWindow.cs:77-84`) と `IHasCustomMenu.AddItemsToMenu` (`OriginalHierarchyWindow.cs:72-75`) のみ

### 主要クラス責務 (1 行)

- `OriginalHierarchyWindow.cs:18` — EditorWindow 本体。Toolbar/TreeView/StatusBar を構築し全コラボレータを束ねる。
- `HierarchyTreeView.cs:16` — `MultiColumnTreeView` ラッパ。6 カラム (visibility/lock/name/type/tag/layer) と行バインドを管理。
- `OriginalHierarchyToolbar.cs:12` — UIElements `Toolbar`。Create メニュー・Refresh ボタン・`ToolbarSearchField`・Columns メニュー。
- `OriginalHierarchyDatabase.cs:17` — 開いている全シーンを走査し `HierarchyNode` ツリーを生成 (50ms debounce)。
- `HierarchyFilterEngine.cs:9` — 検索クエリのトークナイズと一致ノード収集 (`n:`, `t:`, `tag:`, `l:`, `s:`, `a:`, 否定 `-`)。
- `HierarchySelectionSync.cs:16` — TreeView 選択 ↔ `Selection.objects` を `suppressSync` フラグで双方向同期。
- `HierarchyDragAndDrop.cs:18` — MCTV の `canStartDrag`/`setupDragAndDrop`/`dragAndDropUpdate`/`handleDrop` を実装。
- `HierarchyContextMenu.cs:20` — `ContextualMenuManipulator` で右クリックメニューを構築 (Cut/Copy/Paste/Rename/Create/Scene 操作等)。
- `HierarchyVisibilityController.cs:13` — `SceneVisibilityManager` をラップしフォルダ/シーンへ伝播 (`suppressEvent` 抑制)。
- `VirtualFolderManager.cs:17` — 仮想フォルダ CRUD + `GlobalObjectId` ↔ `instanceid:` メンバー解決。
- `OriginalHierarchyData.cs:31` — `HierarchyNode` (Runtime) + `VirtualFolder`/`ColumnState`/`OriginalHierarchyData` (Serializable)。
- `OriginalHierarchyDatabase.cs:17` (同上) — 永続化先 `ProjectSettings/IsuzuOriginalHierarchy.json`。
- `OriginalHierarchySettings.cs:8` — JSON ファイル Load/Save シングルトン。
- `OriginalHierarchyStyles.cs:8` — Color 定数 (USS と二重宣言)。

---

## 2. 選択

### 実装場所
- TreeView 内部選択: `MultiColumnTreeView.selectedItems` を `HierarchyTreeView.SelectedNodes` で取り出し (`HierarchyTreeView.cs:72-100`)
- 選択変更フック: `MultiColumnTreeView.selectionChanged += OnSelectedItemsChanged` (`HierarchyTreeView.cs:150, 1730-1750`)
- プログラム選択: `HierarchyTreeView.SetSelection(IEnumerable<HierarchyNode>, preserveExpansion)` (`HierarchyTreeView.cs:702-737`)
  - 内部で `treeView.SetSelectionByIdWithoutNotify(ids)` を呼び `suppressSelectionEvent` で `selectionChanged` を抑制
- Unity Selection 同期: `HierarchySelectionSync.OnTreeSelectionChanged` / `OnUnitySelectionChanged` (`HierarchySelectionSync.cs:87-172`)
- Select All / Deselect All / Invert / Children: `HierarchyContextMenu.cs:1597-1670` 経由 (`SetNodeSelection` 内で `Selection.objects` 同時更新)
- ウィンドウ側 SelectAll: `OriginalHierarchyWindow.SelectAllGameObjects` (`OriginalHierarchyWindow.cs:566-596`)

### Shift / Ctrl 対応
**無し (= MultiColumnTreeView 標準動作に丸投げ)**

- `MultiColumnTreeView` 自身は連続クリックの Shift 範囲 / Ctrl トグルを内部で処理するが、**Unity 公式 Hierarchy が持つ `lastClickedID` ベースのアンカー方式とは一致しない**:
  - 公式は `InternalEditorUtility.GetNewSelection` で 100 行ほどの分岐 (clickedInTheMiddle / noGapsInSelection / usingArrowKeys 等) を持つ (`unity-hierarchy.md:69-95`, `unity-treeview-base.md:61-93`)
  - MCTV 内部の `ListViewController` 系は単純な「Shift = range fill, Ctrl = toggle」のみで、矢印キー連動・ギャップ判定・「再クリックで no-op」などの細やかさが無い
- 検索やフィルタが効いた状態 (`HierarchyFilterEngine.Apply` 後) では各ノードがクローン (`CloneNodeShallow`, `HierarchyFilterEngine.cs:394-411`) されるため、選択ステートを安定 ID で復元するロジック (`RestoreSelectionByStableIds`, `HierarchyTreeView.cs:611-620`) が必要 → 公式 `TreeViewState<int>.selectedIDs` の `[Serializable]` 永続化方式とは別物

### Selection.objects 同期
- TreeView → Selection: `HierarchySelectionSync.OnTreeSelectionChanged` (`HierarchySelectionSync.cs:87-123`)
  - `Selection.objects = gameObjects.ToArray()`
  - **`Selection.SetSelectionWithActiveInstanceID` を使わないため active 要素が「最後にクリックされたもの」にならない** (Unity 公式は最後の id を active にする, `unity-hierarchy.md:132-137`)
- Selection → TreeView: `HierarchySelectionSync.OnUnitySelectionChanged` (`HierarchySelectionSync.cs:125-172`)
  - `Selection.gameObjects` → `go:{instanceID}` 文字列 → `FindNodesByStableIds` で逆引き
  - 再入は `suppressSync` フラグで防止
- 公式の `IsTreeViewSelectionInSyncWithBackend` / `SyncIfNeeded` (`unity-hierarchy.md:138-147`) と異なり「直近ユーザ操作時刻による framing 抑制」「`RectSelection` 中のスキップ」「`m_FrameOnSelectionSync`」 は無い
- Lock 機能: `HierarchySelectionSync.Locked` で `OnUnitySelectionChanged` 全体をスキップ (`HierarchySelectionSync.cs:127`)

### lastClickedID 相当の状態管理
**実装無し**

- `OriginalHierarchyWindow` / `HierarchyTreeView` / `HierarchySelectionSync` のいずれも `lastClickedID` 相当を保持していない
- 結果として:
  - Shift+矢印 / Shift+クリック の「アンカー基準範囲拡張」が成立しない (`unity-treeview-base.md:61-93, 156`)
  - 矢印キーで `OffsetSelection(lastClickedID, ±1)` のような移動も無い → 矢印キーは MCTV の標準 (1 行ずつ移動して selectedIds を 1 件に置き換え) しか動かない
  - `SetSelection` 後の framing も `lastClickedID = ids.Last()` に頼らず単純実装
- 代替として「stable id (`go:{instanceID}` / `folder:{guid}` 等の文字列)」を `stableIdToNode` 辞書で管理 (`HierarchyTreeView.cs:34, 1697-1700`) し Rebuild 跨ぎの選択復元のみ実装

---

## 3. ショートカット

### 方式
**`[Shortcut]` 属性は未使用。`KeyDownEvent` + `ExecuteCommandEvent` + `ValidateCommandEvent` の 3 種を rootVisualElement にトリックルダウン登録**

- `OriginalHierarchyWindow.CreateGUI` (`OriginalHierarchyWindow.cs:216-218`):
  ```csharp
  rootVisualElement.RegisterCallback<KeyDownEvent>(HandleKeyDown, TrickleDown.TrickleDown);
  rootVisualElement.RegisterCallback<ValidateCommandEvent>(HandleValidateCommand, TrickleDown.TrickleDown);
  rootVisualElement.RegisterCallback<ExecuteCommandEvent>(HandleExecuteCommand, TrickleDown.TrickleDown);
  ```
- `EditorCommandRouter.GetCommandName(KeyDownEvent, plainFFramesSelection)` (`Editor/Shared/EditorCommandRouter.cs:19-59`) で文字列コマンド名 (`SelectAll`, `Copy`, `Cut`, `Paste`, `Duplicate`, `Find`, `Rename`, `SoftDelete`, `FrameSelected`) を解決
- `TryExecuteHierarchyCommand` で switch 分岐 → `HierarchyContextMenu` のメソッドへ委譲 (`OriginalHierarchyWindow.cs:496-536`)
- text input 上では発火しない (`EditorCommandRouter.IsTextInputTarget`)
- Unity 公式は同等を `EventType.ExecuteCommand` (IMGUI) + `KeyboardGUI` (TreeViewController) の 2 段経由で実現 (`unity-hierarchy.md:165-251`)。OriginalHierarchy は KeyDownEvent ベースで自前再現したかたち
- **Edit メニュー (`%X` 等) からのコマンド配信に未対応**: Unity 公式は Edit メニュー → ExecuteCommand 経路 + 自身のキー解釈の二重で取りに行くが、本実装は KeyDownEvent しか購読していないため、OS チャネルから来るコマンドを取り損なう可能性がある

### 対応キー一覧

| キー | コマンド | ハンドラ |
|------|---------|----------|
| `Ctrl/Cmd + A` | `SelectAll` | `OriginalHierarchyWindow.SelectAllGameObjects` (`:566`) |
| `Ctrl/Cmd + C` | `Copy` | `HierarchyContextMenu.CopySelection` (`:156`) |
| `Ctrl/Cmd + X` | `Cut` | `HierarchyContextMenu.CutSelection` (`:143`) |
| `Ctrl/Cmd + V` | `Paste` | `HierarchyContextMenu.PasteSelection` (`:166`) |
| `Ctrl/Cmd + D` | `Duplicate` | `HierarchyContextMenu.DuplicateSelection` (`:130`) |
| `Ctrl/Cmd + F` | `Find` | `OriginalHierarchyToolbar.FocusSearch` (`:129`) |
| `F2` | `Rename` | `HierarchyContextMenu.RenameFirstSelected` (`:105`) |
| `Delete` / `Backspace` | `SoftDelete` | `HierarchyContextMenu.DeleteSelection` (`:125`) |
| `F` (plain, `plainFFramesSelection=true`) | `FrameSelected` | `HierarchyContextMenu.FrameSelection` (`:179`) |

**未対応キー (公式 Hierarchy にあるもの)**:

- 矢印 (Up/Down/Left/Right) — MCTV 標準動作のみ (Up/Down は 1 件移動するが Shift 拡張不可)
- `Home` / `End` — 未実装
- `PageUp` / `PageDown` — MCTV 標準のみ (`GetNumRowsOnPageUpDown` 相当なし)
- `Enter` (OSX Rename) / `KeypadEnter` — 未実装
- `Alt + Left/Right` (子孫を含めた展開/折りたたみ) — 未実装
- `Ctrl + Shift + A` (`DeselectAll`) / `Ctrl + I` (`InvertSelection`) — 未実装 (context menu のみ)
- `Esc` (Cut 状態解除) — 未実装

---

## 4. UI/描画

### 選択背景
- **USS `.unity-multi-column-view__row-container` / `.unity-tree-view__item--selected` 等のクラスで指定** (`OriginalHierarchyUSS.uss:212-226`)
- 加えて自前で行単位に `hierarchy-row--selected` / `hierarchy-cell--selected` / `hierarchy-label--selected` を bind 時に `EnableInClassList` (`HierarchyTreeView.cs:1310, 1386-1400`)
- 左 2px の青いボーダー: `.hierarchy-row--selected { border-left-width: 2px; border-left-color: var(--isuzu-selection-border) }` (`OriginalHierarchyUSS.uss:294-298`)
- **「フォーカス時のみアクティブ色」(`hasKeyboardFocus`) を切り替えない**: 公式は `selectionStyle.Draw(rect, false, false, true, focused)` でフォーカス有無を切り替える (`unity-hierarchy.md:301-310, 580-582`) が、本実装は USS 一律

### ホバー
- USS `.hierarchy-treeview .unity-list-view__item:hover { background-color: var(--isuzu-hover) }` (`OriginalHierarchyUSS.uss:206-210`)
- C# 側でホバー追跡なし。公式の `enableItemHovering` + `currentHoveredItem` (`unity-hierarchy.md:317-335`) のような「ドラッグ中はホバー強調を消す」「`MouseLeaveWindow` でクリア」も無し

### リネームオーバーレイ
**MultiColumnTreeView 標準のインライン編集は使用しない (列単位 inline rename は MCTV では未提供)**

- 代わりに **モーダル `EditorInputDialog` (Window 内 private class)** で `ShowModalUtility()` を呼ぶ (`HierarchyContextMenu.cs:1952-2039`)
  - UI Toolkit ベース (TextField + OK/Cancel) で 320×110 のモーダル
  - `Return`/`KeypadEnter` で Commit、`Escape` で Cancel
- 既存の `EditorTextPrompt.Show(...)` を `HierarchyContextMenu.RenameGameObject` (`:1399`) / `RenameHeader` (`:1422`) で呼び出し
- 公式 `RenameOverlay` (`unity-hierarchy.md:367-411`) との差:
  - **インラインではなくモーダルなので操作感が異なる**
  - `BeginRowGUI` 非 Repaint で入力受付・`EndRowGUI` Repaint で最前面化のような描画順制御は無し
  - フォーカス喪失時の自動 commit (`EndNameEditing(true)`) も無し (モーダルなので不要だが、ユーザ体験は別物)
  - Domain Reload / シリアライズ越し復元も無し

### アイコン重ね描画
- Name セル: `Image` (16x16) + `Label` 横並び (`HierarchyTreeView.MakeNameCell`, `:1248-1275`)
- アイコン解決:
  - GameObject: `EditorGUIUtility.ObjectContent(go, typeof(GameObject))` → コンポーネント種別アイコン (`HierarchyTreeView.ResolveGameObjectIcon`, `:1431-1444`)
  - Header/Folder: `EditorGUIUtility.IconContent("Folder Icon")` (`:1356`)
  - Scene: `EditorGUIUtility.IconContent("SceneAsset Icon")` (`:1366`)
- アイコンの**色着色 (UE5 風)**: `Image.tintColor` を `Accent` 列挙に応じて変更 (`HierarchyTreeView.GetIconAccent`, `:1403-1429`)
  - `OriginalHierarchyDatabase.PopulateGameObjectMetadata` で Light/Camera/Renderer/Volume の有無で `HierarchyNodeAccent` を決定 (`OriginalHierarchyDatabase.cs:296-370`)
- 可視性 / ロック アイコン: USS の `background-image: resource("d_scenevis_visible_hover")` 等で表現 (`OriginalHierarchyUSS.uss:315-340`)
  - クリック検知は `MakeIconCell` 内で `ClickEvent` 登録 (`HierarchyTreeView.cs:1147, 1205-1228`)
- 行内重ね描画 (Prefab override marker, Cut 半透明, focus アイコン差し替え) は **公式相当の処理なし** (`unity-hierarchy.md:339-349`)

### Ping (フォーカス表示)
- 自前実装: `HierarchyTreeView.PingNode(string nodeId)` (`HierarchyTreeView.cs:825-849`)
  - 行 reveal → `ScrollToItemById` → `hierarchy-row--ping` クラスを 1000ms 付与 → 解除
- スタイル: `.hierarchy-row--ping { background-color: rgba(78,145,204,0.35) }` (`OriginalHierarchyUSS.uss:283-285`)
- 公式の `PingData` フェードイン/アウトアニメ (`unity-treeview-base.md:280-313`) は無し (単純フラッシュ)

---

## 5. ドラッグ&ドロップ

### StartDrag 箇所
**`DragAndDrop.StartDrag` を直接呼ばない (= MCTV 内部呼び出しに委譲)**

- `MultiColumnTreeView.canStartDrag` / `setupDragAndDrop` / `dragAndDropUpdate` / `handleDrop` の 4 コールバックを実装 (`HierarchyDragAndDrop.Initialize`, `:46-66`)
- `OnSetupDragAndDrop` (`HierarchyDragAndDrop.cs:99-138`) では `StartDragArgs` を構築して return するのみ:
  - `startArgs.SetGenericData("IsuzuHierarchyNodes", nodeIds)`
  - `startArgs.SetUnityObjectReferences(gameObjects)`
  - **コメントで明示**: "MCTV は `OnSetupDragAndDrop` の戻り値 `startArgs` を使って内部で `DragAndDrop.StartDrag` を呼ぶ。ここで再度 `DragAndDrop.StartDrag` を呼ぶと 'Starting multiple Drags' が発生" (`:133-135`)
- ドラッグ可能判定: `OnCanStartDrag` で `NodeKind.GameObject` / `Header` / `Folder` のみ許可 (Scene 不可) (`:91-97`)

### 遅延起動の有無
**無し (= MCTV の `mouseDragThreshold` に委ねる)**

- 公式の `DragAndDropDelay.mouseDownPosition` を保持してから `MouseDrag` で `CanStartDrag()` 真になってから StartDrag、というパターン (`unity-hierarchy.md:436-461`, `unity-treeview-base.md:114-126`) は**未実装**
- MCTV 内部に同等の閾値ピクセル判定があるが、`useShiftAsActionKey` 風の選択保留・「ドラッグできなかったら MouseUp で SelectionClick(item, false) を発火」のような Unity 流の選択遅延フローは持たない
- 結果: **既選択行の MouseDown で即時に選択が確定**するため、複数選択行を Inspector へドラッグしようとすると 1 件だけ選び直されるケースが起きる懸念がある (公式が遅延しているのはまさにこの体験を防ぐため)

### ドロップ処理
- `OnHandleDrop` で `DragAndDropPosition` を見て 3 分岐: `OverItem` / `BetweenItems` / `OutsideItems` (`HierarchyDragAndDrop.cs:147-215`)
- ノード種別ごと:
  - GameObject/Header: `ReparentGameObject` で `Undo.SetTransformParent` + `SetSiblingIndex` (`:863-889`)
  - Folder: `VirtualFolderManager.MoveFolder` (`:700-744`)
  - 外部 Prefab: `InstantiateExternalGameObject` で `PrefabUtility.InstantiatePrefab` (`:363-389`)
  - 外部 SceneAsset: `EditorSceneManager.OpenScene(..., Additive)` (`:263-298`)
- 循環参照防止: `IsTransformDescendant` (`:891-906`) / `IsAncestor` (`:908-926`)
- カスタムインデント感度 (公式の `getIndentLevelForMouseCursor` で `cursorDepth` を計算 → 「右にずらしたら子末尾、左にずらしたら祖先の兄弟」) は無し (`unity-hierarchy.md:483-498`)
- 自動展開 (Upon ホバー 0.7s で `SetExpanded(true)`, `unity-hierarchy.md:510-517`) は無し

---

## 6. Unity 公式実装との乖離点 (置換対象)

1. **UI 基盤が `MultiColumnTreeView` (UI Toolkit) で公式の IMGUI `TreeViewController<int>` と全く別系統** — 公式 Hierarchy の細部挙動 (lastClickedID, RenameOverlay, PingData) を再現する基盤を持っていない
2. **`lastClickedID` 相当の状態が皆無** — Shift 範囲拡張のアンカーが取れず、`InternalEditorUtility.GetNewSelection` の高度な分岐 (clickedInTheMiddle / noGapsInSelection / usingArrowKeys) が実現不可
3. **Shift/Ctrl の選択ロジックが MCTV 標準まま** — 矢印キー連動拡張、ギャップ判定、再クリック no-op など Unity 流の細やかさが消えている
4. **`Selection.SetSelectionWithActiveInstanceID` を呼ばない** — `Selection.objects` への代入のみで「最後にクリックされた要素を active にする」契約を満たさない (`HierarchySelectionSync.cs:117`)
5. **Edit メニュー (`%X` 等) からのコマンド配信に未対応** — `KeyDownEvent` 自力検知のみ、IMGUI 系のように OS から流れてくる `ExecuteCommand` を網羅できていない (鋭意 `ExecuteCommandEvent` も登録しているが、Edit メニュー → UIElements 経路の動作はバージョン依存)
6. **`[Shortcut]` 属性を使っていない** — `IsuzuTools/OriginalHierarchy/...` 名前空間でカスタマイズ可能になる利点を放棄。`Edit > Shortcuts...` への露出無し
7. **キーボード対応が貧弱** — `Home`/`End`/`PageUp`/`PageDown`/`Alt+矢印`/`Ctrl+Shift+A`/`Ctrl+I`/`Esc(Cut 解除)`/`Enter(OSX Rename)` 全て未対応
8. **リネームがモーダルダイアログ** — Unity 公式の **インラインオーバーレイ (RenameOverlay)** ではなく `EditorInputDialog.ShowModalUtility` を使うため、F2 → 即その場で編集の操作感が出ない (`HierarchyContextMenu.cs:1952`)
9. **ドラッグ起動の遅延 (`DragAndDropDelay`) を持たない** — 既選択複数行を Inspector に引っ張る操作が破綻しやすい
10. **ドロップ時のインデント感度 / 自動展開 (Auto-Expand) なし** — 階層深さの細かい指定が不可能
11. **ホバー追跡を C# 側で行っていない** — ドラッグ中ホバー強調抑制、`MouseLeaveWindow` クリアといった公式の品質に届かず
12. **Ping アニメが単なる CSS フラッシュ** — `PingData` の段階的フェードと比べ控えめ
13. **`TreeViewState<int>` 相当の `[Serializable]` 一括状態が無い** — 展開/選択/スクロール/検索文字列を一つの状態オブジェクトに集約していない (各機能が個別に session/persist フィールドを持つ — `sessionExpandedNodeIds`, `pendingRevealNodeIds`, `lastRootNodes` 等が `HierarchyTreeView` 内に散在)
14. **検索フィルタが `CloneNodeShallow` で深いコピーを生む** — 公式は `BuildRows` でフラットな可視行を構築するだけ。クローンノード経由のため `SelectionSync` が `stableIdToNode` 辞書を保持する必要がある (本来不要なバンド幅)
15. **`deselectOnUnhandledMouseDown` 相当の挙動不在** — 行外をクリックしても選択が解除されない (公式 Hierarchy は `true` 設定で TreeView 範囲内クリックで解除する仕様, `unity-hierarchy.md:626-628`)

---

## 7. Unity 公式 `TreeView<TIdentifier>` への置換可否評価

> 前提: `UnityEditor.IMGUI.Controls.TreeView<int>` は public abstract class で Unity 6.1 でも利用可能 (`unity-treeview-base.md:317-345, 354-360`)

### そのまま継承で代替できる箇所

- **Shift/Ctrl 範囲・トグル選択** — `InternalEditorUtility.GetNewSelection` 経由で完全に Unity 公式準拠 (自前再現すれば 100 行以上の作業を回避)
- **`lastClickedID` 管理** — `TreeViewState<int>` が保持。`SetSelection(ids, revealAndFrame)` でアンカー自動更新
- **キーボード移動** — `KeyboardGUI` が `Up/Down/Left/Right/Home/End/PageUp/PageDown/F2/Enter` を全部処理
- **`Edit > Cut/Copy/Paste/Duplicate/Delete/SelectAll/DeselectAll/InvertSelection/SelectChildren`** — `ExecuteCommands` で網羅 (Edit メニュー経由のキー対応も自動)
- **RenameOverlay (インライン編集)** — `BeginRename(item, delay)` で公式と同じ UX
- **Ping (フラッシュ + スクロール)** — `FrameItem(id)` で `RevealItem` → `EnsureRowIsVisible` → `BeginPingItem` 一括
- **展開/折りたたみ + Alt 修飾の子孫一括展開** — `SetExpanded/SetExpandedWithChildren` API
- **ドラッグ起動遅延** — `HandleUnusedMouseEventsForItem` 内の `DragAndDropDelay` で自動
- **ドロップ位置判定 (Upon/Above/Below)** — `TreeViewDragging.TryGetDropPosition` が組み込み
- **ホバー追跡 + `MouseLeaveWindow` クリア** — `enableItemHovering = true` で公式と同等動作
- **選択 → Inspector 同期 + `Selection.SetSelectionWithActiveInstanceID`** — Unity 公式ロジック準拠
- **`deselectOnUnhandledMouseDown`** — 1 行設定で実現
- **`[Serializable] TreeViewState<int>` の保存/復元** — `EditorWindow` 側に `[SerializeField]` するだけで Domain Reload 越し復元
- **ステキー列ソート + 検索 (`searchString`)** — `BuildRows` 内で検索適用、`DoesItemMatchSearch` の virtual

### 独自機能 (`TreeView<int>` 化後も残すべき機能)

- **`VirtualFolderManager`** (仮想フォルダ + GlobalObjectId 解決) — `BuildRoot()` で Scene 直下にフォルダ TreeViewItem を挟む形で組み込み可能。`DeleteFolder` / `MoveFolder` / `PromoteInstanceIdsToGlobalObjectId` のロジックはそのまま流用
- **`OriginalHierarchyDatabase` のシーン走査 + デバウンス** — `BuildRoot()` のデータ源として再利用 (Refresh コールで `Reload()` を呼ぶ形)
- **Header (`[Folder] `, `[Header]`, `# ` プレフィクス検出)** — `HierarchyHeaderUtility` は単独で再利用可
- **`HierarchyVisibilityController`** (SceneVisibilityManager 伝播) — TreeView の各行から呼ばれる外部サービスとして残す
- **`HierarchyFilterEngine` の高度なトークン検索** (`t:`, `tag:`, `l:`, `s:`, `a:` + `-` 否定) — `BuildRows` 内 or `DoesItemMatchSearch` override で活用
- **コンポーネント種別アイコン着色** (`HierarchyNodeAccent`) — `RowGUI(args)` の override で `GUI.color` を切り替え (`unity-hierarchy.md:344-345` パターン)
- **ステータスバー** (`{N} items, {N} hidden, locked`) — TreeView 外側の `OnGUI` で別途描画
- **Toolbar** (Create / Refresh / Search / Columns) — 既存実装をそのまま使う (UIElements でも IMGUI でも可)
- **`OriginalHierarchySettings.Data` (ProjectSettings JSON)** — `VirtualFolder` リストと列状態の永続化先として継続
- **`HierarchyContextMenu` の右クリックメニュー全構築** — `contextClickItemCallback` で発火させる形に切り替えるだけでロジック再利用可
- **未保存シーン (`*` サフィックス + タイトル変更)** — TreeView 外側 (`OriginalHierarchyWindow`) の責務として継続
- **多重シーン対応 (Sticky Header はオプション)** — 公式 `GameObjectTreeViewGUI.DoStickySceneHeaders` 相当は internal なので、必要なら自前で実装

### 制約 (`TreeView<int>` 化で失うもの)

- **UI Toolkit 化を完全に断念し IMGUI に戻る** — 現状の USS / Toolbar (`UnityEditor.UIElements.Toolbar`) は併用可だが、TreeView 自体は IMGUI 描画になる
- **多列 (visibility / lock / name / type / tag / layer)** — 公式 `TreeView<int>` は単列前提。複数列は `RowGUI` 内で X 座標分割して自前描画 (`unity-hierarchy.md:285-298` 風)
- **列幅リサイズ / ヘッダ右クリックで列の表示切替** — 公式 `MultiColumnHeader` を別途組み合わせる必要 (`UnityEditor.IMGUI.Controls.MultiColumnHeader` は public で利用可)
- **カスタム可変行高** — 公式 `TreeViewGUIWithCustomItemsHeights` は internal。固定行高で運用するか、リフレクションで踏み込む覚悟が必要

---
