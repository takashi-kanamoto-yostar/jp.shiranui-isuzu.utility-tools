# UE5 Content Browser 機能調査 (Unity 再現対象抽出)

調査日: 2026-05-19 / 対象: Unreal Engine 5.7 Content Browser
目的: Unity 6.1 (AssetDatabase) 上に類似機能を実装する際の機能一覧と優先度付け。

凡例: **Must** = MVP 必須 / **Should** = 早期に実装したい / **Could** = 余力があれば。
UE 独自概念 (UAsset / UMap) は Unity の `.asset` / `.unity` / `.prefab` 等を含む全 AssetDatabase エントリに置換可能と仮定する。

---

## 1. UI 構成

| 機能 | 概要 | 優先度 | Unity 置換時のメモ |
|---|---|---|---|
| Sources Panel (左ペイン) | フォルダツリー + Collections + Favorites のホスト | Must | `AssetDatabase.GetSubFolders` ベースのツリー |
| Asset View (中央ペイン) | サムネイル/リスト/カラム表示の本体 | Must | `EditorGUIUtility.ObjectContent` でサムネイル取得 |
| Filter Bar (検索バー直下) | 有効フィルタをトグルチップで表示 | Must | ScriptableObject で永続化 |
| Path Bar / Breadcrumb | カレントフォルダのパンくず + Back/Forward | Should | `EditorWindow` で履歴スタック保持 |
| Detail / Tooltip Preview | カーソルホバーで大きいサムネイルとメタ表示 | Could | `GUI.tooltip` + プレビュー描画 |
| Collections Panel | Sources 下部に常設 | Should | 後述 (セクション 4) |
| Content Drawer (ショートカット呼出) | Ctrl+Space で一時的にスライド表示 | Should | `EditorWindow` + ホットキー |

## 2. 表示モード

| 機能 | 概要 | 優先度 |
|---|---|---|
| Tiles ビュー | グリッドサムネイル (UE デフォルト) | Must |
| List ビュー | サムネイル + 名前の縦リスト | Should |
| Columns ビュー | プロパティを列で表示する表形式 | Could |
| サムネイルスケールスライダ | Tiny〜Huge を無段階で調整 | Must |
| Ctrl + ホイール拡縮 | カーソルホバー中にスケール変更 | Should |
| サムネイル編集 (Edit Thumbnail) | アセット固有プレビュー画像差し替え | Could |

## 3. フィルタ・検索

| 機能 | 概要 | 優先度 |
|---|---|---|
| タイプ別フィルタ (Animation / Blueprint / Materials …) | カテゴリ別チェック | Must (Unity の Type 階層に対応) |
| Custom Filter (名前・色・検索式) | ユーザー定義トグル | Should |
| テキスト検索 (substring) | 名前部分一致 | Must |
| 高度な検索構文: `Key Op Value` | 例: `Name=Rock & Triangles>10000` | Should |
| 比較演算子: `=`, `==`, `:`, `!=`, `<`, `<=`, `>`, `>=` | 数値メタにも対応 | Should |
| 論理演算子: `AND`/`&&`/`&`, `OR`/`\|\|`/`\|`, `NOT`/`!` + 括弧 | 複合クエリ | Should |
| プレフィックス: `+`(完全一致) / `-`(除外) / `...`(前後方一致) | | Could |
| 主要キー: `Name`, `Path`, `Class`/`Type`, `Collection`/`Tag` | + アセット固有メタ | Should |
| 検索フィールド「空白」入力で利用可能キー一覧表示 | 補助 UX | Could |
| 検索結果を Custom Filter / Collection として保存 | 動的コレクション化 | Should |
| 「Checked Out」「Redirectors」等のソース管理連動フィルタ | VCS 連携 | Could (Git LFS / Plastic) |

## 4. コレクション (Collections)

| 機能 | 概要 | 優先度 |
|---|---|---|
| Local Collection | ローカル PC のみ。Unity では `ProjectSettings/` JSON 保存 | Must |
| Private Collection | 招待ユーザーのみ参照 (VCS 必須) | Could |
| Shared Collection | チーム共有 (VCS 必須) | Should (リポジトリ内 JSON にコミット) |
| Static Collection | 手動でアセット参照を追加 | Must |
| Dynamic Collection | 保存検索式に基づき自動列挙 | Should |
| アセットへの「Manage Collections」右クリック | 複数所属可 | Should |
| コレクションは参照のみ・実体は移動しない | Unity GUID で参照保持 | Must |

Unity 実装メモ: コレクション本体は `List<GUID>` (Static) または `string filterExpr` (Dynamic) を保持する ScriptableObject。Shared は `Assets/Editor/Collections/*.asset`、Local は `ProjectSettings/IsuzuCollections.json` 等で出力先を分岐。

## 5. アセット操作

| 機能 | 概要 | 優先度 |
|---|---|---|
| ドラッグ&ドロップ (内部移動) | フォルダ間移動 | Must |
| ドラッグ&ドロップ (OS → CB の Import) | 外部ファイル取込 | Must (`AssetDatabase.ImportAsset`) |
| コピー / カット / ペースト (Ctrl+C/X/V) | 標準ショートカット | Should |
| Rename (F2) / Delete (Del) | 標準 | Must |
| Duplicate (Ctrl+D) | 複製 | Should |
| Asset Actions サブメニュー | Reimport, Export, Migrate 等 | Should |
| Reference Viewer 呼出 | 後述 | Should |
| Find in Content Browser (Sync) | 別ウィンドウから本体へ同期 | Must (`EditorGUIUtility.PingObject`) |
| Show in Explorer | OS ファイラで開く | Must |

## 6. お気に入り・最近使用・履歴

| 機能 | 概要 | 優先度 |
|---|---|---|
| Favorite Folders (Sources パネル上部に集約) | 右クリック「Add To Favorites」 | Must |
| Favorites Area 表示トグル (View Options) | 折りたたみ可 | Should |
| Recently Opened Assets | 開いたアセット履歴 | Should |
| Back / Forward (ブラウザ風) | フォルダ遷移履歴 | Should |
| Recently Modified フィルタ | 最近変更されたものを抽出 | Could |

## 7. ソースパネル (Folders)

| 機能 | 概要 | 優先度 |
|---|---|---|
| フォルダツリー (Engine / Game / Plugins 階層) | Unity では Assets/ + Packages/ にマップ | Must |
| Set Color (フォルダカラーラベル) | 「Existing colors」再利用 UI 付き | Must |
| Add To / Remove From Favorites | フォルダごとに | Must |
| 「-」プレフィックスでフォルダ除外検索 | `-Blueprints` 等 | Could |
| Show Engine / Plugin / Localized Content トグル | 表示スコープ制御 | Should (Packages 表示制御) |
| New Folder / Rename / Delete | 標準操作 | Must |
| Fix Up Redirectors | アセット移動後の参照修復 | Should (Unity の meta GUID 安定性で軽減可) |

## 8. その他 UX

| 機能 | 概要 | 優先度 |
|---|---|---|
| Reference Viewer (グラフ表示) | 「使う / 使われる」を可視化 | Should (`AssetDatabase.GetDependencies`) |
| Size Map | ディスクサイズで矩形ツリーマップ表示 | Could (FileInfo.Length 集計) |
| Asset Audit | 一括メタ表示・チャンク確認 | Could |
| Migrate | 依存関係ごと別プロジェクトへコピー | Should (`AssetDatabase.ExportPackage`) |
| Bulk Edit via Property Matrix | 複数選択プロパティ一括編集 | Could (`Editor.serializedObject` 共通化) |
| Validate Assets / Asset Validation | ルール検証 | Could |
| Edit Thumbnail / Capture Thumbnail | カスタムサムネイル設定 | Could |
| Source Control 状態オーバーレイ | アイコン左下にバッジ | Could (Plastic/Git ステータス) |

---

## Unity 実装ロードマップ案 (3 段階)

1. **Phase 1 (Must のみ — MVP)**: Sources/Asset View/Tiles・スケール/タイプフィルタ + テキスト検索/Static Local Collection/Favorites Folder/Color Label/基本 D&D・Rename・Delete・Sync。
2. **Phase 2 (Should)**: 高度な検索構文と Custom Filter、Dynamic Collection、Shared Collection (リポジトリ内 .asset)、List ビュー、Back/Forward 履歴、Reference Viewer、Migrate、Content Drawer ホットキー。
3. **Phase 3 (Could)**: Columns ビュー、Size Map、Asset Audit、Property Matrix、VCS オーバーレイ、サムネイル編集。

Unity 特有の留意点:
- UE の UAsset 1 ファイル = Unity の `.asset`/`.prefab`/`.unity` + `.meta` ペア。GUID は `.meta` 側に存在するため、コレクションは **GUID 参照**で保存しパス変更に強くする。
- `ProjectSettings/` に Local 設定、`Assets/Editor/IsuzuCollections/` に Shared 設定を出力し、規約 (CLAUDE.md) の「Assets を汚さない」方針と整合させる。Shared のみ例外として明示。
- Content Drawer 相当はメインメニュー登録 + `EditorWindow.GetWindow` + `ShowPopup` で実装可能。
- フィルタ式パーサは Phase 2 の心臓部。トークナイザ → AST → `Func<AssetItem,bool>` 評価で Dynamic Collection と Custom Filter を共通化する。

## 参考リンク

- [Content Browser in Unreal Engine (5.7)](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine)
- [Content Browser Interface](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-interface-in-unreal-engine)
- [Advanced Search Syntax](https://dev.epicgames.com/documentation/en-us/unreal-engine/advanced-search-syntax-in-unreal-engine)
- [Filters and Collections](https://dev.epicgames.com/documentation/en-us/unreal-engine/filters-and-collections-in-unreal-engine)
- [Reference Viewer](https://dev.epicgames.com/documentation/en-us/unreal-engine/reference-viewer-in-unreal-engine)
- [Collections (UE4 archive)](https://docs.unrealengine.com/4.27/en-US/Basics/ContentBrowser/UserGuide/Collections)
- [Content Browser Search Syntax — ikrima.dev](https://ikrima.dev/ue4guide/misc-ue4-editor/content-browser-search-syntax/)
- [Advanced Search Syntax — Unreal Directive](https://unrealdirective.com/articles/advanced-search-syntax-what-you-need-to-know/)
- [Content Browser Filters — unreal-garden](https://unreal-garden.com/tutorials/content-browser-filters/)
- [Quick Dev Tip #79 — CBgameDev (Filters)](https://www.cbgamedev.com/blog/quick-dev-tip-79-ue4-ue5-content-browser-filters)
- [Quick Dev Tip #31 — CBgameDev (Favorites)](https://www.cbgamedev.com/blog/quick-dev-tip-31-ue4-favourite-folders)
- [Content Browser Explained — gamedevexp](https://gamedevexp.com/unreal-engine-content-browser/)
