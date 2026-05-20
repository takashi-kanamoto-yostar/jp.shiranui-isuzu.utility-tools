# Unity 公式 ProjectBrowser 実装ノート

調査対象 (すべて `H:\Unity Projects\UnitySource\` 配下)。本ノートでは下記の別名で参照する:

- PB : `Editor/Mono/ProjectBrowser/ProjectBrowser.cs`
- PBC1 : `Editor/Mono/ProjectBrowser/ProjectBrowserColumnOne.cs`
- PBPop : `Editor/Mono/ProjectBrowser/ProjectBrowserPopups.cs`
- ATDS : `Editor/Mono/GUI/TreeView/AssetsTreeViewDataSource.cs`
- ATG : `Editor/Mono/GUI/TreeView/AssetsTreeViewGUI.cs`
- ATDrag : `Editor/Mono/GUI/TreeView/AssetOrGameObjectTreeViewDragging.cs`
- OLA : `Editor/Mono/ObjectListArea.cs` (補助。リスト/グリッド側の実体)
- TVC : `Editor/Mono/GUI/TreeView/TreeViewController.cs` (補助。クリック/キー解釈の本体)

---

## 1. 選択ロジック

### 1.1 ViewMode 定義と分岐
- `enum ViewMode { OneColumn, TwoColumns }`、初期値 `TwoColumns` (PB:59-63, PB:121)。
- `SetViewMode` で切替時、`EndRenaming` → `InitViewMode` → `FrameObjectPrivate(Selection.activeInstanceID, ...)` で旧選択を新ビューにフレーム (PB:818-831)。
- 切替時のキーボードフォーカスは
  - 1列で検索中: `m_TreeViewKeyboardControlID` を解放し `m_ListKeyboardControlID` を奪取 (PB:2041-2043)。
  - 1列で非検索: 逆方向に奪取 (PB:2047-2049)。
  - 2列: 常に `m_FolderTree` と `m_ListArea` が独立に keyboardControl を持つ。OnGUI の末尾で `useTreeViewSelectionInsteadOfMainSelection = (keyboardControl == m_TreeViewKeyboardControlID)` を更新 (PB:2092-2093)。これが Delete/Duplicate 系コマンドのターゲットを切り替える鍵。

### 1.2 一列モード (OneColumn)
- ツリーは `m_AssetTree` (PB:747-765)。データソースは `AssetsTreeViewDataSource`、GUI は `AssetsTreeViewGUI`、ドラッグは `AssetsTreeViewDragging`。
- クリック→選択は `TreeViewController.SelectionClick` (TVC:1292) → `data.GetNewSelection` (ATDS:68-110)。
- `AssetsTreeViewDataSource.GetNewSelection` は内部で `InternalEditorUtility.GetNewSelection(...)` を呼び、`selectedIDs / allIDs / lastClickedID / keepMultiSelection / useShiftAsActionKey / allowMultiselection` を渡してネイティブ側で Ctrl/Shift ロジックを解決する (ATDS:95-99)。
- 結果は `AssetTreeSelectionCallback` 経由で `Selection.SetSelectionWithActiveInstanceID(selectedTreeViewInstanceIDs, selectedTreeViewInstanceIDs[0])` (PB:1391)。
- 選択が空になったら `Selection.activeInstanceID = 0` (PB:1393)。
- `Selection` 側から差分が入ってきた場合 (`OnSelectionChange`) は `m_AssetTree.SetSelection(Selection.instanceIDs, revealAndFrameLast)`、`revealAndFrameLast` は `!isLocked && CanFrameAsset(lastID) && Selection.instanceIDs.Length<=1` (PB:1296-1303)。

### 1.3 二列モード (TwoColumns)
- 左: `m_FolderTree` (`ProjectBrowserColumnOneTreeViewDataSource`)、右: `m_ListArea` (`ObjectListArea`)。
- フォルダ選択 → `FolderTreeSelectionCallback` → `SetFoldersInSearchFilter` → `FolderTreeSelectionChanged(true)` → `InitListArea` (PB:1480-1521, 1588-1594)。
- 右ペインで項目クリック → `ListAreaItemSelectedCallback`:
  1. `Selection.instanceIDs = m_ListArea.GetSelection()` (PB:1226)
  2. `m_InternalSelectionChange = true` をセットして `OnSelectionChange` の二重フレームを防止 (PB:1228, 1306)
  3. ダブルクリックなら `OpenListAreaSelection()` (PB:1249-1250)
- 右ペインの「最後にクリックした ID」は `ObjectListAreaState.m_LastClickedInstanceID` (OLA:18)。`SetSelectedAssetByIdx` (OLA:908) と `InitSelection` (OLA:660-669) で更新される。`InitSelection` は「現在の最後クリックが選択に含まれていなければ、選択末尾の ID を `m_LastClickedInstanceID` に置く」「選択が空なら 0」というルール。
- TreeView 側の「直近クリック ID」は `TreeViewState<T>.lastClickedID` (TVC:31)。`SelectionByKey` (TVC:1286-1290) と `SelectionClick` (TVC:1292-1295) → `NewSelectionFromUserInteraction` で `state.lastClickedID = itemID` をセット (TVC:1300)。

### 1.4 Shift / Ctrl の解釈
- `TreeViewController` レベルでクリック種類を判定:
  - 通常クリック : `SelectionClick(item, keepMultiSelection: false)` (TVC:435)
  - 矢印キー    : `SelectionByKey` → `GetNewSelection(item, false, useShiftAsActionKey: true)` (TVC:1288)
  - 右クリック (button==1) : `SelectionClick(item, keepMultiSelection: true)` (TVC:449-450) → 既存選択を保持してターゲットだけ追加。
- 実際の Shift = 範囲、Ctrl/Cmd = トグル、の判定はネイティブ `InternalEditorUtility.GetNewSelection` 内 (ATDS:99 でこの API に丸投げ)。自作する場合は modifier から下記の擬似コードで再現可能:
  1. `Shift` のみ → `lastClickedID` から `clickedID` までの可視範囲を選択にユニオン。
  2. `Ctrl/Cmd` のみ → クリック ID が選択にあれば外す、無ければ加える。`lastClickedID` も更新。
  3. 修飾なし + `keepMultiSelection=false` → クリック ID 単体に置換。
  4. `keepMultiSelection=true` (右クリック) + クリック ID が既に選択中 → そのまま、未選択 → 単体置換。
- 矢印キーは `useShiftAsActionKey=true` で呼ばれる (TVC:1288) ため、Shift+↑↓ で範囲拡張、Ctrl+↑↓ ではフォーカスのみ動かす、といった挙動になる。

### 1.5 直近クリック ID の更新タイミング
- TreeView: `NewSelectionFromUserInteraction` の最後で `state.lastClickedID = itemID` (TVC:1300)。
- ObjectListArea: ナビゲーション (`SetSelectedAssetByIdx`) と外部からの `InitSelection` 後にだけ書き換え (OLA:660-669, OLA:908)。Shift 範囲拡張中は pivot を維持する。
- `OnSelectionChange` 経由で外から `Selection.instanceIDs` が変わったとき、ListArea 側は `InitSelection(Selection.instanceIDs)` で同期。最後クリックは「選択末尾」をデフォルトにする (OLA:664)。

### 1.6 Selection と TreeView/ListArea の同期
- 1列: TreeView 内の選択ハンドラがそのまま `Selection.SetSelectionWithActiveInstanceID(...)` で同期 (PB:1391)。`Selection.instanceIDs != treeViewSelection` の場合は TreeView 側を再セット (PB:1397-1398)。
- 2列: `ListAreaItemSelectedCallback` で `Selection.instanceIDs = ...` を直接設定 (PB:1226)。逆方向 (`OnSelectionChange`) では `m_InternalSelectionChange` でループ防止 (PB:1306)。
- 「フォルダ tree」のキー操作で右ペインの選択を巻き込まないために、Delete/Duplicate 等のコマンドルーティングは `useTreeViewSelectionInsteadOfMainSelection` (PB:2093) で分岐し、`GetTreeViewFolderSelection` (PB:2970-2983) が `m_FolderTree.GetSelection()` を返すか `k_EmptySelection` を返すかを切り替える。

---

## 2. ショートカット

### 2.1 ListArea (右ペイン / 1列検索中) — `ListAreaKeyboardCallback`
PB:1038-1088。
- `Return / KeypadEnter` :
  - Win: `OpenListAreaSelection()` で `AssetDatabase.OpenAsset(id)` (PB:1052-1055, 1136-1143)
  - macOS: `m_ListArea.BeginRename(0f)` (PB:1046-1050)
- `DownArrow` + `Event.current.command` (macOS) : `OpenListAreaSelection()` (PB:1058-1063)
- `UpArrow` + `command` + 2列モード : `ShowParentFolderOfCurrentlySelected()` で親フォルダへ移動 (PB:1065-1070, 1090-1106)
- `Backspace` + 非OSX + 2列 : 親フォルダへ移動 (PB:1072-1077)
- `F2` (非OSX) : `m_ListArea.BeginRename(0f)` (PB:1079-1085)

### 2.2 AssetTree (1列) — `AssetTreeKeyboardInputCallback`
PB:1360-1384。
- `Return / KeypadEnter` (Win): `OpenAssetSelection(Selection.instanceIDs)` (PB:1366-1373)
- `DownArrow + command` (macOS) : `OpenAssetSelection(...)` (PB:1375-1381)

### 2.3 TreeViewController レベルの共通キー (1列&フォルダツリー)
TVC:1140-1234。これは ProjectBrowser 側を経由せず TreeView が直接解釈:
- `LeftArrow` : 折りたたみ (`ChangeFolding(selected, false)`)
- `RightArrow` : 展開 (`ChangeFolding(selected, true)`)
- `UpArrow / DownArrow` : `OffsetSelection(±1)` (Shift と組み合わせると `SelectionByKey` 内の `useShiftAsActionKey=true` が効いて範囲拡張)
- `Home / End` : 先頭/末尾 (`OffsetSelection(±1000000)`)
- `PageUp / PageDown` : `gui.GetNumRowsOnPageUpDown` ぶん移動
- `Return / KeypadEnter` (macOS のみ) : `BeginNameEditing(0f)` (TVC:1213-1218)
- `F2` (非macOS) : `BeginNameEditing(0f)` (TVC:1220-1224)
- `LeftArrow/RightArrow` の depth==0 fast collapse/expand : 親に向けて選択を移動 (TVC:1031-1072)

### 2.4 検索ボックス (`SearchField`)
PB:2449-2495。
- 検索ボックスにフォーカス中の `DownArrow / UpArrow` : リスト未表示なら `m_ListArea.SelectFirst()`、`keyboardControl = m_ListKeyboardControlID` に遷移 (PB:2466-2473)。
- `Esc` : `HandleCommandEvents` 側で `AssetClipboardUtility.CancelCut()` を呼びつつクリア (PB:1870-1875)。フィールド自身の Esc クリアは `EditorGUI.ToolbarSearchField` の標準動作。
- Enter ではフォームを送らず、`m_SearchFieldText` 更新は `EditorApplication.CallDelayed(UpdateSearchDelayed, searchUpdateDelaySeconds)` でデバウンス (PB:2490-2491, `searchUpdateDelaySeconds = SearchUtils.debounceThresholdMs / 1000f`)。

### 2.5 EventCommand 経由のショートカット
キーバインドは Unity Shortcut Manager (Edit/Duplicate/Delete/...) が `EventCommandNames.*` に変換して送り込む。`HandleCommandEvents` (PB:1803-1914) と `HandleCommandEventsForTreeView` (PB:1691-1799) が処理。
- `EventCommandNames.Cut` (Ctrl/Cmd+X) : `AssetClipboardUtility.CutCopySelectedAssets(Cut)` + `Repaint` (PB:1853-1858)。Cut 中のアセットは `GetAssetItemColor` で半透明 (PB:29-31)。
- `EventCommandNames.Copy` (Ctrl/Cmd+C) : `AssetClipboardUtility.CutCopySelectedAssets(Copy)` (PB:1859-1863)
- `EventCommandNames.Paste` (Ctrl/Cmd+V) : `AssetClipboardUtility.PasteSelectedAssets(isTwoColumn)` (PB:1864-1869)
- `EventCommandNames.Duplicate` (Ctrl/Cmd+D) : `AssetClipboardUtility.DuplicateSelectedAssets()` (PB:1838-1851)。Validate 段では選択にアセットがあれば `evt.Use()` だけする。
- `EventCommandNames.Delete` (Shift+Delete) / `SoftDelete` (Delete) : `DeleteSelectedAssets(askIfSure: cmd==SoftDelete)` (PB:1826-1837, 3021-3039)。Soft では確認ダイアログ後 `Focus()` で復帰。
- `EventCommandNames.SelectAll` (Ctrl/Cmd+A) : 1列 + 検索中なら `m_ListArea.SelectAll`、それ以外 1列なら `m_AssetTree.GetRowIDs()` を全選択、2列なら `m_ListArea.SelectAll` (PB:1890-1894, 1916-1939)。
- `EventCommandNames.FrameSelected` (F) : `FrameObjectPrivate(Selection.activeInstanceID, true, false)` (PB:1897-1906)。Hierarchy へのフレームではなく **ProjectBrowser 内で選択をフレーム**。
- `EventCommandNames.Find` (Ctrl/Cmd+F) : `m_FocusSearchField = true` (PB:1907-1912) → 次の OnGUI で検索ボックスにフォーカス。
- `FocusProjectWindowCommand` (= `"FocusProjectWindow"`) : `FrameObjectPrivate(Selection.activeInstanceID, true, false)` + `Focus()` (PB:1876-1888)。
- `Esc` : Cut のキャンセル + Repaint (PB:1870-1875)。
- フォルダツリーがキーボードフォーカスを持つ場合のみ `HandleCommandEventsForTreeView` が先に Delete/Duplicate/Cut/Copy/Paste を消費し、SavedFilter ならフィルタ削除に振替える (PB:1722-1797)。

### 2.6 不可視/Immutable 保護
- `ShouldDiscardCommandsEventsForImmutablePackages` (PB:1663-1681): immutable パッケージや Packages ルートに対する Cut/Paste/Delete/SoftDelete/Duplicate/Esc をブロックし `Invalid Operation` ダイアログを表示。
- `ShouldDiscardCommandsEventsForRootFolders` (PB:1683-1689): ルートフォルダの Delete を弾く。

---

## 3. UI / 描画

### 3.1 レイアウト全体 (`CalculateRects`)
PB:1948-1967。
- 1列: `m_ListAreaRect = (0, toolbar+listHeader, w, h - toolbar - listHeader - bottomBar)`、`m_TreeViewRect = (0, toolbar, w, h - toolbar - bottomBar)`。
- 2列: 左 `m_DirectoriesAreaWidth` で `HandleHorizontalSplitter` (PB:2321-2332, `k_ResizerWidth=5`)、最小値 `minDirectoriesAreaWidth=50, minAssetsAreaWidth=50`。
- ヘッダ高さ `GetListHeaderHeight()` は検索状態で `0` か `k_ToolbarHeight`。

### 3.2 検索結果 / 検索チップ
- `SearchAreaBar` (PB:2626-2646): 「Search:」ラベル + `ExposablePopupMenu` で `All / In Packages / In Assets / Selected folder` のラジオ。`InitSearchMenu` (PB:616-662) で `ExposablePopupMenu.ItemData` を再構築。`Selected folder` は選択フォルダ無しなら disabled (PB:635)。
- `BreadCrumbBar` (PB:2648-2763): 検索していないときの 2 列モードで表示。`m_BreadCrumbs` は `(GUIContent, fullPath)` のリスト (PB:186-187, PB:2700-2713)。Packages のときは `Packages/<displayName>/...` に正規化。各セパレータ (`s_Styles.separator = "ArrowNavigationRight"`) の `DropdownButton` で同階層のサブフォルダ一覧 (`BreadCrumbListMenu.Show`, PB:3167-3224) を出す。

### 3.3 ボトムバー / Zoom スライダ (`BottomBar`)
PB:2765-2799。
- `showIconSizeSlider = (m_ViewMode == TwoColumns) || m_SearchFilter.IsSearching()` — 1列の非検索時にはスライダ非表示。
- `IconSizeSlider` (PB:2615-2624): `GUI.HorizontalSlider(rect, gridSize, minGridSize, maxGridSize)`。
- `ObjectListArea` 側の閾値:
  - `kListLineHeight = 16` (OLA:119): これと等しい `gridSize` のとき List モード (OLA:1108-1114)。
  - `m_MinGridSize=16, m_MinIconSize=32, m_MaxGridSize=96` (OLA:122-124)。
  - `Reflow` (OLA:1116-1182) で List/Grid を切り替え、Grid のとき `itemSize = (gridSize, gridSize+14)`, `topMargin=10, leftMargin=10, verticalSpacing=15, minHorizontalSpacing=12` (OLA:1203-1213)。
- Ctrl/Cmd+ホイールでズーム: `HandleZoomScrolling` (OLA:672-687) — `gridSize += sign*7`、`m_MinIconSize` の壁で `m_MinGridSize` (List) へスナップ。

### 3.4 選択時の枠とラベル色
- ListArea: 選択枠は `ObjectListArea` 内 `Styles` (このノートでは省略、`s_Styles.resultsLabel` 等で `EditorStyles` のセレクトカラーをそのまま使う)。
- TreeView: `AssetsTreeViewGUI.DoItemGUI` (ATG:179-190) で `ProjectBrowser.GetAssetItemColor(item.id)` を `GUI.color` に掛ける。これにより Cut 中 / Safe モードで未インポート資産はアルファ 0.5 (`kFadedOutAssetsColor = (1,1,1,0.5)`, PB:27, PB:31) になる。RootItem は `useBoldFont=true`。
- 検索結果ハイライト枠 (青枠) は `ObjectListArea` 内で `Styles` 経由、Treeは標準の `selectionStyle`。

### 3.5 アイコン
- `AssetsTreeViewGUI.GetIconForItem` (ATG:149-177):
  1. Rename 中なら `CreateAssetUtility.icon`
  2. それ以外は `item.icon`
  3. null かつ `id != 0` なら `AssetDatabase.GetCachedIcon(path)`
  4. フォルダなら空フォルダで `emptyFolderTexture`、展開中なら `openFolderTexture`、それ以外は通常フォルダ。
- `s_OpenFolderIcon / s_EmptyFolderIcon` は `ScalableGUIContent` (ATG:26-27) で DPI スケーリング。
- ColumnOne 側はさらに `Favorites Icon / FolderFavorite Icon / Search Icon` を SavedFilter 用に上書き (PBC1:34-36, 111-138)。
- VCS が有効なら `iconLeftPadding/iconRightPadding = k_IconOverlayPadding(7)` を確保し、`OnIconOverlayGUI` で VCS バッジを描く (ATG:68-73, 192-237)。`postAssetIconDrawCallback` / `postAssetLabelDrawCallback` でユーザフックも可能 (ATG:47-51)。

### 3.6 サムネイル非同期 (`AssetPreview`)
- `ObjectListArea.Reflow` で thumbnail モードのとき `AssetPreview.SetPreviewTextureCacheSize(maxVisibleItems*2 + 30, GetAssetPreviewManagerID())` (OLA:1181)。各 ListArea ごとに独立した `previewManagerID` を持つ。
- `OnDestroy` で `AssetPreview.DeletePreviewTextureManagerByID` (OLA:477-480)。
- 個別アイコンは `AssetPreview.GetAssetPreview(instanceID)` が IsLoadingAssetPreview を経て async 取得 (本体は OLA 内のアイテム描画部 — 本ノートでは詳細省略)。サムネイル取得後の repaint は `m_RepaintWantedCallback` 経由。
- `OnInspectorUpdate` (PB:1596-1600) で `ObjectListArea.OnInspectorUpdate` を呼び、ロード完了済みプレビューがあれば再描画する。

### 3.7 ヘッダ ツールバー
`TopToolbar` (PB:2235-2262):
- 左から `CreateDropdown (+)` (PB:2379-2390) … `Assets/Create` を `EditorUtility.DisplayPopupMenu` で表示。
- 右側に `SearchField`、`TypeDropDown`、`AssetLabelsDropDown`、`LogTypeDropDown`、2列モード時のみ `ButtonSaveFilter` (★)、`ToggleHiddenPackagesVisibility` (隠しパッケージカウント) を並べる。
- 各 Dropdown は `PopupWindow.Show(rect, new PopupList(inputData))`。`PopupList` (PBPop) はカスタムテキスト入力 + 自動補完 (`m_AllowCustom`, `m_EnableAutoCompletion`)、複数選択チェック (`m_PartiallySelected`)、最大件数 (`m_MaxCount`)、アルファベット並べ替え (`m_SortAlphabetically`) をオプションでサポート。Type は `m_MaxCount=0`, Labels は `m_MaxCount=15, m_AllowCustom=true, m_SortAlphabetically=true` (PB:937-989)。

---

## 4. ドラッグ&ドロップ

### 4.1 ドラッグ開始 (AssetsTreeViewDragging)
ATDrag:20-54。
- `CanStartDrag`: ドラッグ対象内に「ルートかつ非 immutable パッケージのフォルダ」がある場合のみ拒否 (ATDrag:27-38)。
- `StartDrag`: `DragAndDrop.PrepareStartDrag()` → `DragAndDrop.objectReferences = ProjectWindowUtil.GetDragAndDropObjects(...)` → `DragAndDrop.paths = ProjectWindowUtil.GetDragAndDropPaths(...)`。1 つなら `ObjectNames.GetDragAndDropTitle`、複数なら `"<Multiple>"`。

### 4.2 ドロップ判定 (AssetsTreeViewDragging.DoDrag)
ATDrag:56-60。
- `parentItem?.id` をドロップターゲットの instanceID として `DragAndDrop.DropOnProjectBrowserWindow(dragToInstanceId, path, perform)` に丸投げ。Move/Copy/Reject 判定はネイティブ側で:
  - 同じプロジェクト内の自前アセットのドラッグ → 既定 Move
  - 外部 (FBX, png, …) からのドロップ → コピー & インポート (Texture → デフォルトインスペクタで Material 生成可能)
  - immutable パッケージへのドロップ → Reject
- `DragAndDropVisualMode.Copy` を希望する場合は Editor 側で Alt 等の修飾を判定するのではなく、`DropOnProjectBrowserWindow` に委ねている。

### 4.3 ColumnOne (フォルダツリー) の特殊処理
PBC1:478-562 (`ProjectBrowserColumnOneTreeViewDragging`)。
- SavedFilter ルートはドラッグ禁止 (PBC1:484-491)。
- SavedFilter 同士は `SavedSearchFilters.CanMoveSavedFilter / MoveSavedFilter` で並べ替え (PBC1:504-518)。
- 「フォルダを SavedFilter 領域にドロップ」→ そのフォルダパスを `SearchFilter.folders=[path]` の Saved Search として保存 (`SavedSearchFilters.AddSavedFilterAfterInstanceID`, PBC1:540-555)。
- それ以外は `base.DoDrag` (= `AssetsTreeViewDragging`) に委譲し、通常のフォルダ移動になる。

### 4.4 ListArea/TreeView 外への確定処理
- `AssetTreeDragEnded` (PB:2214-2226): 自分のツリー由来のドラッグなら結果の `draggedInstanceIds` を選択し直し、`NotifyListenersThatSelectionChanged` でリッスナ通知。外部 (Hierarchy → Project) ドラッグの場合は選択を変更しない (case 628939 対策コメントあり)。
- `FolderTreeDragEnded` (PB:2228-2232): 何もしない。フォルダドラッグ中の選択切替を防ぐ。

---

## 5. ナビゲーション

### 5.1 Breadcrumb
- `BreadCrumbBar` (PB:2648-2763) は 2列モードかつ非検索時のみ。`m_BreadCrumbs` は `(GUIContent, fullPath)` のリストで、`m_SearchFilter.folders[0]` をルートから分割して構築 (PB:2665-2720)。
- Packages 配下の場合、先頭を `Packages` → `<displayName>` → 以降の相対パスに再構成 (PB:2676-2697)。
- 各セグメントクリックで `ShowFolderContents(GetFolderInstanceID(folderPath), false)` (PB:2741)。
- セパレータ `ArrowNavigationRight` の `DropdownButton` で同階層のサブフォルダメニュー (`BreadCrumbListMenu.Show`, PB:3167-3224)。Packages ルートのときは可視パッケージ一覧 (`PackageManagerUtilityInternal.GetAllVisiblePackages`)。
- 複数フォルダ選択中は `"Showing multiple folders..."` ラベル (PB:2759-2762)。

### 5.2 Back / Forward 履歴
- **Unity 公式 ProjectBrowser には Back/Forward 履歴は実装されていない。** `ProjectBrowser.cs` 全体で `history / forward / back / Navigate` といったキーワードは存在しない (Grep 結果なし)。
- 「親に戻る」の操作は `KeyCode.Backspace` (Win) / `Cmd+Up` (macOS) → `ShowParentFolderOfCurrentlySelected()` (PB:1090-1106) のみ。これは Tree 選択を 1 段上に上げ、`SetFolderSelection(parent)` + `m_ListArea.Frame(item.id, true, false)` で右ペインに元の子アイテムをフレーム表示する実装。
- 自前 ProjectBrowser の `NavigationHistory.cs` は Unity 公式に対する **拡張要素** であり、公式相当を目指すならこのままにするか、Backspace と組み合わせるかを設計判断する必要がある。

### 5.3 フォルダ展開状態の保存
- TreeView の expandedIDs は `TreeViewStateWithAssetUtility.expandedIDs` で、`Awake` で `InternalEditorUtility.expandedProjectWindowItems` から復元 (PB:336-353)。
- `LazyTreeViewDataSource.OnExpandedStateChanged` 系で `InternalEditorUtility.expandedProjectWindowItems = expandedIDs.ToArray()` を書き戻し (ATDS:380-386, PBC1:408-411)。
- ColumnOne の **可視ルート (Assets / Packages / Favorites)** の展開状態だけは `EditorPrefs.SetBool("ProjectBrowser" + displayName, expand)` でグローバル永続化 (PBC1:289-292, 413-419)。
- `FetchData` 時、展開フラグが立っていてもサブフォルダが消えていたら自動で `SetExpanded(folderItem, false)` で訂正 (PBC1:380-384)。

### 5.4 フォルダフレーミング
- `FrameObject` (PB:2869-2912): 公開 API。`CanFrameAsset` でフレーム可能か判定、ダメなら `LoadMainAssetAtPath` で main asset に置換 (PB:2873-2890)。`isLocked` の場合は `m_LockTracker.PingIcon()` で「ロック中」だけ視覚的に通知。
- `FrameObjectPrivate` (PB:2914-2936): `ClearSearch()` → ViewMode に応じて `FrameObjectInTwoColumnMode` または `m_AssetTree.Frame(id, frame, ping)`。
- `FrameObjectInTwoColumnMode` (PB:2938-2966): `containingFolder` を求めて `m_FolderTree.Frame(folderInstanceID, frame, ping)` → `ShowFolderContents(folderInstanceID, true)` → `m_ListArea.Frame(instanceID, frame, ping)`。

### 5.5 折りたたみ/展開 操作系
- TVC:1140-1234 (再掲): 左右矢印で `ChangeFolding`、ChildlessなRow の上で押すと `HandleFastCollapse/HandleFastExpand` が「親へ」「次の親へ」選択を移動する (UE の Outliner と同じ感覚)。
- 右クリックメニューの「Reveal in Finder」「Show in Explorer」は外部メニューで実装 (本ノート対象外)。

---

## 6. Isuzu ProjectBrowser で再現すべき仕様 (summary)

下記は「Unity 公式と挙動を合わせるために再現すべき項目」を優先度の高い順に列挙する。**は最重要、★は推奨。

1. ★ **ViewMode を `OneColumn / TwoColumns` の 2 つに統一**し、設定 (Window メニュー) で切替。切替時は `EndRenaming` → `FrameObject(Selection.activeInstanceID)` をかけて旧選択を新ビューに復元する (PB:818-831)。
2. ★★ **直近クリック ID を `lastClickedInstanceID` として TreeView と ListArea で分離管理**。Shift 範囲選択の pivot に使い、`Selection.instanceIDs` で再同期するときは「選択末尾」をデフォルト pivot にする (OLA:660-669)。
3. ★★ **Shift = 範囲拡張 / Ctrl(Cmd) = トグル / 単独 = 置換 / 右クリック = `keepMultiSelection=true` での確保**を `InternalEditorUtility.GetNewSelection` 互換のルールで実装する (ATDS:68-110, TVC:415-450, TVC:1271-1295)。矢印キーは `useShiftAsActionKey=true` 相当で動かす。
4. ★ **Selection との双方向同期** : ListArea で確定したら `Selection.instanceIDs = ...`、外部からの `OnSelectionChange` では `m_InternalSelectionChange` フラグでループを防ぎ、必要なら `Frame` する (PB:1219-1251, 1284-1329)。
5. ★★ **コマンド系ショートカットを `EventCommandNames` 経由で処理** : `Cut/Copy/Paste/Duplicate/Delete/SoftDelete/SelectAll/FrameSelected/Find/FocusProjectWindow` の Validate/Execute を実装 (PB:1803-1914)。`FrameSelected` は Project 内でのフレーム、`Find` は検索ボックスへフォーカス。
6. ★ **F2 / Enter のリネーム** を OS で分岐 : 非OSX は `F2` で開始、`Return`/`Enter` で Open (Win) もしくは Rename (macOS)。`Cmd+Down` (macOS) / `Enter` (Win) を Open に統一 (PB:1042-1086, 1360-1384)。
7. ★ **親フォルダへ戻るキー** : Windows は `Backspace`、macOS は `Cmd+Up`。両方とも `ShowParentFolderOfCurrentlySelected` 相当 (PB:1065-1077)。
8. ★ **検索ボックス→リストへの遷移** : 検索フィールドにフォーカス中の `↑/↓` で `SelectFirst()` + `keyboardControl = listKeyboardControlID` (PB:2466-2473)。検索文字列はデバウンス更新 (PB:2490-2491)。`Ctrl/Cmd+F` で `m_FocusSearchField = true`。
9. ★★ **Zoom スライダ** を 2列モード または検索中だけ表示 (`showIconSizeSlider`)。`gridSize == kListLineHeight(=16)` なら List モード、それ以外は Grid モード。Grid セルは `(gridSize, gridSize+14)`、`m_MinGridSize=16, m_MinIconSize=32, m_MaxGridSize=96` (OLA:1108-1213)。
10. ★ **Ctrl/Cmd+ホイールでズーム** : `gridSize += sign*7`、`m_MinIconSize` を跨ぐ際は List ↔ 最小 Icon にスナップ (OLA:672-687)。
11. ★ **AssetPreview の非同期キャッシュ** : `AssetPreview.SetPreviewTextureCacheSize(visible*2 + 30, managerID)` を Reflow 時に設定し、`OnInspectorUpdate` で再描画 (OLA:1181, PB:1596-1600)。
12. ★ **Cut 中アセットの淡色化** : `GetAssetItemColor(instanceID)` で半透明 `(1,1,1,0.5)`。ListArea/TreeView 双方で適用 (PB:27-31, ATG:179-190)。
13. ★ **ドラッグ&ドロップは `DragAndDrop.DropOnProjectBrowserWindow` に委譲** : 自前で Move/Copy 判定をせず、`parentItem?.id` をターゲットにして Unity ネイティブの判定 (immutable 拒否含む) に任せる (ATDrag:56-60, PB:2214-2226)。
14. ★ **Breadcrumb** : 2列モードかつ非検索時のみ表示。Packages 配下は `Packages/<displayName>/...` に正規化。各セグメントクリックで `ShowFolderContents`、セパレータでサブフォルダ DropDown (PB:2648-2763, 3167-3224)。
15. ★ **`Selected folder` を含む検索範囲チップ** : `All / In Packages / In Assets / Selected folder` のラジオを `ExposablePopupMenu` で実装。`Selected folder` は選択フォルダ無しなら disabled (PB:616-662, 2626-2646)。
16. ★ **Type / Label / Log Type の PopupList** : Type は固定 19 種類のうち最初を選択済み、Label はユーザ自由入力可 + 最大 15 件 + アルファベット順、Log Type は Warnings/Errors の 2 種類 (PB:845-989, PBPop)。
17. ★ **フォルダ展開状態の永続化** : `InternalEditorUtility.expandedProjectWindowItems` に同期、可視ルート (Assets/Packages/Favorites) は `EditorPrefs.GetBool("ProjectBrowser" + displayName, true)` で永続 (PB:336-353, ATDS:380-386, PBC1:285-292, 408-419)。
18. ★ **空フォルダアイコン / 展開中アイコン** を `emptyFolderTexture / openFolderTexture` で差し替え (ATG:149-177, PBC1:111-138)。
19. ★ **immutable / Packages ルート / Assets ルートの保護** : Cut/Paste/Delete/Duplicate を `ShouldDiscardCommandsEventsForImmutablePackages` と `ShouldDiscardCommandsEventsForRootFolders` で弾く (PB:1663-1689)。
20. ★ **`FrameObject` を公開 API** として残し、Hierarchy/Inspector からの `EditorGUIUtility.PingObject` 相当が ProjectBrowser でも動く (PB:2869-2912)。`isLocked` の場合は `PingIcon()` だけ実行する。
21. **(オプション) Back/Forward 履歴は公式に無いカスタム機能。** 自前で持っていてもよいが、`Backspace` / `Cmd+Up` の親移動と衝突しないようキーは Alt+← / Alt+→ など別系統に割り当てる (`NavigationHistory.cs` 既存)。

---

参照箇所の `ファイル:行` は本ノート上部の別名表 (PB / PBC1 / PBPop / ATDS / ATG / ATDrag / OLA / TVC) を用いている。
