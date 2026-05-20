# Unity 公式 Web 文献ベストプラクティス集

調査日: 2026-05-20
対象 Unity バージョン: Unity 6.1 (6000.1) を中心に、6.0 / 6.2 / 6.3 の動向もカバー
調査者: Claude (Web 調査専従サブエージェント)

---

## 1. UI Toolkit vs IMGUI TreeView (Unity 6.1)

### 結論

**現時点 (Unity 6.1) の Unity 公式推奨は UI Toolkit (`UnityEngine.UIElements.TreeView`)。** 
ただし「重い使い方 (Hierarchy / ProjectBrowser 相当)」 では以下の重要な但し書きが付く。

| 観点 | UI Toolkit TreeView | IMGUI `TreeView<T>` |
|------|---------------------|---------------------|
| 公式推奨 | **強く推奨** (新規開発) | レガシー扱い・既存資産向け |
| 仮想化 | 標準で組込み (FixedHeight / DynamicHeight) | あり (内部実装) |
| 1 万件以上の規模 | スクロール時 1 万〜5 万件で快適 (虚化済) | スクロール後に持続的なフレーム負荷が発生する既知問題 (Case 970882) |
| 個別 Add の負荷 | **個別 Add は重い** → バッチ Add 必須 | 個別 Add 自体は軽いが Reload が必要 |
| `ExpandAll()` | 内部実装でフルリビルドを誘発し致命的に重い (要避ける) | `SetExpandedRecursive` は比較的軽い |
| Drag & Drop | `canStartDrag` / `setupDragAndDrop` / `handleDrop` をオーバーライド | `CanStartDrag` / `SetupDragAndDrop` / `HandleDragAndDrop` |
| MultiColumn | UI Toolkit `MultiColumnTreeView` あり | `MultiColumnHeader` あり |
| 改修コスト | XAML 風 UXML + USS でスタイリング容易 | OnGUI ループ内で重い計算が走りやすい |

**実務上の推奨方針 (Hierarchy/ProjectBrowser 規模)**:
- 新規実装は **UI Toolkit `TreeView` で組む**。Unity 公式が SceneHierarchy/ProjectBrowser 自体を 6.3 から UI Toolkit 化している方針に追従するのが最も将来安全。
- 個別更新は必ず**バッチ化**して `RefreshItems()` 呼び出しを集約する。`Rebuild()` は makeItem/destroyItem 変更時のみ。
- `TreeViewItemData<T>` 構造体ベースでデータを構築し、`SetRootItems()` で渡す。
- 大規模スケールでは Unity 2023.3.0a15 以降の TreeView 改善が効くため、6.1 環境では問題は更に少ない。

### 引用元

- [Unity Manual: Create TreeView with IMGUI](https://docs.unity3d.com/6000.0/Documentation/Manual/TreeViewAPI.html)
- [Unity Manual: TreeView (UI Toolkit)](https://docs.unity3d.com/6000.0/Documentation/Manual/UIE-uxml-element-TreeView.html)
- [Unity Manual: Create list and tree views](https://docs.unity3d.com/6000.0/Documentation/Manual/UIE-ListView-TreeView.html)
- [Unity ScriptReference: IMGUI.Controls.TreeView](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/IMGUI.Controls.TreeView.html)
- [Unity Comparison of UI systems in Unity](https://docs.unity3d.com/6000.4/Documentation/Manual/UI-system-compare.html)
- [Optimizing UI Toolkit Treeview Performance — Unity Discussions (Antoine, Unity staff)](https://discussions.unity.com/t/optimizing-ui-toolkit-treeview-performance-for-large-scale-object-addition-in-unity/934544)
- [(Case 970882) Editor gets slow when using UnityEditor.IMGUI.Controls](https://forum.unity.com/threads/case-970882-editor-gets-slow-when-using-unityeditor-imgui-controls.505471/)

---

## 2. ShortcutManager のベストプラクティス

### 2-1. ShortcutAttribute 構築シグネチャ

UnityCsReference のソースから 6 種類のコンストラクタが確認できる:

```csharp
// 1. ID のみ + 任意の context
ShortcutAttribute(string id, Type context = null)
// 2. ID + context + KeyCode + Modifier
ShortcutAttribute(string id, Type context, KeyCode defaultKeyCode, ShortcutModifiers = None)
// 3. ID + context + tag + KeyCode + Modifier
ShortcutAttribute(string id, Type context, string tag, KeyCode defaultKeyCode, ShortcutModifiers = None)
// 4. ID + context + tag + KeyCode + Modifier + priority (競合解決優先度)
ShortcutAttribute(string id, Type context, string tag, KeyCode defaultKeyCode, ShortcutModifiers, int priority)
// 5. Global shortcut (context 無し)
ShortcutAttribute(string id, KeyCode defaultKeyCode, ShortcutModifiers = None)
```

### 2-2. メソッド形状の必須条件

`[Shortcut(...)]` を付けたメソッドは **static** であり、かつ **引数なし** または **`ShortcutArguments` 1 引数** のいずれか。

### 2-3. context パラメータの落とし穴

| 落とし穴 | 詳細 | 対策 |
|---------|------|------|
| 内部ウィンドウ型は公開されていない | Hierarchy ウィンドウ (`SceneHierarchyWindow`) などは internal で `typeof(...)` 出来ない | 自作 `EditorWindow` を作るか、`IShortcutContext` を実装した独自コンテキストを `ShortcutManager.RegisterContext()` で登録 |
| context は EditorWindow 派生 **または** IShortcutContext 実装の **どちらか** | 両立は不可。両方を満たす型は Unity が検出時に拒否 | クラスの責務を分ける |
| context 登録/解除の対称性 | `OnEnable` で `RegisterContext`、`OnDisable` で `UnregisterContext` を忘れるとリーク | always pair both lifecycle hooks |
| ID 命名規則 | 公式に厳密な規約は無いが、`displayName` は ID を継承する。慣例として `"PackageName/Category/Action"` 形式 (例: `"Animation/Next Frame"`) | パッケージ名でプリフィックス、`/` で階層 |
| ID 衝突 | 同一 ID が複数アセンブリに存在すると後勝ち or エラー | パッケージ固有プリフィックス (例: `IsuzuUtilityTools/Hierarchy/ToggleMemo`) を厳守 |
| プロファイル衝突 | デフォルトキー (`Ctrl+H` 等) は Unity 既定と衝突しやすい | デフォルト無し (`KeyCode.None`) で登録し、ユーザに Shortcuts プリファレンスで設定させる |
| `Discovery` 警告 | 不正属性は `DiscoveryInvalidShortcutReporter` がコンソールに警告 | エディタ起動時にログを確認 |

### 2-4. ベストプラクティスまとめ

1. **ID には必ずパッケージプリフィックス**。Isuzu Utility Tools の場合は `IsuzuUtilityTools/<Tool>/<Action>`。
2. **デフォルトキーは原則指定しない**。ユーザがプリファレンスで割当てる前提。割当てる場合も既定 Unity ショートカット (Ctrl+P, Ctrl+S, Ctrl+D 等) は絶対回避。
3. **context は必ず指定**。グローバル shortcut は本当に必要な時のみ。
4. **`IShortcutContext` の `active` プロパティは軽量に**。OnGUI と同じ頻度で呼ばれる可能性。
5. **`RegisterContext` / `UnregisterContext` を EditorWindow ライフサイクルで対称に**。

### 引用元

- [Unity ScriptReference: ShortcutAttribute](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ShortcutManagement.ShortcutAttribute.html)
- [Unity ScriptReference: ShortcutManager.RegisterContext](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ShortcutManagement.ShortcutManager.RegisterContext.html)
- [UnityCsReference: ShortcutAttribute.cs (master)](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Modules/ShortcutManagerEditor/ShortcutAttribute.cs)
- [UnityCsReference: ContextManager.cs (master)](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Modules/ShortcutManagerEditor/ContextManager.cs)
- [UnityCsReference: DiscoveryInvalidShortcutReporter.cs](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Modules/ShortcutManagerEditor/DiscoveryInvalidShortcutReporter.cs)
- [Unity Discussions: ShortcutAttribute context](https://discussions.unity.com/t/shortcutattribute-context/907163)
- [Unity Discussions: How do I use Unity Shortcuts context classes?](https://discussions.unity.com/t/how-do-i-use-unity-shortcuts-context-classes/768047)
- [Unity Discussions: IShortcutToolContext — Can I use it, pretty please??](https://discussions.unity.com/t/ishortcuttoolcontext-can-i-use-it-pretty-please/752296)

---

## 3. 著名なカスタム Hierarchy/ProjectBrowser

| # | リポジトリ | URL | 概要 | Isuzu と被る範囲 |
|---|-----------|-----|------|-----------------|
| 1 | **arimger/Unity-Editor-Toolbox** | https://github.com/arimger/Unity-Editor-Toolbox | カスタム属性/ドロワー + Hierarchy オーバーレイ + Project window アイコン + Toolbar 拡張の総合パッケージ。**MIT License**。フル IMGUI 実装 (UI Toolkit と衝突あり)。`EditorApplication.hierarchyWindowItemOnGUI` ベース。Header オブジェクトを `#h` プリフィックスで作成 | HierarchyEnhancer / HierarchyMemo / HierarchyFavorites の大半。設計が複雑なので「過剰抽象を削ぐ」参考に |
| 2 | **WooshiiDev/HierarchyDecorator** | https://github.com/WooshiiDev/HierarchyDecorator | Headers / styles / コンポーネントアイコン / アクティブトグル / 行交互背景 / Missing script 警告。MIT。IMGUI ベース。ScriptableObject を `Assets/HierarchyDecorator/` 配下に持つ | HierarchyEnhancer の見た目寄り機能と完全に被る。シンプル度参考になる |
| 3 | **febucci/unitypackage-custom-hierarchy** | https://github.com/febucci/unitypackage-custom-hierarchy | Tree view 表示 + コンポーネントアイコン + グループ/ディバイザ。UPM 対応。Tools メニューから初期化。687 stars | HierarchyEnhancer の Header/Divider 機能 |
| 4 | **truongnguyentungduy/hierarchy-2** | https://github.com/truongnguyentungduy/hierarchy-2 | Hierarchy 拡張の老舗。詳細なメタデータ表示・整理機能 | HierarchyEnhancer 全般 |
| 5 | **RimuruDev/Unity-Editor-Hierarchy-2** | https://github.com/RimuruDev/Unity-Editor-Hierarchy-2 | hierarchy-2 のフォーク。Unity 最新版で MissingReferenceException が出るバグを修正 | 3,4 と同等 |
| 6 | **JVinceW/NHierarchy-2** | https://github.com/JVinceW/NHierarchy-2 | 同上系列のフォーク | 同上 |
| 参考 | **baba-s/awesome-unity-open-source-on-github** | https://deepwiki.com/baba-s/awesome-unity-open-source-on-github/3.2-hierarchy-project-and-scene-view-tools | Hierarchy/Project/Scene 系ツールのまとめ | 参考インデックスとして有用 |

**ProjectBrowser 完全置換系** は AssetStore/GitHub いずれにも本格的な公開実装は少ない (Unity 内部実装の `ProjectBrowser` が internal で extension hook が限定的なため)。最も近いのは **Unity-Editor-Toolbox** の Project window アイコン拡張機能のみ。

### 引用元

- [Hierarchy, Project & Scene View Tools index — baba-s/awesome-unity-open-source-on-github](https://deepwiki.com/baba-s/awesome-unity-open-source-on-github/3.2-hierarchy-project-and-scene-view-tools)
- [Custom Hierarchy for Unity: Icons, Colors & Toggles — Febucci Blog](https://blog.febucci.com/2020/10/custom-hierarchy-for-unity/)
- [How To Customize Unity3d Hierarchy Window — ilkinulas](http://ilkinulas.github.io/unity/2016/07/20/customize-unity-hierarchy-window.html)

---

## 4. Unity 6.1 新設 API (Hierarchy / Search 関連)

### 4-1. `Unity.Hierarchy` ネームスペース (実験的)

Unity が 2023.2 から導入を開始した、**新世代の高性能データ指向 Hierarchy データコンテナ**。
ランタイム互換で、Editor の Hierarchy ウィンドウもこれを下敷きにする方向。

| API | 用途 |
|-----|------|
| `Hierarchy` | エントリポイント。ノード生成/削除/親変更 |
| `HierarchyNode` | 軽量ハンドル (ID + Version のみ) |
| `HierarchyNodeTypeHandler` | GameObject / Entity 等の異種ノード共存 |
| `HierarchyFlattened` | UI 表示用のフラット配列 (バーチャライズ向け) |
| `HierarchyViewModel` | 折りたたみ / 検索フィルタ済みビュー |
| `Hierarchy.SetParent(node, parent, index)` | 親変更 & 子リストの順序指定 |
| `HierarchyFlattened.AsReadOnlySpan` | 高速イテレーション |
| `HierarchyViewModel.FlagsChanged` | フラグ変更イベント |

**ステータス**: 2026-05 時点でも API は **未確定** (internal/experimental)。Unity 6.6 で安定化予定。

### 4-2. `HierarchyWindow.BindViewItem` (Unity 6.3+)

Unity 6.3 で導入された **新 Hierarchy 拡張モデル**:

```csharp
HierarchyWindow.BindViewItem += OnBindViewItem;

static void OnBindViewItem(HierarchyViewItem viewItem)
{
    if (viewItem.Handler is HierarchySceneHandler) { /* customize */ }
    // viewItem に VisualElement を Add できる
}
```

**重要な事実**:
- Unity 6.3 で `EditorApplication.hierarchyWindowItemOnGUI` は新 Hierarchy ウィンドウでは **動作しなくなった**。
- Unity 公式 (Sebastian LH) は「IMGUI と UI Toolkit が根本的に非互換のため、`hierarchyWindowItemOnGUI` の互換維持パスはない」と明言。
- 新 Hierarchy は 6.3 時点で **preview**、デフォルト化は **6.6** 予定。
- **Unity 6.1 では旧 IMGUI Hierarchy が現役**。`hierarchyWindowItemOnGUI` は引き続き利用可能。

### 4-3. 6.1 環境での実装方針

Unity 6.1 開発では:
1. 当面は `EditorApplication.hierarchyWindowItemOnGUI` ベースで実装 (互換性最大)。
2. 設計時に「6.6 で `HierarchyWindow.BindViewItem` へ移行する」前提を残す (Drawer ロジックを描画 API から分離して保つ)。
3. UI Toolkit を併用する新規ツールでは `Unity.Hierarchy` 名前空間に直接依存しない (まだ unstable)。

### 引用元

- [Unity Discussions: What is Unity.Hierarchy for?](https://discussions.unity.com/t/what-is-unity-hierarchy-for/926286)
- [Unity Discussions: Feedback on the new Hierarchy panel (in 6.3)](https://discussions.unity.com/t/feedback-on-the-new-hierarchy-panel-in-6-3/1685573)
- [Unity Discussions: EditorApplication.hierarchyWindowItemOnGUI broken in 6.3](https://discussions.unity.com/t/editorapplication-hierarchywindowitemongui-broken-in-6-3/1707367)
- [Unity Manual: New Hierarchy window (6.5)](https://docs.unity3d.com/6000.5/Documentation/Manual/new-hierarchy.html)
- [Unity ScriptReference: EditorApplication.hierarchyWindowItemOnGUI](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/EditorApplication-hierarchyWindowItemOnGUI.html)

---

## 5. `Selection.activeContext` の用途

### 仕様

- **シグネチャ**: `public static Object Selection.activeContext { get; }`
- **戻り値**: `SetActiveObjectWithContext(Object obj, Object context)` 経由で設定された context オブジェクト。
- **可用性**: Unity 6.0 で確認 (それ以前から存在する可能性)。

### 用途と思想

`activeObject` (実選択オブジェクト) と分離した **「どのコンテナで選ばれたか」** を保持するための仕組み。

代表的なユースケース:

1. **マルチシーン編集** で複数シーンに同名 GameObject がある場合、どのシーンに属する選択かを区別。
2. **Prefab Stage / Sub-scene** 編集中に、Stage オブジェクト自体を context として保持。
3. **Inspector のコンテキストメニュー** で右クリック対象を区別する (左クリック選択と独立)。
4. **検索結果ウィンドウ** から選んだとき、検索 provider を context として残す。

### 実装側で注意すべき点

- `Selection.activeObject = obj` だけだと context はクリアされる。`Selection.SetActiveObjectWithContext(obj, ctx)` を使う。
- カスタム Hierarchy で「シーン跨ぎ選択」を扱う場合、`activeContext` に **シーンルートまたは EditorWindow** を入れて区別すると Unity 標準と整合する。

### 引用元

- [Unity ScriptReference: Selection.activeContext](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Selection-activeContext.html)
- [Unity ScriptReference: Selection.SetActiveObjectWithContext](https://docs.unity3d.com/ScriptReference/Selection.SetActiveObjectWithContext.html)
- [Unity Answers: What is Selection.SetActiveObjectWithContext for?](https://answers.unity.com/questions/1351328/what-is-selectionsetactiveobjectwithcontext-for.html)
- [Unity Answers: Determine the Scene that is selected when using context menu](https://answers.unity.com/questions/1499089/determine-the-scene-that-is-selected-when-using-co.html)

---

## 6. `UnityEditor.Search` との連携可能性

### 6-1. 既定 SearchProvider

Unity Search はデフォルトで以下 3 つの provider が常駐:

| トークン | provider | スコープ |
|---------|----------|---------|
| `p:` | **Project** | Assets フォルダ全体 |
| `h:` | **Hierarchy** | 現在開いているシーンの GameObject |
| `set:` | **Settings** | Project Settings / Preferences |

これらは default で同時実行され、結果がマージされる。**opt-in な provider は default と組合せ不可** (トークン明示が必須)。

### 6-2. カスタム SearchProvider 作成

```csharp
[SearchItemProvider]
internal static SearchProvider CreateProvider()
{
    return new SearchProvider("isuzu_memo", "Hierarchy Memo")
    {
        priority = 100,
        filterId = "memo:",
        fetchItems = (context, items, provider) => FetchMemoItems(context, provider),
        fetchThumbnail = (item, ctx) => item.thumbnail,
        fetchDescription = (item, ctx) => item.description,
        trackSelection = (item, ctx) => SyncSelection(item),
        startDrag = (item, ctx) => StartDragForMemo(item),
    };
}
```

主なハンドラ:

- **`fetchItems`** (必須): 検索コンテキストから item を yield
- `fetchKeywords`: クエリ補完候補
- `fetchLabel` / `fetchDescription` / `fetchThumbnail`: 表示
- `startDrag`: D&D 対応 (Asset/Scene provider もここで `DragAndDrop` を populate)
- `trackSelection`: 選択追従 (Ping 動作など)
- `toObject`: SearchItem → Unity Object 変換

### 6-3. Isuzu Utility Tools との連携シナリオ

1. **HierarchyMemo の検索 provider**: `memo:` トークンでメモ内容を検索 → Hierarchy 内の GameObject を結果表示。
2. **FolderComment の検索 provider**: `comment:` でフォルダコメント本文を全文検索。
3. **HierarchyFavorites の検索 provider**: `fav:` でお気に入り GameObject を即座にピン留め表示。
4. **既存 ColoredConsole とは連携不向き** (Console は Search の対象外)。

`UnityEditor.Search.SearchService.ShowContextual(...)` を `[Shortcut(...)]` から呼べば、ホットキー一発で対象 provider を開くことも可能。

### 引用元

- [Unity Manual: Search Providers](https://docs.unity.cn/Manual/search-providers.html)
- [Unity Manual: Search overview](https://docs.unity3d.com/6000.0/Documentation/Manual/search-overview.html)
- [Unity Manual: The SearchProvider class](https://docs.unity.cn/Manual/api-search-provider-class.html)
- [Unity Manual: Search GameObjects with the Hierarchy search provider](https://docs.unity3d.com/Manual//search-scene.html)
- [Unity Manual: Use search providers (6000.6)](https://docs.unity3d.com/6000.6/Documentation/Manual/search-use-provider.html)
- [Quick Search package: UnityEditor.Search namespace](https://docs.unity3d.com/Packages/com.unity.quicksearch@3.0/api/UnityEditor.Search.html)

---

## 7. Manual / ScriptReference の重要ページ一覧

### Hierarchy / Scene

- [Manual: Manage GameObjects in the Hierarchy window (6.0)](https://docs.unity3d.com/6000.0/Documentation/Manual/Hierarchy.html)
- [Manual: Hierarchy window (6.2)](https://docs.unity3d.com/6000.2/Documentation/Manual/Hierarchy.html)
- [Manual: New Hierarchy window (6.5 preview)](https://docs.unity3d.com/6000.5/Documentation/Manual/new-hierarchy.html)
- [ScriptReference: EditorApplication.hierarchyWindowItemOnGUI](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/EditorApplication-hierarchyWindowItemOnGUI.html)
- [ScriptReference: EditorApplication.hierarchyChanged](https://docs.unity3d.com/ScriptReference/EditorApplication-hierarchyChanged.html)
- [ScriptReference: SceneVisibilityManager](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/SceneVisibilityManager.html)
- [UnityCsReference: SceneHierarchy.cs](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Editor/Mono/SceneHierarchy.cs)
- [UnityCsReference: SceneHierarchyWindow.cs](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Editor/Mono/SceneHierarchyWindow.cs)
- [UnityCsReference: StageNavigationManager.cs](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Editor/Mono/SceneManagement/StageManager/StageNavigationManager.cs)

### TreeView (IMGUI)

- [Manual: Create TreeView with IMGUI](https://docs.unity3d.com/6000.0/Documentation/Manual/TreeViewAPI.html)
- [ScriptReference: IMGUI.Controls.TreeView](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/IMGUI.Controls.TreeView.html)
- [ScriptReference: IMGUI.Controls.TreeViewState](https://docs.unity3d.com/ScriptReference/IMGUI.Controls.TreeViewState.html)

### TreeView (UI Toolkit)

- [Manual: TreeView (UI Toolkit)](https://docs.unity3d.com/6000.0/Documentation/Manual/UIE-uxml-element-TreeView.html)
- [Manual: Create list and tree views](https://docs.unity3d.com/6000.0/Documentation/Manual/UIE-ListView-TreeView.html)

### Selection / Search

- [ScriptReference: Selection](https://docs.unity3d.com/ScriptReference/Selection.html)
- [ScriptReference: Selection.activeContext](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Selection-activeContext.html)
- [ScriptReference: Selection.SetActiveObjectWithContext](https://docs.unity3d.com/ScriptReference/Selection.SetActiveObjectWithContext.html)
- [Manual: Search overview](https://docs.unity3d.com/6000.0/Documentation/Manual/search-overview.html)
- [Manual: Search Providers](https://docs.unity.cn/Manual/search-providers.html)

### Shortcut Manager

- [Manual: Use the Shortcuts manager (6.0)](https://docs.unity3d.com/6000.0/Documentation/Manual/UnityHotkeys.html)
- [ScriptReference: ShortcutAttribute](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ShortcutManagement.ShortcutAttribute.html)
- [ScriptReference: ShortcutManager](https://docs.unity3d.com/ScriptReference/ShortcutManagement.ShortcutManager.html)
- [ScriptReference: ShortcutManager.RegisterContext](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ShortcutManagement.ShortcutManager.RegisterContext.html)
- [UnityCsReference: ShortcutAttribute.cs](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Modules/ShortcutManagerEditor/ShortcutAttribute.cs)
- [UnityCsReference: ContextManager.cs](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Modules/ShortcutManagerEditor/ContextManager.cs)

### Drag & Drop

- [ScriptReference: DragAndDrop](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/DragAndDrop.html)
- [ScriptReference: DragAndDropVisualMode](https://docs.unity3d.com/ScriptReference/DragAndDropVisualMode.html)
- [ScriptReference: DragAndDrop.AddDropHandler](https://docs.unity3d.com/ScriptReference/DragAndDrop.AddDropHandler.html)
- [Manual: Create a drag-and-drop UI to drag between Editor windows](https://docs.unity3d.com/6000.2/Documentation/Manual/UIE-drag-across-windows.html)

### AssetDatabase / Project workflow

- [Manual: Asset workflow](https://docs.unity3d.com/6000.0/Documentation/Manual/AssetWorkflow.html)
- [Manual: Refreshing the Asset Database](https://docs.unity3d.com/6000.2/Documentation/Manual/AssetDatabaseRefreshing.html)
- [Blog: Tips for working more effectively with the Asset Database](https://unity.com/blog/engine-platform/tips-for-working-more-effectively-with-the-asset-database)

---

## 8. Forum / Discussions の重要スレッド

### 8-1. EditorApplication.hierarchyWindowItemOnGUI broken in 6.3 (★最重要)

URL: https://discussions.unity.com/t/editorapplication-hierarchywindowitemongui-broken-in-6-3/1707367

**抜粋 (Sebastian LH, Unity staff)**:
> "There is no path to maintain `EditorApplication.hierarchyWindowItemOnGUI` as a functional extensibility point" — IMGUI と UI Toolkit が根本的に非互換のため、互換維持できない。
> 新拡張 API は `HierarchyWindow.BindViewItem`。Unity 6.6 でデフォルト化、6.5/6.6 で full API parity を計画。

### 8-2. Feedback on the new Hierarchy panel (in 6.3)

URL: https://discussions.unity.com/t/feedback-on-the-new-hierarchy-panel-in-6-3/1685573

**抜粋**:
> Sebastien LH: "We are still hard at work making the new hierarchy window ready for prime-time" / "we don't want to give the impression that this is a recommended workflow just yet."
> Antoine B: selection sync issue を修正、6.3 stable に間に合う。

### 8-3. What is Unity.Hierarchy for?

URL: https://discussions.unity.com/t/what-is-unity-hierarchy-for/926286

**要点**: `Unity.Hierarchy` は data-oriented, runtime-compatible なノードコンテナ。`Hierarchy` / `HierarchyNode` / `HierarchyFlattened` / `HierarchyViewModel` / `HierarchyNodeTypeHandler` で構成。**未確定 API**。

### 8-4. Optimizing UI Toolkit Treeview Performance for Large Scale Object Addition

URL: https://discussions.unity.com/t/optimizing-ui-toolkit-treeview-performance-for-large-scale-object-addition-in-unity/934544

**抜粋**:
- 個別追加 (1 件ずつ Add) は ~0.5 秒の遅延が発生する。
- **「1 件追加と 1000 件追加で大差なし」** → バッチ追加が正解。
- `hierarchyTreeView.ExpandAll()` は内部的にフルリビルドを呼ぶため致命的に重い。
- Antoine (Unity staff): 2023.3.0a15 で大幅なパフォーマンス改善あり。

### 8-5. How do I use Unity Shortcuts context classes?

URL: https://discussions.unity.com/t/how-do-i-use-unity-shortcuts-context-classes/768047

**要点**: `context` パラメータは EditorWindow 派生型 or `IShortcutContext` 実装型。Hierarchy 等の internal window 型は使用不可。

### 8-6. ShortcutAttribute context

URL: https://discussions.unity.com/t/shortcutattribute-context/907163

### 8-7. IShortcutToolContext — Can I use it, pretty please??

URL: https://discussions.unity.com/t/ishortcuttoolcontext-can-i-use-it-pretty-please/752296

### 8-8. Tree View UI Tool Kit

URL: https://discussions.unity.com/t/tree-view-ui-tool-kit/942893

### 8-9. Custom Editor Search bar

URL: https://discussions.unity.com/t/custom-editor-search-bar/72047

### 8-10. (Case 970882) Editor gets slow when using UnityEditor.IMGUI.Controls

URL: https://forum.unity.com/threads/case-970882-editor-gets-slow-when-using-unityeditor-imgui-controls.505471/

IMGUI TreeView の長期パフォーマンス劣化問題 (10,000 件 + スクロール後に持続的フレーム負荷)。

---

## 付録: 重要発見の根拠スニペット

### IMGUI Hierarchy 拡張の終焉時期

Unity 公式 (Sebastian LH) の明言:
> "There is no path to maintain `EditorApplication.hierarchyWindowItemOnGUI` as a functional extensibility point."
> 6.3: 新 Hierarchy preview / 6.5-6.6: API parity / **6.6: default 化**

→ **Isuzu Utility Tools は Unity 6.1 開発中なので IMGUI ベースで OK。ただし Drawer ロジックを描画 API から分離して 6.6 移行余地を残す設計が必須**。

### Shortcut context 型の制約

UnityCsReference `ContextManager.cs` より:
> A context type cannot both derive from EditorWindow and implement IShortcutContext. The context type must either be null, derive from EditorWindow, or implement IShortcutContext.

### TreeView の規模感

- IMGUI TreeView: 10,000 件で動くが、スクロール後にフレーム負荷が残る既知バグ。
- UI Toolkit TreeView: 10,000〜50,000 件でも快適。ただし**個別 Add は遅い** → バッチ化必須。`ExpandAll()` は避ける。
