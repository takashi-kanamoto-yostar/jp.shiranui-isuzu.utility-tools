# Unity SceneHierarchy 細目機能リスト

公式 Unity 6.1 ソース (`H:\Unity Projects\UnitySource\Editor\Mono\`) と公式マニュアルから抽出した
Isuzu OriginalHierarchy 未実装 (または再確認すべき) 細目機能。参照は `ファイル名:行番号`。

調査対象主要ファイル:
- `SceneHierarchyWindow.cs` (406 行 / ウィンドウ層)
- `SceneHierarchy.cs` (2408 行 / 機能本体)
- `SceneHierarchySortingWindow.cs` (146 行 / カスタムソート UI)
- `GUI/TreeView/GameObjectTreeViewGUI.cs` (862 行 / 行描画)
- `GUI/TreeView/GameObjectTreeViewDataSource.cs` (718 行 / フィルタ/ソート)
- `GUI/TreeView/GameObjectTreeViewItem.cs` (67 行 / アイテム型)
- `GUI/TreeView/AssetOrGameObjectTreeViewDragging.cs` (465 行 / ドラッグ)
- `SceneVisibility/SceneVisibilityHierarchyGUI.cs` (294 行 / 可視/ピック列)
- `GUI/TreeView/SubSceneGUI.cs`
- `SceneHierarchyStageHandling.cs`

---

## 1. ソート (TransformSorting + SortingWindow)

### 1.1 HierarchySorting 抽象クラスと派生クラス
- `SceneHierarchyWindow.cs:390-405` で 2 つのソート方式を定義。
  - `TransformSorting` (デフォルト): Transform child order。アイコン `"DefaultSorting"`、tooltip `"Transform Child Order"`。
  - `AlphabeticalSorting`: アルファベット順。アイコン `"AlphabeticalSorting"`、tooltip `"Alphabetical Order"`。
- アイコンは `ScalableGUIContent` でズーム対応 (`SceneHierarchyWindow.cs:397, 403`)。
- ベースクラスは `internal abstract class HierarchySorting` (`SceneHierarchyWindow.cs:390-393`)。
- ソート結果はデータソース側で適用 (`GameObjectTreeViewDataSource.cs:235` `property.alphaSorted = IsUsingAlphaSort()`、`HierarchyProperty` 内部でソート)。

### 1.2 ソート切替 UI
- ツールバー右側にドロップダウン (`SceneHierarchyWindow.cs:207-210`)。
- `hasSortMethods` が true (=2 種以上登録) のときのみ表示 (`SceneHierarchy.cs:186`)。
- ドロップダウン本体は `SceneHierarchySortingWindow` (`SceneHierarchySortingWindow.cs:7-145`):
  - `ShowAsDropDown` でポップアップ。
  - 50 ms 以内の再オープンを抑止する `s_LastClosedTime` (`SceneHierarchySortingWindow.cs:69-70`)。
  - 名前順にソートしたトグル一覧。スタイル `"MenuToggleItem"`。
  - 選択時 `OnSelectCallback` を呼び即閉じる (`SceneHierarchySortingWindow.cs:135-143`)。

### 1.3 Alphabetical ソートのプレファレンス連動
- Preferences > General の `Enable Alphanumeric Sorting` で有効化 (`PreferencesSettingsProviders.cs:209, 650-651, 1253`)。
- EditorPrefs キー `"AllowAlphaNumericHierarchy"` (`SceneHierarchy.cs:381, 550, 1253`)。
- 切替時に `EditorApplication.dirtyHierarchySorting` がトリガー → `DirtySortingMethods()` で全ウィンドウ更新 (`SceneHierarchy.cs:379-385, 543`)。
- 自動テスト時は `InternalEditorUtility.isHumanControllingUs == false` で常に Alphabetical を登録 (`SceneHierarchy.cs:336, 550`)。

### 1.4 ソートクラス追加用フック (Public API)
- `SceneHierarchyHooks` 経由でユーザ定義 HierarchySorting を追加可能 (確認されている公式拡張ポイント)。

### 1.5 重いソート方式への警告
- `Styles.fetchWarning` = `console.warnicon.sml` + tooltip "The current sorting method is taking a lot of time. Consider using 'Transform Sort' in playmode for better performance." (`SceneHierarchy.cs:33-39`)。
  - PlayMode 中に CustomSorting で遅いときの警告アイコン。

---

## 2. Tag/Layer 表示オプション

- 公式 Unity 6.x の SceneHierarchy 本体には **行ごとの Tag/Layer 表示オプションは存在しない** (デフォルト UI は GameObject 名 + Prefab/Override/Picking/Visibility のみ)。
- 拡張は `EditorApplication.hierarchyWindowItemOnGUI` (`GameObjectTreeViewGUI.cs:427-438`) を通じて行うのが Unity 標準のやり方。Tag/Layer 表示はこの拡張ポイントで自前実装する想定 (Unity 純正機能には含まれていない)。
- 行の右端は Prefab Mode の `>` ボタン用に固定で予約され、`hierarchyWindowItemOnGUI` の rect はその分削られる (`GameObjectTreeViewGUI.cs:431-437`)。
  - `rect.xMax -= rightArrow.fixedWidth + rightArrow.margin.horizontal`

---

## 3. GameObject 有効トグル

### 3.1 Unity 公式 Hierarchy には行頭の「有効/無効チェックボックス」は **存在しない**
- 確認: `GameObjectTreeViewGUI.cs` 全文に GameObject.activeSelf 制御用の Toggle 描画は無い。
- 代わりに「非アクティブ GameObject の行をグレー描画」する仕組みのみ (色は `colorCode >= 4` で disabled スタイルへ切替: `GameObjectTreeViewGUI.cs:725-746`)。
- disabled スタイル:
  - `GameObjectStyles.disabledLabel` (`"PR DisabledLabel"`)
  - `GameObjectStyles.disabledPrefabLabel` (`"PR DisabledPrefabLabel"`)
  - `GameObjectStyles.disabledBrokenPrefabLabel` (`"PR DisabledBrokenPrefabLabel"`)
  - (`GameObjectTreeViewGUI.cs:32-36`)

### 3.2 colorCode の意味
- `colorCode & 3` で 4 種の objectColorType:
  - `0 = Normal`, `1 = Prefab`, `2 = BrokenPrefab` (`GameObjectTreeViewGUI.cs:22-28`)。
- `colorCode >= 4` (bit 2) で renderDisabled。
- `colorCode` は ネイティブ `HierarchyProperty.colorCode` から供給 (`HierarchyProperty.bindings.cs:147`)。

### 3.3 「有効トグル」は左の SceneVisibility (目アイコン) と別概念
- SceneVisibility は Editor 専用の「シーンビューでの可視性」のみ。GameObject.activeSelf には影響しない。
- 公式 Hierarchy では activeSelf の直接トグル UI は提供されていない (拡張アセットでよく追加される機能)。

---

## 4. Set as Default Parent (Unity 6)

### 4.1 機能
- `SceneHierarchy.cs:1860-1865` で Shortcut 定義: `[Shortcut("Hierarchy View/Set as Default Parent")]`。
- ラベル: `"Set as Default Parent"` / `"Clear Default Parent"` (`SceneHierarchy.cs:44-45`)。
- 右クリックメニュー: `SceneHierarchy.cs:1387-1401` で動的に Set/Clear を切替。
  - 選択無し or DummyPrefabStageRoot or 既に PrefabStage の Root の場合は Disabled。
  - 既に DefaultParent でかつ ActiveScene 内のオブジェクトなら "Clear" 表示。
  - それ以外は "Set" 表示。

### 4.2 永続化
- `SessionState` の `"DefaultParentObject-{sceneGUID}"` キーに instanceID を保存 (`SceneHierarchy.cs:1855-1875`)。
- Undo 対応: `InternalEditorUtility.RegisterSetDefaultParentObjectUndo` (`SceneHierarchy.cs:1950, 1974`)。

### 4.3 強調表示
- ActiveScene の Default Parent 行のラベルが `lineBoldStyle` (Bold) に切り替わる (`GameObjectTreeViewGUI.cs:748-752`)。
- `s_ActiveParentObjectPerSceneGUID` (Dictionary) で sceneGUID -> instanceID をキャッシュ (`GameObjectTreeViewGUI.cs:70-77`)。
- PrefabStage 中はそのスコープ内の DefaultParent を強調 (`GameObjectTreeViewGUI.cs:749`)。

### 4.4 整合性チェック
- シーン間でオブジェクトが移動した場合に Default Parent を自動クリア (`GameObjectTreeViewGUI.cs:91-110`)。
  - `RemoveInvalidActiveParentObjects()` は Drag 完了後 (`SceneHierarchy.cs:736`) で呼ばれる。

### 4.5 ActiveScene 連動
- DefaultParent を Set すると対象 GameObject の所属シーンが ActiveScene に切替 (`SceneHierarchy.cs:1951-1952`)。
- ActiveScene 切替後の Set トグル挙動が特殊 (`SceneHierarchy.cs:1929-1933`):
  - 非 ActiveScene の DefaultParent をトグルすると、ActiveScene 切替のみ行い DefaultParent はそのまま維持。

### 4.6 青背景強調 (オーバーライドマージン)
- Prefab Override マージン (青/橙バー) は `HandlePrefabInstanceOverrideStatus` (`GameObjectTreeViewGUI.cs:440-454`):
  - `HasPrefabInstanceNonDefaultOverridesOrUnusedOverrides_CachedForUI` が true の行の左端 2 px に
  - 選択中 `EditorGUI.k_OverrideMarginColorSelected` / 非選択 `EditorGUI.k_OverrideMarginColor` を描画。
  - rect は `rect.x + utilityBarWidth, rect.y + 1, 2, rect.height - 2`。

---

## 5. Multi-scene + Scene ヘッダ

### 5.1 Scene ヘッダ表示
- `IsSceneHeaderInHierarchyWindow(scene)` = `scene.IsValid()` (`SceneHierarchy.cs:669-672`)。
- ヘッダ背景スタイル `"SceneTopBarBg"` (`GameObjectTreeViewGUI.cs:38-39`)。
- ヘッダアイコン `"SceneAsset Icon"` (`GameObjectTreeViewGUI.cs:46-47`)。
- ActiveScene の名前は **Bold** (`GameObjectTreeViewGUI.cs:232, 419-421`)。
- 未保存変更があるシーン名末尾に `*` (`GameObjectTreeViewGUI.cs:695-696`)。
- ロード状態に応じてサフィックス追加 (`GameObjectTreeViewGUI.cs:698-709`):
  - `NotLoaded` → " (not loaded)"
  - `Loading` → " (is loading)"
  - `Unloading` → " (is unloading)"
- 未ロードシーンは `EditorGUI.DisabledScope` で薄く描画 (`GameObjectTreeViewGUI.cs:712-715`)。

### 5.2 Sticky Scene Header (スクロール時の固定)
- シーン数が 2 以上のとき、スクロールに追従する Sticky Header を上部に描画 (`GameObjectTreeViewGUI.cs:198-247`)。
- 最初の可視行が別シーンに移行する直前で位置調整 (`GameObjectTreeViewGUI.cs:222-224`)。
- macOS では context click を Sticky Header 専用にハンドル (`GameObjectTreeViewGUI.cs:249-271`)。
- 折りたたみボタン (foldout) も Sticky Header 上に描画 (`GameObjectTreeViewGUI.cs:273-290`)。
  - Alt+クリックで子孫まで一括展開 (`m_TreeView.ChangeExpandedState(item, newExpanded, Event.current.alt)` `GameObjectTreeViewGUI.cs:280`)。

### 5.3 Scene 右端のオプションボタン (歯車)
- `PaneOptions` スタイルの 3 ドットボタン (`GameObjectTreeViewGUI.cs:530-546`)。
- クリック領域は 24×rect.height (アイコン 16×16 より大きめ) (`GameObjectTreeViewGUI.cs:542-544`)。
- 押下時にシーンヘッダの context menu を表示 (`GameObjectTreeViewGUI.cs:508-512`)。

### 5.4 Scene 行右側の OnPostHeaderGUI 拡張
- 内部 delegate `OnPostHeaderGUI(Rect, scenePath)` (`GameObjectTreeViewGUI.cs:60-61`) でシーンヘッダ右側に追加 GUI を描画可能 (VCS 拡張等で使用)。

### 5.5 Scene Header コンテキストメニュー項目 (`SceneHierarchy.cs:1500-1622`)
- `Set Active Scene` (ロード済み + ActiveScene 化可能 + 複数シーン)
- `Save Scene` / `Save Scene As` (Sub Scene でないとき) / `Save All` (複数シーン)
  - PlayMode 中は基本 Disabled (Authoring Scene のみ可)
- `Unload Scene` / `Load Scene` (ロード状態で切替表示)
- `Remove Scene` (シーン全削除不可など条件あり)
- `Discard changes` (ダーティ + ファイル実在のとき)
- `Find In Project` (Scene Asset を Project Window で Ping)
- `Add New Scene` (Untitled Scene が無い & PlayMode 外)
- `Prefab/Remove Unused Overrides...`
- 末尾に Create GameObject 系一式 (Cube/Empty/etc.) を Scene ターゲットで追加

### 5.6 シーンの並べ替え
- シーンヘッダ自体をドラッグして Hierarchy 内で並び順を変更可能 (`AssetOrGameObjectTreeViewDragging.cs:367-463` `DoDragScenes`)。
- ProjectBrowser から SceneAsset をドラッグ → 該当位置に Additive ロード (Alt 押下で `AdditiveWithoutLoading`) (`AssetOrGameObjectTreeViewDragging.cs:408-412`)。

---

## 6. 静的フラグ / Missing Script アイコン

### 6.1 静的フラグ専用の表示は無い
- 公式 Hierarchy には `static` フラグ表示の専用 UI は **存在しない**。
- `EditorApplication.hierarchyWindowItemOnGUI` で自前描画する必要あり。

### 6.2 Missing Script の検出
- `GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(GameObject)` (`GameObjectUtility.bindings.cs:122`) で missing script 数を取得可能。
- 公式 Hierarchy 行描画では **missing script 警告アイコンは描画されない**。Inspector でのみ警告される。
- Prefab Asset の missing script 検出: `PrefabImporterEditor.m_PrefabsWithMissingScript` 等で扱われる。

### 6.3 オーバーレイアイコン
- `GameObjectTreeViewItem.overlayIcon` (`GameObjectTreeViewItem.cs:18`)。
- 設定箇所: `SetItemOverlayIcon` (`GameObjectTreeViewGUI.cs:597-638`)。
  - `PrefabUtility.IsAddedGameObjectOverride(go)` のとき `"PrefabOverlayAdded Icon"` を表示 (`GameObjectTreeViewGUI.cs:605-606`)。
- VCS 拡張用に asset path / Asset[] をキャッシュし、`Overlay.DrawHierarchyOverlay` でアイコン左に VCS バッジ (`GameObjectTreeViewGUI.cs:609-637, 772-796`)。

### 6.4 Cut 中のオブジェクト
- `CutBoard.IsGameObjectPartOfCutAndPaste` が true の行は α=0.5 で薄く描画 (`GameObjectTreeViewGUI.cs:762-765`)。

### 6.5 Prefab アイコン取得
- `PrefabUtility.GetIconForGameObject(go)` で Prefab 状態を加味したアイコン (`GameObjectTreeViewGUI.cs:573`)。
- SubScene Header は `sceneIcon` に差し替え (`GameObjectTreeViewGUI.cs:570-571`)。

---

## 7. Locked Inspector 追従

### 7.1 Hierarchy 側のロック機構
- `EditorGUIUtility.EditorLockTracker` を使用 (`SceneHierarchy.cs:100-106`)。
- ロックボタンは右上のタブ歯車エリアに描画 (`SceneHierarchyWindow.cs:268-271` → `SceneHierarchy.cs:2316-2319` `DoWindowLockButton`)。
- スタイル: `"IN LockButton"` (`SceneHierarchy.cs:41`)。
- ウィンドウメニューにも追加: `m_LockTracker.AddItemsToMenu(menu)` (`SceneHierarchy.cs:2269`)。

### 7.2 ロック中の Selection 同期挙動
- `SyncIfNeeded()` (`SceneHierarchy.cs:615-634`) でロック中はフレーミングをスキップ:
  - `bool frame = (!isLocked || m_FrameOnSelectionSync || userJustInteracted) && !m_RectSelectInProgress;`
  - ユーザが直前 (0.2 秒以内) に操作した場合は強制的にフレーミング (`m_LastUserInteractionTime`)。
- 新規 GameObject 作成時はロック中でも次回 sync で frame するフラグ (`m_FrameOnSelectionSync = true`) (`SceneHierarchy.cs:949`)。

### 7.3 アニメーションフレーミング
- ユーザ操作直後は animated framing (`SceneHierarchy.cs:629`)。

---

## 8. 空白クリックで選択解除

### 8.1 設定箇所
- `m_TreeView.deselectOnUnhandledMouseDown = true;` (`SceneHierarchy.cs:280`)。
- TreeViewController 側ロジック (`TreeViewController.cs:967`):
  - 行外マウスダウン (左ボタン) かつ selectedIDs.Count > 0 で選択クリア。
- ContextClickOutsideItems 内でも `Selection.activeInstanceID = 0` で明示クリア (`SceneHierarchy.cs:1669`):
  - 「空白で右クリックメニューから新規 GameObject を作ったとき、選択を継承せず最後のロード済みシーン直下に作る」ため。

---

## 9. オートスクロール

### 9.1 ドラッグ時の端スクロール
- TreeViewController に専用フラグ・速度設定は無く、IMGUI 標準の auto-scroll に依存 (確認: `dragScroll/MarginScroll/HandleAutoScroll` 等のキーワードは見つからない)。

### 9.2 Frame 時の表示位置
- `treeView.Frame(id, frame, ping, animatedFraming)` でターゲット行までスクロール (`SceneHierarchy.cs:2311`)。
- 親が折り畳まれている場合は `RevealItem` で祖先を一括展開 (`GameObjectTreeViewDataSource.cs:103-142`)。
- Sticky Header と重ならないよう、Frame 用 rect を 1 行分上に拡張 (`GameObjectTreeViewGUI.cs:319-335`)。

### 9.3 EndPing 挙動
- MouseDown が Hierarchy 内に入った瞬間に Ping を中断 (`SceneHierarchy.cs:644-647`)。
- 同じ ID へ再 Frame するときは Ping を消さない (連続 Ping 維持) (`SceneHierarchy.cs:2304-2307`)。

---

## 10. Expand/Collapse All (Alt クリック)

### 10.1 Alt+ Foldout クリックで子孫全部展開/折りたたみ
- `m_TreeView.ChangeExpandedState(item, newExpanded, Event.current.alt)` (`GameObjectTreeViewGUI.cs:280`)。
- alt フラグが true のときは `SetExpandedWithChildren` 経路 (`TreeViewController.cs:1127`、`LazyTreeViewDataSource.cs:99-107`、`TreeViewDataSource.cs:296-301`)。

### 10.2 Window メニュー: Collapse All
- ウィンドウ歯車メニューに `"Collapse All"` (`SceneHierarchy.cs:2267`、実装 `SceneHierarchy.cs:2251-2255`)。
- `treeViewState.expandedIDs.Clear()` + `ReloadData()`。
- 注: **"Expand All" は公式メニューに無い** (`ExpandAll()` メソッドは public 実装あり: `SceneHierarchy.cs:2257-2263`、ただし AddItemsToWindowMenu に登録されない)。

### 10.3 SetExpandedRecursive (Public API)
- `SceneHierarchyWindow.SetExpandedRecursive(int id, bool expand)` (`SceneHierarchyWindow.cs:273-276`) → ScriptableObject から呼べる。

### 10.4 シーン作成/オープン時の自動展開
- `OnSceneCreated` / `OnSceneOpened` で当該シーンを自動展開 (`SceneHierarchy.cs:473-483`)。
- 単一シーンプロジェクト起動時もシーンを自動展開 (`SceneHierarchy.cs:580-584`)。
- 展開状態は Unity 終了時に Scene 名で永続化 / 再起動時に復元 (`SceneHierarchy.cs:439-466, 587, 591-592`)。
  - layout に scene 名のリストとして保存 (`m_ExpandedScenes`)。

---

## 11. 検索ハイライト

### 11.1 検索キーワードのラベル内ハイライトは **無い**
- 検索結果行のラベル文字列内で一致部分を色付けする処理は公式実装には存在しない。
- 検索中の表示加工は以下のみ:
  - 検索結果のフラットリスト化 + シーン区切りヘッダ自動挿入 (`GameObjectTreeViewDataSource.cs:454-516` `InitializeSearchResults`)。
  - 検索中はアイテム depth = 0 (`GameObjectTreeViewDataSource.cs:459`)。
  - 検索中はインデントなしでアルファ順表示 (`GameObjectTreeViewDataSource.cs:506-512`)。

### 11.2 SearchModeHierarchyWindow
- 検索モードはツールバーの検索フィールド左ドロップダウン:
  - `All` / `Name` / `Type` (SearchableEditorWindow 標準モード)。
- 設定: `SceneHierarchy.SetSearchFilter(searchString, SearchModeHierarchyWindow)` (`SceneHierarchy.cs:777-801`)。

### 11.3 検索パス表示 (Search Result Path)
- 検索結果で 1 つ選択した時、画面下に Path 情報を `inspectorBig` 背景で表示 (`SceneHierarchy.cs:2321-2371`):
  - "Path:" 行 + 親 GameObject 名を辿って表示。
  - 行数が treeView の半分を超えると中央部を `...` で省略。

### 11.4 検索クリア時のフレーミング
- 検索中に行を選んでから検索クリアすると、その選択行を自動 Frame (`SceneHierarchy.cs:792-800`)。
  - `m_DidSelectSearchResult` フラグで追跡。
- キーボードフォーカスも復元 (`SceneHierarchy.cs:797-799`)。

### 11.5 SearchSessionHandler
- `SearchService.SceneSearchSessionHandler` 経由で検索フィルタを評価 (`GameObjectTreeViewDataSource.cs:32, 462-495`)。
- カスタム SearchProvider (Search Engine) 連携可能。

---

## 12. Drag preview

### 12.1 DragAndDrop タイトル
- 単一アイテム: `ObjectNames.GetDragAndDropTitle(obj)` (`AssetOrGameObjectTreeViewDragging.cs:117-118`)。
- 複数: `"<Multiple>"` (`AssetOrGameObjectTreeViewDragging.cs:113-115`)。
- シーンドラッグ単独: `scene.path` (`AssetOrGameObjectTreeViewDragging.cs:121`)。

### 12.2 ドラッグ中のオブジェクト並び順保持
- `SortIDsInVisiblityOrder` で可視順にソートしてから StartDrag (`AssetOrGameObjectTreeViewDragging.cs:88`)。

### 12.3 ドロップ位置の判定 (Above/Below/Upon)
- `TreeViewDragging.DropPosition` で 3 種を区別、`HierarchyDropFlags` (`DragAndDrop.bindings.cs:25`) のビット フラグに変換 (`AssetOrGameObjectTreeViewDragging.cs:155-207`):
  - `None` / `SearchActive` / `DropUpon` / `DropBetween` / `DropAbove` / `DropAfterParent`。
- 検索中で Upon 以外のドロップ位置は無視 (`AssetOrGameObjectTreeViewDragging.cs:184-187`)。

### 12.4 親子間の最初の子へのドロップ判定
- Above ドロップ位置 + 親の最初の子を狙ったとき `DropAfterParent` フラグ付与 (`AssetOrGameObjectTreeViewDragging.cs:203-207`)。

### 12.5 SubScene の無効ドロップ判定
- Prefab Mode/SubScene でドロップ先が祖先になる場合は拒否 (`AssetOrGameObjectTreeViewDragging.cs:251-276`)。

### 12.6 NotEditable HideFlags のドロップ拒否
- `HideFlags.NotEditable` フラグ付きの GameObject へのドロップは Rejected (`AssetOrGameObjectTreeViewDragging.cs:317-344`)。

### 12.7 Prefab 置換ドロップ
- ドラッグ中の Prefab に対し Replace メニューを表示 (`AssetOrGameObjectTreeViewDragging.cs:220-224`、`PrefabReplaceUtility`)。

### 12.8 ドラッグ終了後の選択リセット
- `OnDragEndedCallback` で `draggedItemsFromOwnTreeView == true` のときのみ選択を更新 (`SceneHierarchy.cs:726-740`):
  - Prefab を Hierarchy にドラッグした場合の選択保持に配慮 (case 628939)。
- Default Parent の整合性チェックを実行 (`RemoveInvalidActiveParentObjects()` `SceneHierarchy.cs:736`)。

### 12.9 ホバー時のドロップ先背景
- `GameObjectStyles.hoveredBackgroundColor` で hover 行をハイライト (`GameObjectTreeViewGUI.cs:43-44, 396-405`)。
- ドラッグ中は Hover ハイライトを抑制 (`GameObjectTreeViewGUI.cs:399-400`)。

### 12.10 Cut 状態の半透明
- `CutBoard.hasCutboardData && CutBoard.IsGameObjectPartOfCutAndPaste(go)` の行はアイコンを α=0.5 (`GameObjectTreeViewGUI.cs:762-765`)。

---

## 13. その他細目

### 13.1 ペースト系コマンド (Unity 6 の Paste Special)
- `Edit/Paste Special/Paste as Child (Keep Local Transform)` `%#V` (Ctrl+Shift+V) (`SceneHierarchyWindow.cs:326-327`)。
- `Edit/Paste Special/Paste as Child (Keep World Transform)` (`SceneHierarchyWindow.cs:329-330`)。
- ValidatePasteAsChild で実行可否 (`SceneHierarchyWindow.cs:332-334`)。
- Context menu にも両方追加 (`SceneHierarchy.cs:1162-1166, 1329-1330`)。

### 13.2 Cut/Copy/Paste/Duplicate/Delete/Rename
- すべて EventCommand 経由で処理 (`SceneHierarchy.cs:1057-1097`)。
- Custom Parent For New GameObjects がある場合、その祖先は Cut/Copy/Duplicate 不可 (`SceneHierarchy.cs:1054-1055`)。
- Esc で Cut バッファをクリア (`SceneHierarchy.cs:1144-1148`)。

### 13.3 Select All / Deselect All / Invert Selection / Select Children / Select Prefab Root
- すべてコマンド経由 + Context menu (`SceneHierarchy.cs:1098-1138, 1351-1369`)。
- `Select Children` は子孫がいるときのみ Enabled (`IsSelectChildrenAvailable()` `SceneHierarchy.cs:2139-2164`)。

### 13.4 Find References in Scene / in Project
- Selection 有のとき Context menu に追加 (`SceneHierarchy.cs:1372-1379`)。
- 実装: `SearchableEditorWindow.SearchForReferencesToInstanceID` (`SceneHierarchy.cs:1460-1466`)。

### 13.5 Prefab 関連 Context メニュー (`SceneHierarchy.cs:1178-1305`)
- `Prefab/Open Model` (Model Prefab のとき)
- `Prefab/Open Asset in Context` / `Prefab/Open Asset in Isolation`
- `Prefab/Select Asset` (Project Window で Ping)
- `Prefab/Select Root`
- `Prefab/Go to Added GameObject in '<sourceRoot>'` (Added Override のとき)
- `Apply/Revert Added GameObject(s)` (HandleApplyRevertMenuItems)
- `Prefab/<Replace 系>`
- `Prefab/Unpack` / `Prefab/Unpack Completely`
- `Prefab/Remove Unused Overrides...`

### 13.6 Prefab Mode 移行ボタン (右矢印)
- 行右端の `>` ボタン (`GameObjectTreeViewGUI.cs:827-860`)。
- Hover で `PrefabStageUtility.GetPrefabButtonContent` のツールチップ。
- Alt+クリックなどの修飾キーで PrefabStage モードを切替 (`PrefabStageUtility.GetPrefabStageModeFromModifierKeys()` `GameObjectTreeViewGUI.cs:851`)。
- 表示条件: Prefab Instance Root + Connected/Broken (Model Prefab は除外) (`GameObjectTreeViewGUI.cs:640-677`)。

### 13.7 Stage Header (Prefab Mode breadcrumb)
- `SceneHierarchyStageHandling.StageHeaderGUI` (`SceneHierarchyStageHandling.cs:113-`)。
- 高さ 25 px (`SceneHierarchyWindow.cs:22 kStageHeaderHeight`)。
- PrefabStage のときに treeView 上に描画 (`SceneHierarchyWindow.cs:160-167`)。
- 未保存変更で `*` 追加 (`SceneHierarchyStageHandling.cs:100-102`)。
- Asset 欠落時は `labelBoldMissing` スタイルで赤系 (`SceneHierarchyStageHandling.cs:166`)。

### 13.8 GameObject 作成ドロップダウン (ツールバー左)
- `+` ボタン (`SceneHierarchy.cs:952-974`)。
- スタイル: `EditorStyles.toolbarCreateAddNewDropDown` + アイコン `"CreateAddNew"` (`SceneHierarchy.cs:38, 954`)。
- 中身は `GameObject/...` MenuItem を反映 + `SceneHierarchyHooks.AddCustomItemsToCreateMenu`。

### 13.9 RenameOverlay
- 新規作成時に自動 rename mode (`SceneHierarchyWindow.s_EnterRenameModeForNewGO` = `SavedBool("SceneHierarchyWindow.RenameNewObjects", true)`) (`SceneHierarchyWindow.cs:18`)。
- ウィンドウメニューに `"Rename New Objects"` トグル (`SceneHierarchy.cs:2271`)。
- `NotEditable` HideFlags は Rename 拒否 (`GameObjectTreeViewGUI.cs:340-356`)。
- Scene Header / SubSceneHeader は Rename 不可 (`GameObjectTreeViewDataSource.cs:646-656`)。

### 13.10 Frame Selected の検索クリア挙動
- `FrameSelected` コマンドで `SetSearchFilter("", All, true)` → `UnfocusSearchField()` → `FrameObject` (`SceneHierarchyWindow.cs:283-289`、`SceneHierarchyWindow.cs:228-236`)。
- つまり Frame するとき検索がアクティブなら自動でクリアされる。

### 13.11 Find コマンド (Ctrl+F)
- `evt.commandName == "Find"` で検索フィールドにフォーカス (`SceneHierarchyWindow.cs:222-227`)。

### 13.12 Up/Down 矢印キー の検索フィールドからの抜け
- 検索フィールドフォーカス中の Up/Down で treeView へキーボードフォーカス移動 (`SceneHierarchyWindow.cs:197-202`)。

### 13.13 Hover 状態
- `m_TreeView.enableItemHovering = true` (`GameObjectTreeViewGUI.cs:126`) で hovered item を保持。
- `Object hoveredObject` プロパティで現在ホバー中のオブジェクトを公開 (`SceneHierarchyWindow.cs:153`)。

### 13.14 デバッグメニュー (Developer Mode)
- `Unsupported.IsDeveloperMode()` のとき以下を窓メニューに追加 (`SceneHierarchy.cs:2273-2279`):
  - `DEVELOPER/Debug Mode - Hierarchy`
  - `DEVELOPER/Debug Mode - Prefab Scene`
  - `DEVELOPER/Debug Mode - Expanded State Persistence`
  - `DEVELOPER/Debug Mode - Preview Scenes`
- SessionState 永続化 (`SceneHierarchy.cs:129-155`)。

### 13.15 IconState (SceneVisibility) の hover/normal 切替
- `SceneVisibilityHierarchyGUI.cs:14-49` で 2 セット (normal/hover) × 8 種類 (visible/hidden × all/mixed × picking/visibility) のアイコンを定義。
- アイコン:
  - `scenevis_visible` / `scenevis_visible-mixed` / `scenevis_hidden` / `scenevis_hidden-mixed`
  - `scenepicking_pickable` / `scenepicking_pickable-mixed` / `scenepicking_notpickable` / `scenepicking_notpickable-mixed`
  - + 各 `_hover` バリエーション

### 13.16 SceneVisibility utility bar
- 幅 = `k_IconWidth(16) * 2 + k_VisibilityIconPadding(0) * 3 = 32 px` (`SceneVisibilityHierarchyGUI.cs:82-88`)。
- 中身: 可視性アイコン (16) + ピッキングアイコン (16)。
- 背景色: `EditorResources.GetStyle("game-object-tree-view-scene-visibility").GetColor("background-color")` (`SceneVisibilityHierarchyGUI.cs:51-52`)。

### 13.17 SceneVisibility の Alt クリック
- `SceneVisibilityManager.ToggleVisibility(go, !Event.current.alt)` (`SceneVisibilityHierarchyGUI.cs:198`)。
- Alt なし → 子孫含めて切替、Alt 押下 → 当該 GameObject のみ切替。
- 同様に `TogglePicking` (`SceneVisibilityHierarchyGUI.cs:226`)。

### 13.18 SceneVisibility のアイコン表示条件
- 非アクティブな (hidden/notpickable) ものは常に表示。
- 全可視/ピック可で hover 中のみ表示 (`SceneVisibilityHierarchyGUI.cs:177, 233-248`)。
- 子に Mixed があれば常に表示 (Mixed アイコン)。

### 13.19 SubScene Header 描画
- Sub Scene の vertical line (折りたたみ階層線) (`GameObjectTreeViewGUI.cs:487` `SubSceneGUI.DrawVerticalLine`)。
- SubScene Header は GameObject だが背景色を変える (`SubSceneGUI.DrawSubSceneHeaderBackground` `GameObjectTreeViewGUI.cs:391`)。
- SubScene Header は Bold フォント (`SubSceneGUI.UseBoldFontForGameObject` `GameObjectTreeViewGUI.cs:730-731`)。
- SubScene Info プロバイダ: `SceneHierarchyHooks.provideSubScenes` (`GameObjectTreeViewDataSource.cs:237-238`)。

### 13.20 Hierarchy 内オブジェクトの Untitled シーン管理
- Untitled シーンは 1 つしか許可しない (`SceneHierarchy.cs:2087-2099` `AddNewScene`)。

### 13.21 Double Click の挙動
- Scene Header → Active Scene 化 (`SceneHierarchy.cs:679-697`)。
- SubScene Header → 該当 SubScene を Active Scene 化 (`SceneHierarchy.cs:683-691`)。
- 通常 GameObject → SceneView を `FrameLastActiveSceneView()` (`SceneHierarchy.cs:701-703`)。

### 13.22 SceneView の RectSelect 連動
- `RectSelection.rectSelectionStarting/Finished` で `m_RectSelectInProgress` 管理 (`SceneHierarchy.cs:546-547, 602-613`)。
- 矩形選択完了後に hierarchy 側を同期 (`selectionSyncNeeded = true`)。

### 13.23 RowGUI コールバック (Public API)
- `EditorApplication.hierarchyWindowItemOnGUI` (各行描画時) (`GameObjectTreeViewGUI.cs:427-438`)。
- `EditorApplication.refreshHierarchy` (再描画要求) (`SceneHierarchy.cs:542`)。
- `EditorApplication.dirtyHierarchySorting` (ソート変更通知) (`SceneHierarchy.cs:543`)。

### 13.24 SceneHierarchyHooks (Public API)
- `AddCustomItemsToCreateMenu(menu)` (作成ドロップダウン拡張)
- `AddCustomGameObjectContextMenuItems(menu, go)` (右クリック拡張)
- `AddCustomSceneHeaderContextMenuItems(menu, scene)`
- `AddCustomSubSceneHeaderContextMenuItems(menu, info)`
- `provideSubScenes` (SubScene 情報供給)

### 13.25 hierarchyWindowItemOnGUI の rect 縮小
- 右端の `>` ボタンとマージン分だけ rect を縮める (`GameObjectTreeViewGUI.cs:431-437`)。
- 拡張描画は `>` ボタンと衝突しないようになっている。

### 13.26 Properties... メニュー
- 選択中のオブジェクトを Property Editor (Floating Inspector) で開く (`SceneHierarchy.cs:1432-1435`)。

### 13.27 EditorApplication.hierarchyChanged の遅延
- `m_IgnoreNextHierarchyChangedEvent` で rename 直後の OnHierarchyChange 重複呼び出しを抑制 (`SceneHierarchy.cs:308-310, 837-846`)。

### 13.28 Prefab Override マージン
- `EditorGUI.k_OverrideMarginColor` / `k_OverrideMarginColorSelected` の縦バー (`GameObjectTreeViewGUI.cs:440-454`)。
- Outermost Prefab Instance Root のみ。

### 13.29 PreviewScene 表示
- Developer Mode で `PreviewScenesVisibleInHierarchy` を切替可能 (`SceneHierarchy.cs:147-155`)。
- 通常は非表示。

### 13.30 検索結果のシーンヘッダ
- 検索中も Scene ごとに区切りヘッダ行を挿入 (PrefabStage 中は除く) (`GameObjectTreeViewDataSource.cs:518-531`)。

### 13.31 hierarchyWindowItemInstanceIDs API
- `GetCurrentVisibleObjects()` で可視行の displayName 配列を取得可能 (テスト用 public API) (`SceneHierarchy.cs:418-427`)。

### 13.32 通常 GameObject の SetExpanded
- `SceneHierarchyWindow.SetExpanded(int id, bool expand)` (`SceneHierarchyWindow.cs:278-281`)。

### 13.33 Window Lock の Public 制御
- `SceneHierarchy.isLocked` 内部プロパティ (`SceneHierarchy.cs:102-106`)。

---

## 14. Isuzu OriginalHierarchy 実装優先度

### 必須 (Unity 公式互換 OS の基本)

1. **Scene Header の太字 Active Scene 表示** (`#5.1`)
2. **未保存変更時の `*` サフィックス** (`#5.1`)
3. **Sticky Scene Header** (複数シーン時のスクロール追従) (`#5.2`)
4. **Set as Default Parent (Bold 表示 + Set/Clear メニュー + SessionState 永続化)** (`#4`)
5. **Prefab Override マージン (左端 2 px 青/橙バー)** (`#13.28`)
6. **Prefab Mode 移行ボタン (右端 `>`)** (`#13.6`)
7. **TransformSorting / AlphabeticalSorting 切替ドロップダウン** (`#1.2`)
8. **検索結果のシーン区切りヘッダ + フラット化** (`#11.1, #13.30`)
9. **検索クリア時の自動 Frame** (`#11.4`)
10. **Frame Selected で検索を自動クリア** (`#13.10`)
11. **Window Lock + ロック中の Selection 同期スキップ** (`#7`)
12. **空白クリックで Selection 解除 (deselectOnUnhandledMouseDown)** (`#8`)
13. **Alt + Foldout クリックで子孫一括展開** (`#10.1`)
14. **Collapse All ウィンドウメニュー項目** (`#10.2`)
15. **Cut 中の半透明 (α=0.5) 行表示** (`#12.10, #6.4`)
16. **オーバーレイアイコン (Prefab Added Override の +)** (`#6.3`)
17. **非アクティブ行のグレー表示 (colorCode bit 2)** (`#3.1-3.2`)
18. **Prefab/BrokenPrefab ラベルスタイル (青/赤)** (`#3.1`)
19. **Rename New Objects トグル + 自動 rename mode** (`#13.9`)
20. **Paste as Child (Local/World Transform)** (`#13.1`)
21. **Find References in Scene / Project Context menu** (`#13.4`)
22. **Select Children / Select Prefab Root / Invert Selection** (`#13.3`)
23. **Esc で Cut バッファクリア** (`#13.2`)
24. **DragAndDrop の DropPosition 3 種判定 (Above/Below/Upon) + HierarchyDropFlags** (`#12.3`)
25. **SceneAsset を Hierarchy にドラッグ → Additive Open** (`#5.6`)

### 推奨 (現代的に必要)

26. **Search Result Path GUI (下部の親パス表示)** (`#11.3`)
27. **Up/Down で検索フィールドから treeView へフォーカス遷移** (`#13.12`)
28. **Ctrl+F で検索フィールドへフォーカス** (`#13.11`)
29. **新規 GameObject 作成時に locked でも次回 Frame** (`#7.2`)
30. **ユーザ操作直後の animated framing** (`#7.3`)
31. **SubScene Header の Bold + 背景強調** (`#13.19`)
32. **シーン展開状態の Unity 終了時の Scene 名永続化** (`#10.4`)
33. **Properties... メニューで Floating Inspector** (`#13.26`)
34. **Unpack/Unpack Completely Prefab メニュー** (`#13.5`)
35. **Remove Unused Overrides (Prefab Overrides cleanup)** (`#13.5`)
36. **複数シーンの並べ替えドラッグ** (`#5.6`)
37. **シーン Header コンテキストメニュー全項目 (Save/Load/Unload/Discard 等)** (`#5.5`)
38. **検索フィールドのスタイル統一 (SearchableEditorWindow)** (`#11.2`)
39. **OnPostHeaderGUI 拡張ポイント (シーン名右側)** (`#5.4`)
40. **シーン右端の歯車 (Options) ボタン** (`#5.3`)
41. **Alt 押下による SceneVisibility 単一/再帰切替** (`#13.17`)
42. **SceneVisibility の hover 時のみ表示ロジック** (`#13.18`)
43. **Tag/Layer 表示は拡張ポイント (`EditorApplication.hierarchyWindowItemOnGUI`) で実装する設計** (`#2`)
44. **Locked Inspector との独立性 (Hierarchy 側で別途 LockTracker)** (`#7.1`)
45. **Hover 行の WhiteBackground スタイル + ドラッグ中の抑制** (`#12.9`)

### 任意 (なくても困らない)

46. **Developer Mode 用デバッグメニュー 4 種** (`#13.14`)
47. **PreviewScene 表示切替** (`#13.29`)
48. **重いソート方式への警告アイコン** (`#1.5`)
49. **macOS 専用の Sticky Header コンテキストクリック対応** (`#5.2`)
50. **VCS Overlay 描画 (`Overlay.DrawHierarchyOverlay`)** (`#6.3`)
51. **Custom Drag Handler (`SetCustomDragHandler`)** (`#12.9`)
52. **SubScene の vertical line (階層インデント線)** (`#13.19`)
53. **検索パスの中央 `...` 省略アルゴリズム** (`#11.3`)
54. **Find In Project (Scene Asset Ping)** (`#5.5`)
55. **Add New Scene Context menu** (`#5.5`)
56. **PrefabStageMode の修飾キー切替 (Alt+`>`)** (`#13.6`)
57. **Untitled Scene の単一性制約** (`#13.20`)
58. **SceneHierarchyHooks 公式拡張ポイント完全対応** (`#13.24`)
59. **ProjectBrowser での Prefab Asset 選択時 Ping** (`#13.5`)
60. **Loading/Unloading のサフィックス (" (is loading)" 等)** (`#5.1`)

---

## 未検出だった重要機能 5 件サマリ (これまでの実装/メモには無さそうな項目)

1. **Set as Default Parent (Unity 6 新機能)** — `SceneHierarchy.cs:1860-1976`。Shortcut + Context menu + SessionState 永続化 + 太字強調 + ActiveScene 切替連動 + 不整合自動クリアまで含む、Unity 6 で追加された比較的新しい機能。`s_ActiveParentObjectPerSceneGUID` Dictionary によるシーン毎の追跡が肝。

2. **検索クリア時の自動 Frame + キーボードフォーカス復元** — `SceneHierarchy.cs:792-800`。`m_DidSelectSearchResult` で検索中に何かを選んだかを追跡し、検索クリア時にその選択をハイライト+フォーカス。同様に `FrameSelected` コマンドも検索を自動クリアする (`SceneHierarchyWindow.cs:283-289`)。Hierarchy 全体の UX を支える重要なディテール。

3. **TransformSorting / AlphabeticalSorting + SceneHierarchySortingWindow** — `SceneHierarchySortingWindow.cs:7-145` + `SceneHierarchy.cs:976-1009`。Preferences の `AllowAlphaNumericHierarchy` で有効化、`EditorApplication.dirtyHierarchySorting` で全ウィンドウ同期、`HierarchySorting` 抽象クラスでサードパーティ拡張可能。50 ms 連続オープン抑止などの細かい UX も。

4. **Sticky Scene Header (スクロール追従)** — `GameObjectTreeViewGUI.cs:198-247`。複数シーン時のみ、最初の可視行が次シーンに移行する瞬間に自然にスライドする実装。Alt+Foldout クリックで子孫一括展開、macOS で context click の独自処理、TreeView reload 時の `GUIUtility.ExitGUI()` まで含まれる。

5. **Prefab Override マージン + Added Override Overlay アイコン** — `GameObjectTreeViewGUI.cs:440-454` (青/橙 2 px バー) + `GameObjectTreeViewGUI.cs:605-606` (PrefabOverlayAdded Icon)。`HasPrefabInstanceNonDefaultOverridesOrUnusedOverrides_CachedForUI` でキャッシュ、選択/非選択で色変化、`PrefabUtility.prefabInstanceModificationCacheCleared` でキャッシュ無効化 (`SceneHierarchyWindow.cs:68-73`)。Inspector ヘッダの Override バッジと完全に対応する Hierarchy 側の表示。

---

## 参考: 既知だが意外と詳細仕様の重い項目

- **GameObject ColorCode** — bit 0-1 が prefab type, bit 2 が disabled。HierarchyProperty.bindings.cs:147 のネイティブから供給。
- **VCS Overlay** — `Provider.GetAssetByGUID` / `Overlay.DrawHierarchyOverlay` / `IIconOverlayExtension` の二系統対応 (`GameObjectTreeViewGUI.cs:609-637`)。EditorApplication.isPlaying 中は描画スキップ。
- **HideFlags.NotEditable** — Rename, Drag, Cut/Copy/Duplicate/Delete をブロック (`GameObjectTreeViewGUI.cs:349-353`, `AssetOrGameObjectTreeViewDragging.cs:341-344`)。
- **Last Interacted Hierarchy** — マウスダウン時に `s_LastInteractedHierarchy` 更新、新規 GameObject 作成時のフォーカス対象決定に使用 (`SceneHierarchyWindow.cs:336-359`)。
- **AssemblyReload 時のクリア** — `m_TreeViewState.OnAwake()` で reload を生き残らない状態をクリア (`SceneHierarchy.cs:507-512`)。
- **OnQuit での expanded clear** — instanceID は次回起動で変わるので layout に冗長保存しない (`SceneHierarchy.cs:590-596`)。
