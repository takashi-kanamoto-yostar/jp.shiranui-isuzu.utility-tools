# Requirements — OriginalHierarchy / ProjectBrowser 改良

## 1. 背景

`Editor/OriginalHierarchy/` (Scene Hierarchy 自前実装) と `Editor/ProjectBrowser/` (Project window 自前実装) の Shortcut/Selection/UI が Unity 公式 (SceneHierarchy/ProjectBrowser) と乖離している。具体的には:

- Shift 範囲選択が公式互換でない (`InternalEditorUtility.GetNewSelection` の 4 トポロジ判定未実装)
- `[Shortcut]` 属性が一切使われておらず、ユーザがキーバインドを再割り当てできない
- リネームが自前モーダルダイアログで、公式の `RenameOverlay` 風インライン編集ではない
- D&D が `DragAndDropDelay` を使っておらず、複数選択ドラッグで選択が 1 件に潰れる
- ProjectBrowser の `Backspace` が SoftDelete に取られ、Unity 標準の「親フォルダへ移動」と衝突
- Prefab Instance 内部子の親子変更ガードが無い
- Stage / Prefab Mode に追随していない
- `OnPostprocessAllAssets` が古いシグネチャで `didDomainReload` を取れず、import worker 中に再帰呼び出しの危険

調査結果は `.orchestra/research/` 配下 21 ファイルに集約済み。本書はそれを踏まえ、**破壊的変更を許容して** Unity 公式と並べて遜色ないレベルへ作り直す要件を定義する。

## 2. 目的とゴール

- **G1**: Selection の振る舞いを Unity 公式 SceneHierarchy / ProjectBrowser と pixel-perfect で揃える (Shift/Ctrl/矢印キー/Home/End/PageUp/Down + クリック範囲拡張)。
- **G2**: 全ショートカットを `[Shortcut]` 属性 + `IShortcutContext` で公式登録し、Shortcut Manager UI で再割り当て可能にする。
- **G3**: Rename をインライン (`RenameOverlay` 相当) に置換。F2 → 行内編集 → Enter/Esc/フォーカスロストで Commit/Cancel。
- **G4**: D&D を `DragAndDropDelay` (6px) + 4px Drop position 判定 + `GenericData` で自分発判別 + Immutable Package 拒否に統一。
- **G5**: Prefab Instance / Stage / AssetDatabase events を公式契約どおりに扱う。
- **G6**: Domain Reload / Maximize / Undock / 複数 Window 同時表示で破綻しないライフサイクル設計。
- **G7**: 既存独自機能 (`NavigationHistory`, `FolderComment`, `VirtualFolder`) は残存。設定ファイルパスとフィールド名は維持し、ユーザの設定資産を壊さない。
- **G8**: Unity 6.3 で `EditorApplication.hierarchyWindowItemOnGUI` 等の IMGUI Hierarchy 拡張が停止される問題に備え、描画/データレイヤを分離し将来 `Unity.Hierarchy` API に移行可能な構造にする。

## 3. 機能要件 (FR)

### FR-1. Selection (両ツール共通)

- **FR-1.1** 単純クリック → クリックした 1 件を選択 + active = clicked。
- **FR-1.2** Ctrl/Cmd クリック → 既存選択にトグル追加/除去。active = clicked (除外の場合は 0 件にしない限り別の要素)。
- **FR-1.3** Shift クリック → anchor (`lastClickedID`) と現在クリック間の表示順範囲を選択。anchor が無ければ active を anchor として扱う。
- **FR-1.4** Shift + 矢印 → anchor から拡張選択。アロー方向に伸縮 (公式の `noGapsInSelection` / `usingArrowKeys` ロジック相当)。
- **FR-1.5** Ctrl + 矢印 (Cmd + 矢印 on macOS) → active のみ移動、選択集合は不変。Space で集合に追加。
- **FR-1.6** Home / End → 先頭 / 末尾を選択 + active 更新。Shift 修飾で拡張。
- **FR-1.7** PageUp / PageDown → 表示可能行数だけ移動。Shift 修飾で拡張。
- **FR-1.8** 矢印 Left / Right → フォルダ/子のいる行で折り畳み/展開 (フォルダ無しの行では何もしない)。Alt 修飾で子孫全体。
- **FR-1.9** Selection.objects は `Selection.SetSelectionWithActiveInstanceID(ids, lastClickedID)` 経由で同期。再入は `s_SuppressSync` フラグで防ぐ。
- **FR-1.10** `lastClickedID` (Hierarchy 用) / `lastClickedInstanceID` (ProjectBrowser 用) を `[SerializeField]` で永続化。Domain Reload を跨いで復元。

### FR-2. Shortcut (両ツール)

- **FR-2.1** 全ショートカットを `[Shortcut("IsuzuTools/<Tool>/<Action>", typeof(<Ctx>))]` で登録。第 2 引数は対応する `IShortcutContext` 実装クラスの型。
- **FR-2.2** `IShortcutContext.active` は `EditorWindow.focusedWindow == myWindow && !myWindow.IsRenaming` を判定。RenameOverlay 編集中はショートカットを通さない。
- **FR-2.3** ID prefix は `"IsuzuTools/OriginalHierarchy/..."` と `"IsuzuTools/ProjectBrowser/..."` で完全分離。`"Hierarchy View/"` `"Scene View/"` `"Project Browser/"` 等の Unity 予約 prefix は使わない。
- **FR-2.4** デフォルトキー指定は Unity 標準と衝突するもの (Ctrl+D, F2, Delete, Backspace 等) は **無指定** にし、ユーザに割り当てさせる。Frame (`F`)、ナビゲーション系のみデフォルト指定する。
- **FR-2.5** Edit メニュー由来のコマンドキー (Cut/Copy/Paste/Duplicate/Delete/SelectAll/FrameSelected/Find/InvertSelection/SelectChildren) は `Event.commandName + EventType.ExecuteCommand` を `ExecuteCommands` メソッドで捕捉する二段構え。
- **FR-2.6** OriginalHierarchy のショートカット ID リスト (最低限):
  - `IsuzuTools/OriginalHierarchy/Rename` (default: なし)
  - `IsuzuTools/OriginalHierarchy/Frame` (default: F)
  - `IsuzuTools/OriginalHierarchy/ExpandAll` (default: なし)
  - `IsuzuTools/OriginalHierarchy/CollapseAll` (default: なし)
  - `IsuzuTools/OriginalHierarchy/SetAsDefaultParent` (default: なし) (新規)
  - `IsuzuTools/OriginalHierarchy/ToggleActive` (default: Alt+Shift+A) (独自)
- **FR-2.7** ProjectBrowser のショートカット ID リスト (最低限):
  - `IsuzuTools/ProjectBrowser/Rename` (default: なし)
  - `IsuzuTools/ProjectBrowser/Open` (default: なし)
  - `IsuzuTools/ProjectBrowser/Frame` (default: F)
  - `IsuzuTools/ProjectBrowser/GoToParent` (default: なし)
  - `IsuzuTools/ProjectBrowser/HistoryBack` (default: Alt+LeftArrow) (独自)
  - `IsuzuTools/ProjectBrowser/HistoryForward` (default: Alt+RightArrow) (独自)
  - `IsuzuTools/ProjectBrowser/NewFolder` (default: なし)

### FR-3. Rename (両ツール)

- **FR-3.1** F2 で active 行のインラインリネーム開始 (`IsuzuRenameOverlay<T>` を `Editor/Shared/Rename/` に実装)。
- **FR-3.2** 行内に `TextField` をオーバーレイ描画。リネーム中の行はラベルを空にして下地が見える。
- **FR-3.3** Enter で Commit、Esc/フォーカスロスト/外側 MouseDown で Cancel。空文字/空白のみの場合は元の名前に戻す。
- **FR-3.4** Commit 時:
  - GameObject: `Undo.RecordObject(go, "Rename GameObject")` + `go.name = newName`。Unity 公式の `ObjectNames.SetNameSmartWithInstanceID` は internal API のため使えない (`ObjectNames.SetNameSmart(go, newName)` は public だが instanceID 経路ではない)。Undo 名生成と duplicate suffix " (1)" 自動付与は `Undo.RecordObject` + 自前 `GenerateUniqueGameObjectName(parent, baseName)` ヘルパで再現する。
  - Asset: `AssetDatabase.RenameAsset(path, newName)` でリネーム + 結果がエラーなら fallback で元に戻す。
- **FR-3.5** Domain Reload 中に編集状態が消えても破綻しないこと (`isRenaming = false` に戻るだけ)。
- **FR-3.6** 既存の `EditorTextPrompt` モーダルは「ファイル名先頭で必要な場合の例外フォールバック」のみに残し、デフォルトはインラインに置換。

### FR-4. Drag & Drop (両ツール)

- **FR-4.1** MouseDown で開始位置を保存、MouseDrag で 6px (`DragAndDropDelay.k_DragOffset`) 超えてから `StartDrag` を呼ぶ。
- **FR-4.2** 開始時に `DragAndDrop.PrepareStartDrag()` → `objectReferences`/`paths` 設定 → `SetGenericData("IsuzuTools/<Tool>", payload)` でソース判別マーカー → `StartDrag(title)`。
- **FR-4.3** Drop position 判定: 行の高さの上下 4px 帯が Above/Below、中央が Upon。CanBeParent=false の行は Above/Below のみ。
- **FR-4.4** Immutable Package (`PackageManager.PackageInfo.IsImmutable`) への Drop は `DragAndDropVisualMode.Rejected`。
- **FR-4.5** Hierarchy ↔ Project の双方向 D&D:
  - Project → Hierarchy: Prefab を `PrefabUtility.InstantiatePrefab` で実体化。
  - Hierarchy → Project: GameObject を `PrefabUtility.SaveAsPrefabAssetAndConnect` で Prefab 化。
- **FR-4.6** Auto-expand: フォルダ/親候補上で 0.7 秒以上ホバーすると展開。
- **FR-4.7** ProjectBrowser 内部の Move は `AssetDatabase.MoveAsset`、Copy は `AssetDatabase.CopyAsset` + `Undo.RegisterAssetsMoveUndo` で Undo 可能化 (Move のみ Undo 可)。
- **FR-4.8** Alt 押下で強制 Copy、未押下時はクロスフォルダ Move、内部 Move は親変更扱い。

### FR-5. Prefab Instance (Hierarchy)

- **FR-5.1** 親子変更時、対象 GameObject が `PrefabUtility.IsPartOfNonAssetPrefabInstance(go) && !PrefabUtility.IsOutermostPrefabInstanceRoot(go) && !PrefabUtility.IsAddedGameObjectOverride(go)` の場合は `DragAndDropVisualMode.Rejected` + `EditorUtility.DisplayDialog` で警告。
- **FR-5.2** 複製は `Object.Instantiate` を使わず、Hierarchy 上で `Unsupported.PasteGameObjects` / `ClipboardUtility.DuplicateGO` 相当を内製。internal API が必要な場合は `Selection.objects` を Cut/Paste 経由で代替。
- **FR-5.3** Hierarchy 行の文字色を Prefab 状態で変える: 通常=白、Prefab Instance=青 (#5293E7 相当)、Missing/Broken=赤、Disabled=半透明。
- **FR-5.4** Added Override は行末に `PrefabOverlayAdded Icon` を重ねる (任意、優先度低)。
- **FR-5.5** Set as Default Parent (Unity 6 新機能) を右クリックメニューに追加し、`EditorUtility.SetDefaultParentObject(go)` を呼ぶ。設定行は太字表示。

### FR-6. Stage / Prefab Mode (Hierarchy)

- **FR-6.1** `UnityEditor.SceneManagement.PrefabStage.prefabStageOpened` / `prefabStageClosing` を OnEnable で購読、OnDisable で解除。`StageNavigationManager` は internal のため使えない。
- **FR-6.2** 表示するシーンは `PrefabStageUtility.GetCurrentPrefabStage()` で取得した PrefabStage が non-null なら `prefabStage.scene` 1 件、null なら `UnityEngine.SceneManagement.SceneManager.sceneCount` / `GetSceneAt(i)` 全件 (`isLoaded` のみ)。Main Stage と Prefab Stage は public API のみで判定する。
- **FR-6.3** Stage 切替時に TreeView を Reload + `lastClickedID` を Stage 内の有効 ID にクランプ。クランプは Stage の全 GameObject を `EnumerateScenes()` 経由で走査し、`lastClickedID` が含まれなければ null/0 にリセット。
- **FR-6.4** Sub-scene (Entities 提供) は Unity 6.1 の標準 SceneManager 列挙で十分動くため特別扱いしない。

### FR-7. AssetDatabase events (ProjectBrowser)

- **FR-7.1** 5 引数版 `OnPostprocessAllAssets(imported, deleted, moved, movedFrom, didDomainReload)` を採用。legacy 4 引数版は **書かない**。
- **FR-7.2** コールバック先頭で `AssetDatabase.IsAssetImportWorkerProcess()` を確認し、worker 中は early return。
- **FR-7.3** Database 更新はバッチ化: コールバック中は **dirty フラグ** を立てるだけ、`EditorApplication.delayCall` で実 reload を 1 回に集約。
- **FR-7.4** `EditorApplication.projectChanged` も保険的に購読し、import が 1 ファイルだけで OnPostprocessAllAssets を取りこぼした場合に reload を発火。
- **FR-7.5** 削除時の path→guid 逆引きは `Dictionary<string, string>` を Database に持たせて O(1) にする。
- **FR-7.6** `EnsureIntermediateFolders` を Reload 毎に実行し、Package 追加で中間フォルダが抜けないようにする。

### FR-8. Cut/Copy/Paste/Duplicate/Delete (ProjectBrowser)

- **FR-8.1** `Editor/Shared/AssetClipboard/` に状態保持クラスを実装。`enum {Cut, Copy, None}` + `HashSet<string> guids`。
- **FR-8.2** Cut 状態の行は `GUI.color *= new Color(1,1,1,0.5f)` でフェード表示。Paste 1 回でリセット。
- **FR-8.3** Paste (Move = Cut):
  - destination = 現在フォルダ、空なら `Assets/`
  - 全 path を `AssetDatabase.GenerateUniqueAssetPath` で衝突回避
  - `Undo.RegisterAssetsMoveUndo(paths)` 呼出 (internal の場合は Reflection か `AssetDatabase.MoveAssetsToTrash + ImportAsset` のフォールバック)
  - `AssetDatabase.StartAssetEditing` / `MoveAsset` / `StopAssetEditing`
- **FR-8.4** Paste (Copy) は連続貼付け可、internal `AssetDatabase.CopyAsset` を使い `GenerateUniqueAssetPath` で衝突回避。
- **FR-8.5** Duplicate (Ctrl+D) = 内部的に Cut → Copy → Paste(同フォルダ) のショートカット。
- **FR-8.6** Delete:
  - `EventCommandNames.SoftDelete` (Backspace) → `AssetDatabase.MoveAssetsToTrash` (OS ゴミ箱)
  - `EventCommandNames.Delete` (Shift+Delete) → 確認ダイアログ → `MoveAssetsToTrash`
- **FR-8.7** ルート (`Assets`, `Packages/<package-root>`) と Immutable Package は全操作で除外。

### FR-9. 検索 (ProjectBrowser)

- **FR-9.1** Toolbar 検索ボックスの入力は **そのまま `AssetDatabase.FindAssets(string)` に渡す**。Unity 公式の DSL (`t:` `l:` `a:` `b:` `ref:` `glob:` `i:`) は内蔵パーサが解釈する。
- **FR-9.2** chip 表示は任意 (`FilterToSearchFieldString` 相当のフォーマッタを書く)。最低限テキスト入力で動作すれば良い。
- **FR-9.3** 検索結果モードはフォルダグループ表示しない (フラットリスト)。検索クリア時は `lastClickedID` の行を Frame。

### FR-10. 残存独自機能

- **FR-10.1** `NavigationHistory` (Back/Forward 32 件、Alt+←/→) は維持。Backspace との衝突を解消するため `Backspace` を **「親フォルダへ移動」(`GoToParent`)** にリバインドし、SoftDelete は `Delete` キーのみに変更。
- **FR-10.2** `FolderComment` は維持。設定ファイル `ProjectSettings/IsuzuProjectBrowser.json` のスキーマは変えない (フィールド追加は OK)。
- **FR-10.3** `VirtualFolderManager` (OriginalHierarchy の仮想フォルダ) は維持。
- **FR-10.4** (取消) — 旧 `HierarchyMemo` はパイプライン開始前に `Editor/HierarchyEnhancer/` ごと削除済 (git status `D` flag) のため保存対象外。本パッケージでは復元しない。

### FR-11. EditorWindow ライフサイクル

- **FR-11.1** `OnEnable` で:
  - `[SerializeField]` state から復元
  - 全 event 購読 (`EditorApplication.update`, `Selection.selectionChanged`, `EditorApplication.hierarchyChanged`, `EditorApplication.projectChanged`, `StageNavigationManager.instance.stageChanged`, `Undo.undoRedoPerformed`)
  - `ShortcutManager.RegisterContext(new IsuzuShortcutContext(this))`
  - TreeView 初期化
- **FR-11.2** `OnDisable` で OnEnable と完全対称な解除を行う。`ShortcutManager.UnregisterContext` 必須 (リーク防止)。
- **FR-11.3** 同型 Window 複数インスタンス対応: `s_Instances` 静的リストで全インスタンスを追跡、`IShortcutContext.active` で `focusedWindow == this` を判定。
- **FR-11.4** Domain Reload 越え: `[SerializeField]` で `m_TreeViewState`, `m_LastClickedID`, `m_SearchString`, `m_ExpandedIds` を保持。
- **FR-11.5** `hasUnsavedChanges` は本ツールでは使用しない (auto-save 方針)。

## 4. 非機能要件 (NFR)

- **NFR-1**: 大規模対応 — Hierarchy: 5,000 GameObjects、ProjectBrowser: 50,000 assets まで快適 (Reload 100ms 以内)。
- **NFR-2**: Coding standards — `CODING_STANDARDS.md` 準拠。
- **NFR-3**: 名前空間 — `IsuzuUtilityTools.OriginalHierarchy` / `IsuzuUtilityTools.ProjectBrowser` / `IsuzuUtilityTools.Shared.*` (新規)。
- **NFR-4**: asmdef — パッケージで 1 つを維持。
- **NFR-5**: 永続化 — `ProjectSettings/Isuzu*.json` のみ。Assets 以下を汚さない。
- **NFR-6**: 将来 UI Toolkit Hierarchy 移行への備え — 描画 (HierarchyTreeView) とデータ (HierarchyDatabase) は完全分離。Drawer は `Rect/GUIStyle` を受け取らない interface ベース API にする。
- **NFR-7**: テスト — Editor PlayMode テストで Selection 4 トポロジ + Shortcut firing + Rename commit/cancel + DragAndDropDelay 6px 判定 + AssetClipboard Move/Copy を verify。

## 5. スコープ外 (Out of Scope)

- UI Toolkit `HierarchyWindow.BindViewItem` への完全移行 (Unity 6.3+ 待ち)
- `UnityEditor.Search` SearchProvider 連携 (将来検討)
- Multi-scene 編集の高度サポート (基本動作のみ)
- 検索キーワードのラベル内ハイライト (公式にもない)
- Cut Asset のアウトライン描画 (公式仕様どおり半透明フェードのみ)
- Saved Search Filter (`SavedSearchFilter`) — BinaryFormatter なので捨てる

## 6. 移行戦略

- **破壊的変更**を前提とするため、既存ユーザの `ProjectSettings/Isuzu*.json` は読めれば `OnEnable` で migrate するが、書き出しは新スキーマで上書き。
- 旧フィールドは 1 リリース猶予期間後に削除予定 (本パッケージは個人用なので即削除でも OK)。
- 既存ショートカット (`Event.current.keyCode` 直叩き) は全廃。ユーザのキーバインドは初回起動で defaults に戻る。

## 7. 完了条件 (Acceptance Criteria)

- [ ] OriginalHierarchy で Unity 公式 SceneHierarchy と同じキー入力で同じ結果 (Selection / Rename / Frame / Cut/Copy/Paste/Duplicate/Delete / SelectAll / InvertSelection / SelectChildren)
- [ ] ProjectBrowser で Unity 公式 ProjectBrowser と同じキー入力で同じ結果 (上記 + Backspace で親フォルダ + F2 インラインリネーム)
- [ ] Shortcut Manager UI で全 ID が表示され再割り当て可能
- [ ] D&D 複数選択で選択が保たれる
- [ ] Prefab Instance 内部子の親子変更が阻止される
- [ ] Prefab Mode 進入で Hierarchy が Prefab 内に絞られる
- [ ] AssetDatabase の Import / Move / Delete が ProjectBrowser に即時反映
- [ ] Domain Reload を跨いで Selection/Expanded/Search が保持
- [ ] NavigationHistory / FolderComment / VirtualFolder の既存機能は完全動作
- [ ] Coding standards 準拠 (`/refactor-style` で 0 違反)
