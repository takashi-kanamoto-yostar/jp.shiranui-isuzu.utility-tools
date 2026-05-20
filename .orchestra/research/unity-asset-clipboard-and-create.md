# Unity 公式 Asset Cut/Copy/Paste/Create 完全仕様

参照は UnitySource ベース。`H:\Unity Projects\UnitySource\` 配下の相対パスで表記。

---

## 1. AssetClipboardUtility

実装: `Editor/Mono/ProjectBrowser/AssetClipboardUtility.cs`

### 状態管理

- 静的フィールド (`AssetClipboardUtility.cs:15-16`)
  - `static HashSet<ObjectIdentifier> assetClipboard` — Cut/Copy 対象を `ObjectIdentifier` (アセット永続ID) で保持。`Object` 参照を直接持たないので、Domain Reload を跨いでも壊れにくい設計。
  - `static PerformedAction performedAction` — `enum { Cut, Copy, None }` (`:354-359`)
- `Reset()` (`:340`) は HashSet を空にするだけ。`performedAction` は `CancelCut()` (`:334`) と `PasteCutAssets()` 末尾 (`:304`) で `None` に戻す。Copy はペースト後も保持される(連続ペースト可能)。
- `CanPaste()` (`:317`) は `performedAction != None`。
- ObjectIdentifier の取得は `ObjectIdentifier.GetObjectIdentifierFromObject` (`:83`) または `...FromInstanceID` (`:227`)。

### Cut 視覚効果

- 「アウトライン」ではなく **アイコン全体を 50% アルファでフェード** する方式 (`ProjectBrowser.cs:27,29-32`):
  ```
  static readonly Color kFadedOutAssetsColor = new Color(1, 1, 1, 0.5f);
  GetAssetItemColor(int instanceID) =>
      (isInSafeMode && !AssetReference.IsAssetImported) || HasCutAsset(instanceID)
          ? GUI.color * kFadedOutAssetsColor : GUI.color;
  ```
- 適用箇所: `AssetsTreeViewGUI.cs:186` (1-column tree), `ObjectListLocalGroup.cs:919, 1556` (2-column grid/list)。
- 判定: `AssetClipboardUtility.HasCutAsset(instanceID)` (`:322-332`) — `performedAction == Cut` かつ `assetClipboard.Contains(identifier)` のときだけ true。Copy ではフェードしない。
- `Escape` キーで `CancelCut()` が呼ばれフェードが解除される (`ProjectBrowser.cs:1792-1797, 1870-1875`)。

### Paste の Move/Copy 判定

`PasteSelectedAssets(bool isTwoColumnView)` (`:31-65`):
1. ターゲットフォルダを決める:
   - 2-column もしくは複数選択 → `ProjectWindowUtil.GetActiveFolderPath()` (= アクティブフォルダ。なければ `"Assets"`)
   - 1-column かつ単一選択 → 選択がフォルダなら `path + "/"`、そうでなければ `Path.GetDirectoryName(path)`
2. `performedAction` で分岐:
   - `Copy` → `PasteCopiedAssets(targetPath)` — `assetClipboard` は保持 (連続貼付け可)
   - `Cut`  → `PasteCutAssets(targetPath)` → 末尾で `Reset()` + `performedAction = None`

#### PasteCopiedAssets (`:94-167`)

- 各エントリについて:
  - **サブアセット**で `ISubAssetNotDuplicatable` または `GameObject` (Prefab の子等) → スキップしてエラー出力 (`:107-111, 156-164`)
  - **サブアセット (それ以外)** → `Object.Instantiate(asset)` をして `AssetDatabase.CreateAsset(..., newPath)` で **メインアセット隣に新規ファイル化** (`:113-145`)。拡張子は `NativeFormatImporterUtility.GetExtensionForAsset(asset)`。アセット名に無効文字があると `_` に置換し警告。
  - **メインアセット (`EditorUtility.IsPersistent`)** → `AssetDatabase.GenerateUniqueAssetPath(GetValidPath(assetPath, destination))` で衝突回避済みパスを生成し、`AssetDatabase.CopyAsset(assetPath, newPath)` (`:148-153`)

#### PasteCutAssets (`:169-205`)

1. 全 `assetPaths` を先に列挙
2. `Undo.RegisterAssetsMoveUndo(assetPaths)` を呼ぶ (`:182`) — **Move は Undo 可能**
3. 各エントリで:
   - `GetValidPath(assetPath, destination)` → ターゲット直下の同名パス候補
   - そのパスに既存アセットがあれば `GenerateUniqueAssetPath` で衝突回避
   - `AssetDatabase.ValidateMoveAsset(old, new)` が空文字を返したときだけ `AssetDatabase.MoveAsset(old, new)`
4. 最後に `Reset()` + `AssetDatabase.Refresh()`

### 複数選択時の挙動

- Cut/Copy はループで `assetClipboard.Add(identifier)` のみ (`:81-86, 222-229`)。
- Paste は HashSet を for で走査するため **順序は不定**。
- フォルダ操作専用 API `CutCopySelectedFolders` / `PasteFolders` / `DuplicateFolders` (`:208-315`) — 主に 1-column ツリービュー (`HandleCommandEventsForTreeView` `ProjectBrowser.cs:1691-1799`) から呼ばれる。「Assets」ルートフォルダは除外 (`:220-224`)。

### Duplicate のエントリ

- `DuplicateSelectedAssets()` (`:17-21`) — Ctrl+D 経路。**`performedAction = None` にしてから** `DuplicateAssets(Selection.objects)` を呼び、その戻りを `Selection.objects` に代入。
- `DuplicateAssets(IEnumerable<Object>)` (`:67-71`) は `CutCopyAssets` → `PasteCopiedAssets()` (destination = null = 同じフォルダ) を順に呼ぶだけ。
- `DuplicateFolders(int[])` (`:208-212`) は Copy → `PasteFoldersAfterCopy()` (destination = null) で同フォルダ複製。

### GetValidPath (`:345-352`)

`destination == null` ならパスそのまま (= 同フォルダ複製)。それ以外は `target + "/" + ファイル名のみ`。

---

## 2. EndNameEditAction

定義: `Editor/Mono/ProjectBrowser/ProjectWindowUtil.cs:43-57` の `namespace ProjectWindowCallback`。
`ScriptableObject` 派生で `HideFlags.HideAndDontSave`。`Action`/`Cancelled`/`CleanUp` の3メソッド。

### 派生クラス全列挙 (本体側)

| クラス | 行 | 役割 |
|---|---|---|
| `DoCreateNewDefaultAsset` | `ProjectWindowUtil.cs:59-78` | `CreateAsset(EditorUtility.InstanceIDToObject(instanceId), pathName)` → `ObjectFactory.FinalizeObjectAndAwake` → `SaveAssetIfDirty` → `FrameObjectInProjectWindow`。Cancel 時 `Selection.activeObject = null` |
| `DoCreateNewAsset` | `:80-93` | `CreateAsset(instance, GenerateUniqueAssetPath(pathName))` → `FrameObjectInProjectWindow`。Cancel 時 `Selection.activeObject = null` |
| `DoCreateFolder` | `:95-103` | `AssetDatabase.CreateFolder(dir, name)` → `ShowCreatedAsset(o)` |
| `DoCreateScene` | `:105-116` | `EditorSceneManager.CreateSceneAsset(pathName, true)` |
| `DoCreateFolderWithTemplates` | `:118-144` | フォルダ生成後 `CreateScriptAssetFromTemplate` を template ごとに呼ぶ。`ResourcesTemplatePath`, `UseCustomPath`, `templates` プロパティを持つ |
| `DoCreatePrefab` | `:146-161` | 一時 `GameObject("New Prefab")` を `PrefabUtility.SaveAsPrefabAsset` |
| `DoCreatePrefabVariant` | `:163-171` | `resourceFile` (= ソース prefab path) から `PrefabUtility.CreateVariant` |
| `DoCreateScriptAsset` | `:173-180` | `ProjectWindowUtil.CreateScriptAssetFromTemplate(pathName, resourceFile)` |
| `DoCreateAssetWithContent` | `:182-191` | `filecontent` フィールドを `CreateScriptAssetWithContent` で書き出し |
| `DoCreateAnimatorController` | `:193-200` | `AnimatorController.CreateAnimatorControllerAtPath` |
| `DoCreateAudioMixer` | `:202-221` | `AudioMixerController.CreateMixerControllerAtPath`、`resourceFile` を outputInstanceID として再利用するハック |
| `DoCreateAudioRandomContainer` | `:223-279` | 選択中 AudioClip からまとめて生成、または空生成 |

### CreateAsset の呼び出し経路

```
[Menu/Shortcut]
  └─ ProjectWindowUtil.CreateAsset(asset, "New X.ext")    // :343
        └─ StartNameEditingIfProjectWindowExists(
               instanceId, DoCreateNewAsset, pathName, miniThumbnail, null)   // :345
                ↓
        ProjectBrowser exists?
          YES → pb.BeginPreimportedNameEditing(...)        // :726
                  ↓
                EndRenaming()                              // :2832
                ValidateCreateNewAssetPath(pathName)       // :2806/2844
                CreateAssetUtility.BeginNewAssetCreation   // CreateAssetUtility.cs:76
                  ├─ AssetDatabase.GetUniquePathNameAtSelectedPath  // または GenerateUniqueAssetPath
                  └─ m_EndAction = endAction を保持
                ListArea.BeginNamingNewAsset(orig, id, isFolder)  // ObjectListArea.cs:503
                  └─ RenameOverlay.BeginRename(...)                // :509
          NO → pathName に "Assets/" を補完 → EndNameEditAction(action, ..., accepted=true) を即実行 // :731-735
                  └─ action.Action() → AssetDatabase.CreateAsset
```

`RenameOverlay` で Enter が押されると `ObjectListArea.RenameEnded()` (`ObjectListArea.cs:545-`) が走り、`CreateAssetUtility.EndNewAssetCreation(name)` → `ProjectWindowUtil.EndNameEditAction(endAction, instanceId, path, resourceFile, true)` (`ProjectWindowUtil.cs:322-333`) で `action.Action()` が実行される。
- `EndNameEditAction(...)` の冒頭で `pathName = AssetDatabase.GenerateUniqueAssetPath(pathName)` (`:324`) — 2重の衝突回避 (BeginNew でも既に GenerateUnique 済み)。
- Escape の場合は `EndNewAssetCreationCanceled` 経由で `accepted=false` → `action.Cancelled()` が呼ばれ、`Selection.activeObject = null` が走る `EndNameEditAction` 系もある。
- 必ず `action.CleanUp()` (= `DestroyImmediate(this)`) が走る。

---

## 3. ProjectWindowUtil API

### 主要 Create API

| API | 行 | 用途 |
|---|---|---|
| `CreateAsset(Object asset, string pathName)` | `ProjectWindowUtil.cs:343-346` | **既存の `Object` インスタンス**をアセット化。`DoCreateNewAsset` 経由。`AssetPreview.GetMiniThumbnail(asset)` をアイコンに使う |
| `CreateAssetWithContent(string filename, string content, Texture2D icon = null)` | `:488-493` | テンプレ無しで生のテキスト内容を書き出す。`DoCreateAssetWithContent` 経由 |
| `CreateScriptAssetFromTemplateFile(string templatePath, string defaultNewFileName)` | `:495-526` | `.cs/.shader/.asmdef/.asmref/その他` の拡張子からアイコン自動選択、`DoCreateScriptAsset` 経由。`#NAME#` `#SCRIPTNAME#` `#SCRIPTNAME_LOWER#` `#ROOTNAMESPACEBEGIN/END#` `#NOTRIM#` のマクロ展開あり (`:664-701`) |
| `CreateFolder()` | `:351-354` | `DoCreateFolder` 経由で `"New Folder"`。ショートカット `Ctrl+Shift+N` (`:350`) |
| `CreateFolderWithTemplates(name, params templates)` | `:356-365` | フォルダ + 中にテンプレファイル一括生成 |
| `CreateScene()` | `:381-384` | `DoCreateScene` 経由 `"New Scene.unity"` |
| `CreateAssetWithContent` 内部実装 `CreateScriptAssetWithContent` | `:592-605` | `AssetModificationProcessorInternal.OnWillCreateAsset(path)` → 改行コード正規化 → `File.WriteAllText(fullPath)` → `AssetDatabase.ImportAsset(path)` → `LoadAssetAtPath` を返す |
| `CreateScriptAssetFromTemplate(pathName, resourceFile)` | `:703-707` | テンプレファイル読み出し → `PreprocessScriptAssetTemplate` (マクロ展開) → `CreateScriptAssetWithContent` |

### StartNameEditingIfProjectWindowExists

`ProjectWindowUtil.cs:709-737`:
```
public static void StartNameEditingIfProjectWindowExists(
    int instanceID, EndNameEditAction endAction,
    string pathName, Texture2D icon, string resourceFile,
    bool selectAssetBeingCreated = true)
```
- `instanceID == 0` は予約値とぶつかるので `ProjectBrowser.kAssetCreationInstanceID_ForNonExistingAssets = Int32.MaxValue - 1` (`ProjectBrowser.cs:25`) に置換 (`:719-720`)。
- ProjectBrowser があれば `pb.Focus()` → `BeginPreimportedNameEditing(...)` → `pb.Repaint()`。
- 無ければ `pathName` に `"Assets/"` を補完して **その場で `EndNameEditAction(endAction, instanceID, pathName, resourceFile, true)` を実行** (= リネーム UI 無しでデフォルト名のまま確定)。

### その他の主要 API

| API | 行 | 役割 |
|---|---|---|
| `GetActiveFolderPath()` | `:298-306` | アクティブフォルダ。ProjectBrowser 無ければ `"Assets"` |
| `TryGetActiveFolderPath(out string)` | `:308-320` | **2-column かつ ProjectBrowser 存在時のみ** true。Cut/Copy/Paste ターゲット決定に使う |
| `ShowCreatedAsset(Object o)` | `:528-534` | `Selection.activeObject = o; FrameObjectInProjectWindow(o.GetInstanceID())` |
| `FrameObjectInProjectWindow(int)` | `:744-751` | `pb.FrameObject(id, false)` |
| `EndNameEditAction(action, id, path, res, accepted)` | `:322-333` | リネーム UI 終了時に呼ばれる本体。`GenerateUniqueAssetPath` で再衝突回避してから Action/Cancelled → CleanUp |
| `DeleteAssets(List<int> instanceIDs, bool askIfSure)` | `:1042-1160` | 後述 (Delete) |
| `GetMainPathsOfAssets(IEnumerable<int>)` | `:1162-1171` | InstanceID → main asset path (yield) |

---

## 4. Duplicate

### Project ウィンドウからのエントリ

- 単一/複数アセット (Ctrl+D 等の `EventCommandNames.Duplicate`):
  - 2-column: `AssetClipboardUtility.DuplicateSelectedAssets()` (`ProjectBrowser.cs:1843`)
  - 1-column ツリー上で「フォルダ選択」状態: `AssetClipboardUtility.DuplicateFolders(instanceIDs)` (`ProjectBrowser.cs:1754`)

### ファイル名 collision 回避

実装の中核は **必ず `AssetDatabase.GenerateUniqueAssetPath` を通す**こと:
- 通常アセット: `AssetClipboardUtility.cs:150` → `AssetDatabase.CopyAsset(assetPath, newPath)`
- フォルダ: `AssetClipboardUtility.cs:251` → 同上
- サブアセット → ファイル化: `AssetClipboardUtility.cs:135-141` で `{dir}/{newName}.{ext}` を作って `GenerateUniqueAssetPath`
- `GenerateUniqueAssetPath` 自体は `AssetDatabase.bindings.cs:185` の `extern`。Native 実装が `"Foo.prefab"` → `"Foo 1.prefab"` → `"Foo 2.prefab"` ... と末尾連番を付ける。
- サブアセットの **オブジェクト名** が `Path.GetInvalidFileNameChars()` / `/` / `\` を含む場合は `_` に置換して警告 (`AssetClipboardUtility.cs:90-133`)。

### AssetDatabase API

```
extern public static string GenerateUniqueAssetPath(string path);           // bindings.cs:185
extern public static bool   CopyAsset(string path, string newPath);          // bindings.cs:281
extern public static bool   CopyAssets(string[] paths, string[] newPaths);   // bindings.cs:285
extern public static string MoveAsset(string oldPath, string newPath);       // bindings.cs:245  // 戻り = エラー文字列、成功時 ""
extern public static string ValidateMoveAsset(string oldPath, string newPath); // bindings.cs:243
extern public static string CreateFolder(string parentFolder, string newFolderName); // bindings.cs:145  // 戻り = GUID
extern public static void   CreateAsset(Object asset, string path);          // bindings.cs:297
extern internal static string GetUniquePathNameAtSelectedPath(string fileName); // bindings.cs:575
```

`GetUniquePathNameAtSelectedPath` は **アクティブ選択フォルダ配下** で重複を避けて返すヘルパ。`CreateAssetUtility.BeginNewAssetCreation` で「相対ファイル名のみが来た場合」に使われている (`CreateAssetUtility.cs:86`)。

---

## 5. Delete (SoftDelete vs DeleteAsset)

### Project ウィンドウのコマンド分岐

`ProjectBrowser.cs:1722-1742, 1826-1837`:
```
askIfSure = (commandName == EventCommandNames.SoftDelete);  // = ユーザーキー入力
DeleteSelectedAssets(askIfSure);
```

つまり `Delete` (削除メニュー/コマンド) = ダイアログ無し、`SoftDelete` (Backspace/Delete キー) = ダイアログあり。両方とも内部は `ProjectWindowUtil.DeleteAssets` 経由 (`ProjectBrowser.cs:3034`)。

### ProjectWindowUtil.DeleteAssets (`ProjectWindowUtil.cs:1042-1160`)

1. `"Assets"` ルートフォルダ含むなら拒否ダイアログ。
2. `GetMainPathsOfAssets(instanceIDs)` で main アセットのパスのみ抽出 (サブアセットは含めない)。
3. `askIfSure` のとき:
   - パス3件 + "..." を表示する確認ダイアログ。
   - 文中に **"You cannot undo the delete assets action."** を必ず入れる → **Undo 不可** を明示。
   - `.mat` を含んでいて子マテリアルがあれば再ペアレンティング確認ダイアログを追加。
4. 実体: `AssetDatabase.StartAssetEditing()` → `AssetDatabase.MoveAssetsToTrash(paths, failedPaths)` → `AssetDatabase.StopAssetEditing()` (`:1123-1137`)。
5. 失敗時は VCS オフライン状況も判定してメッセージを切替。
6. 最後に `PackageManager.Client.Resolve(false)`。

### MoveAssetToTrash vs DeleteAsset

`AssetDatabase.bindings.cs:251-275`:
```
public enum RemoveAssetOptions { MoveAssetToTrash = 0, DeleteAssets = 2 }    // :21-25

extern public static bool MoveAssetToTrash(string path);                       // :252  // OS のゴミ箱に移動
public static bool MoveAssetsToTrash(string[] paths, List<string> outFailedPaths)
    => DeleteAssetsCommon(paths, outFailedPaths, true);                        // :257-264
extern public static bool DeleteAsset(string path);                            // :267  // 完全削除
public static bool DeleteAssets(string[] paths, List<string> outFailedPaths)
    => DeleteAssetsCommon(paths, outFailedPaths, false);                       // :269-276
```

### ユースケース別の正しい選択

| 状況 | 使うべき API | 根拠 |
|---|---|---|
| ユーザー操作によるアセット削除 (Project ウィンドウ相当) | `MoveAssetsToTrash` | Unity 本体の `DeleteSelectedAssets` がこれ。OS ゴミ箱に行くので外部 (Explorer/Finder) で復元可 |
| スクリプトによる中間ファイル削除/クリーンアップ | `DeleteAsset` / `DeleteAssets` | ゴミ箱を経由しない完全削除 |
| バッチ処理で大量削除 | `DeleteAssets(string[], List<string>)` + `StartAssetEditing/StopAssetEditing` | 個別 `DeleteAsset` ループより高速 |
| 単発削除 | `MoveAssetToTrash(string)` または `DeleteAsset(string)` | |

---

## 6. Undo

### Project 操作で Undo 可能なもの/不可能なもの

| 操作 | API | Undo 可否 | 根拠 |
|---|---|---|---|
| **Move (Paste-Cut, Drag&Drop で別フォルダへ)** | `AssetDatabase.MoveAsset` | **可能** | `AssetClipboardUtility.PasteCutAssets` が `Undo.RegisterAssetsMoveUndo(assetPaths)` を呼ぶ (`AssetClipboardUtility.cs:182`)。Native 実装 `Editor/Src/Undo/AssetUndo.cpp:59` |
| **Rename (Rename Asset)** | `AssetDatabase.RenameAsset` / Move | 可能 | `Editor/Src/Undo/AssetUndo.h:51` の `RegisterAssetRenameUndo` (Move と内部で同等扱い)。Drag&Drop でも `RegisterAssetsMoveUndo` を呼んでいる (`Editor/Src/DragAndDropForwarding.cpp:2848, 3070`) |
| **Copy / Duplicate** | `AssetDatabase.CopyAsset` | **不可** | RegisterAssetsMoveUndo 等の呼び出しなし。新規ファイルは Undo 対象外 |
| **CreateAsset / CreateFolder** | `AssetDatabase.CreateAsset` / `CreateFolder` | **不可** | `ObjectFactory.cpp:69` に `// todo : Undo not supported on Asset yet.` のコメント。`EndNameEditAction` 系の Cancel は単に `Selection.activeObject = null` するだけで、すでに作成されたアセットは残る (ただし通常 `accepted=true` の場合のみ Action が走るのでキャンセル時は最初から作らない) |
| **Delete (MoveAssetToTrash / DeleteAsset)** | 同上 | **不可** | `ProjectWindowUtil.cs:1094` のダイアログ文言 "You cannot undo the delete assets action." が明示 |
| `Undo.RegisterCreatedObjectUndo` | (Object 専用 API) | シーン内 Object は可、アセットは非対応 | `UnityEditor.api:9287` |

### `Undo.RegisterAssetsMoveUndo` の可視性

```csharp
// Editor/Mono/Undo/Undo.bindings.cs:343-344
[FreeFunction("RegisterAssetsMoveUndo")]
internal static extern void RegisterAssetsMoveUndo(string[] assetPaths);
```

**`internal`** なので外部パッケージから直接は呼べない。Move 時の Undo を効かせたければ:
1. `AssetDatabase.MoveAsset` を直接呼ぶ → Native 側で自動的に Undo 登録されるかは要検証 (`DragAndDropForwarding.cpp` では明示的に Register している)
2. リフレクションで internal を叩く

Editor の Drag&Drop による Move は Native 側 (`DragAndDropForwarding.cpp:3070`) で Undo 登録される一方、純粋な `AssetDatabase.MoveAsset` 単体呼び出しでは登録されない可能性が高い (`AssetClipboardUtility` が明示登録しているのが傍証)。

---

## 7. Isuzu ProjectBrowser に再現すべきパターン

### 7.1 Cut / Copy / Paste 状態管理

**最小構成 (ObjectIdentifier 不使用バージョン)**:
```csharp
internal static class IsuzuAssetClipboard {
    static readonly HashSet<string> s_Guids = new();
    enum Action { None, Cut, Copy }
    static Action s_Action = Action.None;

    public static bool HasCutAsset(string guid)
        => s_Action == Action.Cut && s_Guids.Contains(guid);

    public static bool CanPaste() => s_Action != Action.None;

    public static void Cut(IEnumerable<string> guids)  { Set(guids, Action.Cut); }
    public static void Copy(IEnumerable<string> guids) { Set(guids, Action.Copy); }
    public static void Cancel() { s_Guids.Clear(); s_Action = Action.None; }

    static void Set(IEnumerable<string> guids, Action a) {
        s_Guids.Clear();
        foreach (var g in guids) s_Guids.Add(g);
        s_Action = a;
    }

    public static void Paste(string destFolder) {
        if (s_Action == Action.Copy) PasteAsCopy(destFolder);
        else if (s_Action == Action.Cut) { PasteAsMove(destFolder); Cancel(); }
    }
}
```
- ObjectIdentifier は internal API なので、外部パッケージなら **GUID + サブアセット LocalFileId** で管理するのが妥当 (サブアセット対応しないなら GUID のみで十分)。
- 静的フィールドは Domain Reload を跨ぐと消えるので、必要なら `[SerializeField]` な ScriptableSingleton か `SessionState` (`EditorPrefs` の一時版) に退避する。

### 7.2 Cut 視覚効果

50% アルファのフェードがオフィシャル流。Project ウィンドウの拡張なら不可能だが、自作 ProjectBrowser なら `EditorGUI` で描画する直前に `Color prev = GUI.color; GUI.color *= new Color(1,1,1,0.5f);` でラップする。

### 7.3 Paste の Move/Copy 必須シーケンス

Move (= Cut+Paste):
```
1. paths[] = 対象アセットの現在パス収集
2. (Move Undo を効かせたければ) Undo.RegisterAssetsMoveUndo(paths)
   ※ internal なのでリフレクション必須。妥協するなら未対応 = Move は Undo 不可
3. foreach asset:
     var dest = AssetDatabase.GenerateUniqueAssetPath(destFolder + "/" + Path.GetFileName(src));
     var err  = AssetDatabase.ValidateMoveAsset(src, dest);
     if (string.IsNullOrEmpty(err)) AssetDatabase.MoveAsset(src, dest);
     else Debug.LogError(err);
4. AssetDatabase.Refresh()  // 念のため
```

Copy (= Copy+Paste / Duplicate):
```
1. foreach asset:
     var dest = AssetDatabase.GenerateUniqueAssetPath(destFolder + "/" + Path.GetFileName(src));
     AssetDatabase.CopyAsset(src, dest)
2. AssetDatabase.Refresh()
```

エッジケース:
- `"Assets"` ルートフォルダは Cut/Copy/Delete 対象から除外 (`AssetClipboardUtility.cs:220-224`)。
- Move 失敗時 (ValidateMoveAsset がエラー文字列を返す) は対象スキップしてリストに残さない。
- destination が **同じフォルダ** のとき Move は不要 = Copy として扱う (Duplicate ケース)。実装では Copy 経路を通すのが安全 (`AssetClipboardUtility.DuplicateAssets` がそうしている)。
- サブアセット (Prefab 内子オブジェクト等) を選択した場合、メインアセット化して別ファイルにするか、エラーを出すかをまず決める。シンプル実装なら「main アセットのみ対象」と割り切る (`AssetDatabase.IsMainAsset(instanceID)` でフィルタ)。

### 7.4 新規アセット作成のフォーカス遷移再現

公式と同じ仕組みを再現したい場合:
```
StartNameEditing(...) {
    // 1. アクティブフォルダを確定
    var folder = TryGetActiveFolderPath() ?? "Assets";
    // 2. ユニーク名生成
    var path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{defaultName}");
    // 3. RenameOverlay 相当の UI を開く (自前で TextField でも可)
    BeginInlineRename(path, onAccepted: name => {
        var finalPath = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{name}{ext}");
        endAction.Action(0, finalPath, resourceFile);
    });
}
```

「リネーム UI を出さずに即作る」シンプル版なら `EndNameEditAction` 抽象をスキップして `AssetDatabase.CreateFolder` / `CreateAsset` / `File.WriteAllText` + `AssetDatabase.ImportAsset` を直接呼ぶだけで OK。

### 7.5 Delete

```
public static void DeleteSelected(string[] paths, bool askIfSure) {
    if (paths == null || paths.Length == 0) return;
    if (askIfSure) {
        var msg = string.Join("\n", paths.Take(3)) + (paths.Length>3?"\n...":"")
                + "\n\nYou cannot undo the delete assets action.";
        if (!EditorUtility.DisplayDialog("Delete selected asset?", msg, "Delete", "Cancel"))
            return;
    }
    var failed = new List<string>();
    AssetDatabase.StartAssetEditing();
    AssetDatabase.MoveAssetsToTrash(paths, failed);   // ← OS ゴミ箱
    AssetDatabase.StopAssetEditing();
    if (failed.Count > 0) Debug.LogError("Some assets could not be deleted: " + string.Join(", ", failed));
}
```

ショートカット (Delete/Backspace) と「メニュー Delete」で `askIfSure` を切替えるのが公式流 (Mac は Cmd+Delete でゴミ箱)。

### 7.6 Duplicate (Ctrl+D)

```
public static string[] Duplicate(IEnumerable<string> paths) {
    var newPaths = new List<string>();
    foreach (var src in paths) {
        var dest = AssetDatabase.GenerateUniqueAssetPath(src);  // 同フォルダ・連番
        if (AssetDatabase.CopyAsset(src, dest)) newPaths.Add(dest);
    }
    AssetDatabase.Refresh();
    Selection.objects = newPaths.Select(AssetDatabase.LoadMainAssetAtPath).ToArray();
    return newPaths.ToArray();
}
```

### 7.7 Undo 戦略まとめ

| 操作 | 戦略 |
|---|---|
| Cut → Paste (Move) | 妥協案: `Undo.RegisterAssetsMoveUndo` をリフレクションで呼ぶ。それが嫌なら Undo 非対応と明示 |
| Copy → Paste / Duplicate | Undo 不可。実装上 Selection を Undo に登録するだけでも UX 改善 (`Undo.RegisterCompleteObjectUndo(Selection.objects, "Duplicate")`) |
| Create | Undo 不可。誤作成時はユーザー手動 Delete |
| Delete (MoveToTrash) | Undo 不可。OS ゴミ箱から復元可だが Editor 側からは復元 API なし。確認ダイアログ必須 |
| Rename | `AssetDatabase.RenameAsset` 戻り値 (エラー文字列) を見て、成功時は Native の Undo 登録に乗ると期待 (要動作確認) |

### 7.8 必要 API + 呼び出し順序まとめ

| シーン | 必要 API |
|---|---|
| Cut/Copy 状態管理 | 自前 `HashSet<string>` + enum + `Selection.assetGUIDs` から取得 |
| 視覚フェード | `GUI.color *= new Color(1,1,1,0.5f)` を描画ラップ |
| Paste-Move | `AssetDatabase.ValidateMoveAsset` → `AssetDatabase.MoveAsset` → `Refresh` (+任意で Undo.RegisterAssetsMoveUndo via reflection) |
| Paste-Copy / Duplicate | `AssetDatabase.GenerateUniqueAssetPath` → `AssetDatabase.CopyAsset` → `Refresh` |
| CreateFolder | `AssetDatabase.CreateFolder(parent, name)` → 戻り GUID → `GUIDToAssetPath` → `LoadAssetAtPath` |
| CreateAsset (テキスト) | `File.WriteAllText(fullPath, content)` → `AssetDatabase.ImportAsset(path)` → `LoadAssetAtPath` |
| CreateAsset (Object) | `AssetDatabase.CreateAsset(obj, AssetDatabase.GenerateUniqueAssetPath(path))` |
| Delete | `AssetDatabase.StartAssetEditing` → `MoveAssetsToTrash(paths, failed)` → `StopAssetEditing` |
| Rename | `AssetDatabase.RenameAsset(path, newName)` (戻り = エラー文字列、空なら成功) |
| Focus 戻し | `Selection.activeObject = newAsset; EditorGUIUtility.PingObject(newAsset);` (公式の `FrameObjectInProjectWindow` 相当) |
| アクティブフォルダ取得 | 公式 `ProjectWindowUtil.GetActiveFolderPath()` (= internal だがメソッド自体は internal static、リフレクション必要)。または `Selection.activeObject` から `AssetDatabase.GetAssetPath` → `IsValidFolder` 判定で代替 |

### 7.9 エッジケース処理

1. **`"Assets"` ルートフォルダ**は Cut/Copy/Delete/Move 不可。
2. **Immutable パッケージ** (`AssetsMenuUtility.SelectionHasImmutable()`) はコマンド無効化 — internal API なので外部から `PackageInfo.FindForAssetPath(path).source == Embedded/Local` 等で代替判定。
3. **Packages ルート** (`kPackagesFolderInstanceId = int.MaxValue`) は除外。
4. **サブアセット**は基本扱わない (扱うなら `Object.Instantiate` → `CreateAsset` の経路)。
5. **同一フォルダへの Move** は `MoveAsset` がエラーを返すので、`GenerateUniqueAssetPath` で別名にするか、Copy として扱う。
6. **ファイル名衝突**は必ず `GenerateUniqueAssetPath` を通す (二重に通しても無害)。
7. **Cut 後に元アセットが削除/移動された** 場合、`ObjectIdentifier.ToObject` が null を返す経路がある (`AssetClipboardUtility.cs:101, 177, 250` でハンドルしていない箇所もあるので、自前実装では null チェックを追加)。
8. **Escape キー**で Cut 状態キャンセル + 視覚フェード解除を必ず実装する (`ProjectBrowser.cs:1792-1797, 1870-1875`)。
9. **`StartAssetEditing` / `StopAssetEditing`** で大量削除/コピーを高速化 (バッチ import を抑制)。
10. **`AssetDatabase.Refresh()`** は Move/Copy/Delete 後に明示的に呼ぶ (公式も呼んでいる)。
