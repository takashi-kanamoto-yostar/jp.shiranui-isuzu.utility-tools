# IsuzuProjectBrowser — Implementation Tasks

実装タスクを依存順に列挙。並列化可能なタスクはマーカーで明示。

## T01. パッケージ骨格セットアップ
- `Editor/ProjectBrowser/` ディレクトリ作成。
- `ProjectBrowserData.cs` に `[Serializable]` データ型 (`AssetEntry`, `FavoriteEntry`, `FolderColorEntry`, `LocalStaticCollection`, `ViewState`) を実装。
- `ProjectBrowserSettings.cs` にシングルトン Settings + `EditorJsonUtility` Load/Save + SettingsProvider 登録。
- `ProjectBrowserMenus.cs` に `[MenuItem("Window/Isuzu Utility Tools/Project Browser")]` 登録 (空のウィンドウを開くまで)。
- `ProjectBrowserStyles.cs` にスタイル定数とアイコンキャッシュ。
- `ProjectBrowserUSS.uss` に USS 変数とベースクラス定義。
- 名前空間 `IsuzuUtilityTools.ProjectBrowser` 統一、`sealed class` 適用。
- **受入**: メニューから空 EditorWindow が開く。Settings JSON が `ProjectSettings/IsuzuProjectBrowser.json` に保存/復元される。

## T02. アセット列挙基盤 (Database)
- `ProjectBrowserDatabase.cs` に static シングルトン + `[InitializeOnLoadMethod]` 初期化。
- 起動時に `AssetDatabase.FindAssets("", new[]{"Assets","Packages"})` で全 GUID を `AssetEntry` 配列に変換。
- `AssetPostprocessor.OnPostprocessAllAssets` の static フックを置き、imported/deleted/moved の差分マージ。
- `event Action OnDataChanged` を公開。
- `GetEntriesInFolder(string folderGuid, bool recursive)` / `GetEntryByGuid(string guid)` API。
- **受入**: コンソールに `AssetDatabase` 列挙完了ログ。Asset を Project に追加すると `OnDataChanged` が発火する (ログ確認)。
- **依存**: T01

## T03. ThumbnailCache 非同期パイプライン
- `ThumbnailCache.cs` を実装。
- `AssetPreview.SetPreviewTextureCacheSize(2048)` を `[InitializeOnLoadMethod]` で適用。
- `RequestPreview(guid, callback)` API。キャッシュヒット→即返却 / ミス→`AssetPreview.GetMiniTypeThumbnail` を仮値で返却 + キュー追加。
- `EditorApplication.update` で `AssetPreview.IsLoadingAssetPreview` をポーリング。完了したら callback。
- LRU で 4096 件上限。
- **受入**: 適当な EditorWindow で 100 件アセットのプレビューを順次取得し、メインスレッドがブロックしない (Profiler で確認)。
- **依存**: T01
- ⚡ T02 と並列可

## T04. NavigationHistory
- `NavigationHistory.cs` に Back/Forward 32段スタック。
- `Push(folderGuid)`, `Back()`, `Forward()`, `CanBack`, `CanForward` API。
- ViewState 経由で永続化。
- **受入**: 単体動作確認 (ログでの遷移確認で十分)。
- **依存**: T01
- ⚡ T02/T03 と並列可

## T05. FilterEngine (MVP)
- `FilterEngine.cs` に `IAssetFilter` インタフェース定義 (Phase 2 拡張点)。
- `BasicFilter` 実装:
  - substring (大文字小文字無視) と複数タイプフィルタの AND 評価。
  - **複数タイプフィルタは OR 評価** (`entry.TypeName ∈ activeTypeFilters` であれば通過)。
  - タイプフィルタが空のときは「全タイプ通過」とみなす。
- `IEnumerable<AssetEntry> Apply(IEnumerable<AssetEntry>, string searchText, IList<string> typeFilters)`。
- 1,000 件以下は同期、それ以上は分割評価 (IEnumerator)。
- **世代カウンタによる古い結果破棄**: `FilterEngine` は `int currentGeneration` を持つ。`BeginEvaluation()` 呼出でインクリメント、結果適用直前に「自分の generation == currentGeneration」を再チェック。不一致なら結果を捨てる。
- **受入**: 単体動作確認。3,000件で 100ms 以内。タイプフィルタ OR 動作確認 (Texture + Material 両方有効時に両タイプが表示される)。連続入力で古い結果が UI に出ないことを確認。
- **依存**: T01
- ⚡ T02/T03/T04 と並列可

## T06. ProjectBrowserWindow 骨格 + UI Toolkit ルート
- `ProjectBrowserWindow.cs` に UI Toolkit `rootVisualElement` 組立。
- `TwoPaneSplitView` 横分割 (左=Sources, 右=Asset View)。
- ツールバー (空のプレースホルダ) を上部に配置。
- USS をロード。
- `[SerializeField] ViewState transientState` で Domain Reload 復元 (**各ウィンドウインスタンスごとに独立**)。
- 複数ウィンドウサポート: `OnEnable` で `Settings.OnSettingsChanged += Repaint` を購読、`OnDisable` で解除。
- 新規ウィンドウ作成時は `Settings.defaultViewState` をコピーして `transientState` を初期化。
- **受入**: ウィンドウが 3ペイン構成で表示され、分割線がドラッグできる。サイズが保存される。**ウィンドウを 2 つ並べて開き、それぞれのフォルダ選択・スクロール位置が独立して保持されることを確認**。
- **依存**: T01

## T07. SourcesPanel + FolderTreeView
- `SourcesPanel.cs` に Favorites / FolderTree / Collections の縦並び。
- `FolderTreeView.cs` で UI Toolkit `TreeView` を `AssetDatabase.GetSubFolders` で構築。
- 展開状態を ViewState.ExpandedFolderGuids に保存/復元。
- 選択時 ViewState.CurrentFolderGuid 更新 + Window へ通知イベント発火。
- 右クリックメニュー (お気に入り追加/解除、カラーラベル、新規フォルダ、リネーム、削除、エクスプローラで開く)。
- カラーラベルはフォルダ行頭 4px バー + アイコン tinting。
- **受入**: Assets/Packages ツリーが表示され、選択でイベントが発火する。展開状態が永続化される。色設定が保存され表示に反映される。
- **依存**: T06, T02

## T08. AssetView Tiles ビュー
- `AssetView.cs` に Tiles モードを実装。
- `ListView` (FixedHeight, virtualization) を「行=N タイル横並び」方式で構築。
- `AssetTile.cs` (1タイル `VisualElement`): サムネイル + 名前 + 型バッジ + 選択枠。
  - `AssetTile` は `currentGuid` フィールドを保持。
  - `bindItem` で `currentGuid = entry.Guid` をセット。
  - `unbindItem` で `currentGuid = null` にクリア。
  - サムネイル callback 内で `if (this.currentGuid != callbackGuid) return;` ガード (スクロール後の再バインドで古い callback による誤反映を防止)。
- `GeometryChangedEvent` で列数 N を再計算 → `RefreshItems()`。
- サムネイルスケールスライダ (32-128px) + Ctrl+ホイール対応。
- `ThumbnailCache.RequestPreview` を `bindItem` から呼び、完了時 `RefreshItem(index)`。
- 単一選択/Shift範囲/Ctrl個別選択、Ctrl+A、`Selection.activeObject` 同期。
- ダブルクリック → `AssetDatabase.OpenAsset`。
- **受入**: 5,000件以上のフォルダでスクロール60fps (Profiler スクリーンショット必須)。サムネイル非同期表示。**高速スクロール後にタイルのサムネイルがずれないことを目視確認** (currentGuid ガード動作)。スケール変更が即反映。選択動作。
- **依存**: T06, T02, T03

## T09. Asset View List ビューと切替
- AssetView に List モード追加 (FixedHeight ListView、行=単一エントリ)。
- ツールバーの View Mode toggle で切替、ViewState に保存。
- **受入**: 切替で表示が変わり、状態が保存される。
- **依存**: T08

## T10. ツールバー (検索 + フィルタチップ + Path Bar + Back/Forward)
- ツールバー領域に: Back / Forward / Up / Path Bar / Search field / View toggle / Scale slider / Filter dropdown / Settings ボタン。
- 検索: 80ms デバウンスで FilterEngine 呼出 → AssetView 更新。
- タイプフィルタ: ドロップダウン (Texture / Material / Prefab / Scene / Script / Audio / Animation / ScriptableObject / Folder) → 検索バー直下にチップ表示 (× で個別解除、Clear All)。
- Path Bar: 現フォルダ階層をクリック可能セグメントで表示。
- Back/Forward は `NavigationHistory` を駆動。Alt+←/→ ショートカット。
- **受入**: 検索とフィルタが 100ms 以内に反映 (1,000件)。Path Bar クリックで遷移。Back/Forward 動作。
- **依存**: T06, T05, T04, T08

## T11. ドラッグ&ドロップ
- `DragAndDropController.cs` を実装。
- AssetView → 外部 (Hierarchy/SceneView/Inspector/標準 Project): `DragAndDrop.objectReferences` + `paths` 両セット。
- 外部 → AssetView: フォルダドロップで `AssetDatabase.MoveAsset`、OS ファイルで `AssetDatabase.ImportAsset`。
- 内部 (フォルダ間移動): TreeView ノードへのドロップ。
- `DragExitedEvent` で必ずクリーンアップ。
- **受入**: 4 方向の D&D が動作 (Hierarchy / SceneView / OS / 内部移動)。
- **依存**: T07, T08

## T12. コンテキストメニュー
- `ContextMenuController.cs` を実装。
- 右クリック時:
  1. `Selection.objects = guids→objects` を**メニュー構築前に**同期。
  2. **単一の `GenericMenu`** に Isuzu 上部項目 → セパレータ → Unity 標準 `Assets/` 項目 (`EditorApplication.ExecuteMenuItem` 経由) → セパレータ → Isuzu 下部拡張項目 を組み立てる。
  3. `menu.ShowAsContext()` で 1 回だけ表示する (二重メニュー禁止)。
- 標準項目の最低限ハードコードリスト (フォールバック): `Create/Folder`, `Create/C# Script`, `Reimport`, `Delete`, `Rename`, `Show in Explorer`, `Open`, `Copy Path`。
- Isuzu 拡張項目: 「Find in Project」「Add to Favorites / Remove」「Set Folder Color > 8色」「Add to Collection > 既存コレクション一覧」。
- F2 Rename / Del 削除 / Ctrl+D Duplicate ショートカット (Window 側の `KeyDownEvent` で実装)。
- **受入**: 右クリックで**単一のメニュー**が表示され、Create サブメニュー / Show in Explorer / Reimport が動作する。Isuzu 拡張項目 (お気に入り、カラー、コレクション追加) も同じメニュー内に表示され動作する。
- **依存**: T07, T08

## T13. お気に入り機能
- `FavoritesStore` を Settings 内に実装。
- Sources Panel 上部 Favorites セクションを実体化 (ドラッグ並べ替え対応)。
- フォルダ右クリック「お気に入りに追加/解除」が動作。
- **受入**: お気に入り追加・並べ替え・解除が動作し永続化される。
- **依存**: T07

## T14. フォルダカラーラベル
- `FolderColorStore` を Settings 内に実装。
- 8色プリセット + カラーピッカー。
- TreeView 描画でカラーバー + アイコン tinting 反映。Path Bar にも反映。
- **受入**: 色設定が保存・表示される。
- **依存**: T07

## T15. ローカル Static コレクション
- `CollectionStore` を Settings 内に実装。
- Sources Panel 下部 Collections セクションを実体化 (新規/リネーム/削除)。
- D&D でアセット追加、右クリックで削除。
- クリックで AssetView にメンバを表示 (Database から GUID 解決)。
- **受入**: コレクションの CRUD と表示が動作し永続化される。
- **依存**: T07, T08

## T16. SettingsProvider と Edit/Project Settings 統合
- `Edit > Project Settings > Isuzu > Project Browser` に SettingsProvider 登録。
- 設定項目: 既定ビューモード、サムネイルキャッシュサイズ (スライダ 1000-10000)、Packages 表示 ON/OFF、Hidden Folders 表示 ON/OFF。
- **受入**: Project Settings から設定でき、即時反映される。
- **依存**: T01

## T17. パフォーマンス検証 & UI 仕上げ
- USS の細部調整 (ホバー遷移、選択枠、タイル間マージン)。
- Pro/Personal Skin 双方の表示確認 (USS が Pro Skin 想定なので Personal でも視認できることを確認)。
- すべてのアイコンボタンに tooltip 設定。
- **N1 パフォーマンスの設計担保**:
  - UI Toolkit `ListView` (`FixedHeight` + `virtualizationMethod = FixedHeight`) を採用し、行数に比例しない一定コストで描画される構造を保証 (N1.1)。
  - `AssetTile.bindItem` 内で重い同期処理を行わず、サムネイル取得は `ThumbnailCache.RequestPreview` で非同期化 (N1.3)。
  - 検索は 80ms デバウンス + 16ms 分割評価 + 世代カウンタで古い結果を破棄 (N1.4)。
  - `AssetPreview.SetPreviewTextureCacheSize(Settings.ThumbnailCacheSize)` で 1000〜10000 のキャッシュサイズを初期化時に適用 (N1.5)。
- **Profiler 実機計測**: 本プロジェクトの自動実装環境では Unity プロセスを起動できないため、N1.1〜N1.2 の数値計測 (FPS / 起動時間) は実装フェーズの受入対象外とし、ユーザーが Unity Editor で `Window > Isuzu Utility Tools > Project Browser` を開いてから手動計測する。設計上の根拠は上記の通り。
- **受入** (実装フェーズ): N1 を満たす設計が実装に反映されていること (コード上の virtualization 採用・非同期サムネイル・世代管理) を確認する。Profiler スクリーンショットの提出は別途の Unity 起動環境で行う。
- **依存**: T08, T09, T10, T11, T12, T13, T14, T15

## T18. 受入確認チェックリスト実行
- requirements.md の受入基準 1〜12 を順に手動実行し、各項目の合格を確認。
- 不合格があれば該当タスクへ戻る。
- **依存**: T17

---

## 並列化マトリクス

- **Wave 1 (T01 完了後)**: T02 / T03 / T04 / T05 を並列実行可。
- **Wave 2 (T06 + T02 完了後)**: T06 → T07, T08。T07 と T08 は並列可。
- **Wave 3 (T07 + T08 完了後)**: T09, T10, T11, T12, T13, T14, T15 を並列実行可。
- **Wave 4**: T16 は T01 以後いつでも可。T17 は全先行完了後。T18 は最終。

ワーカー割当: 3〜4 名の Agent でフェーズごとに役割分担すると効率的。
- Worker A: Database/サムネイル/履歴系 (T02, T03, T04)
- Worker B: Window/SourcesPanel/AssetView (T06, T07, T08, T09)
- Worker C: ツールバー/D&D/メニュー/お気に入り/カラー/コレクション (T05, T10, T11, T12, T13, T14, T15)
- Worker D (任意): Settings/SettingsProvider/仕上げ (T16, T17)
