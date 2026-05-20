# Design: OriginalHierarchy UE5スタイル刷新

## アプローチ

既存実装は維持。スタイル層 (USS + Styles.cs + TreeView列定義 + アイコン色マッピング) のみ刷新する。

## 変更ファイル

### 1. `OriginalHierarchyStyles.cs`
UE5配色に合わせて Color 定数を更新。

```csharp
internal static class OriginalHierarchyStyles
{
    // UE5 Outliner palette
    internal static readonly Color BackgroundDark      = HexColor("#1a1a1a");
    internal static readonly Color BackgroundToolbar   = HexColor("#252525");
    internal static readonly Color BackgroundHeader    = HexColor("#222222");
    internal static readonly Color Foreground          = HexColor("#cccccc");
    internal static readonly Color ForegroundActive    = HexColor("#eeeeee");
    internal static readonly Color ForegroundDim       = HexColor("#999999");
    internal static readonly Color ForegroundIcon      = HexColor("#555555");
    internal static readonly Color ForegroundIconHover = HexColor("#aaaaaa");
    internal static readonly Color Selection           = HexColor("#1e4a6e");
    internal static readonly Color Hover               = HexColor("#2a2a2a");
    internal static readonly Color BorderStrong        = HexColor("#111111");
    internal static readonly Color BorderWeak          = HexColor("#333333");
    internal static readonly Color BorderInput         = HexColor("#3a3a3a");
    internal static readonly Color LinkText            = HexColor("#5a9fd4");

    // Icon accents (component-based coloring)
    internal static readonly Color AccentScene      = HexColor("#e8a030"); // World/Scene/Camera
    internal static readonly Color AccentLight      = HexColor("#e8c050"); // Light/Sun
    internal static readonly Color AccentMesh       = HexColor("#6aaedc"); // MeshRenderer
    internal static readonly Color AccentVolume     = HexColor("#8aaac8"); // VolumetricFog/Volume
    internal static readonly Color AccentFolder     = HexColor("#cccccc");
    internal static readonly Color AccentDefault    = HexColor("#888888");

    internal const string UssPath = "Packages/jp.shiranui-isuzu.utility-tools/Editor/OriginalHierarchy/OriginalHierarchyUSS.uss";

    private static Color HexColor(string hex) { /* parse #RRGGBB */ }
}
```

### 2. `OriginalHierarchyUSS.uss`
USS変数を UE5 配色に書き換え。

```css
:root {
    --isuzu-bg-dark:        rgb(26, 26, 26);
    --isuzu-bg-toolbar:     rgb(37, 37, 37);
    --isuzu-bg-header:      rgb(34, 34, 34);
    --isuzu-fg:             rgb(204, 204, 204);
    --isuzu-fg-active:      rgb(238, 238, 238);
    --isuzu-fg-dim:         rgb(153, 153, 153);
    --isuzu-fg-icon:        rgb(85, 85, 85);
    --isuzu-fg-icon-hover:  rgb(170, 170, 170);
    --isuzu-selection:      rgb(30, 74, 110);
    --isuzu-hover:          rgb(42, 42, 42);
    --isuzu-border-strong:  rgb(17, 17, 17);
    --isuzu-border-weak:    rgb(51, 51, 51);
    --isuzu-border-input:   rgb(58, 58, 58);
    --isuzu-link:           rgb(90, 159, 212);
}

.hierarchy-window {
    background-color: var(--isuzu-bg-dark);
    color: var(--isuzu-fg);
    border-width: 1px;
    border-color: rgb(68, 68, 68);
    border-radius: 4px;
}

.hierarchy-toolbar {
    background-color: var(--isuzu-bg-toolbar);
    border-bottom-width: 1px;
    border-bottom-color: var(--isuzu-border-strong);
    height: 30px;
    padding-left: 6px;
    padding-right: 6px;
}

.hierarchy-toolbar__search {
    background-color: var(--isuzu-bg-dark);
    border-width: 1px;
    border-color: var(--isuzu-border-input);
    border-radius: 3px;
    height: 22px;
    flex-grow: 1;
}

/* MultiColumnTreeView ヘッダー */
.hierarchy-treeview .unity-multi-column-header {
    background-color: var(--isuzu-bg-header);
    border-bottom-width: 1px;
    border-bottom-color: var(--isuzu-border-weak);
    height: 24px;
}

.hierarchy-treeview .unity-multi-column-header__column-title {
    color: var(--isuzu-fg-dim);
    font-size: 11px;
}

/* 行 */
.hierarchy-row { height: 22px; }
.hierarchy-row:hover { background-color: var(--isuzu-hover); }
.unity-collection-view__item--selected > .hierarchy-row { background-color: var(--isuzu-selection); }
.unity-collection-view__item--selected > .hierarchy-row .hierarchy-label { color: var(--isuzu-fg-active); }

.hierarchy-label { color: var(--isuzu-fg); font-size: 12px; }
.hierarchy-label--folder { color: var(--isuzu-fg-active); -unity-font-style: bold; }

.hierarchy-icon { width: 16px; height: 16px; }
.hierarchy-icon--visibility-on { -unity-background-image-tint-color: var(--isuzu-fg-icon-hover); }
.hierarchy-icon--visibility-off { -unity-background-image-tint-color: var(--isuzu-fg-icon); opacity: 0.3; }

.hierarchy-statusbar {
    background-color: var(--isuzu-bg-toolbar);
    border-top-width: 1px;
    border-top-color: var(--isuzu-border-strong);
    height: 20px;
    color: var(--isuzu-fg-dim);
}
```

### 3. `HierarchyTreeView.cs` カラム構成変更

#### Before
```
Visibility (24px, fixed) | Lock (24px, fixed) | Name (stretch) | Tag (80px) | Layer (80px)
```

#### After (MVP)
```
Visibility (28px, fixed) | Lock (28px, fixed) | Name (stretch) | Type (160px)
```

Tag/Layer 列は削除する。要件の「カラム表示/非表示」機能を維持するため、ヘッダー右クリックメニューは既存実装を流用。

#### Type列の bindCell
```csharp
private Column CreateTypeColumn()
{
    return new Column
    {
        name = "type",
        title = "Type",
        width = 160f,
        minWidth = 80f,
        makeCell = () => {
            var label = new Label();
            label.AddToClassList("hierarchy-type-label");
            return label;
        },
        bindCell = (element, index) => {
            var node = this.GetNodeAtIndex(index);
            var label = (Label)element;

            if (node?.Kind == NodeKind.GameObject && node.GameObject != null)
            {
                label.text = GetPrimaryComponentTypeName(node.GameObject);
            }
            else if (node?.Kind == NodeKind.Scene)
            {
                label.text = "Scene";
            }
            else if (node?.Kind == NodeKind.Folder)
            {
                label.text = "Folder";
            }
            else
            {
                label.text = string.Empty;
            }
        },
    };
}

private static string GetPrimaryComponentTypeName(GameObject go)
{
    // Transform 以外で最初に見つかった Component の型名を返す。なければ "GameObject"
    var components = go.GetComponents<Component>();

    foreach (var c in components)
    {
        if (c == null || c is Transform) continue;
        return c.GetType().Name;
    }

    return "GameObject";
}
```

### 4. アイコン色マッピング

`HierarchyTreeView.cs` の Name列 makeCell/bindCell で、Image の `tintColor` を コンポーネント種別に応じて変更。

```csharp
private static Color GetIconAccent(HierarchyNode node)
{
    if (node.Kind == NodeKind.Scene) return OriginalHierarchyStyles.AccentScene;
    if (node.Kind == NodeKind.Folder) return OriginalHierarchyStyles.AccentFolder;
    if (node.Kind != NodeKind.GameObject || node.GameObject == null)
        return OriginalHierarchyStyles.AccentDefault;

    var go = node.GameObject;

    if (go.GetComponent<Light>() != null) return OriginalHierarchyStyles.AccentLight;
    if (go.GetComponent<Camera>() != null) return OriginalHierarchyStyles.AccentScene;
    if (go.GetComponent<Renderer>() != null) return OriginalHierarchyStyles.AccentMesh;

    // UnityEngine.Rendering.Volume (URP/HDRP) — null check で対応
    var volumeType = Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime");
    if (volumeType != null && go.GetComponent(volumeType) != null) return OriginalHierarchyStyles.AccentVolume;

    return OriginalHierarchyStyles.AccentDefault;
}
```

Name列の bindCell で Image (アイコン) の `style.unityBackgroundImageTintColor = GetIconAccent(node)` を設定。

## イベント・データフロー

変更なし。既存の `Database → Filter → TreeView` フローを維持。

## 互換性

- `OriginalHierarchyData.ColumnState` に既存 "tag" / "layer" が永続化されていた場合、起動時に該当列は存在しないため `SetColumnsState` で `FindColumn(state.Key)` が null を返してスキップされる (既存実装で対応済み)。
- 新規追加の "type" 列は、永続化がない初回は既定幅 160px で表示。

## テスト

EditMode テストは省略 (MVP)。手動確認項目:
1. ウィンドウを開いて配色が UE5 風になっている (黒ベース、青選択)
2. Type列にコンポーネント名が表示される (例: Light, Camera, MeshFilter等)
3. Camera 所持GO のアイコンがオレンジ、Light がイエロー、MeshRenderer がブルー
4. ホバー時に行が `#2a2a2a` に変わる
5. 既存機能 (フォルダ作成、検索、Visibility切替) が動作する
