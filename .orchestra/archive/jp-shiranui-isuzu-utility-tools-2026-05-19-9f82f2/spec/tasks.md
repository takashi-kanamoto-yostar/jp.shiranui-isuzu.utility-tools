# Tasks: UE5スタイル刷新

## T1. Styles 定数刷新

**ファイル**: `Editor/OriginalHierarchy/OriginalHierarchyStyles.cs`

- Color 定数を UE5 配色に書き換え (BackgroundDark, BackgroundToolbar, BackgroundHeader, Selection, Hover, ForegroundDim 等)
- アイコンアクセントカラー追加 (AccentScene, AccentLight, AccentMesh, AccentVolume, AccentFolder, AccentDefault)
- `HexColor(string)` ヘルパ追加 (内部 ColorUtility.TryParseHtmlString)

**検収**: コンパイル通る、色定数が新値になっている

## T2. USS 刷新

**ファイル**: `Editor/OriginalHierarchy/OriginalHierarchyUSS.uss`

- `:root` の `--isuzu-*` 変数を UE5 配色に
- `.hierarchy-window`, `.hierarchy-toolbar`, `.hierarchy-row`, `.hierarchy-label`, `.unity-multi-column-header` 等のスタイル更新
- 行高 22px、ヘッダー高 24px、Toolbar高 30px に統一
- ProjectBrowserUSS との独立性確保 (`:root` ではなく `.hierarchy-window` スコープでも可)

**検収**: Unity でウィンドウを開いて配色変化が見える

## T3. TreeView カラム構成変更 + Type列追加

**ファイル**: `Editor/OriginalHierarchy/HierarchyTreeView.cs`

- `CreateTagColumn` / `CreateLayerColumn` を削除
- `CreateTypeColumn` を新規追加 (幅 160px、最小 80px、resizable)
- `BuildColumns` を `[Visibility, Lock, Name, Type]` の4列に
- `GetPrimaryComponentTypeName(GameObject)` ヘルパ追加
- ColumnVisibility / ColumnLock 幅を 24 → 28 に変更

**検収**: Type列にコンポーネント名表示、Tag/Layer は表示されない

## T4. アイコン色マッピング

**ファイル**: `Editor/OriginalHierarchy/HierarchyTreeView.cs`

- Name列の bindCell でアイコン Image の `style.unityBackgroundImageTintColor` を `GetIconAccent(node)` で設定
- `GetIconAccent(HierarchyNode)` private static メソッド追加
- Scene/Folder/Light/Camera/Renderer/Volume 等の判定ロジック

**検収**: Light は黄色、Camera/Scene はオレンジ、MeshRenderer は青、フォルダは白で表示

## 並列化

- T1, T2 並列可
- T3, T4 は T1, T2 完了後 (同じファイルを編集するため T3 → T4 順次でOK)

## チーム編成

単一の Lead worker (Opus) で4タスクとも対応。スタイル刷新は密結合で並列化メリットが薄い。
