# Unity PrefabUtility 完全統合仕様

Isuzu OriginalHierarchy が Prefab Instance を含む GameObject 操作 (作成 / 親子 / 削除 / リネーム / 複製) を正しく扱うために必要な、Unity 6.1 内部実装ベースの API リファレンスと挙動仕様。

参照ソース:

- `H:\Unity Projects\UnitySource\Editor\Mono\Prefabs\PrefabUtility.cs` (C# 公開 API 本体, 4028 行)
- `H:\Unity Projects\UnitySource\Editor\Mono\Prefabs\PrefabUtility.bindings.cs` (Native bindings, 449 行)
- `H:\Unity Projects\UnitySource\Editor\Mono\Prefabs\PrefabOverrides\PrefabOverridesUtility.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\SceneHierarchy.cs` (Hierarchy 操作の正解パターン)
- `H:\Unity Projects\UnitySource\Editor\Mono\GUI\TreeView\GameObjectTreeViewGUI.cs` (表示色 / オーバーレイ)
- `H:\Unity Projects\UnitySource\Editor\Src\Utility\GameObjectHierarchyProperty.cpp` (colorCode 算出ネイティブ)
- `H:\Unity Projects\UnitySource\Editor\Src\EditorHelper.cpp` (Restructure 禁止ダイアログ)
- `H:\Unity Projects\UnitySource\Editor\Src\Prefabs\Prefab.cpp` (Root reparent 許可ロジック)

---

## 1. Prefab Instance 判定 API

すべて `UnityEditor.PrefabUtility` の `public static`。引数は `Object componentOrGameObject` を取り、`GameObject` / `Component` 両方を受け付ける (内部で `GetGameObject` する)。

| Method | 戻り値 | 用途 / 判定範囲 |
|--------|--------|-----------------|
| `IsPartOfAnyPrefab(obj)` | bool | アセット / インスタンスを問わず、任意の Prefab に属するか (`PrefabUtility.bindings.cs:351`) |
| `IsPartOfPrefabAsset(obj)` | bool | プロジェクト上の `.prefab` 内の永続オブジェクトか (`bindings.cs:360`) |
| `IsPartOfPrefabInstance(obj)` | bool | Prefab インスタンスの一部か。**ネスト Prefab の内部も true**、アセット内の入れ子インスタンスも true (`bindings.cs:368`) |
| `IsPartOfNonAssetPrefabInstance(obj)` | bool | 非永続な Prefab インスタンス。**シーン上 / Prefab Stage 上のもの**だけが true。Apply 系の判定で正解 (`bindings.cs:378`) |
| `IsPartOfRegularPrefab(obj)` | bool | 通常 Prefab か (`bindings.cs:388`) |
| `IsPartOfModelPrefab(obj)` | bool | Model Prefab (`.fbx` 等) か (`bindings.cs:392`) |
| `IsPartOfVariantPrefab(obj)` | bool | Prefab Variant か (`bindings.cs:396`) |
| `IsPartOfImmutablePrefab(obj)` | bool | 編集不可な Prefab (Model / read-only フォルダ等) (`bindings.cs:401`) |
| `IsPrefabAssetMissing(obj)` | bool | 元アセットが見つからない (赤表示) (`bindings.cs:404`) |
| `IsAnyPrefabInstanceRoot(go)` | bool | 「いずれかの」Prefab インスタンス root か。ネスト Prefab の内側 root も true (`PrefabUtility.cs:2056`) |
| `IsOutermostPrefabInstanceRoot(go)` | bool | **最外殻**の Prefab インスタンス root か。Apply/Revert/Unpack の主対象判定 (`PrefabUtility.cs:2062`) |
| `GetNearestPrefabInstanceRoot(obj)` | GameObject | 直近 (含 self) のインスタンス root を返す native (`bindings.cs:410`) |
| `GetOutermostPrefabInstanceRoot(obj)` | GameObject | 最外殻 Prefab インスタンス root (`bindings.cs:407`) |
| `GetPrefabInstanceStatus(obj)` | enum | `NotAPrefab` / `Connected` / `MissingAsset` (Unity 6 で `Disconnected` は廃止 `PrefabUtility.cs:30,2982`) |
| `GetPrefabAssetType(obj)` | enum | `NotAPrefab` / `Regular` / `Model` / `Variant` / `MissingAsset` (`PrefabUtility.cs:17,2993`) |
| `GetCorrespondingObjectFromSource<T>(obj)` | T | インスタンス → 対応アセット側オブジェクト。**ネストの場合は 1 階層上のアセットを返す**。さらに上を辿るには再帰 (`PrefabUtility.cs:2662`) |
| `GetCorrespondingObjectFromOriginalSource<T>(obj)` | T | 完全に最上流のアセットを返す (`PrefabUtility.cs:2668`) |
| `GetPrefabInstanceHandle(obj)` | Object | ネイティブの `PrefabInstance` ハンドル。null なら接続が壊れている / Missing (`bindings.cs:41`) |
| `GetPrefabAssetPathOfNearestInstanceRoot(obj)` | string | `AssetDatabase.GetAssetPath(GetOriginalSourceOrVariantRoot(obj))` のショートカット (`PrefabUtility.cs:2068`) |
| `IsAddedGameObjectOverride(go)` | bool | この GO が Prefab インスタンス下に **後から追加された** override か (`PrefabUtility.cs:2744`) |
| `IsAddedComponentOverride(component)` | bool | コンポーネント追加 override か (`bindings.cs:205`) |

> **Disconnected は存在しない**: Unity 2018.3 のネスト Prefab 改修以降、`PrefabInstanceStatus.Disconnected` / `IsDisconnectedFromPrefabAsset` は `[Obsolete]` で常に false 固定。Hierarchy で赤になるのは **`Connected` + `MissingAsset`** のみ。

### Outermost vs Nearest

- ネスト Prefab A の中に Prefab B が入っている時、B の子の判定:
  - `GetNearestPrefabInstanceRoot(child)` → B のインスタンス root
  - `GetOutermostPrefabInstanceRoot(child)` → A のインスタンス root
- Apply / Unpack / 削除制限はすべて **Outermost 基準** (`SceneHierarchy.cs:1764,1776,1787`)

---

## 2. Instantiate / Connect

```csharp
public static Object InstantiatePrefab(Object asset);
public static Object InstantiatePrefab(Object asset, Scene destinationScene);
public static Object InstantiatePrefab(Object asset, Transform parent);
```

`PrefabUtility.cs:2324-2338`。引数なし版は `EditorSceneManager.GetTargetSceneForNewGameObjects()` (アクティブシーン or DontDestroyOnLoad シーン) に配置。

**プロジェクトから Prefab をドラッグ投下する正解**:

```csharp
if (PrefabUtility.GetPrefabAssetType(source) != PrefabAssetType.NotAPrefab)
{
    instance = PrefabUtility.InstantiatePrefab(source) as GameObject;
}
else
{
    instance = Object.Instantiate(source);
    instance.name = source.name;     // (Clone) サフィックス除去
}
Undo.RegisterCreatedObjectUndo(instance, "Instantiate GameObject");
```

→ 現状 `HierarchyDragAndDrop.cs:363-389` で実装済み、これが正解パターン。

**Connect (廃止予定)**: `ConnectGameObjectToPrefab` は `[Obsolete]`。代わりに以下:

- 普通の GO を Prefab インスタンス化: `PrefabUtility.ConvertToPrefabInstance(plainGO, asset, settings, mode)` (`PrefabUtility.cs:2500`)
- 既存インスタンスの差し替え: `ReplacePrefabAssetOfPrefabInstance(instanceRoot, newAsset, settings, mode)` (`PrefabUtility.cs:2422`)

---

## 3. 親子変更時の挙動

### 3.1 Root の reparent: **OK (override として記録)**

ネイティブコメント `Prefab.cpp:1041`:

> "In order to do reparenting of the root game object all that is required is that it is a prefab instance"

→ Prefab インスタンスの **outermost root** はシーン内で自由に親を変えられる。`m_RootOrder` / `m_LocalPosition` 等は通常の `PropertyModification` として記録される。

### 3.2 内部要素 (root 以外) の reparent: **禁止**

`EditorHelper.cpp:96` のダイアログ文言:

> "Children of a Prefab instance cannot be moved, and components cannot be reordered."
> "Cannot restructure Prefab instance"

→ Prefab インスタンスの **内部子 GameObject** を Hierarchy 上で他の親に動かそうとすると、ネイティブ側で `ShowPrefabInstanceRestructuringDialog` が出てキャンセルされる。`Transform.SetParent` を C# から直接呼んでも同様に拒否される。

回避手段はダイアログ内に明記:

1. Prefab Mode で開いてアセット側を編集する
2. Unpack してから操作する

### 3.3 Added GameObject の挙動

- **「Prefab インスタンスの内部に新規 GO を子として作る」** → `IsAddedGameObjectOverride == true` となる「追加オーバーライド」扱い
- その GO はオーバーライドの中で自由に reparent 可能 (Prefab 構造の一部ではないため)
- 判定: `PrefabUtility.cs:2744-2770` — 「親が Prefab の一部 かつ 自身が Prefab の一部ではない (または別 Prefab の root)」

### 3.4 OriginalHierarchy 実装での注意

- D&D で子に動かす前に必ず

  ```csharp
  if (PrefabUtility.IsPartOfNonAssetPrefabInstance(go)
      && !PrefabUtility.IsOutermostPrefabInstanceRoot(go))
  {
      // 親子変更不可。エラーダイアログ or 無視
      return;
  }
  ```

  でガード。これが無いと `Transform.SetParent` 時に Unity の native ダイアログが暴発する。

---

## 4. 削除 / DeleteOverride

### 4.1 ケース別の正解 API

| 対象 | 状況 | API |
|------|------|-----|
| 通常 GO | シーン上の素の GO | `Undo.DestroyObjectImmediate(go)` |
| Prefab インスタンス outermost root | 丸ごと消す | `Undo.DestroyObjectImmediate(root)` (OK) |
| Prefab インスタンス内部の子 (= asset 由来) | 削除 | **「Removed GameObject」override** として記録される。`Undo.DestroyObjectImmediate` で OK だが、内部的には GO 自体は破壊されず modification list に追加される |
| Added GameObject override | 削除 | `PrefabUtility.RevertAddedGameObject(go, InteractionMode.UserAction)` (`PrefabUtility.cs:1917`)。内部で `Undo.DestroyObjectImmediate(go)` を呼ぶ |

`SceneHierarchy.cs:1755`:

```csharp
void DeleteGO() { Unsupported.DeleteGameObjectSelection(); }
```

→ 標準ヒエラルキーは `Unsupported.DeleteGameObjectSelection` (native) を呼ぶ。これは選択中の各 GO について上記分岐をネイティブで自動処理する。

### 4.2 Removed GameObject override の Apply / Revert

```csharp
public static void ApplyRemovedGameObject(GameObject instanceGO, GameObject assetGO, InteractionMode);  // PrefabUtility.cs:1682
public static void RevertRemovedGameObject(GameObject instanceGO, GameObject assetGO, InteractionMode); // PrefabUtility.cs:1874 周辺
```

- `Apply`: アセット側からも実体を削除 (EditPrefabContentsScope で開いて transform を破棄)
- `Revert`: removed-list から外し、インスタンス上に復元

### 4.3 ガード

- インスタンス内部要素を削除しようとして root を破壊しないため、`Object.DestroyImmediate(go, allowDestroyingAssets:true)` のような強制破壊は **絶対に呼ばない**
- アセット側 (`EditorUtility.IsPersistent(go) == true`) を `DestroyImmediate` で消すと `.prefab` ファイル自体を破壊する → 必ず事前に弾く

---

## 5. リネーム制限

- **Prefab インスタンスの outermost root**: リネーム可能 (override として記録される)
- **インスタンス内部の子 GO**: リネーム可能だが `m_Name` の `PropertyModification` として記録される (= override 扱い)
- **アセット側オブジェクト** (`EditorUtility.IsPersistent` true): リネーム可。ただし `AssetDatabase.RenameAsset` を介すべき。GO の `name` を直接書き換えてもファイル名は変わらない

→ TreeView 上の `BeginNameEditing` → `name` 代入 → `Undo.RecordObject(go, "Rename")` で十分。reparent と違い、ネイティブブロックは無い。

---

## 6. 複製の正しい経路

`SceneHierarchy.cs:1730` の正解パターン:

```csharp
void DuplicateGO() { ClipboardUtility.DuplicateGO(m_CustomParentForNewGameObjects); }
```

`ClipboardUtility.cs:160`:

```csharp
internal static void DuplicateGO(Transform fallbackParent)
{
    CutBoard.Reset();
    FilterSelection(canDuplicateGameObject);
    bool customParentIsSelected = GetIsCustomParentSelected(fallbackParent);
    Unsupported.DuplicateGameObjectsUsingPasteboard();      // ← これがすべてを正しく処理する
    duplicatedGameObjects?.Invoke(Selection.gameObjects);
    if (customParentIsSelected)
        Selection.activeTransform.SetParent(fallbackParent, true);
}
```

**ポイント**: `Unsupported.DuplicateGameObjectsUsingPasteboard` (内部 `[FreeFunction]`) が、Prefab インスタンスかどうかを自動で見分け、

- インスタンスなら → 新規 `PrefabInstance` ハンドルを生成し overrides を継承
- 通常 GO なら → `Object.Instantiate` 相当

を行う。**自力で `Object.Instantiate(prefabInstance)` してはいけない** — Prefab 接続が切れたり、`m_PrefabInstance` の参照が共有されて壊れる。

OriginalHierarchy で Ctrl+D を実装する場合:

```csharp
[Shortcut("Hierarchy View/Duplicate", typeof(OriginalHierarchyWindow), KeyCode.D, ShortcutModifiers.Action)]
private static void DuplicateShortcut()
{
    ClipboardUtility.DuplicateGO(null);
}
```

または直接 `EventCommandNames.Duplicate` を Selection に流すか、`Unsupported.DuplicateGameObjectsUsingPasteboard()` を直呼び。

---

## 7. Apply / Revert overrides

### 7.1 Prefab 全体

```csharp
public static void ApplyPrefabInstance(GameObject root, InteractionMode);   // PrefabUtility.cs:303
public static void RevertPrefabInstance(GameObject root, InteractionMode);  // PrefabUtility.cs:286
public static void ApplyPrefabInstances(GameObject[] roots, InteractionMode); // 343
```

- 必ず `IsOutermostPrefabInstanceRoot(root) == true` を満たす GO を渡す
- `ThrowExceptionIfNotValidPrefabInstanceObject` (`PrefabUtility.cs:234`) で次を検証:
  - GameObject か Component であること
  - `IsPartOfPrefabInstance(obj) == true`
  - apply の場合 `EditorUtility.IsPersistent(obj) == false`

### 7.2 個別オブジェクト / 個別プロパティ

```csharp
ApplyObjectOverride(obj, assetPath, InteractionMode);        // PrefabUtility.cs:1226
RevertObjectOverride(obj, InteractionMode);                  // PrefabUtility.cs:1258
ApplyPropertyOverride(SerializedProperty, assetPath, mode);  // PrefabUtility.cs:483
ApplyAddedComponent(component, assetPath, mode);             // PrefabUtility.cs:1298
RevertAddedComponent(component, mode);                       // PrefabUtility.cs:1390
ApplyAddedGameObject(go, assetPath, mode);                   // PrefabUtility.cs:1760
ApplyAddedGameObjects(go[], assetPath, mode);                // PrefabUtility.cs:1765
RevertAddedGameObject(go, mode);                             // PrefabUtility.cs:1917
ApplyRemovedGameObject(instanceGo, assetGo, mode);           // PrefabUtility.cs:1682
RevertRemovedGameObject(instanceGo, assetGo, mode);          // PrefabUtility.cs:1893 付近
ApplyRemovedComponent / RevertRemovedComponent               // 同パターン
```

### 7.3 プロパティ変更の記録

```csharp
PrefabUtility.RecordPrefabInstancePropertyModifications(targetObject);  // bindings.cs:113 (FreeFunction)
```

C# から動的にプロパティを書き換えた直後に呼ぶことで override として記録。`SerializedObject` 経由なら自動で呼ばれるので不要。`Prefab.cpp:1039` 参照。

### 7.4 Unpack

```csharp
PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.OutermostRoot, InteractionMode.UserAction); // 単層
PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely,    InteractionMode.UserAction); // 全層
```

- 制約: `IsOutermostPrefabInstanceRoot(root)` 必須 (`PrefabUtility.cs:2880`)
- 内部要素を自由に動かしたい場合の最終手段

---

## 8. Hierarchy 表示色判定

### 8.1 ネイティブの colorCode 算出

`GameObjectHierarchyProperty.cpp:436` (C++ native):

```cpp
// Two least important bits map to enum GameObjectColorType in C#
// Higher bits indicate disabled state
int GetColorCode()
{
    if (sceneHeader) return 0;
    GameObject& go = ...;
    bool inactive = !go.IsActive() || (go.GetHideFlags() & kNotEditable);
    PrefabInstance* prefabInstance = go.GetPrefabInstance();
    if (prefabInstance != NULL)
    {
        if (prefabInstance->GetSourcePrefab().IsValid()
            && prefabInstance->GetSourcePrefab()->GetRootGameObject().IsValid())
            return inactive ? 5 : 1;        // 青 (Connected)
        else
            return inactive ? 6 : 2;        // 赤 (BrokenPrefab / MissingAsset)
    }
    return inactive ? 4 : 0;                // 通常 (黒 / グレー)
}
```

### 8.2 C# 側マッピング

`GameObjectTreeViewGUI.cs:22-28`:

```csharp
enum GameObjectColorType { Normal = 0, Prefab = 1, BrokenPrefab = 2, Count = 3 }
// 下位 2bit = type, bit2 = disabled
bool renderDisabled = colorCode >= 4;
```

`GameObjectTreeViewGUI.cs:728-746` のスタイル選択:

| 状態 | colorCode | スタイル名 | 表示 |
|------|-----------|------------|------|
| 通常 active | 0 | `Styles.lineStyle` | 黒文字 |
| 通常 inactive | 4 | `GameObjectStyles.disabledLabel` | グレー文字 |
| Prefab active | 1 | `"PR PrefabLabel"` | **青文字** (#5093E1 系) |
| Prefab inactive | 5 | `"PR DisabledPrefabLabel"` | 薄青グレー |
| Missing/Broken Prefab active | 2 | `"PR BrokenPrefabLabel"` | **赤文字** |
| Missing/Broken Prefab inactive | 6 | `"PR DisabledBrokenPrefabLabel"` | 薄赤グレー |
| Default parent object のある GO | (上記 + 太字) | `Styles.lineBoldStyle` 上書き | ボールド (`GameObjectTreeViewGUI.cs:748-752`) |

### 8.3 オーバーレイアイコン

`GameObjectTreeViewGUI.cs:605-606`:

```csharp
if (PrefabUtility.IsAddedGameObjectOverride(go))
    item.overlayIcon = EditorGUIUtility.LoadIcon("PrefabOverlayAdded Icon");  // + バッジ
```

→ Added override の GO アイコン右下に「+」マーク。

### 8.4 OriginalHierarchy で同等表示を作る判定式

```csharp
private static (Color color, bool bold) ResolveLabelStyle(GameObject go, bool isDefaultParent)
{
    var inactive = !go.activeInHierarchy;
    Color color;

    if (!PrefabUtility.IsPartOfAnyPrefab(go))
    {
        color = inactive ? Styles.GrayText : Styles.NormalText;
    }
    else if (PrefabUtility.IsPrefabAssetMissing(go))
    {
        color = inactive ? Styles.DisabledRed : Styles.PrefabRed;
    }
    else
    {
        color = inactive ? Styles.DisabledBlue : Styles.PrefabBlue;
    }

    return (color, isDefaultParent);
}
```

色値は `PR PrefabLabel` 系の `GUIStyle.normal.textColor` をリフレクションで取るか、EditorGUIUtility.isProSkin で分岐。`unity-hierarchy-decoration.md` に類例あり。

---

## 9. SetAsDefaultParent (Unity 6 機能)

### 9.1 公開 API

```csharp
EditorUtility.SetDefaultParentObject(GameObject defaultParentObject);   // Unity 6
EditorUtility.ClearDefaultParentObject();
```

- アクティブシーン単位で 1 つの GameObject を「デフォルト親」に指定
- 新規 GO 作成 / D&D 時に **自動で子になる**
- ヒエラルキー上で **太字 + 細い枠線** で強調表示

### 9.2 内部実装

`SceneHierarchy.cs:1855-1976` の保存方式:

- `SessionState.SetInt("DefaultParentObject-{sceneGUID}", instanceID)` で保存
- `InternalEditorUtility.RegisterSetDefaultParentObjectUndo(sceneGUID, prevID, "Set Default Parent Object")` で Undo 連携
- ショートカット: `Shortcut("Hierarchy View/Set as Default Parent")` (`SceneHierarchy.cs:1860`)

`SceneHierarchy.cs:1884-1956 SetDefaultParentObject(bool toggle, GameObject = null)`:

- 引数なしなら `Selection.objects` の末尾を採用
- `PrefabStageUtility.IsGameObjectThePrefabRootInAnyPrefabStage(go)` ならスキップ (Prefab Mode の dummy root には設定不可)
- 同じ GO の再設定 = toggle off (default 解除)
- アクティブシーン外の GO に対する設定は「アクティブシーンを切り替えてから設定」のフローになる

### 9.3 取得

```csharp
int id = SceneHierarchy.GetDefaultParentForSession(sceneGUID);
```

`SceneHierarchy.cs:1867` に internal。外部から取得するには `SessionState.GetInt($"DefaultParentObject-{sceneGUID}", 0)` を直接読む。

### 9.4 表示反映

`GameObjectTreeViewGUI.cs:748-752`:

```csharp
var sceneGUID = s_ActiveParentObjectPerSceneGUID.FirstOrDefault(x => x.Value == goItem.id).Key;
if (!string.IsNullOrEmpty(sceneGUID) && (EditorSceneManager.GetActiveScene().guid == sceneGUID
                                       || PrefabStageUtility.GetCurrentPrefabStage() != null))
{
    lineStyle = Styles.lineBoldStyle;  // ← 太字化
}
```

`UpdateActiveParentObjectValuesForScene(sceneGUID, id)` でディクショナリ更新。

### 9.5 OriginalHierarchy で対応する場合

1. **読み**: `SessionState.GetInt($"DefaultParentObject-{scene.guid}", 0)` でアクティブシーンの ID を取得し、対応 GO を太字レンダリング
2. **書き**: 公式の `EditorUtility.SetDefaultParentObject(go)` を呼ぶだけで OK (内部で SessionState 更新 + Undo 登録)
3. **新規 GO 作成時**: 自分で `Instantiate` する場合は `GameObject.scene` 設定後に `EditorUtility.GetDefaultParentObject()` (※ 未公開) を経由しない — Unity が `Unsupported.PasteGameObjectsFromPasteboard` 等を介する場合は自動適用される

---

## 10. Isuzu OriginalHierarchy 必須対応リスト

`HierarchyDragAndDrop.cs` / `HierarchyContextMenu.cs` / `HierarchyTreeView.cs` で **Prefab Instance を編集する経路すべて**を洗い出し、それぞれ以下のように対応する。

### 10.1 D&D: プロジェクト → Hierarchy (新規インスタンス化)

- 現状 `HierarchyDragAndDrop.cs:363-389 InstantiateExternalGameObject` で正しく実装済
- 強化案: ドラッグソースが Variant / Model の場合の警告は不要 (`InstantiatePrefab` が処理)
- 配置後の reparent (`PlaceExternalGameObject`) は新規インスタンスの outermost root に対するものなので OK

### 10.2 D&D: Hierarchy 内で reparent

**新規ガード必須** (`HierarchyDragAndDrop.cs:391-411 PlaceSceneGameObject`):

```csharp
private static bool CanReparentInPrefab(GameObject go)
{
    if (!PrefabUtility.IsPartOfNonAssetPrefabInstance(go))
        return true;                                            // 素の GO は OK
    if (PrefabUtility.IsOutermostPrefabInstanceRoot(go))
        return true;                                            // outermost root は OK
    if (PrefabUtility.IsAddedGameObjectOverride(go))
        return true;                                            // Added override は OK
    return false;                                               // 内部子は不可
}
```

→ false の場合 `EditorUtility.DisplayDialog("Cannot restructure Prefab instance", ...)` でユーザーに通知。`Transform.SetParent` を呼ばない。

### 10.3 D&D: 同じインスタンス内での sibling 並び替え

- `SetSiblingIndex` も「Children of Prefab instance cannot be moved」の規制対象
- → 上記 `CanReparentInPrefab` と同じガードを適用

### 10.4 削除 (`HierarchyContextMenu.cs:1436 DeleteSelectedNodes`)

- 現状 `Undo.DestroyObjectImmediate(node.GameObject)` 一発 — これは Unity の標準と一致しており、ネイティブが Added override は完全削除 / 内部子は Removed override 化 / アセットは弾く、を自動でやる
- ただし **複数選択で `node.GameObject` が同じ Prefab インスタンス内で混在している場合**の Undo 単位が崩れる可能性 → `Undo.IncrementCurrentGroup()` でグルーピング、または `Unsupported.DeleteGameObjectSelection()` に置き換え

```csharp
Selection.objects = nodes.Select(n => (Object)n.GameObject).ToArray();
Unsupported.DeleteGameObjectSelection();  // Hierarchy 標準と完全一致の挙動
```

### 10.5 リネーム

- 内部子のリネームは override 記録される。**特別な処理不要**
- ただしアセット root を直接リネーム ( `EditorUtility.IsPersistent(go)` true) する場合は `AssetDatabase.RenameAsset(path, newName)` を使用 — `go.name = newName` だけだとファイル名が同期しない
- `Undo.RecordObject(go, "Rename")` を必ず呼ぶ

### 10.6 複製 (Ctrl+D)

- 現状 OriginalHierarchy に Duplicate 経路があるか不明
- 実装する場合は **必ず** `ClipboardUtility.DuplicateGO(null)` または `Unsupported.DuplicateGameObjectsUsingPasteboard()` を使用
- `Object.Instantiate(prefabInstanceGO)` は厳禁 (Prefab 接続が破壊される)

### 10.7 新規 GameObject 作成

- `new GameObject()` → `Undo.RegisterCreatedObjectUndo`
- **Default Parent Object を尊重したい場合** は手動で `SetParent` する。`EditorUtility.SetDefaultParentObject` は読み取り API が公開されていないため、`SessionState.GetInt($"DefaultParentObject-{scene.guid}", 0)` 経由で取得して `EditorUtility.InstanceIDToObject(id) as GameObject` で復元

### 10.8 アイコン / 表示色

`HierarchyTreeView` のラベル描画関数で以下を統合:

| 判定 | 表示 |
|------|------|
| `PrefabUtility.IsAnyPrefabInstanceRoot(go)` | `PrefabUtility.GetIconForGameObject(go)` (`PrefabUtility.cs:2090`) — アセットアイコン |
| `PrefabUtility.IsAddedGameObjectOverride(go)` | アイコン右下に「+」 overlay (`PrefabOverlayAdded Icon`) |
| `PrefabUtility.IsPrefabAssetMissing(go)` | 文字色 = 赤 |
| `IsPartOfNonAssetPrefabInstance` かつ Missing でない | 文字色 = 青 (`PR PrefabLabel` のテキストカラー) |
| `!go.activeInHierarchy` | アルファ 0.5 |
| `instanceID == DefaultParentForSession` | 太字 |

### 10.9 Prefab Mode (Stage) 対応

- `PrefabStageUtility.GetCurrentPrefabStage()` で Prefab Mode 中か検査
- Prefab Mode 中は通常シーンが裏に残るが、`SceneManager` で取れる scene は preview scene
- root の `PrefabStageUtility.IsGameObjectThePrefabRootInAnyPrefabStage(go)` は **特殊扱い** が必要:
  - リネーム不可 (アセット名と紐付く)
  - 削除不可
  - Default parent に指定不可 (`SceneHierarchy.cs:1897`)
- `PrefabStage.prefabContentsRoot` を使って root を確実に取得

### 10.10 Apply / Revert メニュー (右クリック)

最小限実装するなら:

```csharp
if (PrefabUtility.IsOutermostPrefabInstanceRoot(go))
{
    menu.AddItem("Prefab/Apply All", false, () =>
        PrefabUtility.ApplyPrefabInstance(go, InteractionMode.UserAction));
    menu.AddItem("Prefab/Revert All", false, () =>
        PrefabUtility.RevertPrefabInstance(go, InteractionMode.UserAction));
    menu.AddSeparator("Prefab/");
    menu.AddItem("Prefab/Unpack",          false, () =>
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.UserAction));
    menu.AddItem("Prefab/Unpack Completely", false, () =>
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.UserAction));
}
```

### 10.11 イベント購読 (UI 更新)

```csharp
PrefabUtility.prefabInstanceReverted += OnPrefabReverted;       // PrefabUtility.cs:2851
PrefabUtility.prefabInstanceUnpacked += OnPrefabUnpacked;       // PrefabUtility.cs:2870
PrefabStage.prefabSaved += OnPrefabSaved;
EditorApplication.hierarchyChanged += OnHierarchyChanged;       // 汎用
```

Prefab 操作後はツリーの再構築が必要 (`PrefabInstanceHandle` の入れ替わりで参照が無効化される)。

---

## 付録 A: 既存 OriginalHierarchy 実装の Prefab 関連箇所

| ファイル | 行 | 内容 | 評価 |
|---------|----|------|------|
| `HierarchyDragAndDrop.cs` | 372-389 | プロジェクト Prefab を `InstantiatePrefab` でインスタンス化 | 正しい |
| `HierarchyDragAndDrop.cs` | 391-411 | シーン GO の reparent (`Undo.SetTransformParent`) | **Prefab 内部要素ガードが無い** |
| `HierarchyContextMenu.cs` | 1436-1465 | `Undo.DestroyObjectImmediate` で削除 | 単体は OK だが選択複数時の Undo グルーピング推奨 |

## 付録 B: 想定 NG パターン

| 操作 | 結果 |
|------|------|
| `Object.Instantiate(prefabInstanceGO)` | Prefab 接続が破壊、Hierarchy 上で識別不能になる |
| `go.transform.SetParent(other)` (内部子) | ネイティブダイアログで阻止、Selection が壊れる場合あり |
| `DestroyImmediate(assetGO)` (`EditorUtility.IsPersistent` true) | `.prefab` ファイル破壊 |
| アセット root の `name = ...` 直接書き換え | ファイル名と乖離 |
| `PrefabUtility.ApplyPrefabInstance(innerChild, ...)` | `ThrowExceptionIfNotValidPrefabInstanceObject` で例外。outermost root を渡す |
| `UnpackPrefabInstance(child, ...)` | `IsOutermostPrefabInstanceRoot` 検査で例外 |
| Apply 系を `EditorUtility.IsPersistent(go) == true` の GO に呼ぶ | `ThrowExceptionIfInstanceIsPersistent` で例外 |
