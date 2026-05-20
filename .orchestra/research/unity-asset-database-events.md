# Unity AssetDatabase イベント・Refresh 完全仕様

Unity 6.1 (6000.1) ソースを一次資料として整理。Isuzu ProjectBrowser が
プロジェクトの外部編集 (Explorer / git pull / IDE 自動生成等) や Unity 内部
操作の両方にリアルタイム追随するために必要な API・イベントの全体像。

参照元:

- AssetPostprocessor.cs: `H:\Unity Projects\UnitySource\Editor\Mono\AssetPostprocessor.cs`
- AssetModificationProcessor.cs: `H:\Unity Projects\UnitySource\Editor\Mono\AssetModificationProcessor.cs`
- AssetDatabase.bindings.cs: `H:\Unity Projects\UnitySource\Modules\AssetDatabase\Editor\ScriptBindings\AssetDatabase.bindings.cs`
- AssetDatabase.cs (importPackage* イベント): `H:\Unity Projects\UnitySource\Editor\Mono\AssetDatabase\AssetDatabase.cs`
- AssetsModifiedProcessor.cs (Experimental): `H:\Unity Projects\UnitySource\Editor\Mono\AssetDatabase\AssetsModifiedProcessor.cs`
- AssetMoveInfo.cs: `H:\Unity Projects\UnitySource\Editor\Mono\AssetDatabase\AssetMoveInfo.cs`
- AssetDatabaseExperimental.bindings.cs: `H:\Unity Projects\UnitySource\Modules\AssetDatabase\Editor\ScriptBindings\AssetDatabaseExperimental.bindings.cs`
- EditorApplication.cs: `H:\Unity Projects\UnitySource\Editor\Mono\EditorApplication.cs`
- ProjectBrowser.cs: `H:\Unity Projects\UnitySource\Editor\Mono\ProjectBrowser\ProjectBrowser.cs`
- AssetEvents.cs (canonical pattern): `H:\Unity Projects\UnitySource\Editor\Mono\SceneManagement\StageManager\AssetEvents.cs`
- Native trigger of projectChanged: `H:\Unity Projects\UnitySource\Editor\Src\Selection\SceneInspector.cpp`
- Web: `https://docs.unity3d.com/6000.1/Documentation/ScriptReference/AssetPostprocessor.OnPostprocessAllAssets.html`
- Web: `https://docs.unity3d.com/6000.1/Documentation/ScriptReference/AssetModificationProcessor.html`
- Web: `https://docs.unity3d.com/6000.1/Documentation/ScriptReference/AssetDatabase.StartAssetEditing.html`
- Web: `https://docs.unity3d.com/6000.1/Documentation/ScriptReference/EditorApplication-projectChanged.html`
- Web: `https://docs.unity3d.com/ScriptReference/AssetDatabase.IsAssetImportWorkerProcess.html`
- Web: `https://docs.unity3d.com/6000.1/Documentation/ScriptReference/AssetDatabase.DisallowAutoRefresh.html`
- Web: `https://docs.unity3d.com/6000.1/Documentation/ScriptReference/AssetDatabase.LoadObjectAsync.html`

---

## 1. OnPostprocessAllAssets

### 1.1 シグネチャ (2 種類)

`AssetPostprocessor.cs:183` (legacy) と `AssetPostprocessor.cs:212-232` の reflection 解決
コードから、ネイティブは**シグネチャ違いを 2 つ受け付ける**:

```csharp
// (A) legacy: didDomainReload なし
private static void OnPostprocessAllAssets(
    string[] importedAssets,
    string[] deletedAssets,
    string[] movedAssets,
    string[] movedFromAssetPaths);

// (B) Unity 2021.2+: didDomainReload あり
private static void OnPostprocessAllAssets(
    string[] importedAssets,
    string[] deletedAssets,
    string[] movedAssets,
    string[] movedFromAssetPaths,
    bool didDomainReload);
```

実装要件:

- `AssetPostprocessor` 派生クラスの **`static`** メソッド (アクセス修飾子は public/private 不問)
- `TypeCache.GetTypesDerivedFrom<AssetPostprocessor>()` で検出
  (`AssetPostprocessor.cs:217`)
- 引数の型と数が完全一致しないと検出されない (signature ベース、attribute 不要)
- (A) と (B) は別物として両方検出されるので、**両方実装すると 2 回呼ばれる**

### 1.2 配列の意味

ネイティブ層は 5 配列で渡してくるが、最初の 2 つを合成して **`importedAssets`** に
詰めて managed 側に渡す: `AssetPostprocessor.cs:382-385`:

```csharp
static void PostprocessAllAssets(
    string[] importedAssets,
    string[] addedAssets,   // ← 内部で importedAssets と合算
    string[] deletedAssets,
    string[] movedAssets,
    string[] movedFromPathAssets,
    bool didDomainReload)
{
    object[] args = { importedAssets, deletedAssets, movedAssets, movedFromPathAssets };
    ...
}
```

| 配列 | 意味 |
|------|------|
| `importedAssets` | 新規追加+再 import されたアセットパス (`addedAssets` も含む) |
| `deletedAssets` | 削除されたアセットパス (`.meta` 単独削除を含まない) |
| `movedAssets` | 移動/リネーム後のパス |
| `movedFromAssetPaths` | `movedAssets` と**同じ index** で対応する旧パス |
| `didDomainReload` | true: domain reload 直後の最初の呼び出し |

注意点:

- `movedAssets.Length == movedFromAssetPaths.Length` は保証される
  (`AssetDatabase.bindings.cs:1025` で `Debug.Assert` あり)
- ファイル名は変わらず**フォルダだけ動いた**ような単純移動でも `movedAssets` に
  入る。再 import が必要なら `importedAssets` にも入る
- パスは常に Unity 形式 (`/` 区切り, `Assets/...` または `Packages/...` から始まる)
- `didDomainReload == true` の呼び出しは**全配列が空でも発火**する
  (`AssetPostprocessor.cs:399-403`: `containsNoAssets` でも MethodDomainReload 版だけは
  invoke される)。これにより domain reload 直後の cache 再構築が可能

### 1.3 呼ばれる頻度・タイミング

`AssetPostprocessor.cs:381` ヘッダコメント:
> "Postprocess on all assets once an automatic import has completed"

公式 ScriptReference (6000.1):
> "after importing of any number of assets is complete (when the Assets progress bar
> has reached the end)"

- `AssetDatabase.Refresh()` / `ImportAsset()` のバッチ単位で**1 回**
- `StartAssetEditing` / `StopAssetEditing` で囲まれた範囲は**1 回**にまとまる
- domain reload 後の最初の Update tick で 1 回 (`didDomainReload=true`)
- 個別アセット import の場合は per-asset でなく per-batch
- callback 内で更に `ImportAsset` を呼ぶと、その import 完了後に再帰的に
  もう一度 `OnPostprocessAllAssets` が走る (公式ドキュメント)

### 1.4 順序制御

- `[RunAfterClass(typeof(X))]` / `[RunBeforeClass(typeof(X))]` /
  `[RunBeforeAssembly]` / `[RunAfterAssembly]` 属性 (`OrderedCallbackCollection`)
- `GetPostprocessOrder()` は `OnPostprocessAllAssets` には**効かない**
  (per-asset postprocess methods 用、`AssetPostprocessor.cs:107`)
- 同じバッチ内では importer 種別ごとに per-asset postprocess
  (`OnPostprocessTexture` 等) → 最後にまとめて `OnPostprocessAllAssets`

---

## 2. AssetDatabase.Refresh / StartAssetEditing / StopAssetEditing

### 2.1 用途別の使い分け

| API | 何をする | いつ呼ぶ | 注意 |
|-----|---------|---------|------|
| `Refresh(options)` | ディスクをスキャンし変更を検出 → import パイプライン起動 | 外部から生成したファイルを Unity に認識させる時 | **Worker process では throw** (`AssetDatabase.bindings.cs:384`) |
| `StartAssetEditing()` | 自動 import を停止 (内部カウンタ +1) | 大量 import/Move/Copy をバッチ化 | 必ず `try/finally` で `StopAssetEditing` |
| `StopAssetEditing()` | カウンタ -1, 0 になったら蓄積分を 1 回でまとめて import | バッチ完了時 | `StartAssetEditing` と**ペア必須**。漏れると Editor がフリーズ |
| `AssetEditingScope` | RAII (IDisposable) ラッパ | `using` で自動 dispose | `AssetDatabase.bindings.cs:198-238` |
| `DisallowAutoRefresh()` | ファイル変更検出を抑止 | Auto Refresh 一時停止 | カウンタ式、`Refresh()` を明示呼出すれば走る |
| `AllowAutoRefresh()` | 抑止解除 | DisallowAutoRefresh とペア | |
| `ReleaseCachedFileHandles()` | ファイルハンドル解放 | 外部プロセスでアセットを書き換える前 | `AssetDatabase.bindings.cs:240-241` |

### 2.2 Refresh のオプション

`AssetDatabase.bindings.cs:28-37`:

```csharp
[Flags]
public enum ImportAssetOptions
{
    Default                     = 0,
    ForceUpdate                 = 1 << 0,   // 強制再 import
    ForceSynchronousImport      = 1 << 3,   // 同期 import
    ImportRecursive             = 1 << 8,
    DontDownloadFromCacheServer = 1 << 13,
    ForceUncompressedImport     = 1 << 14,
}
```

`Refresh()` は `ImportAssetOptions.Default` のとき**非同期**。
完了通知は `OnPostprocessAllAssets` / `EditorApplication.projectChanged` で受ける。

### 2.3 StartAssetEditing でサポートされる操作

公式ドキュメント (6000.1) が**明示的に推奨**するのは 4 つだけ:

- `AssetDatabase.ImportAsset`
- `AssetDatabase.MoveAsset`
- `AssetDatabase.CopyAsset`
- `AssetDatabase.AddObjectToAsset`

それ以外 (`LoadAssetAtPath`, `FindAssets` 等の検索系) は
**Start/Stop の paused 期間中は期待した結果を返さない**。

### 2.4 推奨パターン

```csharp
// Editor バッチ書き換えの基本形
AssetDatabase.StartAssetEditing();
try
{
    foreach (var path in paths)
        AssetDatabase.ImportAsset(path);
}
finally
{
    AssetDatabase.StopAssetEditing();
}

// あるいは using で RAII
using (new AssetDatabase.AssetEditingScope())
{
    // batched operations
}
```

---

## 3. importPackage* イベント

`AssetDatabase.cs:18-86` で 5 つのイベントが定義されている (`.unitypackage` のみ):

| イベント | デリゲート型 | 呼ばれる場面 |
|---------|------------|------------|
| `importPackageStarted` | `ImportPackageCallback(string packageName)` | `.unitypackage` import 開始 |
| `importPackageCompleted` | `ImportPackageCallback(string packageName)` | 全アイテム import 成功 |
| `onImportPackageItemsCompleted` | `Action<string[] items>` (event ではなく Action) | 選択された個別アイテムの import 完了 |
| `importPackageCancelled` | `ImportPackageCallback(string packageName)` | ユーザーがダイアログでキャンセル |
| `importPackageFailed` | `ImportPackageFailedCallback(string packageName, string errorMessage)` | import 失敗 |

注意:

- これらは **Package Manager (UPM, `Packages/manifest.json`) には発火しない**。
  `AssetDatabase.ImportPackage(path, interactive)` 経由の `.unitypackage` 限定
  (`AssetDatabase.bindings.cs:810-830`)
- UPM パッケージの追加・削除を捕捉したい場合は `UnityEditor.PackageManager.Events`
  (本ドキュメント対象外) を使う
- `importPackageStarted` 中は AssetDatabase が import モードなので、
  内部で `ImportAsset` 等の呼出は禁止 (`PreventExecutionInState` で
  `ManagedException` がスロー)

---

## 4. EditorApplication.projectChanged

### 4.1 シグネチャ

`EditorApplication.cs:236-241`:

```csharp
public static event Action projectChanged;   // 引数なし
```

`EditorApplication.cs:442-451` の `Internal_CallProjectHasChanged()` は
ネイティブから `[RequiredByNativeCode]` で呼び出され、subscribed delegate を
順に invoke する。

### 4.2 何が発火させるか

ネイティブのトリガ点 (`Editor\Src\Selection\SceneInspector.cpp:866-876`):

```cpp
void SceneTracker::ProjectHasChanged()
{
    ...
    Scripting::UnityEditor::EditorApplicationProxy::Internal_CallProjectHasChanged();
}
```

つまり「SceneTracker がプロジェクト変更を観測した時」。具体的には公式ドキュメント:

> "creating, renaming, or reparenting assets, as well as moving or renaming
> folders in the project... fires during the next update of the editor application"

要点:

- **OnPostprocessAllAssets と同じ契機で発火**するが、独立したイベント
- **次の Editor Update で発火** (即時ではない) → batching され**1 イベント =
  複数操作**になりがち
- **どのアセットが変わったか情報なし** (引数なし)
- `HideFlags.HideInHierarchy` のアセットは発火させない

### 4.3 OnPostprocessAllAssets との関係

| 観点 | OnPostprocessAllAssets | EditorApplication.projectChanged |
|------|----------------------|--------------------------------|
| 引数 | 4 配列 + bool | なし |
| 粒度 | 何がどう変わったか分かる | 「何かが変わった」だけ |
| 用途 | データ DB の差分更新 | UI の Repaint, ResetViews |
| 呼出順 | 先 (import 完了直後) | 後 (次 Update tick) |
| 派生クラス必要 | `AssetPostprocessor` 派生が必要 | event 購読のみ |

ProjectBrowser 自体の使い方 (`ProjectBrowser.cs:248`, `:454`):

```csharp
EditorApplication.projectChanged += OnProjectChanged;
// ...
private void OnProjectChanged() { ResetViews(); }
```

→ Unity 公式の ProjectBrowser も**差分情報なしで全リセット**している。
これがシンプル路線。詳細な差分更新が必要なら `OnPostprocessAllAssets` を使う。

---

## 5. AssetModificationProcessor

`AssetModificationProcessor.cs` 全体。全メソッドが **`static`**、
派生クラス名は何でも良く、シグネチャでネイティブが検出する。

### 5.1 全メソッド一覧

| Method | シグネチャ | 戻り値の意味 |
|--------|----------|------------|
| `OnWillCreateAsset` | `static void OnWillCreateAsset(string path)` | 戻り値なし。`.meta` 含む新規アセット生成直前 (`AssetModificationProcessor.cs:96`) |
| `OnWillSaveAssets` | `static string[] OnWillSaveAssets(string[] paths)` | 実際に保存すべきパス配列を返す。空配列なら全部キャンセル (`:137-194`) |
| `OnWillMoveAsset` | `static AssetMoveResult OnWillMoveAsset(string fromPath, string toPath)` | `DidNotMove` / `FailedMove` / `DidMove`。複数 callback の戻り値は `\|=` で OR 結合 (`:197-218`) |
| `OnWillDeleteAsset` | `static AssetDeleteResult OnWillDeleteAsset(string assetPath, RemoveAssetOptions options)` | `DidNotDelete` / `FailedDelete` / `DidDelete`。VCS hook より前に走り、いずれかが `DidDelete` 系を返すと Unity 側の物理削除をスキップ (`:221-246`) |
| `FileModeChanged` | `static void FileModeChanged(string[] assets, FileMode mode)` | (内部用) `:116` |
| `IsOpenForEdit` (multi) | `static bool IsOpenForEdit(string[] assetOrMetaFilePaths, List<string> outNotEditablePaths, StatusQueryOptions statusQueryOptions)` | true = 全部編集可。false = 1 つ以上編集不可 (out リストに記入) (`:330-376`) |
| `IsOpenForEdit` (legacy) | `static bool IsOpenForEdit(string assetOrMetaFilePath, out string message)` | true = 編集可 (`:374`) |
| `CanOpenForEdit` (multi/legacy) | `IsOpenForEdit` と同形 | 同上、`canOpenForEditVariant=true` (`:320-323`) |
| `MakeEditable` | `static bool MakeEditable(string[] paths, string prompt, List<string> outNotEditablePaths)` | true = checkout 等成功 (`:594-608`) |
| `OnStatusUpdated` | `static void OnStatusUpdated()` | 戻り値なし。VCS ステータス更新後 (`:546-564`) |

### 5.2 検出メカニズム

`AssetModificationProcessor.cs:79-92`:

```csharp
static System.Collections.Generic.IEnumerable<System.Type> AssetModificationProcessors
{
    get
    {
        if (assetModificationProcessors == null)
        {
            List<Type> processors = new List<Type>();
            processors.AddRange(TypeCache.GetTypesDerivedFrom<AssetModificationProcessor>());
            assetModificationProcessors = processors.ToArray();
        }
        return assetModificationProcessors;
    }
}
```

- `AssetModificationProcessor` 派生クラスを `TypeCache` で発見
- 各候補メソッドは `BindingFlags.Static | Public | NonPublic` で reflection 取得
- 引数型と戻り値型を `CheckArgumentTypesAndReturnType` で厳格チェック、
  不一致は **`Debug.LogWarning`** が出る (`:28, :51`)

### 5.3 注意

- `OnWillMoveAsset` で `AssetMoveResult.FailedMove` を返すと Unity は移動を諦める
- `OnWillDeleteAsset` で `AssetDeleteResult.DidDelete` を返した場合、Unity は
  物理削除を**しない** (callback 側が自分で削除した想定)
- `OnWillCreateAsset` は `.meta` の生成にも反応する → ノイズ多
- 全 callback は**メインスレッドで同期実行**、重い処理を書くと Editor が固まる

---

## 6. 排他制御

### 6.1 worker process の検出

`AssetDatabase.bindings.cs:990-991`:

```csharp
[FreeFunction("AssetDatabase::IsAssetImportProcess")]
public extern static bool IsAssetImportWorkerProcess();
```

公式ドキュメントの要点:

- Asset Import Worker は**別プロセス**で並列に import を回す
- 各 worker は独自の global state を持ち、メインプロセスとは同期されない
- worker 内で static フィールドや global cache を書き換えると inconsistency

→ `[InitializeOnLoad]` や `[InitializeOnLoadMethod]` で AssetDatabase に
ハンドラを登録する系のコードは、必ず冒頭で:

```csharp
if (AssetDatabase.IsAssetImportWorkerProcess())
    return;
```

### 6.2 PreventExecutionInState 一覧

`AssetDatabase.bindings.cs:66-76`:

```csharp
internal enum AssetDatabasePreventExecution
{
    kNoAssetDatabaseRestriction = 0,
    kImportingAsset = 1 << 0,                  // import 中
    kImportingInWorkerProcess = 1 << 1,        // worker process 内
    kPreventCustomDependencyChanges = 1 << 2,
    kGatheringDependenciesFromSourceFile = 1 << 3,
    kPreventForceReserializeAssets = 1 << 4,
    kDomainBackup = 1 << 5,
}
```

つまり以下の状態は**特に**操作禁止:

| 状態 | 禁止される代表 API |
|-----|-----------------|
| `kImportingAsset` (import 中) | `Refresh()`, `StartAssetEditing()`, `SaveAssets()`, `MoveAsset`, `DeleteAsset`, `CreateAsset` |
| `kImportingInWorkerProcess` | ほぼ全ての書き込み系 + `CreateFolder` (`AssetDatabase.bindings.cs:144`) |
| `kGatheringDependenciesFromSourceFile` | `LoadAssetAtPath`, `LoadMainAssetAtPath`, `CreateAsset`, `LoadObjectAsync` |
| `kDomainBackup` | `LoadAssetAtPath` |

違反すると `ManagedException` or `Error log` がでる (severity 別)。

### 6.3 「refreshing 中の禁止操作」について

ユーザーがメモした「`AssetDatabase.refreshing` プロパティ」は **Unity 6.1 の
public API には存在しない**。Grep で `IsRefreshing` / `isRefreshing` /
`refreshing =>` は 0 ヒット。代わりに使うのは:

- `AssetDatabase.IsAssetImportWorkerProcess()` ← worker かどうかチェック
- ネイティブの `PreventExecutionInState` 機構が自動で**例外を投げてくれる**

つまり「自前で refreshing フラグを見る」より、**禁止操作を呼ばない設計**にする
ほうが正しい。具体的には:

- `OnPostprocessAllAssets` 内で `Refresh()` / `StartAssetEditing()` 呼出禁止
  (上記 `kImportingAsset` 違反)
- `OnPostprocessAllAssets` 内では `LoadAssetAtPath`, `GetMainAssetTypeAtPath`,
  `FindAssets` などの**読み取り系は OK** (上記 enum に含まれない)
- ただし `LoadAssetAtPath` は `kGatheringDependenciesFromSourceFile` 中は禁止
  (= ScriptedImporter の `GatherDependenciesFromSourceFile` から呼ばない)

---

## 7. Unity 6 新 API (Lazy / Async / Experimental)

### 7.1 AssetDatabase.LoadObjectAsync

`AssetDatabase.bindings.cs:803-805`:

```csharp
public extern static AssetDatabaseLoadOperation LoadObjectAsync(string assetPath, long localId);
```

- 戻り値 `AssetDatabaseLoadOperation : AsyncOperation` (`:96-110`)
- `op.LoadedObject` で結果取得、`op.isDone` で完了ポーリング
- ScriptedImporter の `GatherDependenciesFromSourceFile` 中・import 中は禁止

### 7.2 AssetDatabase.RefreshImportMode (Unity 6 新設)

`AssetDatabase.bindings.cs:1042-1064`:

```csharp
public enum RefreshImportMode
{
    InProcess = 0,
    OutOfProcessPerQueue = 1   // ← Unity 6 の並列 import
}
public extern static RefreshImportMode ActiveRefreshImportMode { get; set; }
public extern static int DesiredWorkerCount { get; set; }
public extern static void ForceToDesiredWorkerCount();
```

並列 import のワーカー数を制御。Worker stats は `WorkerStats` struct
(`:1069-1078`) で取得可能。

### 7.3 AssetDatabaseExperimental.OnDemandMode

`AssetDatabaseExperimental.bindings.cs:68-73, 143-147`:

```csharp
public enum OnDemandMode
{
    Off = 0,
    Lazy = 1,        // ← lazy import (アクセス時まで import 遅延)
    Background = 2
}
public extern static OnDemandMode ActiveOnDemandMode { get; set; }
```

`Lazy` / `Background` モードでは artifact が遅延生成される。
ProjectBrowser は icon / preview を要求した時に始めて import が走るので、
**`AssetPreview.GetAssetPreview()` の戻り値が暫定的に null になる**ことがある。
ステータスは `GetOnDemandArtifactProgress(ArtifactKey)` でポーリング。

### 7.4 AssetsModifiedProcessor (Experimental)

`AssetsModifiedProcessor.cs:7-36`:

```csharp
namespace UnityEditor.Experimental
{
    public abstract class AssetsModifiedProcessor
    {
        protected abstract void OnAssetsModified(
            string[] changedAssets,
            string[] addedAssets,
            string[] deletedAssets,
            AssetMoveInfo[] movedAssets);

        protected void ReportAssetChanged(string assetChanged);
    }
}
```

- **import が走る前**に呼ばれる (`AssetDatabase.bindings.cs:1021-1040`)
- `ReportAssetChanged(path)` を呼ぶと、そのアセットも import 対象に追加できる
- `AssetMoveInfo` は `(sourceAssetPath, destinationAssetPath)` の struct
- 「move は `.meta` も一緒に動かないと検出されない」と注釈あり
  (`AssetsModifiedProcessor.cs:25`)
- 用途: import 前にプロジェクトの状態を伺い知る、追加 import を仕掛ける
- ProjectBrowser のリアルタイム追従なら `OnPostprocessAllAssets` で十分。
  AssetsModifiedProcessor は import を**動的に増やす**ための仕組みなので
  対象外でよい

### 7.5 GlobalArtifactVersion (Unity 6)

`AssetDatabase.bindings.cs:844-852`:

```csharp
public extern static UInt32 GlobalArtifactDependencyVersion { get; }
public extern static UInt32 GlobalArtifactProcessedVersion { get; }
```

「全 artifact の世代カウンタ」。`EditorApplication.update` で前回値と比較すれば
「何かが import された」をポーリング検出できる (ただし projectChanged で
十分なので冗長)。

---

## 8. ProjectBrowser 更新経路

### 8.1 公式 ProjectBrowser の購読

`ProjectBrowser.cs:244-260` (OnEnable):

```csharp
EditorApplication.projectChanged += OnProjectChanged;
EditorApplication.pauseStateChanged += OnPauseStateChanged;
EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
EditorApplication.assetLabelsChanged += OnAssetLabelsChanged;
EditorApplication.assetBundleNameChanged += OnAssetBundleNameChanged;
AssemblyReloadEvents.afterAssemblyReload += OnAfterAssemblyReload;
```

`ProjectBrowser.cs:454-457`:

```csharp
private void OnProjectChanged()
{
    ResetViews();   // ← 全 ListArea / FolderTree を ReloadData
}
```

### 8.2 アセット追加 → 表示反映までのコールチェーン

```
[1] ファイルが Assets/ 配下に作られる (外部ツール or Unity の CreateAsset)
        ↓ (Unity Editor がフォーカス取得 or AssetDatabase.Refresh 明示呼出)
[2] ネイティブ: ファイルウォッチャ / Refresh が変更検出
        ↓
[3] AssetModificationProcessor.OnWillCreateAsset / OnWillMoveAsset 等 (前処理)
        ↓
[4] AssetsModifiedProcessor.OnAssetsModified (import 前のフック、experimental)
        ↓
[5] ネイティブ: 各 importer が走る (ScriptedImporter, TextureImporter, ...)
        - 個別 postprocess: OnPreprocessTexture, OnPostprocessTexture, ...
        ↓
[6] AssetPostprocessor.OnPostprocessAllAssets (全アセット import 完了直後)
        - importedAssets / deletedAssets / movedAssets / movedFromAssetPaths
        ↓
[7] ネイティブ SceneTracker::ProjectHasChanged()
    → Internal_CallProjectHasChanged()
        ↓
[8] EditorApplication.projectChanged 発火 (次の Editor Update tick)
        ↓
[9] ProjectBrowser.OnProjectChanged() → ResetViews()
        - m_FolderTree.ReloadData()
        - InitListArea()
        - RefreshSelectedPath()
        ↓
[10] EditorWindow.OnGUI / Repaint で表示
```

ポイント:

- (6) と (8) は**ペア**で必ず両方発火
- (6) は import 直後の同期コールバック、(8) は次フレーム
- (6) で managed DB を更新 → (8) で UI を Repaint、が最適な分業

---

## 9. Isuzu ProjectBrowser に実装すべき購読パターン

### 9.1 データベース不変条件

`ProjectBrowserDatabase.cs` 現状の不変条件を整理:

| 条件 | 保証元 |
|------|-------|
| `EntriesByGuid[guid].Guid == guid` | `AddOrUpdateEntry` |
| folder の `ChildGuidsByFolderGuid[guid]` が常に存在 | `AddOrUpdateEntry` / `BuildIndex` |
| 子 guid は親 folder の `ChildGuidsByFolderGuid` に必ず登録される | `AddOrUpdateEntry` |
| 削除時は親の siblings からも除去 | `RemoveEntry` |
| 移動時は old parent の siblings から除去、new parent に追加 | `MoveEntry` |
| `RootFolderGuids` は `Assets/`, `Packages/`, `Packages/com.*` の root | `BuildIndex` + `AddOrUpdateEntry` |

差分更新で**壊れ得る箇所**:

- `MoveEntry` の `AssetDatabase.AssetPathToGUID(oldParentPath)` は古いパスでも
  `IncludeRecentlyDeletedAssets` を渡さないとフォルダ単位の移動で空文字が返ることがある
- `EnsureIntermediateFolders` は `BuildIndex` でしか呼ばれていない →
  Package を後から追加した時に Packages/com.foo の中間 folder エントリが作られない
  リスクあり

### 9.2 推奨購読パターン

```csharp
private sealed class PostProcessor : AssetPostprocessor
{
    // didDomainReload を取りたければこちらのみ実装する (両方書くと 2 回呼ばれる)
    private static void OnPostprocessAllAssets(
        string[] importedAssets,
        string[] deletedAssets,
        string[] movedAssets,
        string[] movedFromAssetPaths,
        bool didDomainReload)
    {
        // (a) worker process では何もしない
        if (AssetDatabase.IsAssetImportWorkerProcess())
            return;

        // (b) domain reload 直後は index を全捨て → 再構築
        if (didDomainReload)
        {
            ProjectBrowserDatabase.Rebuild();   // BuildIndex を呼び直す
            return;
        }

        // (c) 通常の差分更新
        ProjectBrowserDatabase.ApplyDelta(
            importedAssets, deletedAssets, movedAssets, movedFromAssetPaths);
    }
}
```

UI 側は別経路で:

```csharp
private void OnEnable()
{
    EditorApplication.projectChanged += OnProjectChanged;
    ProjectBrowserDatabase.OnDataChanged += OnDatabaseChanged;
}

private void OnProjectChanged() => Repaint();   // 全リセットはしない、Repaint だけ
private void OnDatabaseChanged() => Repaint();  // 差分反映済の DB を再描画
```

### 9.3 排他制御 (callback 内の禁止事項)

`OnPostprocessAllAssets` の中で**やってはいけない**:

| 禁止操作 | 理由 |
|---------|------|
| `AssetDatabase.Refresh()` | `kImportingAsset` で `Error` ログ |
| `AssetDatabase.StartAssetEditing()` | 同上 |
| `AssetDatabase.ImportAsset(path)` | 部分的に許される (再帰呼出) が無限ループ要注意 |
| `AssetDatabase.SaveAssets()` | `kImportingAsset` で `Error` |
| 重い `LoadAllAssetsAtPath` を全件 | 引数の配列だけに対して走らせる |
| UI を直接触る (`window.Repaint()` を main thread 以外から) | main thread 保証無いケース |

**やって OK**:

- `AssetDatabase.GUIDToAssetPath` / `AssetPathToGUID`
- `AssetDatabase.IsValidFolder` / `GetMainAssetTypeAtPath`
- `AssetDatabase.LoadAssetAtPath` (gathering 中でなければ)
- `AssetImporter.GetAtPath`
- managed cache の更新, イベント発火

### 9.4 リアルタイム追従のための追加フック

外部ファイル変更 (Explorer での貼り付け等) は Editor が**フォーカスを取得するまで
検出されない**。これを早めたいなら:

```csharp
[InitializeOnLoad]
internal static class FocusTrigger
{
    static FocusTrigger()
    {
        if (AssetDatabase.IsAssetImportWorkerProcess()) return;

        EditorApplication.focusChanged += focused =>
        {
            if (focused)
                AssetDatabase.Refresh();
        };
    }
}
```

→ ただし Unity の "Auto Refresh" preference が ON ならデフォルトで同じ事をする。
OFF 環境のユーザー向けの保険。

### 9.5 IsuzuProjectBrowser 改善チェックリスト

現状の `ProjectBrowserDatabase.cs:867-919` をベースに:

1. **`didDomainReload` 版に切り替え** (現状: legacy 4 引数版を使用)。
   reload 後に index を再構築できる
2. **`IsAssetImportWorkerProcess()` early return を追加**
3. **削除パス → guid の逆引きを O(N)** で線形検索 (`:885-887` `FirstOrDefault`)
   → `pathToGuid` Dictionary を併設して O(1) に
4. **`movedAssets` のあとに `importedAssets` を処理** している現状は問題なし
   (move 先パスは既に確定している)。ただし**`deletedAssets` →
   `movedAssets` → `importedAssets` の順**にすると干渉が一番少ない
5. **`EnsureIntermediateFolders` を `AddOrUpdateEntry` 内でも呼ぶ**
   → Package 追加で中間 folder が抜ける問題を解決
6. **`UI Repaint` は `EditorApplication.projectChanged` 側で**
   `ProjectBrowserWindow.Repaint()`。データ更新と UI 更新を分離
7. **`ProjectBrowserDatabase.OnDataChanged` は import 中の同期コール**。
   購読側が重い処理を書くと editor が固まるので、`EditorApplication.delayCall`
   経由で deferred 化するのが安全

---

## 付録: ネイティブ → managed のコールバック一覧 (要点のみ)

| ネイティブ呼出 | managed エントリ | 用途 |
|---------------|---------------|------|
| `PostprocessAllAssets` | `AssetPostprocessingInternal.PostprocessAllAssets` (`:382`) | OnPostprocessAllAssets ディスパッチ |
| `InitPostprocessors` / `CleanupPostprocessors` | `:541`, `:571` | per-asset import の前後 |
| `OnSourceAssetsModified` | `AssetDatabase.bindings.cs:1021` | AssetsModifiedProcessor 用 |
| `Internal_CallProjectHasChanged` | `EditorApplication.cs:443` | projectChanged 発火 |
| `Internal_CallImportPackageStarted/Completed/Cancelled/Failed` | `AssetDatabase.cs:54-86` | .unitypackage |
| `OnWillCreateAsset` | `AssetModificationProcessor.cs:96` | meta 含む新規 |
| `OnWillSaveAssets` | `:137` | Save 前 (キャンセル可) |
| `OnWillMoveAsset` | `:197` | Move 前 |
| `OnWillDeleteAsset` / `OnWillDeleteAssets` | `:221`, `:249` | Delete 前 |
| `FileModeChanged` | `:116` | text/binary 切替 |
| `OnStatusUpdated` | `:546` | VCS ステータス再取得後 |
