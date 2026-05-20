# IsuzuProjectBrowser — Design

## アーキテクチャ概要

```
ProjectBrowserWindow (EditorWindow, UI Toolkit)
├─ ProjectBrowserToolbar          (検索バー / Back-Forward / Path Bar / ViewOptions)
├─ TwoPaneSplitView (horizontal)
│  ├─ SourcesPanel                 (左ペイン)
│  │  ├─ FavoritesSection
│  │  ├─ FolderTreeSection
│  │  └─ CollectionsSection
│  └─ AssetView                    (中央ペイン)
│     ├─ TilesGrid (ListView 行=N タイル)
│     └─ ListMode (ListView 行=1 アセット)
└─ StatusBar (件数・選択数)

Backend
├─ ProjectBrowserDatabase    (アセット列挙キャッシュ / OnPostprocessAllAssets 購読)
├─ ProjectBrowserSettings    (ProjectSettings/IsuzuProjectBrowser.json)
├─ ThumbnailCache            (AssetPreview + LRU)
├─ FavoritesStore            (GUID リスト)
├─ FolderColorStore          (GUID → Color32)
├─ CollectionStore           (LocalStaticCollection[])
├─ NavigationHistory         (Back/Forward 32段)
└─ FilterEngine              (テキスト + タイプ チップ評価)
```

## モジュール責務とファイル分割

`Editor/ProjectBrowser/` 配下に以下を配置:

| ファイル | 責務 |
|---|---|
| `ProjectBrowserWindow.cs` | EditorWindow 本体。rootVisualElement 組立、Domain Reload 対応 `[SerializeField]` 状態。 |
| `ProjectBrowserMenus.cs` | `[MenuItem]` 登録 (`Window/Isuzu Utility Tools/Project Browser` + アセット右クリック「Open in Isuzu Browser」)。 |
| `ProjectBrowserSettings.cs` | `[Serializable]` シングルトン。`ProjectSettings/IsuzuProjectBrowser.json`。SettingsProvider 統合。 |
| `ProjectBrowserDatabase.cs` | アセット列挙 (`AssetDatabase.FindAssets` キャッシュ) + `OnPostprocessAllAssets` 差分反映。`OnDataChanged` イベント。 |
| `ProjectBrowserData.cs` | `[Serializable]` データ型 (`AssetEntry`, `FavoriteEntry`, `FolderColorEntry`, `LocalStaticCollection`, `ViewState`)。 |
| `ProjectBrowserStyles.cs` | USS パス定数、`EditorGUIUtility.IconContent` キャッシュ、Color/Padding/Margin 定数。 |
| `ThumbnailCache.cs` | LRU + 非同期ロードキュー。`EditorApplication.update` で IsLoadingAssetPreview ポーリング。 |
| `FilterEngine.cs` | substring + タイプチップ評価 (タイプチップは OR、検索テキストとは AND) → `Func<AssetEntry, bool>`。世代カウンタ付き非同期評価 (古い結果は破棄)。Phase 2 で AST に拡張可能なインタフェース。 |
| `NavigationHistory.cs` | Back/Forward スタック (32段)。 |
| `SourcesPanel.cs` | 左ペイン (Favorites / Tree / Collections) を組み立てる `VisualElement` 派生。 |
| `FolderTreeView.cs` | `TreeView` ラッパー (UI Toolkit `TreeView`)。展開状態永続化。 |
| `AssetView.cs` | Tiles/List 切替、グリッド列数計算、ListView バインド。 |
| `AssetTile.cs` | 1タイルの `VisualElement` (サムネイル + 名前 + 型バッジ + 選択枠)。 |
| `DragAndDropController.cs` | UI Toolkit イベント → `DragAndDrop` API ブリッジ。 |
| `ContextMenuController.cs` | 単一 `GenericMenu` に Isuzu 拡張項目 + 標準項目 (`EditorApplication.ExecuteMenuItem` 経由) を統合 (二重表示禁止)。 |
| `ProjectBrowserUSS.uss` | USS (色変数 `--isuzu-bg`, `--isuzu-selection`, タイルレイアウト)。 |
| `ProjectBrowserUXML.uxml` | (任意) 静的レイアウト部分のみ。動的部分は C# で構築。 |

asmdef は単一の `Editor/IsuzuUtilityTools.Editor.asmdef` を再利用。新規 asmdef は作らない。

## 名前空間とクラス階層

すべて `IsuzuUtilityTools.ProjectBrowser` 名前空間。クラスは原則 `sealed`。内部ヘルパは `internal`、公開 API は最小限。

## データモデル

```csharp
[Serializable] internal sealed class AssetEntry
{
    public string Guid;
    public string Path;        // Assets/...
    public string Name;        // 拡張子なし
    public string Extension;
    public string TypeName;    // AssetDatabase.GetMainAssetTypeAtPath().FullName
    public long Size;          // FileInfo.Length (遅延読込)
    public long LastModifiedTicks;
    [NonSerialized] public Texture2D CachedPreview;
}

[Serializable] internal sealed class FavoriteEntry { public string Guid; public int Order; }
[Serializable] internal sealed class FolderColorEntry { public string Guid; public Color32 Color; }
[Serializable] internal sealed class LocalStaticCollection
{
    public string Id;          // GUID
    public string Name;
    public List<string> AssetGuids = new();
}
[Serializable] internal sealed class ViewState
{
    public string CurrentFolderGuid;
    public float ThumbnailScale = 64f;
    public int ViewMode;        // 0=Tiles, 1=List
    public List<string> ActiveTypeFilters = new();
    public string SearchText;
    public float SourcesPanelWidth = 240f;
    public List<string> ExpandedFolderGuids = new();
    public List<string> BackHistoryGuids = new();
    public List<string> ForwardHistoryGuids = new();
}
```

## パフォーマンス戦略 (Top Priority)

### スクロール 60fps
- `ListView` (`virtualizationMethod = FixedHeight`、`fixedItemHeight = タイル行高`)。
- Tiles は「行=N タイル横並び」の `VisualElement` を `makeItem` で生成。
- ウィンドウ幅変化 (`GeometryChangedEvent`) で N を再計算 → `ListView.RefreshItems()`。
- `bindItem` 内で重い処理 (FileInfo 読込、依存解決) を禁止。サムネイル要求のみ。
- 選択ハイライトは USS の `:checked` 疑似クラスで切替 (C# 再生成を避ける)。

### サムネイル非同期パイプライン
- `ThumbnailCache.RequestPreview(guid)` を `AssetTile.bindItem` から呼ぶ。
- キャッシュにあれば即座にセット。なければプレースホルダ (`AssetPreview.GetMiniTypeThumbnail`) を返し、キューに追加。
- `EditorApplication.update` で `AssetPreview.IsLoadingAssetPreview` をポーリングし、完了 GUID をリスナーに通知。リスナーが該当 `AssetTile.UpdatePreview` を呼び `ListView.RefreshItem(index)`。
- LRU で 4096 件上限 (`AssetPreview.SetPreviewTextureCacheSize(2048)` と合わせる)。

### アセット列挙キャッシュ
- 起動時に `AssetDatabase.FindAssets("", new[]{"Assets","Packages"})` で全 GUID 取得 → `AssetEntry` 配列を構築。
- `OnPostprocessAllAssets(imported, deleted, moved, _, didDomainReload)` で差分マージ:
  - imported/moved: GUID → `AssetEntry` 更新 (or 新規 add)。
  - deleted: GUID 削除。
  - `OnDataChanged` 発火 → 各ウィンドウが現在のフォルダ/フィルタで再評価。

### スクロール後のサムネイル誤反映防止

- `AssetTile.bindItem` で `ThumbnailCache.RequestPreview(guid, callback)` を呼ぶ際、`AssetTile` は自身が現在表示している `currentGuid` を保持する。
- callback 内で `if (this.currentGuid != callbackGuid) return;` ガードを置き、再バインド後の古い callback による誤更新を防ぐ。
- `unbindItem` でも `currentGuid = null` にクリアして安全側に倒す。

### 検索の非ブロッキング
- 入力イベントから 80ms デバウンス。
- 1,000 件以下 → 同期評価。
- それ以上 → `IEnumerator` で 16ms バジェット分割評価し、`EditorCoroutine` 相当 (`EditorApplication.update`) で実行。
- **世代管理**: `FilterEngine` は `int currentGeneration` を持つ。検索開始時にインクリメントし、評価ループ内で「自分の generation != currentGeneration」なら即破棄。結果適用直前にも再チェックし、古い結果が UI を上書きしない。
- **タイプフィルタ評価**: 複数選択タイプチップは OR 評価 (`type ∈ activeTypeFilters`)、検索テキストとは AND 評価 (両方を満たす)。

## UI 設計 (Top Priority)

### 配色 (USS 変数)
```css
:root {
  --isuzu-bg: #2b2b2b;
  --isuzu-bg-alt: #353535;
  --isuzu-fg: #d4d4d4;
  --isuzu-fg-dim: #9a9a9a;
  --isuzu-selection: #2c5d87;
  --isuzu-selection-border: #4d8ecb;
  --isuzu-hover: #3a3a3a;
  --isuzu-accent: #4ec9b0;
}
```
Personal Skin 用に `EditorGUIUtility.isProSkin == false` のときは別 USS クラスを切替。

### タイルレイアウト
- 既定 64px サムネイル + 18px 名前 + 4px パディング。
- 型バッジは左上 16x16。色ラベル付きフォルダは左下 4x16 のカラーバー。
- 選択枠は `:checked` で 2px ボーダー (--isuzu-selection-border)。
- ホバーは 80ms 遷移で `--isuzu-hover`。

### ツールバー
- 左から: Back / Forward / Up (`▲`) / Path Bar (Breadcrumb) / Search / View Mode toggle / Thumbnail scale slider / Filter dropdown / Settings (歯車)。
- 高さ 24px 固定。

### Sources Panel
- 上=Favorites (展開折りたたみヘッダ)、中=フォルダツリー (TreeView)、下=Collections。
- カラーラベル付きフォルダは行頭 4px カラーバー + アイコン色着け。

## ドラッグ&ドロップ

`DragAndDropController` が UI Toolkit イベントを次のシーケンスで処理:
1. `MouseDownEvent` で選択 GUID リストを記録。
2. `MouseMoveEvent` で 4px 閾値超過 → `DragAndDrop.PrepareStartDrag` → `objectReferences = LoadAll(guids)` + `paths = guids→paths` → `StartDrag("Isuzu Project Browser")`。
3. 受け取り側 (フォルダツリー / Collection ヘッダ) は `DragUpdatedEvent` で `visualMode = Move/Copy` を設定し、`DragPerformEvent` で `AssetDatabase.MoveAsset` または Collection 追加を実行。
4. `DragExitedEvent` で状態クリーンアップ。

## コンテキストメニュー

メニューは**単一の `GenericMenu` に統合**して二重表示を防ぐ。Unity の `Menu.GetMenuItems` 等のメニュー列挙 API は内部利用 (publicでない) のため依存せず、**ハードコードされた標準項目リスト**を `EditorApplication.ExecuteMenuItem` 経由で実行する設計とする。サードパーティ項目への完全互換は MVP では諦め、Phase 2 でリフレクションベースの列挙を検討する。

`ContextMenuController.Show(rect, guids)` の処理順序:
1. `Selection.objects = guids→objects` を同期 (Unity 標準項目が `Selection.objects` を参照するため、必ずメニュー構築前)。
2. `GenericMenu menu = new GenericMenu()` を生成。
3. **Isuzu 拡張項目を上部に追加**:
   - 「Open」 → `AssetDatabase.OpenAsset`
   - 「Find in Project」 → `EditorGUIUtility.PingObject` (標準 Project Window を開いてハイライト)
   - 「Show in Explorer」 → `EditorUtility.RevealInFinder`
4. `menu.AddSeparator("")`。
5. **Unity 標準 `Assets/` メニュー項目をハードコードリストでブリッジ**:
   - `Create/Folder` → `EditorApplication.ExecuteMenuItem("Assets/Create/Folder")`
   - `Create/C# Script` → `Assets/Create/C# Script`
   - `Create/ScriptableObject` → `Assets/Create/ScriptableObject` (存在しない項目は AddDisabledItem に切替)
   - `Reimport` → `Assets/Reimport`
   - `Delete` → `Assets/Delete`
   - `Rename` → `Assets/Rename`
   - `Copy Path` → `Assets/Copy Path`
   - `Refresh` → `Assets/Refresh`
6. `menu.AddSeparator("")`。
7. **「Open Standard Project Menu」** サブ項目 → `EditorUtility.DisplayPopupMenu(rect, "Assets/", null)` をフォールバックで呼ぶ (サードパーティ拡張項目が必要な上級ユーザー向けの逃げ道。Isuzu メニューを閉じた後に呼ばれるため二重表示にならない)。
8. `menu.AddSeparator("")`。
9. **Isuzu 拡張項目を下部に追加**: 「Add to Favorites / Remove」「Set Folder Color > 8色」「Add to Collection > 既存コレクション一覧」「Find References」(Phase 2)。
10. `menu.ShowAsContext()` で 1 回だけ表示。

`EditorApplication.ExecuteMenuItem` は項目が存在しなければ何もせず false を返すため、`AddDisabledItem` への自動切替で UX を整える。

## 永続化レイアウト

`ProjectSettings/IsuzuProjectBrowser.json` は**プロジェクト全体で共有する設定のみ**を保持する。ウィンドウ個別の `ViewState` は永続化対象外とし、各 `ProjectBrowserWindow` インスタンスの `[SerializeField]` で Domain Reload を跨ぐ。

```json
{
  "favorites": [{"guid":"...","order":0}],
  "folderColors": [{"guid":"...","color":{"r":255,"g":128,"b":0,"a":255}}],
  "collections": [{"id":"...","name":"Heroes","assetGuids":["..."]}],
  "defaultViewState": { /* 新規ウィンドウ作成時のテンプレート */ },
  "thumbnailCacheSize": 2048,
  "showPackages": true,
  "showHiddenFolders": false
}
```

`EditorJsonUtility.ToJson(prettyPrint:true)` 使用。

### 複数ウィンドウと ViewState

- F1.4 で複数ウィンドウ起動を許可している。
- `ProjectBrowserWindow.transientState` (`[SerializeField] ViewState`) を各インスタンスが保持し、ウィンドウのドック状態・スクロール位置・選択フォルダ・サムネイルスケール・履歴を**ウィンドウごとに独立**に管理する。
- Unity の `EditorWindow` シリアライズで Domain Reload を跨いで保持される (`SerializedObject` ベース)。
- 新規ウィンドウ作成時の初期値は `defaultViewState` (settings) から読み込む。ユーザーが「現在の状態をデフォルトに保存」アクションを実行したときのみ `defaultViewState` を上書きする。
- アクティブウィンドウが Settings に書き戻すのは `favorites` / `folderColors` / `collections` / `showPackages` 等の**プロジェクト全体設定**のみ。これらは複数ウィンドウから同時編集される可能性があるため、Settings 側で変更通知 (`OnSettingsChanged`) を発火し、全ウィンドウが受信して再描画する。

## Domain Reload 対応

- `ProjectBrowserWindow` は `[SerializeField] ViewState transientState` を保持し、`OnEnable` で復元。**各ウィンドウインスタンスごとに独立して保持される** (Unity の EditorWindow シリアライズ機構による)。
- `ProjectBrowserDatabase` は `static` で `[InitializeOnLoadMethod]` 起動。`didDomainReload == true` 分岐で再構築。
- `Settings` シングルトンは Domain Reload で再ロード、`OnSettingsChanged` を発火して全開いているウィンドウへ通知。
- 全例外を try/catch しログ出力、ウィンドウは最低限のフォールバック UI (再読み込みボタン) を表示。

## エラー処理ポリシー

- 削除済み GUID 参照: 無視 + 次回保存時にクリーンアップ。
- AssetPreview null 連続失敗: ミニ型サムネイルにフォールバック。
- D&D 中のエラー: `DragExitedEvent` で必ず `DragAndDrop.objectReferences = empty`。
- パース失敗 (settings.json 破損): バックアップ (`.bak`) を作成しデフォルト復元。

## テスト戦略

Unity Editor 自動テストは対象外 (このパッケージに既存テストフレームワークなし)。手動受入手順を `tasks.md` に明示し、Profiler スクリーンショットで N1.1 を検証。

## 段階導入

- **MVP (本spec対象)**: F1〜F9 / N1〜N5。
- **Phase 2**: 高度検索構文 (FilterEngine を AST に差し替え)、Dynamic Collection、Reference Viewer、List+Columns ビュー。
- **Phase 3**: Migrate、Size Map、VCS バッジ。

FilterEngine はインターフェース `IAssetFilter` を介して `Func<AssetEntry,bool>` を返すよう設計し、Phase 2 で実装差し替え可能にする。
