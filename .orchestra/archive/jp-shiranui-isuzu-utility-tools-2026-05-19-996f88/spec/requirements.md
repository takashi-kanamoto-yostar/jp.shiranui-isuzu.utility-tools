# IsuzuProjectBrowser — Requirements

## 目的

UE5 Content Browser に触発された、Unity Editor 用のオリジナル Project Browser EditorWindow を提供する。標準 Project ウィンドウを置き換えるのではなく、補助的な高機能ブラウザとして並走させる。本パッケージ `jp.shiranui-isuzu.utility-tools` の 1ツールとして `Editor/ProjectBrowser/` に配置する。

## ユーザー指示による最重点項目 (Top Priority)

- **UI**: UE5 Content Browser の見た目・配置・配色・操作感に可能な限り近づける。
- **動作性**: 大規模アセット (推定 5,000〜30,000 件) 環境でも 60fps のスクロール、サムネイル取得遅延を体感させない非同期パイプライン、サブミリ秒級のクリック応答。

## 機能要件 (MVP = Phase 1)

### F1. ウィンドウとレイアウト
- F1.1 `Window/Isuzu Utility Tools/Project Browser` メニューから開く EditorWindow。
- F1.2 3ペイン構成: 左=Sources Panel (フォルダツリー+Collections+Favorites)、中央=Asset View (Tiles 既定)、上部=ツールバー (検索バー / Path Bar / View Options)。
- F1.3 ペイン分割は `TwoPaneSplitView` 相当でドラッグ可変。**分割幅は各ウィンドウの ViewState (transientState) で保持** (ウィンドウ別に独立)。新規ウィンドウのデフォルト値は `ProjectSettings/IsuzuProjectBrowser.json` の `defaultViewState.sourcesPanelWidth` を初期値として読み込む。
- F1.4 複数ウィンドウ起動を許可 (Tab で複製可能)。各ウィンドウは独立した ViewState (フォルダ選択・スクロール位置・サムネイルスケール・履歴) を持ち、互いに上書きしない。プロジェクト全体の設定 (Favorites / Collections / Folder Colors) は共有し、変更は全ウィンドウへ即時通知される。

### F2. Sources Panel (フォルダツリー)
- F2.1 `Assets/` と `Packages/` をルートとするフォルダツリー。
- F2.2 展開/折りたたみ状態を永続化。
- F2.3 フォルダ右クリック: お気に入り追加/解除、カラーラベル設定 (8色プリセット+ピッカー)、新規フォルダ、リネーム、削除、エクスプローラで開く。
- F2.4 お気に入りフォルダは Sources Panel 上部の「Favorites」セクションに集約表示。
- F2.5 カラーラベルはツリー上のフォルダアイコンに反映され、Asset View のブレッドクラムにも色を伝達。

### F3. Asset View (中央ペイン)
- F3.1 Tiles ビュー (グリッド) を既定とし、List ビューを切替可能。
- F3.2 サムネイルスケールスライダ (Tiny=32px / Small=48 / Medium=64 / Large=96 / Huge=128) + 無段階スライダ。
- F3.3 Ctrl+ホイールでスケール変更。
- F3.4 `UI Toolkit ListView` で仮想化。グリッドは「行リスト」方式で、ウィンドウ幅変化時に列数再計算。
- F3.5 アセット名はサムネイル下にトリミング表示。長い名前はホバーで完全表示 (tooltip)。
- F3.6 タイプ別アイコンを左上にバッジ表示 (`AssetPreview.GetMiniTypeThumbnail`)。

### F4. 検索・フィルタ
- F4.1 ツールバー検索欄: substring 部分一致 (大文字小文字無視) を即時反映。
- F4.2 タイプフィルタチップ (Texture / Material / Prefab / Scene / Script / Audio / Animation / ScriptableObject / Folder)。複数選択 OR。
- F4.3 検索バー直下に有効フィルタチップを表示 (× で個別解除、Clear All)。
- F4.4 検索はメインスレッドをブロックしない (300件超は IEnumerator で分割評価)。連続入力時に古い検索結果が後勝ちで UI を上書きしないこと (世代管理によるキャンセル)。
- F4.5 タイプフィルタの複数選択時の評価は OR (いずれかのタイプに一致すれば通過)。検索テキストとの組合せは AND。

### F5. パスバー (Breadcrumb)
- F5.1 現在フォルダのパスをクリック可能なセグメントで表示。
- F5.2 Back / Forward ボタンで履歴移動 (最大 32 段)。
- F5.3 Alt+← / Alt+→ ショートカット。

### F6. アセット操作
- F6.1 シングルクリック=選択 (`Selection.activeObject` 同期)、ダブルクリック=`AssetDatabase.OpenAsset`。
- F6.2 Shift / Ctrl で複数選択。Ctrl+A 全選択。
- F6.3 右クリックコンテキスト: 単一のメニュー (二重表示禁止) に Isuzu 拡張項目と Unity 標準 `Assets/` 項目 (Create/Show in Explorer/Reimport/Delete/Rename 等) を統合表示する。標準項目は `EditorApplication.ExecuteMenuItem` 経由で実行する。
- F6.4 F2=Rename、Del=削除 (確認ダイアログ)、Ctrl+D=複製。
- F6.5 ドラッグ&ドロップ: Project Browser ⇔ Hierarchy / SceneView / Inspector / 既存 Project Window。`DragAndDrop.objectReferences` + `paths` 両セット。
- F6.6 OS エクスプローラから D&D でインポート (`AssetDatabase.ImportAsset`)。
- F6.7 「Find in Project」: 選択アセットを標準 Project Window でハイライト (`EditorGUIUtility.PingObject`)。

### F7. お気に入りフォルダ
- F7.1 GUID で保存し、パス変更に強い。
- F7.2 Sources Panel 上部の「Favorites」セクションに表示。並べ替え (ドラッグ) 可。

### F8. ローカル Static コレクション (MVP最小)
- F8.1 アセット GUID リストを束ねた名前付きコレクションを作成可。
- F8.2 Sources Panel 下部「Collections」セクションに表示。クリックで Asset View にメンバを表示。
- F8.3 アセット → コレクション へ D&D で追加、右クリックで削除。
- F8.4 `ProjectSettings/IsuzuProjectBrowser.json` に保存。

### F9. 設定
- F9.1 `Edit/Project Settings/Isuzu/Project Browser` に SettingsProvider 登録。
- F9.2 設定項目: 既定ビューモード、サムネイルキャッシュサイズ (1000〜10000)、Packages 表示 ON/OFF、Hidden Folders 表示 ON/OFF。

## 非機能要件

### N1. パフォーマンス (Top Priority)
- N1.1 30,000 件アセット環境でスクロール時 60fps 維持 (UI Toolkit ListView + FixedHeight 仮想化)。
- N1.2 初回ウィンドウ起動から Asset View 表示まで 500ms 以内 (5,000件想定)。
- N1.3 サムネイルロード中もスクロール継続可能。プレースホルダ→順次差し替え。
- N1.4 検索クエリ変更から結果反映まで 100ms 以内 (1,000件想定)。
- N1.5 `AssetPreview.SetPreviewTextureCacheSize(2048)` をデフォルト適用。

### N2. UI/UX (Top Priority)
- N2.1 UE5 Content Browser を参照したダーク基調の配色 (Pro Skin 前提、Personal Skin 互換も維持)。
- N2.2 選択中アセットは青系ハイライト + 1px 枠線。ホバーは弱い背景変化。
- N2.3 タイル間のマージン・パディングは USS 変数で調整可。
- N2.4 ツールバーアイコンは Unity 標準アイコン (`EditorGUIUtility.IconContent`) を優先使用。
- N2.5 すべてのインタラクションに 16ms 以内の視覚フィードバック (ホバー、押下、ドラッグ開始)。

### N3. 安定性
- N3.1 `AssetPostprocessor.OnPostprocessAllAssets` を購読し、外部での Add/Delete/Move を即時反映。
- N3.2 Domain Reload を跨いで開いたウィンドウの状態 (フォルダ選択、スクロール位置、サムネイルスケール) を `SerializeField` で復元。
- N3.3 Domain Reload 中の例外で UI が黒画面化しない (try/catch + ログ)。
- N3.4 削除済みアセットへの参照は次回起動時に自動整理。

### N4. 設計制約
- N4.1 名前空間 `IsuzuUtilityTools.ProjectBrowser`、すべて `sealed class`。
- N4.2 既存パッケージ規約 (`CODING_STANDARDS.md`、CLAUDE.md) に完全準拠。
- N4.3 永続データは `ProjectSettings/IsuzuProjectBrowser.json` のみ (Assets 配下を汚さない)。
- N4.4 ツール間依存なし。共通ロジックは `Editor/Shared/` に置く。
- N4.5 Unity 6.1 / C# 9+ / UI Toolkit を主、IMGUI は `IMGUIContainer` 経由でピンポイント併用のみ。

### N5. アクセシビリティ
- N5.1 主要操作 (検索フォーカス、ビュー切替、Back/Forward、Rename、Delete) にショートカット。
- N5.2 すべてのアイコンボタンに tooltip。

## スコープ外 (Phase 2 以降)

- 高度な検索構文パーサ (`Key Op Value`, AND/OR/NOT)
- Dynamic Collection、Shared Collection
- Reference Viewer、Size Map、Migrate、Property Matrix
- Columns ビュー、VCS バッジ、サムネイル編集
- マルチカーソル/インライン編集

## 受入基準 (MVP)

1. メニューから開ける。
2. 3ペイン構成が表示され、ドラッグでサイズ変更できる。
3. `Assets/` 配下のフォルダツリーが表示され、選択でアセット一覧が更新される。
4. Tiles ビューでサムネイル表示、スケールスライダで拡縮できる。
5. テキスト検索とタイプフィルタが動作する。
6. 標準 Project Window と同様の右クリックメニューが表示され、Create/Show in Explorer が動作する。
7. アセットを Hierarchy / SceneView へ D&D できる。
8. フォルダにお気に入り/カラーラベルを設定でき、ウィンドウを閉じて開き直しても保持される。
9. ローカル Static コレクションを作成でき、アセットを追加/削除/表示できる。
10. 5,000 件以上のアセットを含むプロジェクトでスクロール時 60fps を維持する (Profiler で確認)。
11. Domain Reload 後にウィンドウ状態が復元される。
12. すべて `IsuzuUtilityTools.ProjectBrowser` 名前空間下にあり、`Editor/IsuzuUtilityTools.Editor.asmdef` でビルドできる。
