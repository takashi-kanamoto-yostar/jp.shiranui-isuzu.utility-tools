# Requirements: OriginalHierarchy UE5スタイル刷新

## ゴール

既存 `Editor/OriginalHierarchy/` の機能はそのまま、見た目を UE5 アウトライナー (参考: `D:\Users\Shiranui Isuzu\Downloads\ue5_outliner.html`) に近づける。配色・行高・カラム構成・アイコン色を統一する。

## スタイル要件 (参考HTMLから抽出)

### カラーパレット
- ルート背景: `#1a1a1a` (BackgroundDark)
- Toolbar背景: `#252525`
- カラムヘッダー背景: `#222` / 下線 `#333`
- 行ホバー: `#2a2a2a`
- 行選択: `#1e4a6e` (UE5 ブルー)
- 検索ボックス背景: `#1a1a1a` / 枠 `#3a3a3a`
- ボタンHover: `#3a3a3a` / `#4a4a4a`
- セパレータ: `#111` / `#3a3a3a`

### テキストカラー
- メイン: `#ccc`
- 行ラベル (Active): `#eee`
- 行ラベル (Normal): デフォルト
- カラムヘッダー: `#999`
- Type列: `#999` / `#aaa`
- リンク (例 "SunSky を編集"): `#5a9fd4`
- アイコン (dim): `#555` → hover `#aaa`

### アイコンアクセントカラー
- Scene/World: `#e8a030` (オレンジ)
- Light/Sun: `#e8c050` (黄色)
- MeshRenderer/Box: `#6aaedc` (青)
- Camera: `#e8a030` (オレンジ)
- Fog/Volume: `#8aaac8` (シアン)
- Folder: `#cccccc` (汎用)
- GameObject (empty): `#888` (灰)

### 寸法
- Toolbar高さ: 30px
- 検索ボックス高さ: 22px
- ボタンサイズ: 22x22
- カラムヘッダー高さ: 24px
- 行高さ: 22px
- Visibility列幅: 28px (アイコンのみ)
- Type列幅: 160px
- インデント単位: 12px (UE5の i0=4 / i1=16 / i2=28 / i3=40 を踏襲)

### フォント
- メイン: monospace 推奨 (Consolas/SF Mono) — Unity Editorではデフォルトフォントで代用可
- メインサイズ: 12px
- カラムヘッダー/Type: 11px

## カラム構成

参考HTMLは **3列**: Visibility / Name (Label) / Type。現状の5列 (Visibility / Lock / Name / Tag / Layer) を整理する。

### MVP (Phase A)
- **Visibility** (28px, アイコン) — UE5に合わせる
- **Lock** (28px, アイコン) — 既存機能維持。UE5にないが Unity 独自機能として保持
- **Name** (Stretch, アイコン+ラベル+インデント)
- **Type** (160px) — GameObjectの主要コンポーネント型名を表示 (現状 Tag/Layer を削除して Type に置換)

### Phase 2 (今回省略)
- Tag/Layer 列はオプション扱い (デフォルト非表示、ヘッダー右クリックで表示可能)

## 機能要件 (UE5 HTMLから追加読み取り)

### F1. カラムヘッダーのソート方向アイコン
- 名前列ヘッダーに `↑` / `↓` アイコン表示
- クリックでソート方向トグル (ASC/DESC)
- MVPはASCのみ実装、DESCはPhase 2 でもよい

### F2. インデント表現
- 階層レベルごとに 12px のインデント
- 折りたたみ chevron (`▼` / `▶`) を表示

### F3. アイコンの色付け
- コンポーネント種別ごとにアイコン色を変える
- Scene/World ノード: オレンジ (`#e8a030`)
- Light コンポーネント所持: 黄色 (`#e8c050`)
- MeshRenderer 所持: 青 (`#6aaedc`)
- Camera 所持: オレンジ (`#e8a030`)
- VolumetricFog/Volume: シアン (`#8aaac8`)
- フォルダ: 既定色 (`#cccccc`)
- それ以外の GameObject: 灰 (`#888`)

### F4. 既存機能維持
- 仮想フォルダ、検索、Visibility/Lock、選択同期、D&D、ContextMenu は全て維持
- 機能仕様の変更なし、見た目のみ刷新

## 非機能要件

- 既存実装の壊さない (リファクタ最小)
- USS の `--isuzu-*` 変数を UE5 配色に書き換え
- `OriginalHierarchyStyles.cs` の Color 定数を更新 (USS と値を一致)
- ProjectBrowser など他ツールの色には影響を与えない

## 成功基準

1. ウィンドウを開いて参考HTMLとほぼ同じ配色になる
2. Type列にコンポーネント型名が表示される (例: "MeshFilter", "Light", "Camera")
3. アイコン色がコンポーネント種別ごとに変わる
4. 既存の機能 (フォルダ、検索、Visibility) は全て動作

## Out of Scope

- カスタムアイコン (Tabler Icons相当) の導入 — Unity標準アイコンを使用
- フォント変更 (Consolas固定) — Unity Editor 既定で代用
- タブバー (`.tab-bar`) のドッキング模倣
