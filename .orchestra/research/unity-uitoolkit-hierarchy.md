# Unity 6.x UI Toolkit Hierarchy 新 API 調査

調査時点: 2026-05-20 / 対象 Unity: 6.0 〜 6.6 / 開発環境: Unity 6000.1.17f1
参照ソースツリー: `H:\Unity Projects\UnitySource\` (Tag: `6000.2.0b6`, Branch `6000.2/release`)

---

## TL;DR

- **データモデル (`Unity.Hierarchy`)** はすでに public で安定方向、UI Toolkit `TreeView` の内部実装に組み込まれている。`Hierarchy` / `HierarchyFlattened` / `HierarchyViewModel` / `HierarchyNodeFlags` / `HierarchyNode` / `HierarchyNodeType` / `HierarchyNodeTypeHandlerBase` などはすべて Unity 6.0 から public。
- **`UnityEditor.Hierarchy` (Hierarchy ウィンドウ拡張) 名前空間は 6.1 ソースには存在しない**。実体は 6.3 で `HierarchyWindow` / `HierarchyView` / `HierarchyViewItem` として導入されたが、6.5 時点でも **internal もしくは preview**。Unity 公式 (`sebastienlh`) は 6.5 で「BindView / BindViewItem は使えるが API は変わる」「6.6 で API パリティ目標」と明言。
- **`EditorApplication.hierarchyWindowItemOnGUI` は 6.3 で「新 Hierarchy が有効な場合は呼ばれない」状態**、新 Hierarchy がデフォルト化する 6.6 で deprecated 予定。Unity 6.1 ではまだ完全に動く。
- **ProjectBrowser 側の同等新 API は 6.5 時点で未公開**。`EditorApplication.projectWindowItemOnGUI` は健在。
- **6.1 で使える結論**: `Unity.Hierarchy` のデータ層は使えるが、Hierarchy ウィンドウ拡張 API (`HierarchyWindow.BindViewItem`) は 6.1 には実装されていない。Isuzu の `OriginalHierarchy` は自前 `EditorWindow` + `MultiColumnTreeView` のままで OK、ただし IMGUI コールバック方式 (`hierarchyWindowItemOnGUI`) のツールは将来移行アダプタを噛ませる必要がある。

---

## 1. 新 API 全体像

### 1.1 名前空間 `Unity.Hierarchy` (Module: `HierarchyCore`)

`H:\Unity Projects\UnitySource\Modules\HierarchyCore\` 配下に C# バインディングが存在。Unity 公式 (Robert G, [Discussions](https://discussions.unity.com/t/what-is-unity-hierarchy-for/926286)) によると 2023.2 で導入、「ハイパフォーマンスでスケーラブルな階層データコンテナ」が目的でランタイム互換も視野。

| 型 | ファイル (UnitySource) | アクセス |
|---|---|---|
| `Hierarchy` | `Modules/HierarchyCore/ScriptBindings/Hierarchy.bindings.cs:18` | public sealed |
| `HierarchyNode` (struct) | `Modules/HierarchyCore/ScriptBindings/HierarchyNode.bindings.cs:13` | public readonly struct |
| `HierarchyNodeType` (struct) | `Modules/HierarchyCore/ScriptBindings/HierarchyNodeType.bindings.cs:13` | public readonly struct |
| `HierarchyNodeFlags` (enum) | `Modules/HierarchyCore/ScriptBindings/HierarchyNodeFlags.bindings.cs:10` | public enum (Flags) |
| `HierarchyFlattened` | `Modules/HierarchyCore/ScriptBindings/HierarchyFlattened.bindings.cs:19` | public sealed |
| `HierarchyFlattenedNode` (struct) | `Modules/HierarchyCore/ScriptBindings/HierarchyFlattenedNode.bindings.cs` | public readonly struct |
| `HierarchyViewModel` | `Modules/HierarchyCore/ScriptBindings/HierarchyViewModel.bindings.cs:15` | public sealed |
| `HierarchyNodeTypeHandlerBase` | `Modules/HierarchyCore/Managed/HierarchyNodeTypeHandlerBase.cs:17` | public abstract |
| `HierarchyCommandList` | `Modules/HierarchyCore/ScriptBindings/HierarchyCommandList.bindings.cs` | public sealed |
| `HierarchyPropertyDescriptor` (struct) | `Modules/HierarchyCore/ScriptBindings/HierarchyPropertyDescriptor.bindings.cs` | public struct |
| `HierarchyPropertyId` (struct) | `Modules/HierarchyCore/ScriptBindings/HierarchyPropertyId.bindings.cs` | public struct |
| `HierarchyPropertyStorageType` (enum) | `Modules/HierarchyCore/ScriptBindings/HierarchyPropertyStorageType.bindings.cs` | public enum |
| `HierarchyPropertyUnmanaged<T>` | `Modules/HierarchyCore/Managed/HierarchyPropertyUnmanaged.cs` | public struct |
| `HierarchyPropertyString` | `Modules/HierarchyCore/Managed/HierarchyPropertyString.cs` | public struct |
| `HierarchyNodeChildren` (enumerable) | `Modules/HierarchyCore/Managed/HierarchyNodeChildren.cs` | public struct |
| `HierarchyViewNodesEnumerable` | `Modules/HierarchyCore/Managed/HierarchyViewNodesEnumerable.cs` | public struct |
| `HierarchySearchQueryDescriptor` | `Modules/HierarchyCore/ScriptBindings/HierarchySearch.bindings.cs` | public struct |
| `IHierarchySearchQueryParser` | `Modules/HierarchyCore/Managed/HierarchySearch.cs` | public interface |

### 1.2 ウィンドウ層

- **`UnityEditor.Hierarchy.HierarchyWindow` / `HierarchyView` / `HierarchyViewItem`** … この調査時点で取得した `UnitySource (6000.2.0b6)` には**該当 .cs が存在しない**。`Grep "HierarchyWindow"` で見つかるのは旧 `SceneHierarchyWindow` (IMGUI) のみ。
  - 公式フォーラムでの言及: [Unity dev "sebastienlh" による 6.5 拡張性発言](https://discussions.unity.com/t/feedback-on-the-new-hierarchy-panel-in-6-3/1685573/47)、[6.5 Breaking changes thread](https://discussions.unity.com/t/planned-breaking-changes-in-unity-6-5-updated-2026-03-27/1694205) で `HierarchyView.*` `HierarchyWindow.*` のイベント署名変更がアナウンスされている。
  - つまり 6.3 で `internal`、6.5 で `BindView` / `BindViewItem` 等が部分的に露出、6.6 でフル公開予定。
- **`SceneHierarchyWindow`** … `Editor/Mono/SceneHierarchyWindow.cs:11` (`internal class`)。6.1〜6.2 ソースを見る限り **UI Toolkit 分岐は無く完全 IMGUI**。`useUIToolkit` / `m_HierarchyView` 等のフィールドは存在しない (Grep 0 件)。新 Hierarchy はおそらく 6.3 で **別 EditorWindow として並走**し、Preferences の "Use new Hierarchy window" で切り替えるレイアウトに見える ([docs.unity3d.com 6000.5](https://docs.unity3d.com/6000.5/Documentation/Manual/new-hierarchy.html))。

---

## 2. HierarchyManager / HierarchyNode / HierarchyFlags

> **注意**: ユーザーの調査依頼にあった `HierarchyManager` という型は**この Unity 6.2 ソース内に存在しない**。Grep 0 件。`Modules/HierarchyCore/HierarchyNodeTypeHandlerManager.h` という native ヘッダはあるが、これは C++ 側の handler レジストリで C# には露出していない。実質的に「Manager」相当の役割は `Hierarchy` クラス自身が担う。

### 2.1 `Hierarchy` クラス (`Hierarchy.bindings.cs:18`)

データコンテナ本体。public sealed、`IDisposable`。

主要プロパティ:
- `Root: ref readonly HierarchyNode` — ルートノード参照
- `Count: int` — ノード総数 (Root 含まず)
- `Updating: bool` / `UpdateNeeded: bool` — 増分更新中フラグ
- `IsCreated: bool` — 有効性

主要メソッド:
- ノード操作: `Add`, `Remove`, `Clear`, `SetParent`, `GetParent`, `GetChild`, `GetChildIndex`, `GetChildren`/`EnumerateChildren`, `GetChildrenCount`/`GetChildrenCountRecursive`, `GetNextSibling`, `GetDepth`, `Exists`
- ソート: `SetSortIndex`, `GetSortIndex`, `SortChildren`, `DoesChildrenNeedsSorting`
- 名前/パス: `SetName`, `GetName`, `GetPath`
- プロパティ: `GetOrCreatePropertyUnmanaged<T>`, `GetOrCreatePropertyString`
- ノード型ハンドラ: `GetOrCreateNodeTypeHandler<T>`, `GetNodeTypeHandlerBase<T>(...)`, `EnumerateNodeTypeHandlersBase`, `GetNodeType<T>`, `GetNodeType(in node)`
- 更新: `Update()`, `UpdateIncremental()`, `UpdateIncrementalTimed(ms)`
- 確保: `Reserve(count)`, `ReserveChildren(node, count)`

すべて `IsThreadSafe = true` 指定でスレッドセーフ宣言。

### 2.2 `HierarchyNode` (struct) (`HierarchyNode.bindings.cs:13`)

```csharp
public readonly struct HierarchyNode : IEquatable<HierarchyNode>
{
    public static ref readonly HierarchyNode Null { get; }
    public int Id { get; }       // 一意 ID
    public int Version { get; }  // 世代カウンタ (解放後 ID 再利用検出)
    // 比較演算子, Equals, GetHashCode, ToString
}
```

**16 バイトの値型** (int Id + int Version)。ジェネレーション付き ID なので GC 圧無し、`Span<HierarchyNode>` で大量操作可能。

### 2.3 `HierarchyNodeFlags` (`HierarchyNodeFlags.bindings.cs:10`)

```csharp
[Flags] public enum HierarchyNodeFlags : uint
{
    None     = 0,
    Expanded = 1 << 0,  // ツリー展開状態
    Selected = 1 << 1,  // 選択状態
    Cut      = 1 << 2,  // 切り取り中
    Hidden   = 1 << 3,  // 非表示 (子も含めて隠す)
}
```

**4 種類しか存在しない**。Lock 状態や色付け等の「ツール固有状態」をここに足すことはできない。それらは `HierarchyPropertyUnmanaged<T>` や `HierarchyPropertyString` で別途プロパティとして付与する設計。

### 2.4 `HierarchyNodeType` (struct) (`HierarchyNodeType.bindings.cs:13`)

ノードの種類 ID (int)。`HierarchyNodeTypeHandlerBase` 派生クラスごとに一意の `HierarchyNodeType` が払い出される。例: Unity 内部の GameObject 用ノードタイプ、Scene 用、SubScene 用 etc.

### 2.5 `HierarchyViewModel` (`HierarchyViewModel.bindings.cs:15`)

**`HierarchyFlattened` の上に被せる読み取り専用フィルタ層**。フラグ問い合わせと検索クエリの両方を担当。`TreeView` 等の UI に直接インデックスで `this[int]` を渡せる。

主要 API (抜粋):
- `Count`, `this[int index]: ref readonly HierarchyNode`, `IndexOf`, `Contains`
- `GetParent`, `GetNextSibling`, `GetChildrenCount`, `GetChildrenCountRecursive`, `GetDepth`
- フラグ問い合わせ: `GetFlags`, `HasAllFlags`/`HasAnyFlags`, `DoesNotHaveAllFlags`/`DoesNotHaveAnyFlags`, `HasAllFlagsCount`/`HasAnyFlagsCount`
- フラグ書込: `SetFlags`, `ClearFlags`, `ToggleFlags` (単一/Span/全体)
- ノード列挙: `EnumerateNodesWithAllFlags`, `GetNodesWithAllFlags(Span<HierarchyNode>)`, `GetIndicesWithAllFlags(...)` 等
- 検索: `SetQuery(string)`, `QueryParser` (internal) - `IHierarchySearchQueryParser` 経由でカスタム可
- 更新: `Update`, `UpdateIncremental`, `UpdateIncrementalTimed`
- 列挙子: `GetEnumerator()` で foreach 可

`ReadOnlyHierarchyViewModelList` (`Modules/UIElements/Core/Collections/Controllers/BaseTreeViewController.cs:10`) で `IList` ラッパー化されており、UI Toolkit `TreeView` の `itemsSource` に直接ぶら下がる。

### 2.6 `HierarchyNodeTypeHandlerBase` (`HierarchyNodeTypeHandlerBase.cs:17`)

ノードタイプ別のロジックを実装する抽象基底。`Hierarchy.GetOrCreateNodeTypeHandler<T>()` で生成 (シングルトン)。

オーバーライド可能なメソッド:
- `Initialize()` — 初期化
- `Dispose(bool)` — 破棄
- `GetNodeTypeName(): string` — ノードタイプの名前
- `GetDefaultNodeFlags(in HierarchyNode, HierarchyNodeFlags): HierarchyNodeFlags` — 初期フラグ
- `SearchBegin(HierarchySearchQueryDescriptor)` — 検索開始
- `SearchMatch(in HierarchyNode): bool` — マッチ判定
- `SearchEnd()` — 検索終了

旧 API (Obsolete):
- `ChangesPending()` / `IntegrateChanges(HierarchyCommandList)` → 現行はハンドラ内で `CommandList` プロパティ (`HierarchyCommandList`) にコマンドを積む方式に置換

つまり**カスタムノードタイプの実装は public で可能**。ただし「シーン内 GameObject に対する handler」を追加する形でなく「新しい仮想ノードタイプを作る」用途。GameObject 自体のハンドラは Unity 内部 (native) 実装で C# から差し替え不可。

---

## 3. HierarchyWindow.BindViewItem

### 3.1 6.1 ソースでは未公開

`Grep "BindViewItem"` は UnitySource 6000.2.0b6 全体で **0 件**。**この型/メソッドは 6.2 マスター時点でもまだ Modules/HierarchyCore や Editor/Mono に commit されていない**、もしくは別モジュール (例: 内部の `UnityEditor.Hierarchy` モジュールが未取得分) として存在する可能性。

### 3.2 公式の言及 (Discussions)

[Feedback on the new Hierarchy panel (in 6.3) #47 (sebastienlh)](https://discussions.unity.com/t/feedback-on-the-new-hierarchy-panel-in-6-3/1685573/47) より:

> `HierarchyWindow.BindView` and `HierarchyWindow.BindViewItem` are available, allowing developers to customize row colors by applying stylesheets and modifying visual states.
> The API _will_ change.

同サンプル想定 (公式ロードマップから推定):

```csharp
using UnityEditor.Hierarchy;       // 6.3+ 仮の名前空間
using UnityEngine.UIElements;

[InitializeOnLoadMethod]
static void Initialize()
{
    HierarchyWindow.BindViewItem += OnBindViewItem;
}

static void OnBindViewItem(HierarchyViewItem viewItem)
{
    // viewItem は VisualElement で、Node 情報・行 VE にアクセスできる想定
    // viewItem.AddToClassList("my-tool-row"), USS で背景色等を変える
}
```

### 3.3 旧 `hierarchyWindowItemOnGUI` との差

| 観点 | 旧 (`hierarchyWindowItemOnGUI`) | 新 (`HierarchyWindow.BindViewItem`) |
|---|---|---|
| 描画方式 | IMGUI (`OnGUI` 毎フレーム呼び出し) | UI Toolkit (VisualElement バインド時のみ呼び出し) |
| パラメータ | `(int instanceID, Rect selectionRect)` | `HierarchyViewItem` (VisualElement) |
| 状態 | 毎フレーム再描画 | バインド時に USS クラス追加 → 自動再利用 |
| パフォーマンス | スクロール時に全行再呼び出し | リサイクル + バインド時のみ |
| ターゲット | GameObject (instanceID) | あらゆる `HierarchyNode` (シーン/SubScene/UI VE 等含む) |
| 描画位置 | `selectionRect` を自分でレイアウト | 子 `VisualElement` を Add するだけ |
| キャンセル/可視性制御 | Rect の left 側書込で名前を覆い隠す等の力技 | USS class / `style.display` で正攻法 |
| 廃止予定 | 6.3 から「新 Hierarchy 有効時は呼ばれない」、6.6 で deprecated 予定 | 6.6 でデフォルト化 |

### 3.4 登録ライフサイクル (推定)

公式情報が薄いため**確証は無い**が、形から推測:

1. `HierarchyWindow` インスタンスがウィンドウごとに存在 (複数 Hierarchy 対応)。
2. `BindViewItem` は static event (`event Action<HierarchyViewItem>`) として global hook、もしくは `HierarchyWindow` インスタンス上のイベント。6.5 breaking changes thread の「sender instance as the first parameter」記述から **`Action<HierarchyWindow, HierarchyViewItem>`** 型に 6.5 で変わったと判断。
3. VisualElement の `RegisterCallback<AttachToPanelEvent>` 同様、行 VE が再利用される度に発火。`UnbindViewItem` のような対応イベントもあるはず (USS class のクリーンアップ用)。

---

## 4. カスタム Hierarchy ウィンドウ作成手順 (新 API)

### 4.1 「データ層を借りる」レベルは Unity 6.0 から可能

Unity 6.0+ の **`Unity.Hierarchy` + UI Toolkit `TreeView`** だけで完全なカスタム Hierarchy ウィンドウを作れる。実例: `BaseTreeViewController` (`Modules/UIElements/Core/Collections/Controllers/BaseTreeViewController.cs:66`) が内部でこれをやっている。

最小コード骨子:

```csharp
using Unity.Hierarchy;
using UnityEngine.UIElements;
using UnityEditor;

public class MyHierarchyWindow : EditorWindow
{
    Hierarchy m_Hierarchy;
    HierarchyFlattened m_Flat;
    HierarchyViewModel m_VM;
    TreeView m_TreeView;

    void OnEnable()
    {
        m_Hierarchy = new Hierarchy();
        m_Flat = new HierarchyFlattened(m_Hierarchy);
        m_VM = new HierarchyViewModel(m_Flat);

        // 自前ノードを追加するならカスタム HierarchyNodeTypeHandlerBase を登録
        // m_Hierarchy.GetOrCreateNodeTypeHandler<MyNodeTypeHandler>();

        // または手動で Add
        var root = m_Hierarchy.Root;
        var n = m_Hierarchy.Add(root);
        m_Hierarchy.SetName(n, "Hello");

        m_Hierarchy.Update();
        m_Flat.Update();
        m_VM.Update();

        m_TreeView = new TreeView();
        // itemsSource は ReadOnlyHierarchyViewModelList が理想だが内部型のため
        // BaseTreeViewController 派生を作るのが王道
        rootVisualElement.Add(m_TreeView);
    }

    void OnDisable()
    {
        m_VM?.Dispose();
        m_Flat?.Dispose();
        m_Hierarchy?.Dispose();
    }
}
```

### 4.2 「公式 Hierarchy ウィンドウを拡張する」レベルは 6.1 では不可能

- `HierarchyWindow.BindViewItem` は 6.3 で internal、6.5/6.6 で public。
- 6.1 では既存 `SceneHierarchyWindow` を弄る手段は `SceneHierarchyHooks` (`Editor/Mono/SceneHierarchyHooks.cs:9`) と `EditorApplication.hierarchyWindowItemOnGUI` の 2 系統のみ。
- 後者の延長線で UI Toolkit `VisualElement` を Hierarchy ウィンドウに重ねるハックは可能だが、6.3 以降に動かない。

### 4.3 GameObject シーンを反映するカスタム Hierarchy は?

`Unity.Hierarchy` は**汎用ツリーデータ構造**でしかなく、Unity シーンの GameObject ツリーと自動同期はしない。GameObject ツリーを写像する handler は内部実装 (`Modules/HierarchyCore` 直下には現れない / おそらく Editor モジュール側の native handler)。

つまり 6.1 で「シーン情報を反映する MultiColumnTreeView を自前で持つ」OriginalHierarchy 設計は引き続き有効。Unity が公開 handler を提供したら載せ替えれば良い。

---

## 5. Unity 6.1 での可用性

| API | 6.1 | 6.2 | 6.3 (preview) | 6.5 (preview API) | 6.6 (デフォルト化) |
|---|---|---|---|---|---|
| `Unity.Hierarchy.Hierarchy` 等データ層 | 公開 | 公開 | 公開 | 公開 | 公開 |
| `HierarchyNodeTypeHandlerBase` (カスタムノード) | 公開 | 公開 | 公開 | 公開 | 公開 |
| `HierarchyViewModel` (検索/フラグ) | 公開 | 公開 | 公開 | 公開 | 公開 |
| `HierarchyCommandList` | 公開 | 公開 | 公開 | 公開 | 公開 |
| UI Toolkit `TreeView` (Unity.Hierarchy バックエンド) | 公開 | 公開 | 公開 | 公開 | 公開 |
| 新 Hierarchy ウィンドウ (`HierarchyWindow`) | 無し | 無し | preview (internal) | 一部 public | デフォルト |
| `HierarchyWindow.BindViewItem` | 無し | 無し | internal | preview public (API 変更予告) | 安定 |
| `EditorApplication.hierarchyWindowItemOnGUI` | 動く | 動く | 新 Hierarchy 有効時は呼ばれない | 同上 | deprecated 予定 |
| `EditorApplication.projectWindowItemOnGUI` | 動く | 動く | 動く | 動く | 動く (UI Toolkit ProjectBrowser の予告なし) |

データ層 (`Unity.Hierarchy`) は **2023.2 時点で Robert G が "API は変わる可能性"** と明言、ただし 6000.x で Obsolete 化された API は限定的 (`RegisterNodeTypeHandler`, `UnregisterNodeTypeHandler`, `GetAllNodeTypeHandlersBase*` のみ)。事実上**安定方向**。

ウィンドウ層 (`UnityEditor.Hierarchy`) は **API 流動的**。`sebastienlh` 明言「The API _will_ change」。6.6 まで採用待ちが妥当。

---

## 6. IMGUI → UI Toolkit 移行設計

### 6.1 Isuzu OriginalHierarchy の現状確認

`Packages/jp.shiranui-isuzu.utility-tools/Editor/OriginalHierarchy/HierarchyTreeView.cs:1-40` を見る限り、すでに以下の構成:

- `MultiColumnTreeView` (UI Toolkit) ベース
- 独自 `HierarchyNode` (Unity.Hierarchy のものとは別物、名前衝突注意)
- `idToNode` Dictionary でデータ駆動
- VisualElement の icon-click / rename / selection をイベント化

→ **既に UI Toolkit 化済み**。Unity の新 Hierarchy が来ても自前ウィンドウとして並走可能。移行リスクが大きいのは **「公式 SceneHierarchyWindow に IMGUI で重ね描きしているツール」** (HierarchyEnhancer 系) のみ。

### 6.2 推奨アーキテクチャ (HierarchyEnhancer 相当のレイヤ)

公式 Hierarchy への装飾は描画方式が IMGUI/UIT で 180°変わる。**描画レイヤを分離**して両対応する:

```
[ HierarchyDecorationProvider ]  ← データのみ提供 (instanceID, label, color, icon, badge…)
        |
        +─→ [ IMGUIHierarchyAdapter ]   ← 6.1〜6.5: hierarchyWindowItemOnGUI で描画
        +─→ [ UIToolkitHierarchyAdapter ] ← 6.3〜:    HierarchyWindow.BindViewItem で USS class 付与
```

抽象境界線:

| レイヤ | 持つもの | 持たないもの |
|---|---|---|
| Provider | `(int instanceID) → DecorationData { Color, Texture2D Icon, string Tooltip, ... }` | `Rect`, `GUIStyle`, `VisualElement` |
| Adapter (IMGUI) | `OnGUI(int, Rect)`, GUI.DrawTexture, EditorGUI.LabelField | データ取得ロジック |
| Adapter (UI Toolkit) | VisualElement の AddToClassList, style.backgroundColor 等 | データ取得ロジック |

これで 6.6 で IMGUI 側を捨てるとき Provider と UI Toolkit Adapter だけ残せば良い。

### 6.3 具体的に今やっておくべき抽象化

- **`Rect` を引数に取らない API にする**: 現状 `hierarchyWindowItemOnGUI(int, Rect)` のシグネチャに引きずられて全層が `Rect` を持ち回るコードが多い。`Rect` は IMGUI Adapter 内部にとどめる。
- **`GUIStyle` / `GUI.color` を取り回さない**: USS への移行を見据えて、色は `Color` 値 + 「クラス名 (string)」を返す形にする。
- **`EditorApplication.hierarchyWindowItemOnGUI += ...` の登録は HierarchyDecorationAdapter (IMGUI 専用クラス) に閉じ込める**: 直接ハンドラを書かない。
- **データ取得は Update イベント駆動に**: IMGUI のように「毎フレーム呼ばれる前提」のコードは UI Toolkit BindViewItem では破綻する (バインド時 1 回)。`EditorApplication.hierarchyChanged` や 自前の Subject で push する。
- **複数 Hierarchy ウィンドウ対応**: 6.5 で `(HierarchyWindow sender, ...)` 形式の event に変わる。Adapter は sender ごとに状態を分けられる構造に。
- **ICON/Badge の絶対座標を計算しない**: `selectionRect.xMax - 20` 等のハック描画は UI Toolkit では使えない。「右端から N 個目のスロット」のような論理位置で持つ。

### 6.4 描画 / データ分離の境界

```
ツール固有データ層 (ProjectSettings/Isuzu*.json)
        │
        ▼
HierarchyDecorationProvider  ← 純 C#, Unity API 依存最小 (UnityEngine.Color 程度)
        │
        ▼ (Pull: GetDecoration(instanceID))  or  (Push: OnDecorationChanged event)
        │
HierarchyDecorationRenderer (abstract)
        │
        ├── IMGUIHierarchyRenderer       : Rect 計算, GUI.* 描画
        └── UIToolkitHierarchyRenderer  : USS クラス, VisualElement.style.*
```

Provider と Renderer の間が**唯一の不変インターフェース**。ここを `IsuzuUtilityTools.HierarchyExtensions.IHierarchyDecorationProvider` のような形で固定し、Renderer 側を差し替え可能にする。

### 6.5 6.6 までの実装方針

- **6.1〜6.5 (現在)**: IMGUI Renderer のみ実装。`EditorApplication.hierarchyWindowItemOnGUI` を使う。
- **6.3〜6.5 (Unity の API が internal)**: 静観。手を出さない。
- **6.6 (デフォルト化)**: UI Toolkit Renderer 実装。Reflection で `HierarchyWindow.BindViewItem` を取得して両対応 → 検証後 IMGUI を削除。
- **6.6 移行直後の安全弁**: Preferences の "Use new Hierarchy window" を読んでツールごとに有効化判定する関数を Shared に置く。

---

## 7. ProjectBrowser 側の状況

### 7.1 6.2 ソース時点

- `Editor/Mono/ProjectBrowser/ProjectBrowser.cs` は IMGUI 実装。`Glob` で `H:/Unity Projects/UnitySource/Editor/Mono/**/ProjectBrowser*.cs` 3 ファイルすべて IMGUI 由来。
- `EditorApplication.projectWindowItemOnGUI` は **`Editor/Mono/ObjectListLocalGroup.cs:1065`** で呼ばれており健在。
- `Unity.Hierarchy` バックエンドの ProjectBrowser 化は**ソース内に痕跡なし**。

### 7.2 公式アナウンス

- [6.5 Breaking changes thread](https://discussions.unity.com/t/planned-breaking-changes-in-unity-6-5-updated-2026-03-27/1694205) には ProjectBrowser 関連の deprecation 記述**なし**。
- Unite 2025 UI Toolkit ロードマップ ([UI Toolkit's Missing Roadmap](https://discussions.unity.com/t/ui-toolkits-missing-roadmap-from-unite-2025-whats-coming-in-6-4-6-6/1696853)) でも ProjectBrowser の UI Toolkit 化への言及なし。
- Hierarchy 用 `Unity.Hierarchy` が汎用なので将来的に ProjectBrowser も移行する可能性は高いが、**少なくとも 6.6 ではまだ IMGUI**。

### 7.3 結論

ProjectBrowser を装飾するツール (`ProjectBrowser` 配下の Isuzu ツール) は当面 `EditorApplication.projectWindowItemOnGUI` で続けて OK。**Hierarchy より先に移行する必要はない**。ただし「Provider / Renderer 分離」の設計だけ Hierarchy と揃えておけば、いつ来てもよい。

---

## 参考リンク

- [Unity.Hierarchy.Hierarchy.GetNodeTypeHandlerBase ScriptReference](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Unity.Hierarchy.Hierarchy.GetNodeTypeHandlerBase.html)
- [Unity.Hierarchy.HierarchyNode ScriptReference](https://docs.unity3d.com/6000.1/Documentation/ScriptReference/Unity.Hierarchy.HierarchyNode-ctor.html)
- [What is Unity.Hierarchy for? (Robert G)](https://discussions.unity.com/t/what-is-unity-hierarchy-for/926286)
- [EditorApplication.hierarchyWindowItemOnGUI broken in 6.3](https://discussions.unity.com/t/editorapplication-hierarchywindowitemongui-broken-in-6-3/1707367)
- [Feedback on the new Hierarchy panel (in 6.3)](https://discussions.unity.com/t/feedback-on-the-new-hierarchy-panel-in-6-3/1685573)
- [Planned breaking changes in Unity 6.5](https://discussions.unity.com/t/planned-breaking-changes-in-unity-6-5-updated-2026-03-27/1694205)
- [New Hierarchy window (6000.5 Manual)](https://docs.unity3d.com/6000.5/Documentation/Manual/new-hierarchy.html)
- [New Hierarchy window (6000.6 Manual)](https://docs.unity3d.com/6000.6/Documentation/Manual/new-hierarchy.html)

## 参考: UnitySource のキー行

- `Modules/HierarchyCore/ScriptBindings/Hierarchy.bindings.cs:18` — `Hierarchy` 本体
- `Modules/HierarchyCore/ScriptBindings/HierarchyNode.bindings.cs:13` — `HierarchyNode` struct
- `Modules/HierarchyCore/ScriptBindings/HierarchyNodeFlags.bindings.cs:10` — 4 種フラグ
- `Modules/HierarchyCore/ScriptBindings/HierarchyViewModel.bindings.cs:15` — フィルタ層
- `Modules/HierarchyCore/Managed/HierarchyNodeTypeHandlerBase.cs:17` — カスタムノードハンドラ基底
- `Modules/UIElements/Core/Collections/Controllers/BaseTreeViewController.cs:66` — UI Toolkit TreeView が Unity.Hierarchy をバックエンドに使う実装
- `Editor/Mono/SceneHierarchyWindow.cs:11` — 旧 IMGUI Hierarchy ウィンドウ (6.2 時点で UI Toolkit 分岐なし)
- `Editor/Mono/EditorApplication.cs:159` — `hierarchyWindowItemOnGUI`
- `Editor/Mono/EditorApplication.cs:138` — `projectWindowItemOnGUI`
- `Editor/Mono/GUI/TreeView/GameObjectTreeViewGUI.cs:429` — IMGUI 旧 Hierarchy の呼び出し箇所
- `Editor/Mono/ObjectListLocalGroup.cs:1065` — IMGUI ProjectBrowser の呼び出し箇所
