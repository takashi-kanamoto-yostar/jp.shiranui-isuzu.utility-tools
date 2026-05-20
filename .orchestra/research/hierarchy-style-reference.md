# ProjectBrowser スタイル参照 (色・レイアウト・ファイル構成)

新Hierarchyツールの実装で踏襲する既存パッケージのスタイル基準。

## カラーパレット (ProjectBrowserStyles.cs)

```csharp
BackgroundDark    = new Color(0.169f, 0.169f, 0.169f);
BackgroundAlt     = new Color(0.207f, 0.207f, 0.207f);
Foreground        = new Color(0.831f, 0.831f, 0.831f);
ForegroundDim     = new Color(0.604f, 0.604f, 0.604f);
Selection         = new Color(0.173f, 0.365f, 0.529f);
SelectionBorder   = new Color(0.302f, 0.557f, 0.796f);
Hover             = new Color(0.227f, 0.227f, 0.227f);
Accent            = new Color(0.306f, 0.788f, 0.690f);
```

USS変数として `--isuzu-*` 接頭辞で公開 (ProjectBrowserUSS.uss)。新Hierarchyも同じパレットを採用。

## レイアウト構造 (ProjectBrowserWindow.cs)

```
[Toolbar 30px]                  ← ナビ・検索・ビューモード
[TwoPaneSplitView (水平)]
  ├─ [SourcesPanel 120-480px]  ← フォルダツリー+コレクション
  └─ [縦レイアウト]
      ├─ [PathBar 26px]
      ├─ [FilterChipRow 可変]
      └─ [AssetView 可変]      ← Tiles/List/Details
[StatusBar 20px]                ← アイテム数
```

## UIToolkit ベース

- 全面 UI Toolkit (IMGUI未使用)
- TreeView (FolderTreeView.cs)
- ListView (Tilesビュー)
- MultiColumnListView (List/Detailsビュー)
- USS+C#でスタイリング

## 永続化パターン

`ProjectBrowserSettings.cs`:
- 保存先: `ProjectSettings/IsuzuProjectBrowser.json`
- 形式: `JsonUtility.ToJson()`
- 内容: お気に入り、フォルダ色、コレクション、ViewState (Scale/Mode/PanelWidth)

新Hierarchyも `ProjectSettings/IsuzuOriginalHierarchy.json` に保存。

## ファイル構成基準 (23ファイル、6300行)

各モジュール < 800行で責務分割:

| カテゴリ | 例 |
|---------|-----|
| Window | ProjectBrowserWindow.cs (426行) |
| View | AssetView.cs, SourcesPanel.cs, FiltersPanel.cs |
| Data | ProjectBrowserData.cs, ProjectBrowserDatabase.cs |
| UI Element | AssetTile.cs, FolderTreeView.cs, ProjectBrowserToolbar.cs |
| Controller | DragAndDropController.cs, ContextMenuController.cs, FilterEngine.cs |
| Util | NavigationHistory.cs, ThumbnailCache.cs |
| Settings | ProjectBrowserSettings.cs, ProjectBrowserStyles.cs |

新Hierarchyも同様の責務分割で実装。
