# Unity Hierarchy 装飾 / Ping / Hooks 完全仕様

調査対象 Unity ソース: `H:\Unity Projects\UnitySource\` (Unity 6.1 系)
すべての参照は `ファイル名:行番号` 形式。

---

## 1. SceneVisibilityManager API

`SceneVisibilityManager` は `ScriptableSingleton<SceneVisibilityManager>` で、ネイティブ `SceneVisibilityState`
(`SceneVisibilityState.bindings.cs:16`) をラップし Undo / Scene 永続化 / Stage 連携を担う。

### 1.1 単体 GameObject 用 (`SceneVisibilityManager.cs`)

| Method | 行 | 用途 |
| --- | --- | --- |
| `Show(GameObject, bool includeDescendants)` | 193 | 非表示を解除。Undo 記録あり |
| `Hide(GameObject, bool includeDescendants)` | 199 | 非表示にする |
| `ToggleVisibility(GameObject, bool includeDescendants)` | 524 | 現状態を反転 (eye アイコン左クリック実体) |
| `DisablePicking(GameObject, bool)` | 205 | ピック禁止 |
| `EnablePicking(GameObject, bool)` | 211 | ピック許可 |
| `TogglePicking(GameObject, bool)` | 530 | lock アイコン左クリック実体 |
| `IsHidden(GameObject, includeDescendants=false)` | 351 | 当該 GO が非表示か (子孫まで含む or 自身のみ) |
| `IsPickingDisabled(GameObject, includeDescendants=false)` | 374 | ピック禁止か |
| `IsSelectable(GameObject, includeDescendants=false)` | 387 | `!IsHidden && !IsPickingDisabled` |
| `AreAllDescendantsHidden(GameObject)` | 536 | mixed/all 表示判定 (`AreAllChildrenHidden` ネイティブ) |
| `AreAllDescendantsVisible(GameObject)` | 541 | 同上、表示側 |
| `IsPickingDisabledOnAllDescendants(GameObject)` | 546 | 子孫すべてピック禁止か |
| `IsPickingEnabledOnAllDescendants(GameObject)` | 551 | 子孫すべてピック可か |

### 1.2 複数選択用 (配列受け取り)

| Method | 行 |
| --- | --- |
| `Show(GameObject[], bool)` | 472 |
| `Hide(GameObject[], bool)` | 478 |
| `DisablePicking(GameObject[], bool)` | 484 |
| `EnablePicking(GameObject[], bool)` | 490 |

### 1.3 Scene 単位

| Method | 行 | 用途 |
| --- | --- | --- |
| `Show(Scene)` / `Hide(Scene)` | 277 / 327 | Scene 全体 |
| `EnablePicking(Scene)` / `DisablePicking(Scene)` | 289 / 339 | Scene 全体ピック |
| `AreAllDescendantsHidden(Scene)` | 414 | シーン内全 root が hidden hierarchy |
| `AreAnyDescendantsHidden(Scene)` | 424 | hidden が一つでもあれば |
| `IsPickingDisabledOnAllDescendants(Scene)` | 419 | |
| `IsPickingDisabledOnAnyDescendant(Scene)` | 432 | |
| `GetSceneVisibilityState(Scene)` | 454 | enum `AllHidden / AllVisible / Mixed` |
| `GetScenePickingState(Scene)` | 463 | enum `PickingDisabledAll / PickingEnabledAll / Mixed` |
| `ToggleScene(Scene, SceneVisState)` | 804 | シーンヘッダ eye クリック実体 |

### 1.4 グローバル / Isolation

| Method | 行 | 用途 |
| --- | --- | --- |
| `ShowAll()` | 223 | |
| `HideAll()` | 154 | |
| `EnableAllPicking()` | 233 | |
| `DisableAllPicking()` | 169 | |
| `Isolate(GameObject, bool)` / `Isolate(GameObject[], bool)` | 496 / 505 | Isolation モードに入り対象だけ可視 |
| `ToggleIsolateSelection()` | 773 | (内部) Shift+H ショートカットで使用 |
| `ToggleIsolateSelectionAndDescendants()` | 736 | (内部) Shift+H 子孫含む |
| `ExitIsolation()` | 567 | |
| `IsCurrentStageIsolated()` | 556 | |
| `enableSceneVisibility` (internal) | 41 | `SceneVisibilityState.visibilityActive` |
| `enableScenePicking` (internal) | 47 | |

### 1.5 イベント

| Event | 行 | 用途 |
| --- | --- | --- |
| `static event Action visibilityChanged` | 33 | 状態変化通知 (Hierarchy 再描画用) |
| `static event Action pickingChanged` | 35 | |
| `internal static event Action<bool> currentStageIsIsolated` | 37 | Isolation トグル |

### 1.6 ショートカット (Editor の Shortcut 属性)

| Shortcut Id | 行 | デフォルト | 動作 |
| --- | --- | --- | --- |
| `Scene Visibility/Show All` | 217 | (未割当) | `ShowAll()` |
| `Scene Visibility/Toggle Selection Visibility` | 580 | (未割当) | 選択 GO の表示反転 |
| `Scene Visibility/Toggle Selection And Descendants Visibility` | 622 | **H** | 選択+子孫の表示反転 |
| `Scene Visibility/Exit Isolation` | 722 | (未割当) | `ExitIsolation()` |
| `Scene Visibility/Toggle Isolation On Selection And Descendants` | 728 | **Shift+H** | Isolation トグル |
| `Scene Visibility/Toggle Isolation on Selection` | 767 | (未割当) | |
| `Scene Picking/Toggle Picking On Selection` | 670 | (未割当) | |
| `Scene Picking/Toggle Picking On Selection And Descendants` | 664 | **L** | ピック禁止トグル |

ショートカットコンテキスト = `SceneView` or `SceneHierarchyWindow` がフォーカスのとき有効 (`SceneVisibilityManager.cs:13-29`)。

### 1.7 ネイティブ層 (`SceneVisibilityState.bindings.cs`)

C++ 側に永続化される `SetGameObjectHidden / IsHierarchyHidden / AreAllChildrenVisible / ...` を持つ
`Object` 派生のシングルトン (`SceneVisibilityState.bindings.cs:19` `GetInstance()`)。Undo 対象なので
`Undo.RecordObject(SceneVisibilityState.GetInstance(), "...")` で各操作の前に必ず Undo 記録される。
`internalStructureChanged` (70) はネイティブ→マネージドへのリビルド通知 (Hierarchy へ再 OnGUI を発火)。

---

## 2. 可視性アイコン描画 — SceneVisibilityHierarchyGUI

ファイル: `SceneVisibilityHierarchyGUI.cs`

### 2.1 レイアウト

| 定数 | 行 | 値 |
| --- | --- | --- |
| `k_VisibilityIconPadding` | 82 | 0 |
| `k_IconWidth` | 83 | 16 |
| `utilityBarWidth` | 88 | `0 * 3 + 16 * 2 = 32` (行の左端に確保される領域幅) |

`SceneHierarchy` 側で行 Rect の最左 32px がここに割り当てられ、`rect.xMin` に eye (16px) と lock (16px) が並ぶ
(`SceneVisibilityHierarchyGUI.cs:105-114`)。

### 2.2 アイコンソース

`EditorGUIUtility.TrIconContent` で Editor 組み込みアイコンを利用:

- `scenevis_visible`, `scenevis_visible-mixed`, `scenevis_hidden`, `scenevis_hidden-mixed`
- `scenepicking_pickable`, `scenepicking_pickable-mixed`, `scenepicking_notpickable`, `scenepicking_notpickable-mixed`
- 各 `_hover` バリアント

定義: `SceneVisibilityHierarchyGUI.cs:27-49`

### 2.3 GUIStyle

`Styles.sceneVisibilityStyle = "SceneVisibility"` (63) — `GUI.Button` 用 (内蔵)。

背景色は EditorResources `game-object-tree-view-scene-visibility` USS から取得 (51-61)。
hover / selected / no-focus / 通常で色を選び `Styles.GetItemBackgroundColor` で返す (65-79)。

### 2.4 描画フロー (`DoItemGUI`)

`SceneVisibilityHierarchyGUI.cs:100`:

1. `Event.current.isKey || Layout` ならスキップ (102)
2. `iconRect = rect; iconRect.width = 16`、`icon2Rect = iconRect + 16` の 2 アイコン領域
3. ホット領域 (キーボードイベント横取り防止) を `GUIView.current.MarkHotRegion` で登録 (118-119)
4. アイテムが `GameObject` の場合:
   - 直前がシーンヘッダなら背景を `k_sceneHeaderOverflow` 分下に押し下げる (125-128)
   - `DrawItemBackground` → `DrawGameObjectItemVisibility` → `DrawGameObjectItemPicking`
5. アイテムが Scene ヘッダ:
   - `DrawSceneItemVisibility` / `DrawSceneItemPicking`

### 2.5 eye アイコン挙動 (`DrawGameObjectItemVisibility` 174)

```
isHidden = SVM.IsHidden(go);
shouldDisplay = isItemHovered || isHidden;
if (isHidden)
    icon = childCount==0 || AreAllDescendantsHidden(go) ? hiddenAll : hiddenMixed;
else if (!AreAllDescendantsVisible(go))
    icon = visibleMixed; shouldDisplay = true;
else
    icon = visibleAll;

if (shouldDisplay && GUI.Button(rect, icon, sceneVisibilityStyle))
    SVM.ToggleVisibility(go, !Event.current.alt);
```

要点:
- **クリック時の `includeDescendants` は `!Event.current.alt`** が既定 (= 子孫含めて反転)。**Alt クリックで自身のみトグル** (198)。
  - つまり Unity の挙動は「素のクリック = 子孫まで」「Alt クリック = 自身のみ」。一般的説明と修飾子が逆なので注意。
- Mixed の表示は強制的に icon 表示 (子孫が部分的に非表示)。
- 可視で hover していない時はアイコン非表示 (UIをすっきりさせる)。

### 2.6 lock アイコン挙動 (`DrawGameObjectItemPicking` 202)

eye とまったく同じ構造で `IsPickingDisabled` / `TogglePicking(go, !alt)` を呼ぶ。Alt 同様。

### 2.7 シーンヘッダ用 (`DrawSceneItem*` 230, 258)

- `SVM.GetSceneVisibilityState(scene)` を `AllHidden / AllVisible / Mixed` に分岐。
- AllVisible はホバー時のみ表示、AllHidden / Mixed は常時表示。
- クリック時 `SVM.ToggleScene(scene, state)` (Hide→Show / Show→Hide) または `EnablePicking/DisablePicking(scene)`。
- Alt 修飾なし (シーン単位なので「子孫」の概念がない)。

### 2.8 Shift クリック / その他修飾

ソースコード上 **Shift クリック分岐は存在しない**。修飾子は `Alt` のみ。  
ただし `SceneView` 側からのコンテキスト操作や `Hierarchy` のコンテキストメニュー (`SceneHierarchy.cs` 内) で
`ToggleSelectionVisibility` / `ToggleSelectionAndDescendantsVisibility` を呼ぶショートカットが提供される (§1.6)。

### 2.9 Drag 中の挙動

`isHovered = isHovered && !isDragging;` (108) → ドラッグ中は hover アイコンを出さない (誤動作防止)。

---

## 3. 拡張フック

### 3.1 `EditorApplication.hierarchyWindowItemOnGUI`

宣言: `EditorApplication.cs:156-159`

```csharp
public delegate void HierarchyWindowItemCallback(int instanceID, Rect selectionRect);
public static HierarchyWindowItemCallback hierarchyWindowItemOnGUI;
```

呼び出し: `GameObjectTreeViewGUI.UserCallbackRowGUI` (`GameObjectTreeViewGUI.cs:427-438`)
→ `SceneHierarchy.OnRowGUICallback` (`SceneHierarchy.cs:721-724`) から各行で呼ばれる。

`rect` は **右端の prefab 隔離ボタン分を差し引いた領域** (`rect.xMax -= GameObjectStyles.rightArrow.fixedWidth + margin.horizontal`)。
シーンヘッダ行に対しても呼ばれる (`GameObjectTreeViewGUI.cs:244` の `sceneHeaderItem.id` 経路)。

用途:
- 行末にバッジ・アイコンを描く
- カスタム背景色 (Hierarchy 2 / Editor Console Pro のような Plus 系) を実現
- マウスクリック (`Event.current` を `Use()`) で独自処理を挟む

### 3.2 `SceneHierarchyHooks` (UnityEditor.SceneManagement)

`SceneHierarchyHooks.cs`:

| 公開シンボル | 行 | 用途 |
| --- | --- | --- |
| `Func<SubSceneInfo[]> provideSubScenes` | 27 | DOTS SubScene 風サブシーンを Hierarchy に注入 |
| `Func<SubSceneInfo, string> provideSubSceneName` | 28 | サブシーン表示名 |
| `event Action<GenericMenu, GameObject> addItemsToGameObjectContextMenu` | 29 | GameObject の右クリック追加項目 (`SceneHierarchy.cs:1429`) |
| `event Action<GenericMenu, Scene> addItemsToSceneHeaderContextMenu` | 30 | シーンヘッダ右クリック追加 |
| `event Action<GenericMenu, SubSceneInfo> addItemsToSubSceneHeaderContextMenu` | 31 | SubScene 用 |
| `event Action<GenericMenu> addItemsToCreateMenu` | 32 | Hierarchy 左上の `+` ボタンに追加項目 (`SceneHierarchy.cs:968`) |
| `ReloadAllSceneHierarchies()` | 34 | 全 Hierarchy 強制リロード |
| `CanSetNewParent(Transform, Transform)` | 46 | DnD バリデーション (SubScene 自分自身防止) |
| `CanMoveTransformToScene(Transform, Scene)` | 59 | DnD バリデーション (SubScene 親移動制限) |

### 3.3 利用例

```csharp
[InitializeOnLoadMethod]
static void Hook()
{
    EditorApplication.hierarchyWindowItemOnGUI += (id, rect) =>
    {
        var go = EditorUtility.InstanceIDToObject(id) as GameObject;
        if (go == null) return;
        var badge = new Rect(rect.xMax - 16, rect.y, 16, rect.height);
        GUI.Label(badge, "★");
    };

    SceneHierarchyHooks.addItemsToGameObjectContextMenu += (menu, go) =>
        menu.AddItem(new GUIContent("Custom/Print Name"), false, () => Debug.Log(go.name));

    SceneHierarchyHooks.addItemsToCreateMenu += (menu) =>
        menu.AddItem(new GUIContent("Custom Empty"), false, () => new GameObject("Custom"));
}
```

### 3.4 Unity 6.x 新フック有無の確認結果

`Modules\HierarchyCore\` には `Hierarchy / HierarchyFlattened / HierarchyNode / HierarchyNodeTypeHandlerBase /
HierarchySearch / HierarchyViewModel / HierarchyCommandList` といったデータ層が新設されているが
**OnGUI 系の新公開フックは見当たらず**、SceneHierarchy 経路 (`GameObjectTreeViewGUI` / IMGUI TreeView) は
従来どおり。`HierarchyWindow.itemOnGUI` や `OnGUIIcon` は **公開シンボルとして存在しない**。
新規開発でも `EditorApplication.hierarchyWindowItemOnGUI` と `SceneHierarchyHooks` が事実上唯一の公式拡張点。

---

## 4. Ping 演出

### 4.1 PingData (`Editor\Mono\GUI\PingData.cs`)

ズーム→待機→フェードアウトの 3 フェーズ:

- `m_ZoomTime = 0.2f`         (`PingData.cs:15`)
- `m_WaitTime = 2.5f`         (16)
- `m_FadeOutTime = 1.5f`      (17)
- `m_PeakScale = 1.75f`       (18)

`HandlePing()` (33) が Repaint 中に matrix / color を補間しながら `m_PingStyle.Draw(...)` + `m_ContentDraw(rect)`
で再描画。`isPinging = true` にすると `m_TimeStart = -1` リセット → 次フレームから経過時間で補間。

`m_AvailableWidth` (24) は **アイテムがビュー右端で見切れている場合に、ピボットを右端に移して
スケールアニメが切れないようにする** ためのトリック (53)。

### 4.2 TreeView 側 (`TreeViewGUI.cs`)

```csharp
protected PingData m_Ping = new PingData();      // TreeViewGUI.cs:12

virtual public void BeginPingItem(item, topPixelOfRow, availableWidth)  // 543
{
    m_Ping.isPinging = true;
    m_Ping.m_PingStyle = pingStyle;               // (Styles.ping)
    m_Ping.m_ContentRect = new Rect(
        GetContentIndent(item) + extraSpaceBeforeIconAndLabel,
        topPixelOfRow,
        k_IconWidth + k_SpaceBetweenIconAndText + contentWidth + iconTotalPadding,
        contentHeight);
    m_Ping.m_AvailableWidth = availableWidth;
    m_Ping.m_ContentDraw = (r) => OnContentGUI(r, row, item, displayName, false, false, useBoldFont, true);
    m_TreeView.Repaint();
}

virtual public void EndPingItem() { m_Ping.isPinging = false; }   // 577

void HandlePing()
{
    m_Ping.HandlePing();
    if (m_Ping.isPinging) m_TreeView.Repaint();
}
```

### 4.3 TreeViewController (`TreeViewController.cs:1375-1413`)

```csharp
public void Frame(TIdentifier id, bool frame, bool ping, bool animated)
{
    if (frame) {
        data.RevealItem(id);                     // 親を展開
        int row = data.GetRow(id);
        topPixelOfRow = GetTopPixelOfRow(row);
        EnsureRowIsVisible(row, animated);       // スクロール位置調整 (§5)
    }
    if (ping) {
        int row = data.GetRow(id);
        if (topPixelOfRow >= 0f && row >= 0)
            gui.BeginPingItem(item, topPixelOfRow, m_TotalRect.width + scrollBarOffset);
    }
}

public void EndPing() => gui.EndPingItem();      // 1410
```

### 4.4 SceneHierarchy 側のラッパ (`SceneHierarchy.cs:2291-2314`)

```csharp
public void FrameObject(int instanceID, bool ping)
{
    m_FrameRequestID = instanceID;
    m_FrameRequestPing = ping;
    treeViewReloadNeeded = true;                  // 一度 Reload してから DoPingRequest
    Repaint();
}

void DoPingRequest()                              // 2282
{
    if (m_FrameRequestID != 0)
        FrameObjectPrivate(m_FrameRequestID, true, m_FrameRequestPing, true);
    m_FrameRequestID = 0;
}

void FrameObjectPrivate(int id, bool frame, bool ping, bool animated)  // 2299
{
    if (m_LastFramedID != id) treeView.EndPing();   // 別アイテムなら以前の ping を止める
    m_LastFramedID = id;
    treeView.Frame(id, frame, ping, animated);
    // コンポーネント ID で来た場合は GameObject ID にも再帰
    FrameObjectPrivate(InternalEditorUtility.GetGameObjectInstanceIDFromComponent(id), frame, ping, animated);
}
```

擬似コードまとめ:

```
SceneHierarchyWindow.OnGUI -> EventCommandNames "FrameSelected" 受信 (SceneHierarchyWindow.cs:228)
  -> FrameObject(Selection.activeInstanceID, ping=false)
     -> 次フレーム: DoPingRequest -> FrameObjectPrivate(id, frame=true, ping=ping)
        -> TreeViewController.Frame(id, true, ping, animated)
           -> data.RevealItem (祖先展開)
           -> EnsureRowIsVisible (スクロール)
           -> gui.BeginPingItem -> m_Ping.isPinging = true
        -> 毎フレーム HandlePing で PingData.HandlePing が matrix/color 補間
```

### 4.5 Ping スタイル

`TreeViewGUI.pingStyle` (`TreeViewGUI.cs:103-107`) は仮想プロパティで、サブクラスがオーバーライド可。
基底は `Styles.ping`。

---

## 5. Frame 動作 (F キー)

### 5.1 ショートカット起点

SceneHierarchy ウィンドウがフォーカスのとき **F キー = `EventCommandNames.FrameSelected` コマンド** が送られる
(Unity 標準コマンド)。`SceneHierarchyWindow.cs:228-236`:

```csharp
else if (evt.commandName == "FrameSelected")
{
    if (evt.type == EventType.ExecuteCommand)
        FrameObject(Selection.activeInstanceID, false);   // ping=false
    evt.Use();
    GUIUtility.ExitGUI();
}
```

`Find` コマンド (Ctrl+F) は同じハンドラで検索フィールドにフォーカスする (222-227)。

### 5.2 検索クリア時の自動 Frame

検索文字列を空に戻したとき `m_DidSelectSearchResult` が立っていれば自動で `FrameObjectPrivate(activeID, true, false, false)`
し、ユーザが検索結果で選んだアイテムを画面内に戻す (`SceneHierarchy.cs:791-800`)。

### 5.3 親の自動展開

`data.RevealItem(id)` (`TreeViewController.cs:1381`) は折り畳まれている祖先を順に展開する。
`GameObjectTreeViewDataSource` がこれを実装している。

### 5.4 ぴったり収まるスクロール (`EnsureRowIsVisible` 1325)

`gui.GetRectForFraming(row)` でフレーミング用の Rect (行高 + 余白) を取得し、
スクロール位置 `scrollTop` / `scrollBottom` を補正。`m_UseExpansionAnimation` が真ならアニメで補間
(`ChangeScrollValue` 1355)。

### 5.5 コンポーネント ID 経由のフレーミング

`Selection.activeInstanceID` がコンポーネントを指す場合、`InternalEditorUtility.GetGameObjectInstanceIDFromComponent`
で親 GameObject の ID を取り直して `FrameObjectPrivate` を再帰呼出し (`SceneHierarchy.cs:2313`)。

---

## 6. Isuzu OriginalHierarchy 強化案

`Editor\OriginalHierarchy\HierarchyTreeView.cs` を中核に以下を順に組み込む想定。

### 6.1 可視性アイコン

**実装ライン (Isuzu 側)**:

1. `Editor/OriginalHierarchy/HierarchyVisibilityController.cs` (既存) に
   `SceneVisibilityManager.instance` を組み合わせて以下のメソッドを公開:
   - `bool IsHidden(GameObject)` / `bool IsPickingDisabled(GameObject)`
   - `void ToggleVisibility(GameObject, bool includeDescendants)`
   - `void TogglePicking(GameObject, bool includeDescendants)`
2. `HierarchyTreeView.RowGUI` 中で行 Rect の **左端 32px** にアイコン領域を確保
   (Unity と完全合わせるなら `SceneVisibilityHierarchyGUI.utilityBarWidth = 32`)。
3. `EditorGUIUtility.TrIconContent("scenevis_visible" / "..._hidden" / "scenepicking_pickable" / "..._notpickable"
   + `-mixed` / `_hover` バリアント)` をそのまま使う。GUIStyle は `"SceneVisibility"` でよい。
4. **修飾子**: Alt+クリック=自身のみ、素=子孫含む (Unity 標準と合わせる)。
   - Isuzu 独自に「Shift=兄弟含む」「Ctrl=同階層 toggle」等の拡張余地あり。
5. 状態キャッシュは不要 (`SceneVisibilityState` が C++ 側にあるため毎フレ呼んでも安価)。
6. `SceneVisibilityManager.visibilityChanged` / `pickingChanged` を購読し `Repaint()`。

### 6.2 Ping / Frame

**実装ライン**:

1. `IMGUI.Controls.TreeView` (新 API) を使っているなら **`TreeView.FrameItem(int id)`** が用意されているのでまずそれを呼ぶ。
   - 古い `TreeViewController` ベースなら直接 `m_Controller.Frame(id, true, true, true)` を呼ぶ。
2. ピング演出だけ独自に持つ場合、`PingData` 相当のステートマシンを `HierarchyTreeView` に持たせる:
   ```
   class HierarchyPing {
       float startTime = -1;
       float zoom = 0.2f, wait = 2.5f, fade = 1.5f, peak = 1.75f;
       int targetInstanceId;
       Rect contentRect;
       Action<Rect> drawContent;
   }
   ```
   描画は Unity の `PingData.HandlePing()` (33) をそのまま参考にして
   `Matrix4x4.TRS` でスケール、`GUI.color` でフェードアウト。
3. **F キーハンドリング**: ウィンドウの `OnGUI` 冒頭で
   `if (evt.type == EventType.ExecuteCommand && evt.commandName == EventCommandNames.FrameSelected)`
   を捕まえ `FrameObject(Selection.activeInstanceID, ping:false)`。
   `EditorGUIUtility.CommandEvent("FrameSelected")` を投げると外部からも発火できる。
4. **親の自動展開**: 自前 TreeView なら祖先を辿って `SetExpanded(parentId, true)`。展開後 1 フレーム
   待ってからスクロール (`treeViewReloadNeeded` パターンを真似て `delayCall` or 次 OnGUI まで遅延)。

### 6.3 サードパーティ拡張対応

`OriginalHierarchy` は Unity 公式 Hierarchy の **置き換え** ではなく **増設** なので、既存資産との
互換性のために以下を発火するのが望ましい:

| フック | 発火タイミング | 備考 |
| --- | --- | --- |
| `EditorApplication.hierarchyWindowItemOnGUI` | 各行 OnGUI 末尾 | `rect` は SceneVisibility / Prefab 領域を除いた **コンテンツ領域** を渡す (Unity 仕様に合わせる)。シーンヘッダ行でも呼ぶこと |
| `SceneHierarchyHooks.addItemsToGameObjectContextMenu` | GameObject 右クリック GenericMenu 構築時 | `menu` を `AddCustomGameObjectContextMenuItems` 同様に通す |
| `SceneHierarchyHooks.addItemsToSceneHeaderContextMenu` | シーンヘッダ右クリック | |
| `SceneHierarchyHooks.addItemsToCreateMenu` | `+` ボタンの GenericMenu | |
| `SceneHierarchyHooks.provideSubScenes` / `provideSubSceneName` | ツリー構築時 | DOTS SubScene 対応するなら |

注意:
- これら hooks の内部 invoke (`AddCustomGameObjectContextMenuItems` 等) は **`internal`** なので
  独自に `addItemsToGameObjectContextMenu?.Invoke(menu, go)` をリフレクションかミラー実装で呼ぶ必要がある。
  → Isuzu 側で同名の publicイベントを別途定義する選択肢も検討する (二重発火に注意)。
- `hierarchyWindowItemOnGUI` は **public delegate** なので直接 `EditorApplication.hierarchyWindowItemOnGUI?.Invoke(id, rect)`
  で問題なく呼べる。

### 6.4 動作確認用ショートカット

`SceneVisibilityManager` の既存ショートカット (H / Shift+H / L) は `ShortcutContext` で
`SceneView or SceneHierarchyWindow` フォーカス時のみ有効 (`SceneVisibilityManager.cs:13-29`)。
OriginalHierarchyWindow フォーカス時も発火させたい場合は `IShortcutContext.active` を独自定義
した OriginalHierarchy 用 Context を作り `ShortcutIntegration.instance.contextManager.RegisterToolContext`
で登録する (`SceneVisibilityManager.cs:70` パターン)。

### 6.5 ファイル別実装ターゲット (推奨)

```
Editor/OriginalHierarchy/
  HierarchyVisibilityController.cs   # SVM ラッパ + 列幅定数 utilityBarWidth=32
  HierarchyTreeView.cs               # RowGUI 内で:
                                     #   1) 左 32px に eye/lock 描画 (本仕様 §2)
                                     #   2) コンテンツ領域描画
                                     #   3) hierarchyWindowItemOnGUI?.Invoke(id, contentRect)
                                     #   4) F キー / FrameSelected コマンドを ExecuteCommand で処理
  HierarchyPing.cs (新規)            # PingData 相当のステートマシン + HandlePing
  HierarchyContextMenu.cs            # SceneHierarchyHooks 互換イベント発火
  OriginalHierarchyWindow.cs         # SceneVisibilityManager.visibilityChanged / pickingChanged 購読 → Repaint
```

---

## 付録: 主要参照行サマリ

- `SceneVisibilityHierarchyGUI.cs:88` — utility bar 幅 32 ピクセル
- `SceneVisibilityHierarchyGUI.cs:100` — `DoItemGUI` 入口
- `SceneVisibilityHierarchyGUI.cs:198` — Alt クリック判定 `!Event.current.alt`
- `SceneVisibilityManager.cs:524` — `ToggleVisibility`
- `SceneVisibilityManager.cs:530` — `TogglePicking`
- `SceneVisibilityManager.cs:496` — `Isolate`
- `SceneVisibilityManager.cs:622` — H ショートカット
- `SceneHierarchyHooks.cs:32` — `addItemsToCreateMenu`
- `EditorApplication.cs:159` — `hierarchyWindowItemOnGUI`
- `GameObjectTreeViewGUI.cs:427` — `UserCallbackRowGUI` (フック呼び出し)
- `PingData.cs:33` — `HandlePing` 本体
- `TreeViewGUI.cs:543` — `BeginPingItem`
- `TreeViewController.cs:1375` — `Frame(id, frame, ping, animated)`
- `SceneHierarchyWindow.cs:228` — `FrameSelected` コマンド受信
- `SceneHierarchy.cs:2291` — `FrameObject` ラッパ
- `SceneHierarchy.cs:1429` — `addItemsToGameObjectContextMenu` 呼び出し
- `SceneHierarchy.cs:968` — `addItemsToCreateMenu` 呼び出し
