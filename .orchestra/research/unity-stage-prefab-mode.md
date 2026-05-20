# Unity Stage / Prefab Mode 完全仕様

調査対象は Unity 公式ソース (`H:\Unity Projects\UnitySource\`) と Isuzu OriginalHierarchy 実装。
参照は `ファイル名:行番号` 形式。

---

## 1. StageNavigationManager

`UnityEditor.SceneManagement.StageNavigationManager` は `ScriptableSingleton<T>` の `internal` シングルトン。Stage の履歴・切り替え・ライフサイクルを統括する。

### 1.1 シングルトンアクセス

- 取得: `StageNavigationManager.instance` (StageNavigationManager.cs:12)
- 公開 API は `internal` がほとんど。外部から使えるのは後述の `StageUtility` 経由 + `PrefabStage` の static イベント。

### 1.2 プロパティ

| プロパティ | 戻り値 | 説明 | 行 |
|---|---|---|---|
| `currentStage` | `Stage` | 現在開いている Stage。setter なし | StageNavigationManager.cs:28-32 |
| `mainStage` | `MainStage` | 必ず存在する MainStage インスタンス | StageNavigationManager.cs:34-37 |
| `stageHistory` | `List<Stage>` | 履歴 (パンくず順)。先頭が MainStage | StageNavigationManager.cs:39-42 |
| `autoSave` | `bool` | Prefab Mode の Auto Save | StageNavigationManager.cs:44-48 |
| `contextRenderMode` | `StageUtility.ContextRenderMode` | InContext 編集時の背景描画モード (Normal / GreyedOut / Hidden) | StageNavigationManager.cs:49-53 |

### 1.3 イベント (購読は必須)

```csharp
public event Action<Stage, Stage> stageChanging;                  // previousStage, newStage  (切替の意思決定後・実行前)
public event Action<Stage, Stage> stageChanged;                   // previousStage, newStage  (Hierarchy / SceneView 同期前に発火)
public event Action<Stage> beforeSwitchingAwayFromStage;          // 旧 Stage の保存タイミング
public event Action<Stage> afterSuccessfullySwitchedToStage;      // 旧 Stage 破棄後
```

(StageNavigationManager.cs:23-26)

発火順 (SwitchToStage 内部) は:
1. `beforeSwitchingAwayFromStage(previousStage)` (StageNavigationManager.cs:209)
2. `stageChanging(previousStage, newStage)` (StageNavigationManager.cs:212)
3. 新 Stage の `OnOpenStage()` または `OnReturnToStage()` (StageNavigationManager.cs:241-250)
4. `stageChanged(previousStage, newStage)` (StageNavigationManager.cs:259) ← **Hierarchy 同期で最重要**
5. 旧 Stage 破棄
6. `afterSuccessfullySwitchedToStage(newStage)` (StageNavigationManager.cs:280)

### 1.4 メソッド (主要)

| メソッド | 用途 | 行 |
|---|---|---|
| `SwitchToStage(Stage, bool, Analytics.ChangeType)` | 任意の Stage に切替。setAsFirstItemAfterMainStage で履歴を MainStage 直後にリセット | StageNavigationManager.cs:184 |
| `NavigateBack(Analytics.ChangeType)` | パンくず一段戻る | StageNavigationManager.cs:157-164 |
| `GoToMainStage(Analytics.ChangeType)` | 直接 MainStage へ。MainStage の場合は no-op | StageNavigationManager.cs:166-172 |
| `GetStage(Scene)` | Scene から所属 Stage を逆引き (StageHandle 一致で線形検索) | StageNavigationManager.cs:90-99 |
| `PlaceGameObjectInCurrentStage(GameObject)` | ルート GameObject を現 Stage の Scene に移動 | StageNavigationManager.cs:370-374 |
| `OnSceneOpened/OnNewSceneCreated` | 非 MainStage 中に Scene 操作されたら強制的に MainStage 復帰 | StageNavigationManager.cs:101-115 |

### 1.5 Prefab を開く正規ルート

`PrefabStageUtility.OpenPrefab` 経由 (PrefabStageUtility.cs:54-91)。内部で `OpenPrefabMode` → `SwitchToStage` を呼ぶ (PrefabStageUtility.cs:110-156)。

- `OpenPrefab(string)` — InIsolation
- `OpenPrefab(string, GameObject)` — instance が来れば自動で InContext
- `OpenPrefab(string, GameObject, PrefabStage.Mode)` — モード明示

`OpenPrefab` は **PrefabStage を返すが、ユーザが新しい Prefab を開いた瞬間 `stageChanged` が同期発火する**ため、外部ツールは `stageChanged` のみ購読すれば十分。

---

## 2. Stage クラス階層

`UnityEditor.SceneManagement.Stage` は `ScriptableObject` 派生の `public abstract`。

### 2.1 抽象 / 仮想メンバ (Stage.cs)

| 名前 | 種別 | 用途 | 行 |
|---|---|---|---|
| `OnOpenStage()` | abstract bool | コンテンツのロード | Stage.cs:19 |
| `OnCloseStage()` | abstract void | コンテンツの破棄 | Stage.cs:23 |
| `OnReturnToStage()` | virtual void | パンくず逆戻り時 | Stage.cs:26 |
| `sceneCount` / `GetSceneAt(int)` | abstract | Stage 内の Scene 列挙 | Stage.cs:38-39 |
| `SupportsSaving()` / `Save()` / `DiscardChanges()` | virtual | 保存サポート | Stage.cs:41-55 |
| `assetPath` | virtual string | この Stage が編集対象とするアセットパス | Stage.cs:34 |
| `stageHandle` | virtual `StageHandle` | デフォルトは Main。サブクラスでオーバーライド | Stage.cs:139-142 |
| `SyncSceneViewToStage(SceneView)` | abstract | SceneView を Stage に合わせる | Stage.cs:161 |
| `SyncSceneHierarchyToStage(SceneHierarchyWindow)` | abstract | Hierarchy を Stage に合わせる **← 表示切替の本丸** | Stage.cs:162 |
| `SaveHierarchyState` / `LoadHierarchyState` | virtual | 展開・選択・スクロール状態の永続化 | Stage.cs:164-165 |
| `OnFirstTimeOpenStageInSceneHierachyWindow` | virtual | 初回オープン時の初期化 (PrefabStage は prefabContentsRoot 配下を展開) | Stage.cs:169 |
| `PlaceGameObjectInStage(GameObject)` | abstract | ルート GameObject の親子付け | Stage.cs:184 |
| `GetHashForStateStorage()` | virtual | 永続化キー (デフォルトは assetPath の GUID ハッシュ) | Stage.cs:189-197 |
| `setSelectionAndScrollWhenBecomingCurrentStage` | internal bool | 戻った時に前回選択を復元するか | Stage.cs:113 |

### 2.2 MainStage (`sealed`, MainStage.cs)

- `StageHandle` はデフォルト = `StageHandle.GetMainStageHandle()` (Stage.cs:139, StageHandle.isMainStage)
- `sceneCount` = `SceneManager.sceneCount` (MainStage.cs:19) — **複数シーンを統合**
- `GetSceneAt(i)` = `SceneManager.GetSceneAt(i)` (MainStage.cs:21-24)
- `SyncSceneHierarchyToStage` → `customScenes = null`, `customParentForNewGameObjects = null`, `SetCustomDragHandler(null)` (MainStage.cs:67-73) — フルツリー表示。
- `MainStage` は破棄不可 (`OnCloseStage` でエラーログ) (MainStage.cs:32-35)。

### 2.3 PreviewSceneStage (`abstract`, PreviewSceneStage.cs)

- ベース実装。`OnOpenStage` で `EditorSceneManager.NewPreviewScene()` を内部 `m_Scene` に保持 (PreviewSceneStage.cs:25-29)。
- `sceneCount = 1`, `GetSceneAt(0) = scene` (PreviewSceneStage.cs:12-19)。
- `StageHandle` は `StageHandle.GetStageHandle(scene)` で **`m_CustomScene = scene` を持つ非 Main ハンドル** (PreviewSceneStage.cs:52-55, Stage.cs:325-331)。
- `SyncSceneHierarchyToStage` → `sceneHierarchy.customScenes = new[] { scene }` (PreviewSceneStage.cs:46-50) — その PreviewScene のみ表示。
- 既製サブクラス: `AvatarConfigurationStage`, `PrefabStage`, `LookDev/Stage` (Packages 側)。

### 2.4 PrefabStage (`sealed`, PrefabStage.cs)

PreviewSceneStage の最大の利用例。

- `Mode` enum: `InIsolation` / `InContext` (PrefabStage.cs:49-53)。
- 公開イベント (PrefabStage.cs:55-59):
  ```csharp
  public static event Action<PrefabStage> prefabStageOpened;
  public static event Action<PrefabStage> prefabStageClosing;
  public static event Action<PrefabStage> prefabStageDirtied;
  public static event Action<GameObject> prefabSaving;
  public static event Action<GameObject> prefabSaved;
  ```
- 公開プロパティ:
  - `prefabContentsRoot` — Prefab Mode で編集中のルート GameObject (PrefabStage.cs:268-276)
  - `openedFromInstanceRoot` / `openedFromInstanceObject` — InContext で開く元になったシーンインスタンス (PrefabStage.cs:278-286)
  - `mode` — InIsolation / InContext (PrefabStage.cs:288-291)
  - `assetPath` (override) — `.prefab` のパス (PrefabStage.cs:378)
- `SyncSceneHierarchyToStage` (PrefabStage.cs:1083-1089):
  ```csharp
  sceneHierarchy.customScenes = new[] { scene };
  sceneHierarchy.customParentForNewGameObjects = prefabContentsRoot.transform;
  sceneHierarchy.SetCustomDragHandler(PrefabModeDraggingHandler);
  ```
- `OnFirstTimeOpenStageInSceneHierachyWindow` で `prefabContentsRoot` から下のネストしてない要素を展開 ID として登録 (PrefabStage.cs:1105-1126)。
- `IsPartOfPrefabContents(GameObject)` でステージ内判定。`Selection.activeGameObject` がステージ外なら Frame 時に `prefabContentsRoot` へ強制リセット (PrefabStage.cs:361-374, 1189-1190)。

### 2.5 StageHandle (`public struct`, Stage.cs:235-368)

- `isMainStage` (bool) + `customScene` (Scene) の AND/XOR で識別 (Stage.cs:333-336)。
- `Contains(GameObject)` で「この GameObject が Stage に属するか」を判定 (Stage.cs:243-253):
  - PreviewScene 上の go は `customScene == go.scene` のとき所属
  - Main の go は `EditorSceneManager.IsPreviewScene(go.scene)` が false のとき所属
- `StageHandle.GetStageHandle(Scene)` (Stage.cs:325-331) で Scene から逆引き。

---

## 3. Hierarchy の Stage 切替

実装は `SceneHierarchyStageHandling` (SceneHierarchyStageHandling.cs)。1 つの `SceneHierarchyWindow` あたり 1 個生成される (SceneHierarchyWindow.cs:27, 61-62)。

### 3.1 ライフサイクル

```csharp
// SceneHierarchyStageHandling.OnEnable() — SceneHierarchyStageHandling.cs:36-44
StageNavigationManager.instance.stageChanged += OnStageChanged;
StageNavigationManager.instance.beforeSwitchingAwayFromStage += OnBeforeSwitchingAwayFromStage;
currentStage.SyncSceneHierarchyToStage(m_SceneHierarchyWindow); // 初回同期
```

### 3.2 切替シーケンス (`OnStageChanged` — SceneHierarchyStageHandling.cs:63-78)

```csharp
void OnStageChanged(Stage previousStage, Stage newStage)
{
    if (previousStage is MainStage)
        previousStage.SaveHierarchyState(m_SceneHierarchyWindow); // Non-main は破棄前に保存済み
    newStage.SyncSceneHierarchyToStage(m_SceneHierarchyWindow);   // customScenes 等の再設定
    newStage.LoadHierarchyState(m_SceneHierarchyWindow);          // 展開・選択・スクロール復元
    m_StageHeaderContent = GUIContent.none;                       // ヘッダ再構築フラグ
    if (m_SceneHierarchyWindow.hasSearchFilter)                   // 検索クリア (Stage 跨ぎは意味なし)
    {
        m_SceneHierarchyWindow.SetSearchFilter(string.Empty, ...);
        m_SceneHierarchyWindow.UnfocusSearchField();
    }
}
```

### 3.3 SceneHierarchy 側のフィルタリング機構

`SceneHierarchy.customScenes` / `customParentForNewGameObjects` は `SyncSceneHierarchyToStage` から書き換えられる public プロパティ:
- `customScenes` setter は `Init()` を呼んでツリーを再構築 (SceneHierarchy.cs:54-58)。
- `customParentForNewGameObjects` setter はドラッグハンドラへも伝播 (SceneHierarchy.cs:62-70)。
- `hasCustomScenes` で MainStage 以外か判定 (SceneHierarchy.cs:80-83)。

つまり「Prefab Mode 中は customScenes に PrefabStage の PreviewScene 1 本だけ入る」ことで、TreeView のソースが切り替わる仕組み。

### 3.4 ヘッダ UI (戻るボタン)

`SceneHierarchyStageHandling.StageHeaderGUI` (SceneHierarchyStageHandling.cs:113-193) が左矢印・タイトル・オプションを描画。左矢印クリックで `StageNavigationManager.instance.NavigateBack(...)` を呼ぶ (SceneHierarchyStageHandling.cs:143-146)。`SceneHierarchyWindow.showingStageHeader` で表示有無を決める (SceneHierarchyWindow.cs:35, 162-165)。

---

## 4. Sub-scene

Unity 標準実装は **Entities (DOTS) パッケージ向けの公開フック** `SceneHierarchyHooks` を介してのみ機能する。Sub-scene は MainStage の中で複数 Scene を入れ子表示する仕組みで、Stage 階層には現れない (= 全部 MainStage 扱い)。

### 4.1 SceneHierarchyHooks (SceneHierarchyHooks.cs)

```csharp
public static Func<SubSceneInfo[]> provideSubScenes;          // 提供側 (Entities) が登録
public static Func<SubSceneInfo, string> provideSubSceneName;
public static event Action<GenericMenu, GameObject> addItemsToGameObjectContextMenu;
public static event Action<GenericMenu, Scene> addItemsToSceneHeaderContextMenu;
public static event Action<GenericMenu, SubSceneInfo> addItemsToSubSceneHeaderContextMenu;
public static event Action<GenericMenu> addItemsToCreateMenu;
public static void ReloadAllSceneHierarchies();
public static bool CanSetNewParent(Transform, Transform);
public static bool CanMoveTransformToScene(Transform, Scene);
```

`SubSceneInfo` struct (SceneHierarchyHooks.cs:13-25):
- `Transform transform` — SubScene ヘッダの GameObject (MainStage 上のホスト)
- `Scene scene` — SubScene 本体
- `SceneAsset sceneAsset`
- `Color32 color`
- `string sceneName`

### 4.2 SubSceneGUI (SubSceneGUI.cs)

純粋に Unity 標準 Hierarchy が `SceneHierarchyHooks.provideSubScenes` の戻り値を消費する側。

- `FetchSubSceneInfo()` (SubSceneGUI.cs:16-41) で `provideSubScenes()` を呼んで 3 つの辞書を構築:
  - `GameObject -> SubSceneInfo` (ヘッダ判定)
  - `Scene -> SubSceneInfo` (深さ計算用)
  - `SceneAsset -> SubSceneInfo`
- `IsUsingSubScenes()` (SubSceneGUI.cs:43-46) — `provideSubScenes != null` のみで判定。Entities 未導入なら false で全部スキップ。
- `IsSubSceneHeader(GameObject)` で「SubScene のホスト GameObject か」判定 (SubSceneGUI.cs:93-96)。
- `GetSubScene(GameObject)`, `GetSubSceneInfo(...)`, `GetColorForSubScene(Scene)` で関連情報取得。
- `DrawSubSceneHeaderBackground` / `DrawVerticalLine` で見た目の SubScene セパレータを描画 (SubSceneGUI.cs:183-261)。
- `IsChildOrSameAsOtherTransform` (SubSceneGUI.cs:62-91) は SubScene 境界をまたいで親子を辿る修正版。

### 4.3 結論 (SubScene)

- SubScene は **`StageNavigationManager` とは独立**。MainStage 内のシーンとして列挙される (`SceneManager.GetSceneAt`)。
- 通常の `Scene.GetRootGameObjects()` だけで内容を取れる (= Isuzu OriginalHierarchy はすでに副作用なしで列挙できている)。
- 「SubScene のヘッダ GameObject」だけは MainStage 上にも存在する (Entities が生成)。これを特別扱いするか否かはツール側の判断。

---

## 5. Prefab Mode 中の制限

### 5.1 Hierarchy 表示の絞り込み

`SyncSceneHierarchyToStage` で `customScenes = new[] { scene }` に設定するため、TreeView のソースが PrefabStage の PreviewScene 1 本に絞られる (PrefabStage.cs:1083-1089)。Inspector / Project は無関係。

### 5.2 選択制限

選択そのものをロックする「強制 API」は無いが、PrefabStage が以下で擬似的に保証する:

- **InContext 開始時** `HandleSelectionWhenSwithingToNewPrefabMode` (PrefabStageUtility.cs:158〜) で選択を Prefab 内に再マップ。
- **DelayedFraming** で `Selection.activeGameObject` がステージ外なら `prefabContentsRoot` にリセット (PrefabStage.cs:1189-1190)。
- **`PrefabModeDraggingHandler`** (PrefabStage.cs:1128〜) でドラッグ受け入れを制限:
  - PrefabContentsRoot の兄弟になる Upon 以外の D&D を Reject (PrefabStage.cs:1134-1136)。
  - SceneAsset のドロップを Reject (PrefabStage.cs:1138-1143)。
  - サイクリックネストのチェック。
- ステージ判定の根本は `StageHandle.Contains(GameObject)` (Stage.cs:243-253) と `PrefabStage.IsPartOfPrefabContents` (PrefabStage.cs:361-374)。

### 5.3 ロック・自動保存

- `PrefabStage.SupportsSaving() = true` (PrefabStage.cs:380)。
- `autoSave` は `StageNavigationManager.instance.autoSave` (Saved 設定) (StageNavigationManager.cs:44-48, 15)。
- `SwitchToStage` の冒頭で `previousStage.AskUserToSaveModifiedStageBeforeSwitchingStage()` がダイアログを出す (StageNavigationManager.cs:197-205)。

### 5.4 PlayMode ブロッキング

`OpenPrefabMode` 冒頭で `CheckIfAnyComponentShouldBlockPrefabModeInPlayMode` (PrefabStageUtility.cs:112-117) — Prefab 内に問題コンポーネントがある場合は開かない。

---

## 6. イベント (購読タイミング)

| イベント | 発火元 | 用途 | 推奨購読タイミング |
|---|---|---|---|
| `StageNavigationManager.instance.stageChanged` | StageNavigationManager.cs:24, 259 | Stage が切り替わった (Hierarchy 完全リフレッシュの起点) | `OnEnable` |
| `StageNavigationManager.instance.stageChanging` | StageNavigationManager.cs:23, 212 | 切替決定後の通知 (古い Stage の selection 保存等) | 必要に応じて |
| `StageNavigationManager.instance.beforeSwitchingAwayFromStage` | StageNavigationManager.cs:25, 209 | 旧 Stage 破棄前の保存 | `OnEnable` |
| `StageNavigationManager.instance.afterSuccessfullySwitchedToStage` | StageNavigationManager.cs:26, 280 | 旧 Stage 破棄完了後 | あまり使わない |
| `PrefabStage.prefabStageOpened` (static) | PrefabStage.cs:55, 616 | PrefabStage が正常に開いた直後 | `OnEnable` |
| `PrefabStage.prefabStageClosing` (static) | PrefabStage.cs:56, 637 | PrefabStage が閉じる直前 | `OnEnable` |
| `PrefabStage.prefabStageDirtied` (static) | PrefabStage.cs:57, 1252 | dirty 化 | UI 更新 |
| `PrefabStage.prefabSaving` / `prefabSaved` (static) | PrefabStage.cs:58-59 | 保存前後 | サムネ更新等 |

注意点:
- `stageChanged` は **Hierarchy 同期前**に発火する (StageNavigationManager.cs:259) ため、独自 Hierarchy はここで列挙ソースを再構築すべき。
- `prefabStageOpened` は `OnOpenStage` の中で発火 (PrefabStage.cs:616)、つまり `stageChanged` より前。順番に注意。
- 切替がキャンセル/失敗した場合 (`AskUserToSave` で No / 例外) は `stageChanged` 不発。`afterSuccessfullySwitchedToStage` でフォールバックを意識。
- `EditorSceneManager.sceneOpened` を購読していると、Prefab Mode 中に `OnSceneOpened` が走ると **強制的に MainStage に戻される** (StageNavigationManager.cs:101-107)。OriginalHierarchy が現在やっているシーンイベント購読は MainStage 上では正しいが、Stage 切替を取りこぼす。

---

## 7. Isuzu OriginalHierarchy への影響

### 7.1 現状のステージ対応

**完全に未対応。** `UnityEditor.SceneManagement` の API 参照は一切ない:

```
$ grep "currentStage|PrefabStage|StageNavigationManager|StageHandle" Editor/OriginalHierarchy
# No matches
```

`OriginalHierarchyDatabase` (OriginalHierarchyDatabase.cs:92-112) は常に:

```csharp
var sceneCount = SceneManager.sceneCount;
for (var i = 0; i < sceneCount; i++)
{
    var scene = SceneManager.GetSceneAt(i);
    if (!scene.IsValid()) continue;
    var sceneNode = this.BuildSceneNode(scene);
    this.rootNodes.Add(sceneNode);
}
```

`SceneManager.sceneCount` は **MainStage 上のシーン数のみ**を返す (PreviewScene は別扱い)。
このため Prefab Mode に入っても OriginalHierarchy は **MainStage の Scene を表示し続け**、編集中の PrefabStage は一切表示されない。

購読中のイベント (OriginalHierarchyDatabase.cs:50-56) も Stage 切替を捕まえない:
- `EditorApplication.hierarchyChanged` — Prefab Mode 進入時に発火するが、`SceneManager.sceneCount` が変わらないので tree は変わらない。
- `EditorSceneManager.sceneOpened/sceneClosed/newSceneCreated/sceneSaved/activeSceneChangedInEditMode` — Stage 切替では発火しない。
- `Undo.undoRedoPerformed` — 関係なし。

副次的影響:
- `HierarchySelectionSync` (HierarchySelectionSync.cs:34-71) は `Selection.selectionChanged` のみ購読。Prefab Mode 中に PrefabContentsRoot を選択しても OriginalHierarchy 側の rootNodes には存在しないので空振り。
- `Selection` を OriginalHierarchy 経由で操作した場合、MainStage 上の GameObject に飛ばすため Unity 側が自動的に MainStage へ戻す可能性 (StageNavigationManager.cs:101-107 と同様の挙動はないが、`Selection.activeGameObject` の Scene が現 Stage と不整合)。

### 7.2 最低限実装すべき項目

優先度順:

1. **`StageNavigationManager.instance.stageChanged` を購読** し、`OriginalHierarchyDatabase.ScheduleRefresh()` を呼ぶ。これだけで「Prefab Mode に入ったら再スキャン」は動く。
   ```csharp
   StageNavigationManager.instance.stageChanged += (prev, next) => this.ScheduleRefresh();
   ```
2. **`Refresh()` で現 Stage に応じてシーンソースを切替**:
   ```csharp
   var stage = StageNavigationManager.instance.currentStage;
   for (var i = 0; i < stage.sceneCount; i++)
   {
       var scene = stage.GetSceneAt(i); // MainStage=SceneManager.GetSceneAt, PrefabStage=PreviewScene
       ...
   }
   ```
   `Stage.sceneCount` / `Stage.GetSceneAt(int)` (Stage.cs:38-39) を使うのが最も移植性が高い。`MainStage` は `SceneManager.sceneCount` を返し、`PrefabStage`/`PreviewSceneStage` は 1 を返す (MainStage.cs:19-24, PreviewSceneStage.cs:12-19) ので分岐不要。
3. **ヘッダ UI で戻るボタンを出す** (オプション):
   - `currentStage is MainStage` の真偽で表示切替。
   - `StageNavigationManager.instance.NavigateBack(StageNavigationManager.Analytics.ChangeType.NavigateBackViaUnknown)` を呼ぶ (Analytics.ChangeType は internal だが、`StageUtility.GoBackToPreviousStage()` (StageUtility.cs:96-99) が public ラッパー)。
4. **Lock / Auto Save / Stage タイトル** — `currentStage.CreateHeaderContent()` を呼べる (Stage.cs:120) が internal。代わりに `stage.assetPath` (public) と `stage.hasUnsavedChanges` (internal) を使う。最小実装では「Prefab: foo.prefab *」のような自作ラベルでよい。
5. **Selection ガード** — PrefabStage 中に MainStage 上のオブジェクトを Selection に詰めない。`StageUtility.GetStageHandle(gameObject) == StageUtility.GetCurrentStageHandle()` で判定可能 (StageUtility.cs:80-83 + StageHandle.Contains / Stage.cs:243-253)。
6. **`EditorSceneManager.sceneOpened` 購読を残す場合の注意** — 現状で問題ないが、Prefab Mode 中はこれが走らないことを留意。Stage 切替で MainStage 表示に戻るとき、`OnActiveSceneChanged` も発火しないケースがあるため `stageChanged` 単独で十分。

### 7.3 「Prefab Mode に入ったら Hierarchy を Prefab に絞る」実装方針

最短ルート (推奨):

```csharp
// OriginalHierarchyDatabase.cs
internal void Initialize()
{
    // 既存のシーン系イベント購読 ...

    StageNavigationManager.instance.stageChanged += this.OnStageChanged;
    PrefabStage.prefabStageDirtied += this.OnPrefabStageDirtied; // タイトル * 表示用、任意

    this.Refresh();
}

internal void Dispose()
{
    // ...
    StageNavigationManager.instance.stageChanged -= this.OnStageChanged;
    PrefabStage.prefabStageDirtied -= this.OnPrefabStageDirtied;
}

private void OnStageChanged(Stage previous, Stage next) => this.ScheduleRefresh();

internal void Refresh()
{
    this.rootNodes.Clear();

    var stage = StageNavigationManager.instance.currentStage; // 必ず非 null
    var sceneCount = stage.sceneCount;
    for (var i = 0; i < sceneCount; i++)
    {
        var scene = stage.GetSceneAt(i);
        if (!scene.IsValid()) continue;
        this.rootNodes.Add(this.BuildSceneNode(scene));
    }

    this.Changed?.Invoke();
}
```

これだけで:

- MainStage → `SceneManager.sceneCount` 個の Scene が列挙 (現状と同じ振る舞い)
- PrefabStage → PreviewScene 1 個のみ列挙 (= Prefab の中身だけ表示)
- Stage 切替時に `stageChanged` で自動リフレッシュ

副次調整 (任意):

- `OriginalHierarchyWindow.GetWindowTitle()` で `currentStage.assetPath` を使い「Hierarchy - foo.prefab」表示。
- `HierarchySelectionSync` で `StageUtility.GetCurrentStageHandle().Contains(go)` を満たさない Selection を無視。
- Stage 切替時にフォルダ展開状態を保存→復元 (現状 `OnDisable` のみだが、`beforeSwitchingAwayFromStage` でも保存しておくと安全)。
- ヘッダに左矢印を出して `StageUtility.GoBackToPreviousStage()` を呼ぶ。
- SubScene 対応はしばらく不要 (Entities 未利用前提)。やる場合は `SceneHierarchyHooks.provideSubScenes` を呼んで PrefabStage 同様の特別表示を入れる。

### 7.4 落とし穴メモ

- `stage.GetSceneAt(0)` は PreviewScene なので `EditorSceneManager.IsPreviewScene(scene) == true`。既存の `OnSceneOpened` 系コールバックは走らない。**`stageChanged` 経由 Refresh が唯一の再構築タイミング**。
- `EditorApplication.hierarchyChanged` は PrefabStage 内の Transform 変化でも発火する (確認済み)。デバウンスは現状の 50ms で十分。
- `Stage.assetPath` は MainStage では空文字 (Stage.cs:34)。タイトル表示は null チェック必須。
- スクリプトリロード後、`StageNavigationManager.instance.currentStage` が `null` になる瞬間はない (ScriptableSingleton + `OnEnable` で初期化)。ただし `Initialize()` 時に `currentStage` を即参照する場合は安全のため `?? mainStage` でガード推奨。
- Prefab Mode 中に Asset 変更 (再インポート) があると `prefabStageReloaded` (internal) や `Tick` 経由で `SyncSceneHierarchyToStage` が再呼出される (PrefabStage.cs:1044-1056, 1264-1277)。`stageChanged` は鳴らないので、Prefab 中身が変わったらツリーが取りこぼす可能性。`EditorApplication.hierarchyChanged` で拾えるが、デバウンス期間の取り扱いに注意。
