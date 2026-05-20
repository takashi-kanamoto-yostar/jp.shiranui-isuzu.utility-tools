# 現行 ProjectBrowser 現状分析

調査対象: `Editor/ProjectBrowser/` 配下 26 ファイル。参照表記は `ファイル名:行番号`。
比較対象: `.orchestra/research/unity-project-browser.md` (Unity 公式 PB), `.orchestra/research/unity-treeview-base.md` (TreeViewController 基盤), `.orchestra/research/unity-shortcut-manager.md` (Shortcut Manager)。

---

## 1. アーキテクチャ概要

### 使用 UI 基盤

- **UI Toolkit (UIElements) で完全構築**。`EditorWindow.CreateGUI` で `rootVisualElement` に `TwoPaneSplitView` を組む (`ProjectBrowserWindow.cs:242-362`)。
- IMGUI は `FolderCommentDialog.OnGUI` (`FolderCommentDialog.cs:53` 以下) と `ProjectBrowserWindow.ShowButton` の Lock トグル (`ProjectBrowserWindow.cs:93-100`) のみ。
- 右ペインは IMGUI `ObjectListArea` / `TreeViewController` を使わず、UIElements の `ListView` (Grid) と `MultiColumnListView` (List / Details) を直接ぶら下げる (`AssetView.cs:125-202`)。
- 左ペインは UIElements の `TreeView` (`UnityEngine.UIElements.TreeView`、`TreeViewItemData<string>` 駆動)。`UnityEditor.IMGUI.Controls.TreeView<T>` は使っていない (`FolderTreeView.cs:30-39`)。
- 公式 `ObjectListArea` / `TreeViewController` / `RenameOverlay` / `PingData` のいずれも未使用。

### 主要クラス責務 (1 行ずつ)

- `ProjectBrowserWindow.cs:13` — EditorWindow 本体。`ViewState`/`NavigationHistory` 保持と全パネル組み立て、コマンドルーティング、Unity Selection 同期。
- `SourcesPanel.cs:11` — 左ペイン。Favorites + FolderTreeView + Collections を Foldout で並べる独自 3 セクション構造。
- `FolderTreeView.cs:12` — フォルダツリー (`UIElements.TreeView`)。GUID↔int ID マップ、独自展開状態を `ViewState.ExpandedFolderGuids` に保存。
- `AssetView.cs:13` — 右ペイン本体。Tiles(0) / List(1) / Details(2) を切替、ListView/MultiColumnListView を内部で差し替え。
- `AssetTile.cs:9` — Tiles モードのセルプリミティブ (`VisualElement` 派生)。サムネ + 名前 + Type タグ + ColorBar + 型バッジ。
- `AssetColumns.cs:3` — Details モードのカラム ID 定数群と `MultiColumnDefaults[]` 配列。
- `AssetEntryFormatter.cs:5` — サイズ・期間・タイムスタンプ等のフォーマッタ。
- `AssetSorter.cs:5` — 6 種の独自ソートモード (ExplorerFoldersFirst / NameAsc/Desc / TypeAsc / SizeDesc / ModifiedDesc)。
- `FilterEngine.cs:387` — フィルタの世代管理 + 16ms バジェットの IEnumerator 非同期実行。`BasicFilter` で `t:`/`ext:`/`path:`/`dir:`/`label:`/`bundle:`/`guid:` プレフィックスを解釈。
- `FiltersPanel.cs:10` — 中央ペイン左の縦カラム型フィルタリスト (UE5 風)。9 種固定タイプ。
- `ProjectBrowserToolbar.cs:13` — ヘッダーツールバー全体 (Add/Import/Back/Forward/Up/Search/ViewMode 3 セグメント/Slider/Filter/Sort/Settings) + PathBar + FilterChipRow。
- `NavigationHistory.cs:5` — Back/Forward の 32 個固定上限スタック (Unity 公式に**存在しない**独自機能)。
- `DragAndDropController.cs:12` — D&D 全般。`PointerDown/Move/Up` を `TrickleDown` で先取り、`DragThreshold=4px` で `DragAndDrop.StartDrag` を発火。
- `ContextMenuController.cs:9` — 右クリックメニュー全集合。`GenericMenu` 構築 + `EditorUtility.DisplayPopupMenu("Assets/", null)` 委譲。
- `ProjectBrowserAssetOperations.cs:13` — Cut/Copy/Paste/Duplicate/Delete/Rename を `AssetDatabase` API でラップ。クリップボードは GUID リスト + `clipboardCut` フラグ。
- `ProjectBrowserUndo.cs:13` — `Action` ペアの独自 Undo/Redo スタック (64 件上限)。MoveAsset 限定。
- `ProjectBrowserDatabase.cs:11` — GUID → AssetEntry の全アセットインデックス。`[InitializeOnLoadMethod]` で `delayCall→BuildIndex`。
- `ProjectBrowserSettings.cs:11` — `ProjectSettings/IsuzuProjectBrowser.json` に永続化 (Favorites / FolderColors / FolderComments / Collections / DefaultViewState)。
- `ProjectBrowserStyles.cs:6` — Color/GUIContent ファクトリ。アイコンは `EditorGUIUtility.IconContent`。
- `ProjectBrowserUSS.uss:1` — 全 UIElements のスタイル定義。
- `ThumbnailCache.cs:9` — LRU 4096 件のサムネキャッシュ + `EditorApplication.update` で 1tick 8 件のポーリング。
- `ProjectBrowserMenus.cs:5` — `Window/Isuzu Utility Tools/Project Browser` 起動メニューのみ。
- `ProjectBrowserDiagnostics.cs:15` — MCP/Codex テスト用の `DumpStructure()` 文字列ダンプ。
- `AssetCreator.cs:13` — `Selection.objects = [folder]` で標準 Create メニューの作成先を強制誘導するブリッジ。
- `FolderCommentDialog.cs:8` — Folder Comment 編集 (IMGRUI `EditorWindow.ShowUtility()` ポップアップ)。

---

## 2. 選択

### 実装場所

| 項目 | 場所 |
|------|------|
| Grid (Tiles) クリック → 選択 | `AssetView.HandleTileClicked` (`AssetView.cs:1428-1448`) |
| List (簡易) クリック → 選択 | `AssetView.HandleListRowMouseDown` (`AssetView.cs:1381-1426`) |
| Details (MultiColumn) クリック → 選択 | `AssetView.HandleMultiColumnMouseDown` (`AssetView.cs:1075-1129`) と Unity 標準 selectionChanged `AssetView.cs:1048-1073` |
| 単一選択 | `AssetView.ApplySingleSelect` (`AssetView.cs:1689-1695`) |
| トグル選択 (Ctrl/Cmd) | `AssetView.ApplyToggleSelect` (`AssetView.cs:1697-1705`) |
| 範囲選択 (Shift) | `AssetView.ApplyRangeSelect` (`AssetView.cs:1707-1734`) |
| 全選択 | `AssetView.SelectAll` (`AssetView.cs:1736-1744`) |
| 選択解除 | `AssetView.ClearSelection` (`AssetView.cs:1677-1687`) |
| lastClicked 保持 | `AssetView.lastClickedGuid` (`AssetView.cs:36`)。GUID 文字列 1 個のみ |
| FolderTree 選択 → フォルダ切替 | `FolderTreeView.HandleSelectionChanged` (`FolderTreeView.cs:259-274`) |

### Shift / Ctrl 対応: **有 (簡易自前実装)**

- 修飾キー無し → `ApplySingleSelect`、Ctrl/Cmd → `ApplyToggleSelect`、Shift → `ApplyRangeSelect` の 3 分岐 (`AssetView.cs:1412-1423`, `AssetView.cs:1436-1447`)。
- 範囲は `entries.FindIndex(lastClickedGuid)` と `FindIndex(targetGuid)` の min/max で **常に置換** (`AssetView.cs:1715-1731`)。
- 公式 `InternalEditorUtility.GetNewSelection` (ATDS:95-99) の `clickedInTheMiddle / noGapsInSelection / usingArrowKeys / addExisting` 4 トポロジ判定は**未実装**。Shift クリックで既存ハイライトに「足す」挙動は再現できていない。
- `keepMultiSelection=true` (右クリック時に既存複数選択を保持) 相当も未実装。右クリック時は `if (!selectedGuids.Contains(guid)) ApplySingleSelect(guid)` の単純分岐 (`AssetView.cs:1108-1118`, `AssetView.cs:1469-1473`)。
- Details モードでは Unity 標準の `MultiColumnListView.selectionType=Multiple` に左クリック選択を委ね、`OnMultiColumnSelectionChanged` で吸い上げる (`AssetView.cs:1048-1073`, `AssetView.cs:1127`)。**Tiles/List モードと Details モードで Shift/Ctrl の挙動が一致しない**。

### Selection.objects 同期

- `SyncUnitySelectionAndRefresh` (`AssetView.cs:1746-1758`): 選択 GUID → `AssetDatabase.GUIDToAssetPath` → `LoadMainAssetAtPath` → `Selection.objects = ...` を毎選択操作で実行。
- 逆方向: `Selection.selectionChanged` → `HandleUnitySelectionChanged` (`ProjectBrowserWindow.cs:115-164`)。**自ウィンドウフォーカス中は無視** (`ProjectBrowserWindow.cs:122-125`) して二重トリガを防止。`suppressUnitySelectionSync` フラグも併用 (`ProjectBrowserWindow.cs:34, 147-163`)。
- Details モードの `OnMultiColumnSelectionChanged` も `Selection.objects = ...` を別箇所で実行 (`AssetView.cs:1064-1070`)。**同じ同期処理が 2 箇所に分散**。
- 公式の `m_InternalSelectionChange` フラグ + `OnSelectionChange` 経路 (PB:1228, 1306) と発想は同じだが、Lock 状態 (`isLocked`) / Pin / Frame の条件分岐は浅い。

### 一列/二列モード対応: **無**

- ViewMode は `ModeTiles(0) / ModeList(1) / ModeMultiColumn(2)` の 3 値 (`AssetView.cs:15-17`)。`AssetSortMode` ではなく**右ペイン内**の描画モード切替。
- 公式の `OneColumn / TwoColumns` (PB:59-63) — ツリーをメインビューとして使う / 左右ペイン分割 — に相当するモードは**存在しない**。常に 2 ペイン分割 (`TwoPaneSplitView` ハードコード `ProjectBrowserWindow.cs:263-307`)。
- OneColumn 相当を取りたい場合、`SourcesPanel` を `style.display = None` にする UI は無い。

---

## 3. ショートカット

### 方式: **自前 KeyDownEvent + Validate/ExecuteCommand 併用**。Unity Shortcut Manager は未使用

- ルート: `rootVisualElement.RegisterCallback<KeyDownEvent>(HandleProjectCommandKeyDown, TrickleDown.TrickleDown)` (`ProjectBrowserWindow.cs:359`)。
- 二段重ね: `ValidateCommandEvent` / `ExecuteCommandEvent` も同じ TrickleDown で受ける (`ProjectBrowserWindow.cs:360-361`)。OS の `EventCommandNames`-like 経路に対応。
- AssetView も独立に同じ 3 イベントを `focusable=true` で受ける (`AssetView.cs:60-63`)。**Window と AssetView の 2 段でハンドルされ得る**。
- Undo/Redo は別経路 `HandleUndoRedoKey` (`ProjectBrowserWindow.cs:364-387`) — `ctrl/cmd+Z` / `Y` / `Shift+Z` を直接判定。
- ナビゲーション (Alt+←/→) は `ProjectBrowserToolbar.HandleRootKeyDown` (`ProjectBrowserToolbar.cs:690-707`)。
- 中央のキー→コマンド名変換は `Editor/Shared/EditorCommandRouter.cs:19-59`。
- `[Shortcut]` 属性は 1 個も使われていない (Grep 結果: 該当無し)。研究ノート `unity-shortcut-manager.md` の §5.3.2 で計 21 ID が「定義すべき」と書かれているが**未実装**。

### 対応キー一覧 (現状 EditorCommandRouter 経由)

| キー | コマンド | 起点 |
|------|----------|------|
| `Ctrl/Cmd+A` | `SelectAll` | `EditorCommandRouter.cs:32-33`, `AssetView.cs:1848-1850` |
| `Ctrl/Cmd+C` | `Copy` | `EditorCommandRouter.cs:34-35`, `AssetView.cs:1851-1853` |
| `Ctrl/Cmd+X` | `Cut` | `EditorCommandRouter.cs:36-37`, `AssetView.cs:1854-1856` |
| `Ctrl/Cmd+V` | `Paste` | `EditorCommandRouter.cs:38-39`, `AssetView.cs:1857-1862` |
| `Ctrl/Cmd+D` | `Duplicate` | `EditorCommandRouter.cs:40-41`, `AssetView.cs:1863-1865` |
| `Ctrl/Cmd+F` | `Find` (検索フィールドへフォーカス) | `EditorCommandRouter.cs:42-43`, `ProjectBrowserWindow.cs:426-430` |
| `Ctrl/Cmd+Z` | Undo (`ProjectBrowserUndo.PerformUndo`) | `ProjectBrowserWindow.cs:371-378` |
| `Ctrl/Cmd+Y` / `Ctrl+Shift+Z` | Redo | `ProjectBrowserWindow.cs:379-386` |
| `F2` | `Rename` | `EditorCommandRouter.cs:49-50`, `AssetView.cs:1866-1868` |
| `Delete` | `SoftDelete` → Delete | `EditorCommandRouter.cs:51`, `AssetView.cs:1869-1872` |
| `Backspace` | `SoftDelete` (**!** 親フォルダ移動ではなく削除に割当) | `EditorCommandRouter.cs:52` |
| `Alt+LeftArrow` | NavigateBack | `ProjectBrowserToolbar.cs:697-701` |
| `Alt+RightArrow` | NavigateForward | `ProjectBrowserToolbar.cs:702-706` |

公式 PB との差分:
- **`Enter` で Open は未実装** (公式: PB:1052-1055 / PB:1366-1373)。AssetView の MouseDown ダブルクリックで `OpenAsset` を呼ぶのみ (`AssetView.cs:1120-1124, 1405-1410, 1450-1459`)。
- **`Cmd+Up` (macOS) / `Backspace` (Win) で親フォルダへ移動が未実装**。`Backspace` が `SoftDelete` に取られているため、公式と挙動が衝突。
- **`F` で `FrameSelected` 未実装**。`EditorCommandRouter.GetCommandName(evt, false)` の第 2 引数 false なので `FrameSelected` 経路は無効 (`EditorCommandRouter.cs:54-55`)。
- **`Esc` で Cut キャンセル未実装** (公式: PB:1870-1875)。
- **`FocusProjectWindowCommand` (`"FocusProjectWindow"`) 未実装** (公式: PB:1876-1888)。Hierarchy の `Find References In Project` 等が来ても受けられない。

---

## 4. UI / 描画

### 選択背景

- Tiles: `AssetTile.SetSelected` → `isuzu-pb-asset-tile--selected` クラス (`AssetTile.cs:220-230`)。USS でハイライト。
- List (簡易): `UpdateListRowSelection` → `isuzu-pb-asset-row--selected` (`AssetView.cs:1369-1379`)。
- Details (MultiColumn): cell 単位で `ApplyMultiColumnCellSelection` → `isuzu-pb-multicolumn-cell--selected` をセル全体に振る (`AssetView.cs:861-887`)。**行単位ではなくセル単位の class toggle で実現**。フォーカスフレーム (青枠) は無し。
- 公式の `GetAssetItemColor (cut中半透明)` (PB:27-31, ATG:179-190) **未実装**。Cut 時のフェードアウトは無い。

### ホバー

- USS の `:hover` 擬似クラスで `isuzu-pb-asset-tile:hover` (推定。USS 抜粋未掲載) と `--isuzu-hover` 色変数で描画。
- Favorites 行は明示的に `style.backgroundColor = ProjectBrowserStyles.Hover` を `PointerMoveEvent` で書き換え (`SourcesPanel.cs:200-213`)。

### リネームオーバーレイ

- **未実装**。`ProjectBrowserAssetOperations.Rename` は `EditorTextPrompt.Show("Rename Asset", "Name:", currentName)` のモーダルダイアログを開くだけ (`ProjectBrowserAssetOperations.cs:38`)。
- 公式 `RenameOverlay<TIdentifier>` + `BeginRename(item, 0.5f)` (`unity-treeview-base.md` §3) はゼロ実装。F2 / Mouse Slow Click による「行内インライン編集」は無い。
- Collections だけは独自の `TextField` 切替によるインライン編集を持つ (`SourcesPanel.cs:299-323`)。

### サムネイル

- `ThumbnailCache.cs:28-66` で `AssetPreview.GetAssetPreview(obj)` を `EditorApplication.update` ポーリング (`PollPreviews` `ThumbnailCache.cs:134-186`)。**最大 8 件/tick**。
- 初回は `AssetDatabase.GetCachedIcon(path)` か `AssetPreview.GetMiniTypeThumbnail(type)` をミニアイコンとして即返し (`ThumbnailCache.cs:247-293`)。
- LRU 4096 件上限、`MaxCacheSize` ハードコード (`ThumbnailCache.cs:11`)。
- 公式の `AssetPreview.SetPreviewTextureCacheSize(maxVisibleItems*2 + 30, managerID)` を Reflow 時に呼び直すパターン (OLA:1181) は**部分的**。`[InitializeOnLoadMethod]` で一度だけ `ProjectBrowserSettings.Instance.ThumbnailCacheSize` (1000〜10000) を渡すのみ (`ThumbnailCache.cs:24`)。動的調整は無い。
- `previewManagerID` は使わず**プロジェクトでグローバル共有**。複数ウィンドウ間で衝突する可能性あり。
- Tiles でのバインド: `AssetTile.Bind` (`AssetTile.cs:105-150`) と Details Icon 列 (`AssetView.cs:470-502`) の 2 経路。
- フォルダ展開アイコン (`s_OpenFolderIcon / s_EmptyFolderIcon`) (`unity-project-browser.md` §3.5) **未実装**。閉じたまま固定。

### 検索フィルタ表示

- Toolbar 右側 `ToolbarSearchField` (`ProjectBrowserToolbar.cs:126-131`)。80ms デバウンス (`ProjectBrowserToolbar.cs:15, 380-386`)。
- 検索範囲チップ (PB:2626-2646 の "All / In Packages / In Assets / Selected folder" ラジオ) は**未実装**。
- 代わりに「アクティブ検索 / アクティブ Type フィルタ」を **FilterChipRow** で表示 (`ProjectBrowserToolbar.cs:595-652`)。バツボタン付きで個別解除可。
- BreadCrumb はあるが Packages 配下を `Packages/<displayName>/...` に正規化する処理 (PB:2676-2697) や同階層 DropDown (PB:3167-3224) は**未実装**。単純な `>` 連結 (`ProjectBrowserToolbar.cs:518-593`)。
- 検索クエリの `t:Texture` / `ext:png` / `path:Assets` / `label:Addressable` / `bundle:main` / `guid:...` プレフィックスは独自仕様 (`FilterEngine.cs:214-242`)。公式の `SearchUtils` には乗っていない。

### Zoom スライダ

- `ProjectBrowserToolbar.cs:137-145` で常時表示。公式の `showIconSizeSlider = (m_ViewMode==TwoColumns) || m_SearchFilter.IsSearching()` (`unity-project-browser.md` §3.3) という条件付き表示は無し。
- 範囲は 32〜128 (`AssetView.cs:22-23`, `ProjectBrowserToolbar.cs:16-17`)。公式 `m_MinGridSize=16, m_MinIconSize=32, m_MaxGridSize=96` (OLA:122-124) と異なる。
- `Ctrl+ホイール` ズーム実装あり (`AssetView.HandleWheel` `AssetView.cs:1781-1807`)。delta×4f、List スナップ無し。

### PathBar / BreadCrumb

- PathBar (`ProjectBrowserToolbar.RebuildPathBar` `ProjectBrowserToolbar.cs:518-593`): `path.Split('/')` でセグメント化、各 Label をクリックで `NavigateToFolder`。
- セパレータは Label `>` (`ProjectBrowserToolbar.cs:587-590`)。公式の `ArrowNavigationRight` DropdownButton で同階層メニュー (PB:3167-3224) は**未実装**。

---

## 5. ドラッグ&ドロップ

### StartDrag 箇所 + 遅延起動

- `DragAndDropController.StartDrag` (`DragAndDropController.cs:299-325`): `DragAndDrop.PrepareStartDrag()` → `objectReferences` + `paths` 設定 → `DragAndDrop.StartDrag("Isuzu Project Browser")`。
- **遅延起動あり (自前実装)**。`PointerDownEvent` で `mouseDownPosition` を記録し `pendingDragGuids` を仮置き (`DragAndDropController.cs:48-123`)、`PointerMoveEvent` で `Vector2.Distance >= DragThreshold(=4f)` を超えたら StartDrag (`DragAndDropController.cs:125-166`)。公式の `CanStartDrag` (`ATDrag:27-38`) + `HandleUnusedMouseEventsForItem` (TVC:415-425) と発想は同じだが、自前で 4px threshold を持つ点が独自。
- **`TrickleDown.TrickleDown` で先取り** (`DragAndDropController.cs:37-43`)。UI Toolkit 内部 `ListView` の dragger が pointer capture を奪う前に PointerMove を `StopImmediatePropagation` する苦肉の措置 (`DragAndDropController.cs:156-157`)。
- Mouse 系も併用 (`DragAndDropController.cs:42-43, 191-291`) — Pointer/Mouse 二重実装。debug log が残っている (`DragAndDropController.cs:134, 170, 323`)。

### ドロップ判定

- ルート (`rootVisualElement`) で `DragUpdated / DragPerform / DragExited` を `TrickleDown` 受け (`DragAndDropController.cs:185-189`)。
- `FindFolderRowAt(worldPos)` (`DragAndDropController.cs:375-404`) で `panel.Pick(worldPos)` → 親方向に `userData=guid` を辿る + フォールバックでツリー全行走査 (`FindFolderRowByBound` `DragAndDropController.cs:452-475`)。
- `HasExternalFiles()` で `Assets`/`Packages` 接頭辞でない `DragAndDrop.paths` を検出して `DragAndDropVisualMode.Copy / Move` を分岐 (`DragAndDropController.cs:344, 477-500`)。
- 公式 `DragAndDrop.DropOnProjectBrowserWindow(dragToInstanceId, path, perform)` (ATDrag:56-60) は**未使用**。代わりに自前で `AssetDatabase.MoveAsset` / `File.Copy + ImportAsset` を実行 (`DragAndDropController.cs:502-575`)。
- immutable パッケージ拒否 (PB:1663-1681) は無く、`AssetCreator.NormalizeWritable` で `Packages` 接頭辞を `Assets` にフォールバックするだけ (`DragAndDropController.cs:511`, `AssetCreator.cs:107-120`)。
- 外部ドロップは `File.Copy(sourcePath, uniqueDest, false) + AssetDatabase.ImportAsset` (`DragAndDropController.cs:553-555`)。Texture → Material 自動生成等は不可。

### Collections への D&D 受入

- `SourcesPanel.cs:346-377` — Collection 行ごとに `DragEnter/Leave/Updated/Perform/Exited` を生やし、ドロップでアセットを `AssetGuids` に追加。これは Unity 公式に無い独自機能。

---

## 6. ナビゲーション

### NavigationHistory の独自仕様

- `NavigationHistory.cs:5-119`: `backStack / forwardStack / current` の三本構造、`MaxStackSize = 32` (`NavigationHistory.cs:7`)。
- `Push` 時に `forwardStack.Clear()` (ブラウザ流。`NavigationHistory.cs:38`)。
- `Back/Forward` で current ↔ stack 末尾を swap、上限超で先頭から捨てる (`NavigationHistory.cs:42-76, 112-118`)。
- `ViewState.BackHistoryGuids / ForwardHistoryGuids` に永続化 (`NavigationHistory.cs:78-110`, `ProjectBrowserData.cs:387-388`)。`OnDisable` で書き戻し (`ProjectBrowserWindow.cs:85`)、`OnEnable` で復元 (`ProjectBrowserWindow.cs:72`)。
- 同じ folderGuid を連続 Push しても無視 (`NavigationHistory.cs:27-29`)。
- **Unity 公式 ProjectBrowser に Back/Forward 履歴は無い** (`unity-project-browser.md` §5.2 で明記)。これは Isuzu 独自の拡張機能。
- 上限 32 はハードコード。長期セッションでは即丸まる。

### 親フォルダ移動 (Backspace / Cmd+Up) の有無: **無**

- 親移動は **`ProjectBrowserToolbar.NavigateUp` ボタンのみ** (`ProjectBrowserToolbar.cs:323-344`)。
- ショートカット `Backspace` は `EditorCommandRouter.cs:52` で `SoftDelete` に割当済み — 公式 PB の `Backspace = ShowParentFolderOfCurrentlySelected` (PB:1072-1077) と**衝突**。
- `Cmd+Up` (macOS) (PB:1065-1070) も未バインド。
- Up ボタンが押せる条件は「現在パスが `/` を含む」だけで Packages ルートのガードは曖昧 (`ProjectBrowserToolbar.cs:360-362`)。

### Breadcrumb の有無: **有 (簡易)**

- `ProjectBrowserToolbar.RebuildPathBar` (`ProjectBrowserToolbar.cs:518-593`)。常時表示、`pathBarContainer` の `display` を切替えるロジックは無い。
- 公式は「2列モードかつ非検索時のみ」(PB:2648-2763) — 現行は無条件表示。
- Packages 配下の `Packages/<displayName>` 正規化、複数フォルダ選択時の "Showing multiple folders..." (PB:2759-2762)、セパレータの DropDown (PB:3167-3224) は**未実装**。
- Collection 表示中は `UpdatePathBarForCollection` で `Collection: <名前>` を 1 セグメントだけ描く (`ProjectBrowserWindow.cs:589-606`)。

### フォルダ展開状態の永続化

- `FolderTreeView.SaveExpandedState` (`FolderTreeView.cs:337-354`) — 全 `idToGuid` を走査して `treeView.IsExpanded(id)` を確認 → `ViewState.ExpandedFolderGuids` に書き込み。
- `ApplyExpandedState` (`FolderTreeView.cs:276-299`) — 起動時に listed GUID を ExpandItem。`ExpandItem` 自身が `selectionChanged` を発火する場合があるため `snapshot = expanded.ToArray()` で防御。
- 公式の `InternalEditorUtility.expandedProjectWindowItems` (ATDS:380-386, PBC1:408-411) との同期は**無し**。Unity 標準 Project Window と展開状態が**乖離**する。

### フォルダフレーミング (FrameObject 相当)

- `PingObject` (`ProjectBrowserWindow.cs:179-223`) — `target.AssetPath` → 親フォルダへナビゲート → `assetView.PingGuid(guid)`。
- `assetView.PingGuid` (`AssetView.cs:1614-1636`): `pingedGuids` に追加 → `ScrollToGuidIndex` → 1000ms 後に `ClearPing` (`AssetView.cs:24, 1638-1653`)。
- 公式 `Frame(id, frame, ping, animated)` の `PingData / BeginPingItem / EndPingItem` (`unity-treeview-base.md` §6) アニメーションは無し。USS class `--ping` の固定スタイル。
- 検索フィルタ中に Ping 対象が見えない場合、検索とフィルタを**強制クリアして再試行** (`ProjectBrowserWindow.cs:211-220`) — 公式には無い積極的挙動。
- `isLocked` 時の `PingIcon()` 相当は無し。`SetLocked(true)` で Selection 同期と再描画を止めるだけ (`ProjectBrowserWindow.cs:102-113`)。

---

## 7. Unity 公式実装との乖離点 (置換対象)

1. **`OneColumn / TwoColumns` モードが無い**。現行の 3 値 `Tiles/List/Details` は右ペイン内のレイアウト切替で、公式の「ツリー単体表示」モードは作れない (`AssetView.cs:15-17`)。
2. **Shift 範囲選択が `InternalEditorUtility.GetNewSelection` 互換ではない**。`addExisting`/`clickedInTheMiddle`/`noGapsInSelection`/`usingArrowKeys` 4 トポロジ未実装で、Shift クリックは常に置換 (`AssetView.cs:1707-1734`)。
3. **`keepMultiSelection=true` 経路が無い**。右クリックで既存複数選択を保持してターゲットだけ加える挙動 (TVC:449-450) は無く、`if (!Contains) ApplySingleSelect` の単純分岐のみ (`AssetView.cs:1108-1118`)。
4. **矢印キーによる選択移動が完全に無い**。`UpArrow/DownArrow/PageUp/PageDown/Home/End` (TVC:1140-1234) は実装されていない。`KeyDownEvent` でも処理していない。
5. **`F2` 時のリネームがモーダルダイアログ**。`RenameOverlay` 相当のインライン編集が無い (`ProjectBrowserAssetOperations.cs:38`)。
6. **`Enter / KeypadEnter` で Open が動かない** (Win では Open、macOS では Rename の公式分岐 PB:1042-1086 が未実装)。
7. **`Backspace` が `SoftDelete` に取られて親フォルダ移動と衝突** (`EditorCommandRouter.cs:52` vs PB:1072-1077)。
8. **`Cmd+Up` (macOS) で親移動が無い** (公式: PB:1065-1070)。
9. **`Esc` での Cut キャンセル / Cut 中アセットの半透明 (GetAssetItemColor)** 未実装 (公式: PB:27-31, PB:1870-1875, ATG:179-190)。
10. **`F` キーの `FrameSelected` が EditorCommandRouter で `false` で渡され無効** (`ProjectBrowserWindow.cs:391`, `EditorCommandRouter.cs:54-55`)。Hierarchy → ProjectBrowser へのフレーミングが効かない。
11. **`FocusProjectWindowCommand` 未対応** (公式: PB:1876-1888)。
12. **`InternalEditorUtility.expandedProjectWindowItems` と非同期**。Unity 標準 PB との展開状態が一致しない (公式: ATDS:380-386, PBC1:408-411)。
13. **検索範囲ラジオ (All/In Packages/In Assets/Selected folder)** が無い (公式: PB:616-662, 2626-2646)。
14. **Type / Label / Log Type の PopupList** (PB:937-989, PBPop) が無い。`FilterTypes` 9 種ハードコード (`ProjectBrowserToolbar.cs:19-30`, `FiltersPanel.cs:17-28`)。
15. **`DragAndDrop.DropOnProjectBrowserWindow` を使わず、Move/Copy/Reject を全部自前判定** (`DragAndDropController.cs:502-575`)。immutable パッケージへのドロップ拒否 (PB:1663-1689) は曖昧。
16. **AssetPreview manager ID を持たない**。`SetPreviewTextureCacheSize(visible*2+30, managerID)` の Reflow 時動的調整 (OLA:1181) が無く、`InitializeOnLoadMethod` で 1 回設定のみ (`ThumbnailCache.cs:24`)。複数 PB ウィンドウで衝突するリスク。
17. **`[Shortcut]` 属性 (Shortcut Manager) 未導入**。ユーザーがキーバインドを変更できない (`unity-shortcut-manager.md` §5.3.2 で必要な 21 ID は未定義)。
18. **`isLocked` 時の `PingIcon()` 相当が無い**。Lock 中の Hierarchy ping 試行が黙って無視される (`ProjectBrowserWindow.cs:198-220`)。
19. **2 個の同期経路が重複**。`AssetView.SyncUnitySelectionAndRefresh` (`AssetView.cs:1746-1758`) と `AssetView.OnMultiColumnSelectionChanged` 内 `Selection.objects = ...` (`AssetView.cs:1064-1070`) が **同じ責務を別実装**で持つ。
20. **Tiles の `BindTileRow` で行ごとに `new AssetTile()` を都度追加** (`AssetView.cs:1244-1251`)。AssetTile に登録するイベントハンドラが行追加のたびに増える → 再利用時に解除されない。
21. **Breadcrumb のセパレータ DropDown / Packages 正規化 / "Showing multiple folders..." 未実装** (PB:2648-2763)。
22. **`MultiColumnListView` の左クリック選択を Unity 標準に委ね、Tiles/List とは別経路 (`OnMultiColumnSelectionChanged`)** で吸い上げ — モード切替で Shift/Ctrl 挙動が変化する (`AssetView.cs:1048-1073, 1127`)。

---

## 8. Unity 公式 TreeView\<TIdentifier\> への置換可否評価

> 共通基盤として `Editor/Shared/TreeView/IsuzuTreeViewBase.cs` を作り、`UnityEditor.IMGUI.Controls.TreeView<int>` を継承する想定 (`unity-treeview-base.md` §8 推奨方針)。

### 左ペイン (`FolderTreeView`) の置換可否: **置換推奨 (容易)**

- 現状は `UnityEngine.UIElements.TreeView` で組んでおり、IMGUI Controls 版の `TreeView<int>` に書き換えるだけで以下が無償で手に入る:
  - Shift / Ctrl の正しい範囲選択 (`InternalEditorUtility.GetNewSelection`)
  - 矢印キー / Home / End / PageUp/Down / Left/Right (折りたたみ) — 現状ゼロ
  - F2 / Mac の Return でインライン Rename (`RenameOverlay`)
  - `Frame(id, ping=true)` で公式と同じ黄色フラッシュ
- 移行コスト: `idToGuid / guidToId` (`FolderTreeView.cs:20-21, 119-130`) はそのまま `TreeView<int>` の `TIdentifier=int` にマップ可能。Context menu / D&D は `CanStartDrag` / `SetupDragAndDrop` 経由でフックし直す。
- 注意点: 現行は UI Toolkit ベースで USS テーマ化されているため、IMGUI に戻すと **見た目の追加カスタム** (フォルダアイコンのゴールド tint、ColorBar、`displayName` の特殊書式 `FolderTreeView.cs:175-237`) を `RowGUI` で再実装する必要がある。
- USS テーマを残したいなら IMGUI Controls 版ではなく `UnityEngine.UIElements.TreeView` のまま、**Shift 範囲ロジックだけ `TreeViewSelectionUtility` (Shared) で補強**する選択肢もあり。

### 右ペイン (`AssetView` / `AssetTile`) の置換可否: **置換不可 (タイル/グリッド非対応)**

- 公式 `TreeView<TIdentifier>` は **固定行高の 1 列リスト** が前提 (`unity-treeview-base.md` §5.3、`TreeViewControl/TreeViewControl.cs:1-660` 公開 API)。
- グリッド (Tiles) レイアウトを `RowGUI` 内で複数アイテムを横並べして偽装することは可能だが、`OffsetSelection(±1)` / PageUp/Down / Shift 範囲が**1 次元前提**のため、Tiles モードのキーボードナビゲーションは破綻する。
- 公式 ProjectBrowser も右ペインは `ObjectListArea` (internal、TreeView 派生でない) を独自に持つ。Isuzu でも右ペインは引き続き **UIElements `ListView` / `MultiColumnListView` を維持**するのが妥当。
- Details モードのみ `MultiColumnTreeView`(UI Toolkit) や internal `TreeViewGUIWithCustomItemsHeights` 相当へ寄せる選択肢はあるが、Tiles と 1 つの基盤に統一は不可。
- 現実解: **左ペイン = IMGUI Controls TreeView**、**右ペイン = UIElements ListView/MultiColumnListView (現状維持)** のハイブリッド。`TreeViewSelectionUtility` だけ右ペインの Shift/Ctrl にも適用 (Shared)。

### 独自機能 (FolderComment, NavigationHistory, Sources) で残すべき機能

| 機能 | 残す/廃止 | 理由 |
|------|----------|------|
| `NavigationHistory` (Back/Forward + 32 件) | **残す** (Alt+←/Alt+→ にキー隔離) | 公式に無いブラウザ流ナビ。`Backspace` を解放するため Alt 系に押し込むのが既に良策 (`ProjectBrowserToolbar.cs:690-707`)。 |
| `FolderCommentEntry` (Title/Comment/Color) | **残す** | Isuzu 固有の付加情報。MultiColumn Comment 列 (`AssetView.cs:523-531`) と Tile の Type タグ (`AssetTile.cs:160-172`) で活用済み。 |
| `FolderColorEntry` (フォルダごとの色マーク) | **残す** | PathBar セグメント着色 (`ProjectBrowserToolbar.cs:558-567`) と ColorBar (`AssetTile.cs:255-284`) で活用。 |
| `LocalStaticCollection` + Sources の Collections | **残す** | 公式に無い「自由集合」機能。D&D 受入 (`SourcesPanel.cs:346-377`) と表示モード切替 (`ProjectBrowserWindow.ViewCollection` `ProjectBrowserWindow.cs:522-541`) を活かす。 |
| `SourcesPanel` の Favorites | **残す** | 公式の "Favorites" SavedFilter とは別モデルだが、フォルダ即アクセス UI として有用。 |
| `ProjectBrowserUndo` (独自 64 件) | **残す (要レビュー)** | MoveAsset の Undo を補う目的だが、他の操作 (Delete/Duplicate/Paste) が未登録。Codex で要レビュー。 |
| `AssetSortMode` 6 種 (`AssetColumns.cs:75-83`) | **残す** | 公式 PB のソートよりも豊富 (`ExplorerFoldersFirst` が便利)。 |
| `FilterEngine` の `t:`/`ext:`/`label:` トークン構文 | **残す** | Quick Search / Search Window 風のミニ言語として独自価値あり (`FilterEngine.cs:172-242`)。 |
| `FilterChipRow` (バツボタン付きアクティブフィルタ) | **残す** | 公式の "All/In Packages..." ラジオより視認性が高い (`ProjectBrowserToolbar.cs:595-652`)。 |
| `EditorTextPrompt` モーダル Rename | **置換候補** | `RenameOverlay` インライン編集に置換すべき (`ProjectBrowserAssetOperations.cs:38`)。 |
| `pendingDragGuids` + PointerMove 抑制 | **TreeView 移行で不要化** | `CanStartDrag` フックで公式と同じ遅延起動が手に入る (`DragAndDropController.cs:125-166` 全廃)。 |

---

## 補足: コーディング規約上の主な観察

- **`Debug.Log` が本番コードに残存**: `DragAndDropController.cs:134, 170, 323` — Codex review 痕跡か。最終形では削除すべき。
- **`new HashSet<string>(this.entries.Select(...))` 等の LINQ + アロケーションが選択操作毎に発生** (`AssetView.cs:95, 1593, 1748-1754`)。リスト規模が大きいと GC ヒット。
- **`AssetView.cs` が 1945 行**で単一クラスが肥大。Tiles/List/Details のモード分離 + ColumnFactory の抽出推奨。
- **AssetTile を `BindTileRow` で都度 `new`** (`AssetView.cs:1244-1251`)。`ListView` の row recycling が無効化されている。
- `ContextMenuController.AddStandardItem` (`ContextMenuController.cs:199-211`) は `ExecuteMenuItem` のパスを試行的に呼ぶため、Unity バージョン差で警告が出る可能性がある。
