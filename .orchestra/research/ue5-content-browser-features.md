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
| タイプ別フィルタ (Animation / Blueprint / Materials …) | カテゴリ別チェック | Must |
| Custom Filter (名前・色・検索式) | ユーザー定義トグル | Should |
| テキスト検索 (substring) | 名前部分一致 | Must |
| 高度な検索構文 `Key Op Value` | 例: `Name=Rock & Triangles>10000` | Should |
| 比較演算子 `=`, `==`, `:`, `!=`, `<`, `<=`, `>`, `>=` | 数値メタにも対応 | Should |
| 論理演算子 `AND/&&/&`, `OR/\|\|/\|`, `NOT/!` + 括弧 | 複合クエリ | Should |
| プレフィックス `+`(完全一致) / `-`(除外) / `...`(前後方一致) | | Could |
| 主要キー `Name`, `Path`, `Class`/`Type`, `Collection`/`Tag` | + アセット固有メタ | Should |
| 空白入力で利用可能キー一覧表示 | 補助 UX | Could |
| 検索結果を Custom Filter / Collection として保存 | 動的コレクション化 | Should |
| 「Checked Out」「Redirectors」等の VCS 連動フィルタ | | Could |

## 4. コレクション

| 機能 | 概要 | 優先度 |
|---|---|---|
| Local Collection | ローカル PC のみ。`ProjectSettings/` JSON | Must |
| Private Collection | 招待ユーザーのみ (VCS 必須) | Could |
| Shared Collection | チーム共有 (VCS 必須) | Should |
| Static Collection | 手動でアセット参照を追加 | Must |
| Dynamic Collection | 保存検索式に基づき自動列挙 | Should |
| 右クリック「Manage Collections」 | 複数所属可 | Should |
| 参照のみ・実体は移動しない | Unity GUID 参照 | Must |

## 5. アセット操作

| 機能 | 概要 | 優先度 |
|---|---|---|
| 内部 D&D (フォルダ間移動) | | Must |
| OS → CB D&D (Import) | `AssetDatabase.ImportAsset` | Must |
| Copy / Cut / Paste / Duplicate | | Should |
| Rename (F2) / Delete (Del) | | Must |
| Asset Actions サブメニュー (Reimport, Export, Migrate) | | Should |
| Reference Viewer 呼出 | | Should |
| Find in Content Browser (Sync) / Ping | | Must |
| Show in Explorer | | Must |

## 6. お気に入り・最近使用・履歴

| 機能 | 概要 | 優先度 |
|---|---|---|
| Favorite Folders | 右クリック Add To Favorites | Must |
| Favorites Area 表示トグル | View Options から | Should |
| Recently Opened Assets | | Should |
| Back / Forward 履歴 (ブラウザ風) | | Should |
| Recently Modified フィルタ | | Could |

## 7. ソースパネル (Folders)

| 機能 | 概要 | 優先度 |
|---|---|---|
| フォルダツリー (Engine/Game/Plugins) | Unity は Assets/ + Packages/ | Must |
| Set Color (フォルダカラーラベル + Existing colors 再利用) | | Must |
| Add/Remove Favorites (フォルダ単位) | | Must |
| `-` プレフィックスでフォルダ除外検索 | | Could |
| Engine/Plugin/Localized 表示トグル | | Should |
| New Folder / Rename / Delete | | Must |
| Fix Up Redirectors | Unity の GUID 安定性で軽減 | Should |

## 8. その他 UX

| 機能 | 概要 | 優先度 |
|---|---|---|
| Reference Viewer (依存グラフ) | `AssetDatabase.GetDependencies` | Should |
| Size Map (ツリーマップ) | FileInfo.Length 集計 | Could |
| Asset Audit (メタ一括表示) | | Could |
| Migrate (依存ごと別プロジェクトへ) | `AssetDatabase.ExportPackage` | Should |
| Property Matrix (一括編集) | | Could |
| Asset Validation | | Could |
| Edit / Capture Thumbnail | | Could |
| VCS 状態オーバーレイ (バッジ) | | Could |

---

## Unity 実装ロードマップ案 (3 段階)

1. **Phase 1 (Must — MVP)**: Sources/Asset View/Tiles・スケール/タイプフィルタ + テキスト検索/Static Local Collection/Favorites Folder/Color Label/D&D・Rename・Delete・Sync。
2. **Phase 2 (Should)**: 高度な検索構文と Custom Filter、Dynamic Collection、Shared Collection、List ビュー、Back/Forward 履歴、Reference Viewer、Migrate、Content Drawer ホットキー。
3. **Phase 3 (Could)**: Columns ビュー、Size Map、Asset Audit、Property Matrix、VCS オーバーレイ、サムネイル編集。

Unity 特有の留意点: UE の UAsset 1 ファイル ≒ Unity の `.asset`/`.prefab`/`.unity` + `.meta`。GUID は `.meta` 側に存在するため、コレクションは **GUID 参照**で保存しパス変更に強くする。`ProjectSettings/` に Local、`Assets/Editor/IsuzuCollections/` に Shared を出力し、規約 (CLAUDE.md) の「Assets を汚さない」方針と整合させる (Shared のみ例外として明示)。Content Drawer 相当はメインメニュー登録 + `EditorWindow.GetWindow` + `ShowPopup` で実装可能。フィルタ式パーサは Phase 2 の心臓部 — トークナイザ → AST → `Func<AssetItem,bool>` 評価で Dynamic Collection と Custom Filter を共通化する。
