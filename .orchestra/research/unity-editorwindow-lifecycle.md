# Unity EditorWindow ライフサイクル + ShortcutContext 寿命管理

調査対象: Unity 6.1 (UnityCsReference 相当)
出典は `ファイル名:行番号` (UnitySource ローカル) + 公式 URL を併記。

---

## 1. コールバック呼出順

EditorWindow は `ScriptableObject` 派生で、メソッドは `HostView` (親 GUIView) がリフレクションでデリゲート化して呼ぶ仕組み。
`HostView.CreateDelegates()` (`HostView.cs:137`) で `OnGUI / OnFocus / OnLostFocus / OnProjectChange / OnSelectionChange / OnDidOpenScene / OnInspectorUpdate / OnHierarchyChange / OnBecameVisible / OnBecameInvisible / Update / ModifierKeysChanged / ShowButton` を取得。OnEnable/OnDisable/OnDestroy/Awake は ScriptableObject 由来でネイティブから直接呼ばれる。

### 1.1 通常 Open → Close (`GetWindow<T>()`)

```
ScriptableObject.CreateInstance<T>()
  → __internalAwake()              // hideFlags = HideFlags.DontSave  (EditorWindow.cs:1300-1303)
  → Awake()                        // ユーザ実装（CreateInstance直後 / 1回のみ）
  → OnEnable()                     // ユーザ実装  (★ EditorWindowはここから)
    └ OnEnableINTERNAL()           // activeEditorWindows.Add(this)  (EditorWindow.cs:1312-1315)
  → CreateGUI()                    // UIToolkit用 (rootVisualElement初期化後)
Show() / ShowUtility() / ShowAuxWindow() で HostView へアタッチ
  → HostView.SetActualViewInternal() → RegisterSelectedPane(sendEvents:true)
    → m_OnBecameVisible?.Invoke()  // OnBecameVisible
    → m_OnFocus?.Invoke()          // OnFocus
    → EditorWindow.OnWindowFocusChanged() / windowFocusChanged
ループ:
  → Update (visible windows全て、毎フレーム複数回)
  → OnInspectorUpdate (10Hz)
  → OnHierarchyChange / OnProjectChange / OnSelectionChange (イベント駆動)
  → OnGUI (毎フレーム複数回 / Layout/Repaint/各種Event)
Close():
  → WindowLayout.Unmaximize() if maximized (EditorWindow.cs:1080)
  → HostView.DeregisterSelectedPane(clearActualView:true, sendEvents:true)
    → OnLostFocus                  (HostView.cs:662)
    → OnBecameInvisible            (HostView.cs:663)
  → DockArea.RemoveTab() または ContainerWindow.Close()
  → DestroyImmediate(this, allowDestroyingAssets:true)
    → OnDisable()                  // ユーザ実装
      └ OnDisableINTERNAL()        // SaveViewDataToDisk + activeEditorWindows.Remove  (EditorWindow.cs:1317-1322)
    → OnDestroy()                  // ユーザ実装 (最後)
```

### 1.2 Domain Reload (`AssemblyReload`)

`hideFlags = HideFlags.DontSave` のため Assets には保存されないが、Unity は **ドメインリロード時に EditorWindow を一旦シリアライズしてからデシリアライズ** することで生存させる (`EditorWindow.cs:1302` のコメントと使用パターン)。

```
beforeAssemblyReload:
  → OnDisable()                    // SerializeField 値が暗黙的に書き出される
  (OnDestroy は呼ばれない)
[Assembly Reload]
afterAssemblyReload:
  → __internalAwake() は再呼出されない（既存インスタンスを復元）
  → Awake() も再呼出されない
  → OnEnable()                     // SerializeField 復元済の状態で再開
  → HostView 側で OnBecameVisible / OnFocus が再 Invoke される
```

重要: **OnEnable は何度も呼ばれる**（初回 / DomainReload / Play モード遷移 / scriptingDefineSymbols 変更時）。OnDisable も同様。
→ OnEnable で `+=` するイベントは必ず OnDisable で `-=` する。

### 1.3 Maximize / Restore

`EditorWindow.maximized` setter は `WindowLayout.Maximize/Unmaximize` を呼ぶ (`EditorWindow.cs:374-391`)。

```
Maximize:
  MaximizePrepare (WindowLayout.cs:1127):
    → 現在の root SplitView を kMaximizeRestoreFile にシリアライズ
    → dockArea.actualView = null
       → DeregisterSelectedPane → OnLostFocus + OnBecameInvisible が走る
    → MaximizedHostView を生成、win.actualView = win に再アタッチ
       → RegisterSelectedPane → OnBecameVisible + OnFocus
    → win.OnMaximized()              // virtual, 既定 noop
  (★ OnEnable/OnDisable/OnDestroy は呼ばれない — Window インスタンスは保持)

Unmaximize (WindowLayout.cs:916):
  → MaximizedHostView から実 DockArea へ戻す
    → OnLostFocus + OnBecameInvisible → OnBecameVisible + OnFocus
  → MaximizedHostView を DestroyImmediate
  (★ ターゲット EditorWindow 自体には OnEnable/OnDisable/OnDestroy は来ない)
```

結論: Maximize/Restore で来るのは **OnBecameInvisible / OnBecameVisible / OnLostFocus / OnFocus** のみ。OnEnable/OnDisable に依存する初期化はリセットされない。

### 1.4 Undock / Re-dock

`position` setter (`EditorWindow.cs:1240-1282`) の中で「DockArea が深い階層にある場合」は

```
da.RemoveTab(this);                   // 元のタブから外す（OnLostFocus/OnBecameInvisibleが走る可能性）
CreateNewWindowForEditorWindow(this); // 新 ContainerWindow + DockArea に挿入
```

DockArea.RemoveTab は HostView から actualView を外すため `DeregisterSelectedPane` 経由で `OnLostFocus / OnBecameInvisible` が来る。再 Add で `OnBecameVisible / OnFocus`。
**Window インスタンス自体は保持される**（OnEnable/OnDisable/OnDestroy は呼ばれない）。

ただし「同一タブ群の中で別タブに切り替え」は `DockArea.selected` を変えるだけで、`isSwitchingTab:true` パス (`HostView.cs:651,671`) を通って `OnLostFocus / OnFocus` 程度しか発火しない。

### 1.5 Play モード遷移

`ConfigurableEnterPlayMode` で Domain Reload が有効なら 1.2 と同じ。
無効なら `OnEnable/OnDisable` は呼ばれない。代わりに `EditorApplication.playModeStateChanged` 購読が必須 (ProjectBrowser.cs:250)。

---

## 2. SerializeField の永続化境界

| 境界 | Serialize されるか | 復元後の挙動 |
|------|-------------------|--------------|
| Domain Reload | **Yes** (HideFlags.DontSave でも保持) | OnEnable 再呼出。インスタンス維持 |
| Play モード切替 (DomainReload有) | Yes | 同上 |
| Play モード切替 (DomainReload無) | 触られない | OnEnable 呼ばれない |
| Close (`Close()`) | No (DestroyImmediate) | 完全に消滅 |
| Maximize/Unmaximize の対象 win | (シリアライズされない) | 同一インスタンス保持 |
| Maximize/Unmaximize の周辺 view | **Yes** (`kMaximizeRestoreFile` に書き出し→復元) | 新インスタンスに置き換わる |
| Layout 保存/復元 | Yes (Editor Layout .wlt) | 新インスタンスに復元される |
| Unity 再起動 | Yes (Library/UserSettings/Layouts/CurrentMaximizeLayout.dwlt 等) | 新インスタンスに復元 |

非Serialize なフィールドは Domain Reload で必ず失われるため、OnEnable で再構築する設計が必須。

参考: `EditorWindow.cs:1302` `hideFlags = HideFlags.DontSave; // Can't be HideAndDontSave, as that would make scriptable wizard GUI be disabled`

---

## 3. Save Changes API

`EditorWindow.cs:1042-1069`:

```csharp
public bool hasUnsavedChanges { get; protected set; }   // setter で ContainerWindow に変更通知
public string saveChangesMessage { get; protected set; } // ctorで $"{GetType()} has unsaved changes." (line 1295)
public virtual void SaveChanges()    { hasUnsavedChanges = false; }
public virtual void DiscardChanges() { hasUnsavedChanges = false; }
```

- `hasUnsavedChanges = true` でタイトルに `*` が付き Close ダイアログを出す
- `SaveChanges()` を override してファイル保存を実装し、最後に base.SaveChanges() で `hasUnsavedChanges = false` にする
- `DiscardChanges()` は破棄処理
- 保存ダイアログのメッセージは `saveChangesMessage` を上書き

Isuzu 規約 (永続データは `ProjectSettings/` に JSON 保存) なら、データ更新ごとに `hasUnsavedChanges = true` にし `SaveChanges()` で JSON 書き出す方が安全。

---

## 4. Show variants (`EditorWindow.cs:537-732`)

| API | 用途 | docked? | layoutに保存 | フォーカス | 補足 |
|-----|------|---------|-------------|----------|------|
| `Show()` | 通常 | 可 | Yes | あり | `GetWindow<T>` 経由が一般的 |
| `ShowUtility()` | 浮動 utility | No | No | あり | ShowMode.Utility |
| `ShowAuxWindow()` | aux (フォーカス外れたら自動Close) | No | No | あり | `AddToAuxWindowList()` |
| `ShowModalUtility()` | モーダル utility | No | No | あり | MakeModal で modal loop |
| `ShowModal()` | プラットフォームで挙動分岐 | No | No | あり | Linux のみ ModalUtility |
| `ShowPopup()` | tooltip/dropdown 系 | No | No | 任意 | ShowMode.PopupMenu |
| `ShowAsDropDown(rect, size)` | ボタン下に出す dropdown | No | No | あり | `m_DontSaveToLayout = true` (line 681) |

Isuzu の常駐ツール (HierarchyEnhancer 等) は `Show()` 一択。設定ウィンドウは `ShowUtility()` が無難。

---

## 5. focusedWindow / mouseOverWindow (`EditorWindow.cs:420-453`)

```csharp
static public EditorWindow focusedWindow   // GUIView.focusedView as HostView → actualView
static public EditorWindow mouseOverWindow // GUIView.mouseOverView as HostView → actualView
```

- どちらも null になり得る（フォーカスがネイティブメニュー等にあるとき）
- 判定は OS 由来のイベントに合わせて更新される
- `OnFocus / OnLostFocus` の中で `focusedWindow` を見ると **直前の値** が残っている可能性があるため、`this` で比較する方が安全
- `OnWindowFocusChanged()` イベント (`EditorWindow.cs:435-440`) を購読すれば全 Window の focus 変化を捕捉できる

`ShortcutController` は毎イベント `contextManager.SetFocusedWindow(EditorWindow.focusedWindow)` を呼ぶ (`ShortcutController.cs:138`) ので、ShortcutContext.active は focusedWindow を見て判定して良い。

---

## 6. ShortcutContext 寿命の正解パターン

### 6.1 基本

`IShortcutContext` は単なる `bool active { get; }` インタフェース (`IShortcutContext.cs:10-13`)。

`ShortcutManager` 静的 API (`ShortcutManager.cs:67-69`):
```csharp
public static void RegisterContext(IShortcutContext context)
    => ShortcutIntegration.instance.contextManager.RegisterToolContext(context);
public static void UnregisterContext(IShortcutContext context)
    => ShortcutIntegration.instance.contextManager.DeregisterToolContext(context);
```

ContextManager 内では `m_ToolContexts` (List) または `m_PriorityContexts` (List, `[PriorityContext]` 属性付き) に保持される (`ContextManager.cs:56-58, 125-151`)。**重複 Register はガードされている** (`Contains` チェック) が、**WeakReference ではなく強参照**なので Unregister 忘れはリーク。

### 6.2 OnEnable で RegisterContext / OnDisable で UnregisterContext

```csharp
public class MyWindow : EditorWindow
{
    class Ctx : IShortcutContext
    {
        public MyWindow window;
        public bool active => EditorWindow.focusedWindow == window;
    }
    Ctx m_Ctx;

    void OnEnable()
    {
        m_Ctx = new Ctx { window = this };
        ShortcutManager.RegisterContext(m_Ctx);
    }

    void OnDisable()
    {
        if (m_Ctx != null)
        {
            ShortcutManager.UnregisterContext(m_Ctx);
            m_Ctx = null;
        }
    }
}
```

ポイント:
- **必ず OnDisable で Unregister**。Close 時も Domain Reload 時も OnDisable は呼ばれる
- `m_Ctx` は OnEnable で必ず新規生成する（Domain Reload で参照が切れる可能性、かつ ContextManager 側のリストも空になる — `ShortcutIntegration` が `[InitializeOnLoad]` で再構築されるため）
- `active` の中で `focusedWindow == window` を確認しないと、別 Window がフォーカス中にショートカットが暴発する

### 6.3 Domain Reload 対応

`ShortcutIntegration` は `[InitializeOnLoad]` (`ShortcutController.cs:23-25, 107-111`):
```csharp
static ShortcutIntegration()
{
    EditorApplication.delayCall += EnsureShortcutsAreInitialized;
}
```

つまり Domain Reload 後は **ContextManager が新インスタンスになる**ため、以前 Register したコンテキストは消える。EditorWindow 側は OnEnable が再呼出されるので、**OnEnable で毎回 Register し直せば自然と整合**する。

特殊ケース: `[InitializeOnLoadMethod]` 等で「Window が無くてもグローバルに RegisterContext したい」場合は `EditorApplication.delayCall` 越しに登録する (cf. `EditorWindow.cs:1305-1310` の `OverlayShortcutContext` 登録パターン)。

### 6.4 PriorityContext

`[PriorityContext]` 属性を付けたコンテキストは `m_PriorityContexts` に入り、通常 ToolContext より先に評価される (`ContextManager.cs:82-97, 192-216`)。
複数ツール間で同じキーバインドを別意味で使う場合に有効。Isuzu の Hierarchy/ProjectBrowser のように **特定 Window フォーカス時のみ有効** ならただの ToolContext で十分。

---

## 7. Multi-window 衝突回避

`Resources.FindObjectsOfTypeAll(typeof(T))` で複数インスタンスが返る (`EditorWindow.cs:891, 1011`)。Isuzu の OriginalHierarchy / ProjectBrowser も `Add Tab > Hierarchy` 等で複数開ける。

### 7.1 ShortcutContext の衝突

- ContextManager の `m_ToolContexts` は **インスタンス単位**で保持される (List.Contains による重複ガード)
- 同じ `IShortcutContext` 型の 2 インスタンスを別 Window から登録しても両方残る
- `active` の中で `focusedWindow == this.window` で必ず限定する。これにより同時 active になるのは最大 1 つ
- どうしても「最後に作った 1 つだけアクティブ」にしたい場合は静的フィールド `static Ctx s_Instance` を OnEnable で UnregisterContext(s_Instance); RegisterContext(s_Instance = new Ctx(this)) のように差し替える（SceneView の `s_SceneViews.Count == 0` 判定が近い: `SceneView.cs:1372-1376, 1678-1682`）

### 7.2 Window 識別

```csharp
[SerializeField] string m_WindowGUID;  // SceneHierarchyWindow.cs:43-44 と同じパターン
void OnEnable()
{
    if (string.IsNullOrEmpty(m_WindowGUID))
        m_WindowGUID = GUID.Generate().ToString();
}
```

`ProjectSettings/` JSON に Window 単位の状態を保存する場合は GUID キーで分離する。

---

## 8. Undo callbacks

`Undo.undoRedoPerformed` は **static event**。グローバルに 1 度しか発火しないので

```csharp
void OnEnable()  { Undo.undoRedoPerformed += OnUndoRedo; }
void OnDisable() { Undo.undoRedoPerformed -= OnUndoRedo; }
void OnUndoRedo() { Repaint(); /* TreeView.Reload() 等 */ }
```

- 購読は **OnEnable のみ**（CreateGUI 内だと UIToolkitWindow 限定で順序が変わる）
- Domain Reload で C# 側 event は消えるが OnEnable が再呼出されるので問題ない
- `Undo.willFlushUndoRecord` / `Undo.postprocessModifications` も同じ要領

ProjectBrowser 参考 (`ProjectBrowser.cs:248-260, 269-279`): `EditorApplication.projectChanged`, `pauseStateChanged`, `playModeStateChanged`, `assetLabelsChanged`, `assetBundleNameChanged`, `AssemblyReloadEvents.afterAssemblyReload`, `SearchService.syncSearchChanged` を全て OnEnable で +=、OnDisable で -=。

---

## 9. Isuzu OriginalHierarchy / ProjectBrowser に必須なライフサイクル実装

### 9.1 必須メンバ

```csharp
[SerializeField] string m_WindowGUID;     // Multi-window 識別
[SerializeField] /* state */ m_State;     // SerializeFieldで Domain Reload 跨ぎ復元
[NonSerialized] ShortcutCtx m_Ctx;         // Domain Reload で必ず作り直す
[NonSerialized] bool m_Initialized;
static readonly List<MyWindow> s_Instances = new();
static MyWindow s_LastInteracted;
```

### 9.2 OnEnable

- `m_WindowGUID` 未設定なら `GUID.Generate().ToString()` で発番
- `s_Instances.Add(this)`、`s_LastInteracted = this`
- `m_State` が null なら初期化
- ShortcutContext を **新規生成** して RegisterContext
- グローバル event 購読:
  - `Undo.undoRedoPerformed`
  - `EditorApplication.hierarchyChanged` / `projectChanged`
  - `EditorApplication.playModeStateChanged`
  - `AssemblyReloadEvents.afterAssemblyReload` (UI再構築用 Repaint, cf. ProjectBrowser.cs:262-267)
  - `Selection.selectionChanged`
- `titleContent` / `wantsMouseEnterLeaveWindow` 等のフラグ設定
- TreeView 等の **非Serialize な内部状態**は m_State から復元

### 9.3 OnDisable

- 上記の `+=` を **必ず全て `-=`**
- `ShortcutManager.UnregisterContext(m_Ctx); m_Ctx = null;`
- `s_Instances.Remove(this)`
- 永続データを `ProjectSettings/` JSON に flush (`SaveViewDataToDisk` 相当)
- (Domain Reload 時にもここに来る → 永続化を OnDisable に集約しておけば自然に保存される)

### 9.4 OnDestroy

- `s_LastInteracted == this` なら別インスタンスを後継に
- TreeView や ListArea 等の `OnDestroy()` 連携 (cf. `SceneHierarchyWindow.cs:94-106`, `ProjectBrowser.cs:1602-1609`)
- ShortcutContext は **OnDisable で外す**ので OnDestroy では触らない（DestroyImmediate 前に OnDisable が呼ばれているため）

### 9.5 OnFocus / OnLostFocus

- `s_LastInteracted = this` (OnFocus 時)
- 名前編集中なら `EndRenaming()` (OnLostFocus 時、ProjectBrowser.cs:1257-1262 と同じ)
- ShortcutContext は active で `focusedWindow == this` を見るので、ここで Register/Unregister は **不要**

### 9.6 SaveChanges / hasUnsavedChanges

- 設定 Window 等で dirty trackする場合のみ実装
- `SaveChanges()` で `ProjectSettings/IsuzuXxxSettings.json` を書き出し、`base.SaveChanges()` 相当で `hasUnsavedChanges = false`

### 9.7 Maximize 対応 (虚弱箇所)

- Maximize/Restore では **OnEnable/OnDisable が呼ばれない**
- にもかかわらず `actualView` 付け替えで `OnBecameInvisible / OnBecameVisible` は来る
- **副作用を持つ初期化は OnEnable に集約する**ことで Maximize に影響されない
- TreeView の visual element ツリーが OnBecameInvisible で剥がされる場合は OnBecameVisible で再 attach が必要 (UIToolkit Window のみ顕在化)

---

## 参考リンク

- [EditorWindow ScriptReference](https://docs.unity3d.com/ScriptReference/EditorWindow.html)
- [EditorWindow.OnDestroy](https://docs.unity3d.com/ScriptReference/EditorWindow.OnDestroy.html)
- [ShortcutManager.RegisterContext](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ShortcutManagement.ShortcutManager.RegisterContext.html)
- [Shortcuts Manager Manual](https://docs.unity3d.com/Manual/ShortcutsManager.html)
- [Domain Reloading Manual](https://docs.unity3d.com/6000.1/Documentation/Manual/domain-reloading.html)
- [ConfigurableEnterPlayMode Details](https://docs.unity3d.com/Manual/ConfigurableEnterPlayModeDetails.html)
- [UnityCsReference EditorWindow.cs (master)](https://github.com/Unity-Technologies/UnityCsReference/blob/master/Editor/Mono/EditorWindow.cs)

### ローカルソース参照（UnitySource）

- `Editor/Mono/EditorWindow.cs:1300-1322` (`__internalAwake / OnEnableINTERNAL / OnDisableINTERNAL`)
- `Editor/Mono/EditorWindow.cs:374-398` (`maximized / OnMaximized / CanMaximize`)
- `Editor/Mono/EditorWindow.cs:420-453` (`focusedWindow / mouseOverWindow / windowFocusChanged`)
- `Editor/Mono/EditorWindow.cs:537-732` (`Show / ShowUtility / ShowAuxWindow / ShowModal* / ShowAsDropDown`)
- `Editor/Mono/EditorWindow.cs:1042-1069` (`hasUnsavedChanges / SaveChanges / DiscardChanges`)
- `Editor/Mono/EditorWindow.cs:1071-1101` (`Close`)
- `Editor/Mono/EditorWindow.cs:1240-1282` (`position setter`、undock 経路)
- `Editor/Mono/EditorWindow.cs:1305-1445` (`OverlayShortcutContext` 登録例)
- `Editor/Mono/HostView.cs:108-180` (`actualView setter / Register/DeregisterSelectedPane`)
- `Editor/Mono/HostView.cs:584-680` (`Register/DeregisterSelectedPane` 実装、OnBecameVisible/OnFocus/OnLostFocus/OnBecameInvisible 呼出順)
- `Editor/Mono/GUI/WindowLayout.cs:916-1014` (`Unmaximize`)
- `Editor/Mono/GUI/WindowLayout.cs:1120-1202` (`Maximize / MaximizePrepare / MaximizePresent`)
- `Modules/ShortcutManagerEditor/ShortcutManager.cs:53-70` (`RegisterContext / UnregisterContext` 静的 API)
- `Modules/ShortcutManagerEditor/ContextManager.cs:54-151` (`ToolContext / PriorityContext 管理`)
- `Modules/ShortcutManagerEditor/IShortcutContext.cs:10-13` (`interface 定義`)
- `Modules/ShortcutManagerEditor/ShortcutController.cs:23-178` (`[InitializeOnLoad]` 経由の自動初期化)
- `Editor/Mono/SceneHierarchyWindow.cs:38-116` (`Awake/OnEnable/OnDisable/OnDestroy/OnLostFocus` 実装例)
- `Editor/Mono/ProjectBrowser/ProjectBrowser.cs:244-279, 1602-1609` (`OnEnable/OnDisable/OnDestroy` で event 購読を対称管理する実装例)
- `Editor/Mono/SceneView/SceneView.cs:1354-1455, 1645-1699` (`s_SceneViews.Count == 0` で初回/最後のみ Register/Unregister するパターン)
- `Editor/Mono/SceneView/SceneViewMotion.cs:71-87` (`RegisterShortcutContexts / UnregisterShortcutContexts`)
