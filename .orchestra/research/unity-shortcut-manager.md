# Unity 公式 ShortcutManager 利用ノート

調査対象: `H:\Unity Projects\UnitySource\Modules\ShortcutManagerEditor\` および `H:\Unity Projects\UnitySource\Editor\Mono\` 配下の実利用箇所。
名前空間は `UnityEditor.ShortcutManagement`。

---

## 1. `[Shortcut]` 属性パターン

### 1.1 コンストラクタの種類

`ShortcutAttribute` には以下のオーバーロードがある (ShortcutAttribute.cs:36-59):

| シグネチャ | 用途 |
|-----------|------|
| `ShortcutAttribute(string id, Type context = null)` | デフォルトキー無し。ユーザーが Shortcuts Manager で割り当てる前提。 |
| `ShortcutAttribute(string id, Type context, KeyCode key, ShortcutModifiers mods = None)` | 最もよく使う形。context + 既定キー。 |
| `ShortcutAttribute(string id, Type context, string tag, KeyCode key, ...)` | tag 付き (priorityContext やタググルーピング用)。 |
| `ShortcutAttribute(string id, KeyCode key, ShortcutModifiers mods = None)` | グローバル (context = null)。 |

`ShortcutAttribute` は `AllowMultiple = true` (ShortcutAttribute.cs:14) なので同一メソッドに複数指定可能 (異なるキーや異なる context へバインドできる)。

属性は `[InitializeOnLoad]` のタイミングで `ShortcutAttributeDiscoveryProvider` がリフレクションで全 Method を走査して登録する (ShortcutController.cs:163, 222-228)。**Editor 起動時に静的メソッドのみが拾われる**点に注意 (`Delegate.CreateDelegate(typeof(Action), null, methodInfo)` で null target で生成: ShortcutAttribute.cs:85)。

### 1.2 基本形 + コード例

EditorWindow を context にする最小例 (`AnimEditor.cs:884-892` の実例パターン):

```csharp
namespace IsuzuUtilityTools.OriginalHierarchy
{
    public class OriginalHierarchyWindow : EditorWindow
    {
        [Shortcut("IsuzuTools/OriginalHierarchy/Rename",
                  typeof(OriginalHierarchyWindow),
                  KeyCode.F2)]
        static void RenameShortcut(ShortcutArguments args)
        {
            // args.context は EditorWindow のインスタンス (OriginalHierarchyWindow)
            var window = args.context as OriginalHierarchyWindow;
            window?.BeginRenameSelected();
        }
    }
}
```

`ShortcutArguments.context` には `ContextManager.GetContextInstanceOfType(...)` が解決したインスタンスが入る (ContextManager.cs:192-216)。EditorWindow context の場合は `m_FocusedWindow.Target` がそのまま渡る (ContextManager.cs:200-201)。

### 1.3 context 引数の役割

`context` は「このショートカットが反応する条件」を示す Type。`Discovery` 時に有効性チェックされ (DiscoveryInvalidShortcutReporter.cs:69-103)、context として許される型は次の **3 種のみ**:

1. `null` → グローバル (常に有効)。
2. `EditorWindow` の派生型 → そのウィンドウがフォーカスされている時のみ有効。
3. `IShortcutContext` 実装型 → `active` プロパティが `true` の時のみ有効。

**禁則** (DiscoveryInvalidShortcutReporter.cs:86): 同じクラスが `EditorWindow` から派生し、かつ `IShortcutContext` を実装することはできない。Window 自体に高度な active 判定が必要なら、**別クラスに `IShortcutContext` を実装**して `RegisterContext` する (詳細は §2-§3)。

### 1.4 `[ClutchShortcut]` との違い

`ClutchShortcutAttribute : ShortcutAttribute` (ShortcutAttribute.cs:98-135)。

| 観点 | `[Shortcut]` | `[ClutchShortcut]` |
|-----|--------------|-------------------|
| 発火タイミング | キー押下 1 回で 1 アクション (`ShortcutType.Action`) | キー押下中だけ context が有効、離すと解除 (`ShortcutType.Clutch`) |
| メソッドシグネチャ | `void M()` または `void M(ShortcutArguments)` | `void M(ShortcutArguments args)` 必須。`args.stage` で `Begin`/`End` を判定 |
| 用途 | コマンド実行 (Rename, Delete, Duplicate 等) | 修飾キーを押している間だけツールモード切替 (例: Maya 流の Space, Alt パン) |

`ShortcutType` は `Action`/`Clutch`/`Menu` の 3 値 (ShortcutEntry.cs:21-26)。`Menu` は `[MenuItem]` 経由で内部生成される (`ShortcutType.Menu`)。

---

## 2. `IShortcutContext` 実装

### 2.1 最小定義

```csharp
public interface IShortcutContext { bool active { get; } }
```
(IShortcutContext.cs:10-13)

### 2.2 EditorWindow が自前で実装する正攻法 → **不可**

§1.3 の通り、`EditorWindow` 派生クラスに `IShortcutContext` を実装すると Discovery で「invalid context」として弾かれ Debug.LogWarning が出る (DiscoveryInvalidShortcutReporter.cs:86)。

**Window 自身を context にしたい場合は、context 引数に `typeof(WindowType)` を直接渡せばよい**。これだけで「フォーカス時のみ有効」が成立する (ContextManager.cs:200-201)。`IShortcutContext` を実装する必要が無い。

### 2.3 別クラスで `IShortcutContext` を実装するパターン

「フォーカス + 追加条件 (トグルが ON、リネーム中ではない、フォーカスは別 Window だが Hover している、等)」が要件の場合に使う。

公式実例 `ShortcutContextSample.cs:7-19`:

```csharp
public class CustomShortcutContext : IShortcutContext
{
    public bool active
    {
        get
        {
            if (!(EditorWindow.focusedWindow is ShortcutContextSample view))
                return false;
            return view.toggleValue;   // 追加条件
        }
    }
}

[Shortcut("Custom/Sample", typeof(CustomShortcutContext), KeyCode.Mouse1)]
static void SampleShortcut(ShortcutArguments args) { ... }
```

`OverlayShortcutContext` (EditorWindow.cs:1415-1436) も同じ構造。`active` getter 内で focusedWindow を見て、加えて `ISupportsOverlays` を実装しているかを判定している。getter は呼ばれる度に評価される (Trigger.cs が key event 毎に context 解決する) のでロジックは軽量に保つ。

### 2.4 `active` プロパティの判定基準

- **同期的に高速に評価できること**。`Trigger.HandleKeyEvent` の度に各 context の `active` が読まれる。
- 通常は `EditorWindow.focusedWindow is MyWindow w && w.someState` の形。
- マウスイベント (`KeyCode.Mouse0-6`) でも context active 判定が走る (Trigger.cs:53-61)。

### 2.5 複数 Window が同じ Shortcut id を持つ場合

`Identifier.path` (= shortcut id) は **グローバルに一意**。重複すると `ReportIdentifierConflict` (DiscoveryInvalidShortcutReporter.cs:57-61) で「後勝ち」で無視される。`displayName` も同じ。**だから ID は必ず prefix 付きで衝突を避ける** (§4 参照)。

別 Window でも同じキーを使いたい場合は、**別 ID を割り当てる** (例: `IsuzuTools/OriginalHierarchy/Rename` と `IsuzuTools/ProjectBrowser/Rename` は別 ID)。Unity は同じキー (例: `F2`) を「異なる context」に複数登録することを許す (`ConflictResolver` がコンテキスト集合の重なりだけ警告する: ContextManager.cs:99-110)。

---

## 3. `ContextManager` 登録

### 3.1 静的 (属性のみ)

`typeof(MyWindow)` または `typeof(MyShortcutContext)` を `[Shortcut]` の context に渡しただけでは **`IShortcutContext` インスタンスは自動登録されない**。

- EditorWindow context: `EditorApplication.globalEventHandler` 経由で毎フレーム `contextManager.SetFocusedWindow(EditorWindow.focusedWindow)` が呼ばれている (ShortcutController.cs:138)。**フォーカスだけで成立するので登録不要**。
- `IShortcutContext` context: `ContextManager.m_ToolContexts` または `m_PriorityContexts` に登録されたインスタンスから `GetType()` が一致するものが検索される (ContextManager.cs:168-190)。**登録しないとヒットしない**。

### 3.2 動的 (`ShortcutManager.RegisterContext` / `RegisterToolContext`)

`IShortcutContext` 実装インスタンスを登録する公開 API:

```csharp
ShortcutManager.RegisterContext(myContextInstance);    // ShortcutManager.cs:67
ShortcutManager.UnregisterContext(myContextInstance);  // ShortcutManager.cs:69
```

内部では `ShortcutIntegration.instance.contextManager.RegisterToolContext(context)` を呼ぶ (ShortcutManager.cs:67, ContextManager.cs:125-137)。

呼び出すタイミング:

- `EditorWindow.OnEnable` で `RegisterContext`、`OnDisable` で `UnregisterContext` (ShortcutContextSample.cs:45-53)。
- もしくは `[InitializeOnLoadMethod]` + `EditorApplication.delayCall` で常駐登録 (EditorWindow.cs:1305-1310 の `OverlayShortcutContext` がこの方式)。

`PriorityContext` 属性を付けた IShortcutContext は `m_PriorityContexts` 側に入り (ContextManager.cs:130-137)、通常の ToolContext より優先される (Discovery 後の解決順)。Isuzu 用途では基本不要。

### 3.3 使い分け早見表

| ケース | 方式 |
|--------|-----|
| OriginalHierarchyWindow にフォーカス中だけ動けば OK | `[Shortcut(id, typeof(OriginalHierarchyWindow), KeyCode.F2)]` のみ。`IShortcutContext` 実装も登録も不要。 |
| Window フォーカス + 追加条件 (リネーム編集中は無効、等) | 別クラス `OriginalHierarchyShortcutContext : IShortcutContext` を作り、`OnEnable` で `RegisterContext`、`OnDisable` で `UnregisterContext`。 |
| 複数 Window をまたぐ一括コンテキスト (例: 任意の Isuzu Window がフォーカス) | 別クラス `IsuzuToolsShortcutContext : IShortcutContext` で `active` 内で `focusedWindow is XxxWindow or YyyWindow` を判定し、`[InitializeOnLoadMethod]` で永続登録。 |

---

## 4. 既存ショートカットとの競合回避

### 4.1 予約 prefix

- `"Main Menu/"` は予約 prefix (Discovery.cs:14, 36-46)。Menu 由来のショートカット以外でこの prefix を使うと「Ignoring shortcut attribute with identifier using reserved prefix」警告が出て登録されない。
- Unity 標準 ID は `"Scene View/..."`, `"Hierarchy View/..."`, `"Animation/..."`, `"Grid and Snap/..."`, `"Overlays/..."`, `"Camera/..."` などコンポーネント/機能名 prefix を使っている (SceneHierarchy.cs:1860, GridShortcuts.cs:8 など)。

### 4.2 危険な ID (避けるべき名前)

| 危険 prefix | 理由 |
|-----------|------|
| `Main Menu/...` | 予約。警告 + 無視。 |
| `Hierarchy View/...` | Unity 公式 SceneHierarchy が使用中。重複すると後勝ちで無視 + 警告。 |
| `Scene View/...` | SceneView が大量に登録。 |
| `Project Browser/...` | Unity 公式 ProjectBrowser が使用 (推定。実 ID は menu 経由が多いが避けるのが無難)。 |
| `Animation/...`, `Grid and Snap/...`, `Camera/...`, `Overlays/...` | 各機能が登録済み。 |

### 4.3 推奨 prefix

**`"IsuzuTools/<ToolName>/<Action>"`** を採用する。

- Unity 標準と衝突しない。
- Shortcuts Manager の UI でツリー表示時に `IsuzuTools` グループにまとめて表示される (`/` がツリー区切り)。
- ID は表示名にもなる (`displayName` 未指定時は `identifier` がそのまま使われる: ShortcutAttribute.cs:33)。

### 4.4 デフォルトキーの衝突

- `Ctrl+D` (= `KeyCode.D, ShortcutModifiers.Action`) は `Main Menu/Edit/Duplicate` に予約済み。**自分の context に同じバインドを設定するのは可** (`ContextManager.DoContextsConflict` が context 階層を見て判定: ContextManager.cs:99-110)。ただしユーザーから見ると同じキーが 2 つ意味を持つので混乱しやすい。
- 推奨: **デフォルトキーは出来るだけ未割当か、ツール独自キー (F2, F3, Delete, Enter 等のシングル) のみ** を渡し、修飾キー込みの bind はユーザー任せにする (`[Shortcut(id, typeof(Ctx))]` のように既定キー無しで宣言する形が UnitySource 内で多用されている: SceneHierarchy.cs:1860 等)。
- どうしても修飾キーが必要なら `ShortcutModifiers.Action` (= Win/Linux: Ctrl, Mac: Cmd) を使うとクロスプラットフォームに自然になる (ShortcutEntry.cs:218-226)。

### 4.5 ユーザー再割り当て前提

ユーザーは Shortcuts Manager (Edit > Shortcuts) で全 ID にキーを再割り当て可能 (ShortcutManager.cs:251 `RebindShortcut`、ShortcutProfile に保存)。**デフォルトキーが衝突しても致命傷ではない**: Conflict Resolver Window がユーザーに選択を促す (ConflictResolver.cs)。
ただし「警告ゼロで快適に使える初期状態」を目指すなら §4.4 の推奨に従い、最初から競合させない方が良い。

### 4.6 `ReserveModifiers`

`[ReserveModifiers(ShortcutModifiers.Shift)]` をメソッドまたは context クラスに付けると、その修飾キーが押されていてもショートカットを発火させる (ReserveModifiersAttribute.cs)。ドラッグ中の Shift スナップ等で使うが、Isuzu の通常コマンドでは不要。

---

## 5. Isuzu の OriginalHierarchy/ProjectBrowser に適用する具体方針

### 5.1 ショートカット定義クラスの置き場所

- **ツール固有のショートカットは、ツールフォルダ内に `*Shortcuts.cs` 単一ファイル**を新設して集約する:
  - `Editor/OriginalHierarchy/OriginalHierarchyShortcuts.cs`
  - `Editor/ProjectBrowser/ProjectBrowserShortcuts.cs`
- 名前空間はパッケージ規約通り `IsuzuUtilityTools.OriginalHierarchy` / `IsuzuUtilityTools.ProjectBrowser`。
- クラスは `internal static partial class` で良い。`[Shortcut]` メソッドは `static` 必須 (ShortcutAttribute.cs:85 の `Delegate.CreateDelegate(..., null, methodInfo)` で第 2 引数が null のため)。
- Window 側コマンド本体はインスタンスメソッドで実装し、`static` shortcut から `EditorWindow.focusedWindow as OriginalHierarchyWindow` 経由で呼ぶ (`SceneHierarchy.cs:1860-1865` の `SceneHierarchyWindow.lastInteractedHierarchyWindow?.Repaint()` パターン)。

### 5.2 IShortcutContext 実装方針

**第 1 選択 = `typeof(Window)` を直接使う (IShortcutContext 不要)**。

- `OriginalHierarchyWindow` も `ProjectBrowserWindow` も `EditorWindow` 派生。フォーカス判定だけで十分なケースが大半 (Rename / Delete / Duplicate / Refresh / Navigate Back/Forward 等)。
- 例: `[Shortcut("IsuzuTools/OriginalHierarchy/Rename", typeof(OriginalHierarchyWindow), KeyCode.F2)]`。

**第 2 選択 = 追加条件付き context を作る (リネーム編集中はキー入力をテキスト編集に渡したい等の場合のみ)**。

- 別ファイル `OriginalHierarchyShortcutContext.cs` を作り `IShortcutContext` を実装。
- `active` getter で `focusedWindow is OriginalHierarchyWindow w && !w.IsEditingName` のような条件を書く。
- Window の `OnEnable` で `ShortcutManager.RegisterContext(m_Context)`、`OnDisable` で `UnregisterContext`。Window インスタンスごとに保持 (`OverlayShortcutContext` 実装と同様)。

複数 Window インスタンスが同時に開く可能性は低い (Editor Window は通常 1 個) が、`Resources.FindObjectsOfTypeAll` で複数取得可能な前提で、context インスタンスは「Window インスタンスに紐づくフィールド」として持つのが安全。

### 5.3 列挙すべき ID リスト

以下を Shortcut ID として定義する。すべて `IsuzuTools/<Tool>/<Action>` prefix。

#### 5.3.1 OriginalHierarchy 用 (`typeof(OriginalHierarchyWindow)` を context に)

| ID | 既定キー (案) | 動作 |
|----|--------------|------|
| `IsuzuTools/OriginalHierarchy/Rename` | `F2` | 選択 GameObject のリネーム開始 |
| `IsuzuTools/OriginalHierarchy/Delete` | `Delete` | 選択 GameObject 削除 |
| `IsuzuTools/OriginalHierarchy/Duplicate` | なし (ユーザー設定) | 選択 GameObject 複製 (Ctrl+D との競合回避のため既定無し) |
| `IsuzuTools/OriginalHierarchy/Copy` | なし | 選択 GameObject コピー |
| `IsuzuTools/OriginalHierarchy/Paste` | なし | コピー済みをペースト |
| `IsuzuTools/OriginalHierarchy/Cut` | なし | カット |
| `IsuzuTools/OriginalHierarchy/SelectAll` | なし (Ctrl+A 衝突回避) | 表示中の全 GameObject 選択 |
| `IsuzuTools/OriginalHierarchy/FocusSearch` | `F` | Toolbar 検索フィールドへフォーカス移動 |
| `IsuzuTools/OriginalHierarchy/ClearSearch` | `Escape` | 検索クリア |
| `IsuzuTools/OriginalHierarchy/FrameSelected` | なし | 選択をスクロールでフレーミング |
| `IsuzuTools/OriginalHierarchy/ExpandAll` | なし | 全展開 |
| `IsuzuTools/OriginalHierarchy/CollapseAll` | なし | 全折りたたみ |
| `IsuzuTools/OriginalHierarchy/ToggleActive` | `Alt+Shift+A` | 選択 GameObject の `activeSelf` 反転 |
| `IsuzuTools/OriginalHierarchy/CreateEmpty` | なし | 空 GameObject 生成 (Ctrl+Shift+N と被るので既定無し) |
| `IsuzuTools/OriginalHierarchy/CreateChild` | なし | 選択下に子を作る |
| `IsuzuTools/OriginalHierarchy/MoveUp` | `Alt+UpArrow` | 兄弟順を上へ |
| `IsuzuTools/OriginalHierarchy/MoveDown` | `Alt+DownArrow` | 兄弟順を下へ |
| `IsuzuTools/OriginalHierarchy/ToggleVirtualFolder` | なし | 仮想フォルダ折りたたみ切替 |

#### 5.3.2 ProjectBrowser 用 (`typeof(ProjectBrowserWindow)` を context に)

| ID | 既定キー (案) | 動作 |
|----|--------------|------|
| `IsuzuTools/ProjectBrowser/Rename` | `F2` | 選択 Asset のリネーム |
| `IsuzuTools/ProjectBrowser/Delete` | `Delete` | 選択 Asset 削除 |
| `IsuzuTools/ProjectBrowser/Duplicate` | なし | Asset 複製 |
| `IsuzuTools/ProjectBrowser/Copy` | なし | Asset コピー |
| `IsuzuTools/ProjectBrowser/Paste` | なし | Asset ペースト |
| `IsuzuTools/ProjectBrowser/Cut` | なし | Asset カット |
| `IsuzuTools/ProjectBrowser/SelectAll` | なし | 表示中の全 Asset 選択 |
| `IsuzuTools/ProjectBrowser/FocusSearch` | `F` | Toolbar 検索フィールドへフォーカス |
| `IsuzuTools/ProjectBrowser/ClearSearch` | `Escape` | 検索クリア |
| `IsuzuTools/ProjectBrowser/NavigateBack` | `Alt+LeftArrow` | NavigationHistory.Back |
| `IsuzuTools/ProjectBrowser/NavigateForward` | `Alt+RightArrow` | NavigationHistory.Forward |
| `IsuzuTools/ProjectBrowser/NavigateUp` | `Alt+UpArrow` | 親フォルダへ |
| `IsuzuTools/ProjectBrowser/Refresh` | `F5` | AssetDatabase.Refresh + リスト再構築 |
| `IsuzuTools/ProjectBrowser/RevealInExplorer` | なし | EditorUtility.RevealInFinder |
| `IsuzuTools/ProjectBrowser/OpenAsset` | `Enter` | AssetDatabase.OpenAsset |
| `IsuzuTools/ProjectBrowser/ToggleFavorite` | なし | お気に入りトグル |
| `IsuzuTools/ProjectBrowser/CycleSortMode` | なし | AssetSorter のソート種別を一巡 |
| `IsuzuTools/ProjectBrowser/CycleViewMode` | なし | Tile / List 等の表示切替 |
| `IsuzuTools/ProjectBrowser/ZoomIn` | `Ctrl+=` | サムネサイズ +1 |
| `IsuzuTools/ProjectBrowser/ZoomOut` | `Ctrl+-` | サムネサイズ -1 |

#### 5.3.3 グローバル (任意、context = null)

| ID | 既定キー (案) | 動作 |
|----|--------------|------|
| `IsuzuTools/Global/OpenOriginalHierarchy` | なし | OriginalHierarchyWindow を表示 |
| `IsuzuTools/Global/OpenProjectBrowser` | なし | ProjectBrowserWindow を表示 |
| `IsuzuTools/Global/OpenColoredConsole` | なし | ColoredConsoleWindow を表示 |

グローバル shortcut は priority が `DefaultGlobalPriority = 1_000_000`、context 付きは `DefaultContextPriority = 1_000` で context 付きが先に解決される (ShortcutAttribute.cs:189-201)。

### 5.4 実装テンプレ

```csharp
// Editor/OriginalHierarchy/OriginalHierarchyShortcuts.cs
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    internal static class OriginalHierarchyShortcuts
    {
        const string Prefix = "IsuzuTools/OriginalHierarchy/";

        [Shortcut(Prefix + "Rename", typeof(OriginalHierarchyWindow), KeyCode.F2)]
        static void Rename(ShortcutArguments args)
        {
            if (args.context is OriginalHierarchyWindow w)
                w.BeginRenameSelection();
        }

        [Shortcut(Prefix + "Delete", typeof(OriginalHierarchyWindow), KeyCode.Delete)]
        static void Delete(ShortcutArguments args)
        {
            if (args.context is OriginalHierarchyWindow w)
                w.DeleteSelection();
        }

        // ... 以下同様
    }
}
```

Window 側はインスタンスメソッド (`internal void BeginRenameSelection()` 等) を生やし、ショートカット静的メソッドからはキャストして呼ぶ。リネーム編集中などの「無効化したい瞬間」は **Window 側で `return;` する**か、後から `IShortcutContext` 実装に切り替える。

### 5.5 動作確認手順

1. パッケージをコンパイル後、`Edit > Shortcuts...` を開く。
2. 左ペインに `IsuzuTools` カテゴリが現れることを確認。
3. OriginalHierarchyWindow / ProjectBrowserWindow をフォーカスし、各既定キーが発火することを確認。
4. 別 Window フォーカス時に発火しないことを確認 (context が機能している証明)。
5. ユーザーがキーを再割り当てしても動くことを確認 (`ShortcutProfile` 経由)。

---

## 参考実例

- 公式 IShortcutContext 実装サンプル: `H:\Unity Projects\UnitySource\Modules\ShortcutManagerEditor\Tests\ShortcutManagement\Assets\Samples\Editor\ShortcutContextSample.cs:5-54`
- EditorWindow 直接 context: `H:\Unity Projects\UnitySource\Editor\Mono\Animation\AnimationWindow\AnimEditor.cs:884` (`typeof(AnimationWindow)`)
- グローバル shortcut: `H:\Unity Projects\UnitySource\Editor\Mono\SceneHierarchy.cs:1860` (`[Shortcut("Hierarchy View/Set as Default Parent")]`)
- `IShortcutContext` + 動的登録の完全例: `H:\Unity Projects\UnitySource\Editor\Mono\EditorWindow.cs:1305-1310, 1413-1452` (`OverlayShortcutContext`)
- `ShortcutManager.RegisterContext` 公開 API: `H:\Unity Projects\UnitySource\Modules\ShortcutManagerEditor\ShortcutManager.cs:67-69`
