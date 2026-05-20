# Unity 公式 SearchFilter 完全仕様

調査対象 (Unity 6.1 ソース):
- `H:\Unity Projects\UnitySource\Editor\Mono\ProjectBrowser\SearchFilter.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\SearchUtility.cs` (DSL パーサ本体)
- `H:\Unity Projects\UnitySource\Editor\Mono\ProjectBrowser\SavedSearchFilter.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\ProjectBrowser\CachedFilteredHierachy.cs` ("Hierachy" 綴り)
- `H:\Unity Projects\UnitySource\Editor\Mono\ProjectBrowser\GlobSearchUtilities.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\ProjectBrowser\SearchableEditorWindow.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\ProjectBrowser\ProjectBrowser.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\AssetDatabase\AssetDatabaseSearching.cs`
- `H:\Unity Projects\UnitySource\Editor\Mono\AssetPipeline\ImportLog.bindings.cs`

---

## 1. SearchFilter フィールド全表

`SearchFilter.cs:34-90` で `[SerializeField]` として宣言され、`SearchFilter.cs:73-90` がプロパティ。

| Field (private) | プロパティ | 型 | Prefix DSL | 用途 / 解釈ルール |
| --- | --- | --- | --- | --- |
| `m_NameFilter` | `nameFilter` | `string` | (なし、prefix にマッチしない token を連結) | 名前部分一致。複数 token は空白でつなぐ (`SearchUtility.cs:79`) |
| `m_ClassNames` | `classNames` | `string[]` | `t:<Type>` | 型名 (例 `t:Texture2D` `t:MonoScript`)。複数指定で AND。`SearchUtility.cs:97-104` |
| `m_AssetLabels` | `assetLabels` | `string[]` | `l:<Label>` | AssetLabel フィルタ。`AssetDatabase.GetAllLabels()` から候補生成。`SearchUtility.cs:107-114`, `ProjectBrowser.cs:957-976` |
| `m_AssetBundleNames` | `assetBundleNames` | `string[]` | `b:<name>` | AssetBundle 名フィルタ。`SearchUtility.cs:138-145` |
| `m_ReferencingInstanceIDs` | `referencingInstanceIDs` | `int[]` | `ref:<id>` / `ref:<id>:<path>` / `ref:"path"` | 参照元検索。id 直指定または asset path から `LoadMainAssetAtPath` で id 解決。`SearchUtility.cs:148-194` |
| `m_SceneHandles` | `sceneHandles` | `int[]` | (DSL 未対応、API のみ) | Scene 内検索でターゲットシーンを限定。`CachedFilteredHierachy.cs:294-298` |
| `m_ShowAllHits` | `showAllHits` | `bool` | (DSL 未対応) | true = OR 結合 / false = AND 結合。`SearchableEditorWindow.cs:29` で `SearchMode.All` 時のみ true |
| `m_SkipHidden` | `skipHidden` | `bool` | (DSL 未対応) | Hidden パッケージをスキップ。`ProjectBrowser.cs:1023` |
| `m_SearchArea` | `searchArea` | `SearchArea` enum | `a:all` / `a:assets` / `a:packages` | 検索範囲。`SearchUtility.cs:117-135` |
| `m_Folders` | `folders` | `string[]` | (DSL 未対応、フォルダツリー選択経由) | `SearchArea.SelectedFolders` 時に限定するフォルダパス。`ProjectBrowser.cs:1331-1333` |
| `m_Globs` | `globs` | `string[]` | `glob:<pattern>` (`"`囲み可) | glob → regex 展開。`SearchUtility.cs:197-213`, `GlobSearchUtilities.cs:33-48` |
| `m_ProductIds` | `productIds` | `int[]` | `assetorigin.productid:<id>` (出力時) | AssetStore 由来 product id。出力のみ `SearchFilter.cs:331` (入力 DSL は無い) |
| `m_AnyWithAssetOrigin` | `anyWithAssetOrigin` | `bool` | (DSL 未対応) | AssetOrigin を持つアセットをすべて拾うフラグ |
| `m_OriginalText` | `originalText` | `string` | — | パース前の生検索文字列を保持 (`SearchUtility.cs:30`) |
| `m_ImportLogFlags` | `importLogFlags` | `ImportLogFlags` (Error/Warning) | `i:all` / `i:errors` / `i:warnings` | インポート時のエラー/警告フィルタ。token 定数は `ImportLog.bindings.cs:24-27` |
| `m_FilterByTypeIntersection` | `filterByTypeIntersection` (internal) | `bool` | (DSL 未対応) | 型フィルタを「交差」で評価するか |

### 状態判定 `SearchFilter.GetState()` (`SearchFilter.cs:115-147`)

優先順位:
1. `isSearchActive` (= name/labels/classNames/bundles/globs/productIds/refs/importLog のどれか) かつ `foldersActive` & `SearchArea.SelectedFolders` → `SearchingInFolders`
2. `isSearchActive` のみ → `searchArea` に応じて `SearchingInAssetsOnly` / `SearchingInPackagesOnly` / `SearchingInAllAssets`
3. `foldersActive` のみ → `FolderBrowsing`
4. それ以外 → `EmptySearchFilter`

`m_SceneHandles` と `m_Folders` 単体だけでは `isSearchActive` にカウントされない点が要注意 (`SearchFilter.cs:117-126`)。

---

## 2. DSL 構文

### パース実装

`SearchUtility.ParseSearchString` (`SearchUtility.cs:24-84`) が起点。

1. `RemoveUnwantedWhitespaces` で `": "` を `":"` に正規化 (`SearchUtility.cs:10-14`)。
2. 区切り文字は `" \t,*?"` (`SearchUtility.cs:38`)。`*` `?` が「区切り」扱いになる点が要注意 (= wildcard 自体は走らない、区切られて name token になる)。
3. ダブルクォート `"..."` で囲まれた範囲は分割を保留 (`SearchUtility.cs:51-64`)。
4. 各 token を `CheckForKeyWords` に渡し、マッチしなければ `nameFilter` に連結 (`SearchUtility.cs:76-80`)。
5. token は `prefix:value` または `prefix=value` をサポート (`SearchUtility.cs:86-90`)。`=` は SearchService エンジンが上書きされている場合のみ。

### 全 prefix 一覧

| Prefix | 例 | 処理 (ファイル:行) | 備考 |
| --- | --- | --- | --- |
| `t:` | `t:Texture2D` | `SearchUtility.cs:97-104` | classNames に追加 (複数可) |
| `l:` | `l:architecture` | `SearchUtility.cs:107-114` | assetLabels に追加 |
| `a:` | `a:all` / `a:assets` / `a:packages` | `SearchUtility.cs:117-135` | searchArea 切替 (大小区別なし) |
| `b:` | `b:materialBundle` | `SearchUtility.cs:138-145` | assetBundleNames に追加 |
| `ref:` | `ref:1234` / `ref:1234:Assets/Foo.prefab` / `ref:"Assets/With Space.prefab"` | `SearchUtility.cs:148-194` | instanceID 直指定、または assetPath → `LoadMainAssetAtPath` で解決。失敗時 `Assets/` プレフィックス補正もトライ |
| `glob:` | `glob:Assets/**/*.{png|PNG}` / `glob:"Assets/Art/**"` | `SearchUtility.cs:197-213`, `GlobSearchUtilities.cs:33-48` | クォート対応。複数追加可 |
| `i:` | `i:errors` / `i:warnings` / `i:all` | `SearchUtility.cs:215-233` (token は `ImportLog.bindings.cs:24-27`) | ImportLogFlags 切替 |

### コメントだけ残る prefix (実装なし or 別経路)

`SearchUtility.cs:16-23` のドキュメントコメントには次も列挙されているが、本ファイルの `CheckForKeyWords` には実装されていない:

- `v:versionState` — VCS 状態 (modified 等)。`HierarchyProperty` のネイティブ側で処理されると推測 (本パーサに分岐なし)
- `s:softLockState` — ソフトロック状態。同上

→ Isuzu 版で再現する必要は薄い。

### 出力 (FilterToSearchFieldString) `SearchFilter.cs:320-347`

逆変換は次の prefix を吐く:
- `t:` `l:` (SearchService エンジン上書き時のみ `=`)
- `b:`, `glob:"..."`, `assetorigin.productid:"..."`
- `i:all` / `i:errors` / `i:warnings`

`folders` `referencingInstanceIDs` `sceneHandles` 等は出力に含まれない (内部状態のみ)。

### 分割関数 `SearchFilter.Split` (`SearchFilter.cs:386-398`)

`"\".+?\"|\\S+"` の Regex で「クォート囲みは 1 token、それ以外は非空白を 1 token」に分解、クォートは除去される。

---

## 3. GlobSearchUtilities

`GlobSearchUtilities.cs:10-48`。glob → regex 変換ロジック:

1. `Regex.Escape(glob)` で全文字エスケープ。
2. 基本記号置換 (`k_BasicSymbolsRegex` 経由):
   | glob | regex 置換 (`GlobSearchUtilities.cs:14-29`) |
   | --- | --- |
   | `**/` | `(.+/)?` (任意の階層、末尾は `/`) |
   | `**` | `.*` (任意 0+) |
   | `*` | `[^/]*` (`/` を跨がない) |
   | `?` | `[^/]` |
   | `[abc]` | `[abc]` (そのまま) |
3. 複合記号 (`k_ComplexSymbolsRegex` 経由) — `(a|b|c)` を後段で再度パース (`GlobSearchUtilities.cs:11`, `:30`)。基本記号を先に解いてから OR グループを解く 2 パス。
4. 最終フォーマット: `^(.+/)?{regex}/?$` (`GlobSearchUtilities.cs:47`)
   - これにより `glob:Editor` は「任意の場所にある Editor フォルダ or ファイル」にマッチする (公式コメント `GlobSearchUtilities.cs:44-46`)。
5. `IsRegexValid` で `Regex.Match("", regex)` を試して例外を握る (`GlobSearchUtilities.cs:63-77`)。
6. 公開 API は拡張メソッド `SearchFilter.GlobToRegex()` (`GlobSearchUtilities.cs:79-82`) で `filter.globs` を変換した IEnumerable\<string\> を返す。

---

## 4. CachedFilteredHierachy

ファイル: `CachedFilteredHierachy.cs` (本体クラス名は `FilteredHierarchy`、スペル "Hierarchy" だがファイルは "Hierachy")。

### キャッシュ構造

- `FilterResult[] m_Results` — 全候補 (sub-assets 含む) (`:92`)
- `FilterResult[] m_VisibleItems` — UI 表示用サブセット (`:93`)
- `SearchFilter m_SearchFilter` (`:91`)
- `SearchService.SceneSearchSessionHandler m_SearchSessionHandler` — GameObject 検索エンジン (`:95`)

### Invalidation

`searchFilter` setter (`:128-136`) で `SearchFilter.SetNewFilter` が「実際に変化したか」を返し、変化時のみ `ResultsChanged()` が走る。

`ResultsChanged()` (`:459-503`):
1. `m_Results = new FilterResult[0]` で全消去。
2. 状態に応じて分岐 `AddResults()` (`:445-457`):
   - `FolderBrowsing` → `FolderBrowsing()` (`:358-443`) フォルダ内コンテンツ列挙 (sub-asset 並べ替え込み)
   - `SearchingInAllAssets/InAssetsOnly/InPackagesOnly` → `SearchAllAssets(area)` (`:258-321`)
   - `SearchingInFolders` → `SearchInFolders()` (`:323-356`)
   - `EmptySearchFilter` → 何もしない
3. 検索中は `EditorUtility.NaturalCompare` で name 昇順ソート (`:469`)。
4. `foldersFirst` フラグ ON でフォルダを前方に並べ替え (`:472-491`)。
5. 上限 `maxSearchAddCount = 12000` (`:100`)。

### 表示展開

`RefreshVisibleItems(List<int> expandedInstanceIDs)` (`:505-522`) で展開中の親や検索中の場合だけ sub-asset を `m_VisibleItems` に展開。

### IHierarchyProperty アダプタ

`FilteredHierarchyProperty` (`:559-730`) が `m_Results` 上を `Next/Previous/Find` で歩く。
- `CreateHierarchyPropertyForFilter` (`:564-571`) — Empty フィルタなら素の `HierarchyProperty`、それ以外は `FilteredHierarchyProperty` を返す。

---

## 5. SavedSearchFilter

ファイル: `SavedSearchFilter.cs`。`ScriptableSingleton<SavedSearchFilters>`。

### 永続化先

`[FilePathAttribute("SearchFilters", FilePathAttribute.Location.PreferencesFolder)]` (`SavedSearchFilter.cs:36`)
→ Unity preferences フォルダ (`%LOCALAPPDATA%/Unity/Editor/...` 系) の `SearchFilters` ファイル。**プロジェクト単位ではなくユーザー単位**。

`Save(saveAsText = true)` (`:478`) でテキスト形式 (yaml-like) 保存。

### データ構造

```csharp
[Serializable] class SavedFilter {
    string m_Name;
    int m_Depth;          // ツリー深度 (現状 m_AllowHierarchy=false で 0 or 1)
    float m_PreviewSize;  // -1 = 未指定
    int m_ID;             // ProjectWindowUtil.k_FavoritesStartInstanceID 以降の連番
    SearchFilter m_Filter;
}
```

リスト先頭 (depth 0) が固定の "Favorites" ルート (`:404-415`)。子は depth 1 以上。

### 主要 API (static)

| API | 用途 | 場所 |
| --- | --- | --- |
| `AddSavedFilter(name, filter, previewSize)` | 末尾に追加 | `:53-57` |
| `AddSavedFilterAfterInstanceID(...)` | 任意位置 / 子として追加 | `:59-63` |
| `RemoveSavedFilter(id)` | 子ごと削除 | `:65-68`, `:367-379` |
| `GetFilter(id)` | DeepClone を返す (元を破壊しない) | `:80-86`, `ObjectCopier.cs` で BinaryFormatter clone |
| `UpdateExistingSavedFilter(id, filter, previewSize)` | 上書き | `:134-137` |
| `MoveSavedFilter(...)` / `CanMoveSavedFilter(...)` | DnD 並び替え | `:166-174`, `:184-219`, `:221-255` |
| `ConvertToTreeView()` | TreeView 用 `SearchFilterTreeItem` ツリーを構築 | `:139-142`, `:441-474` |
| `AddChangeListener` / `RefreshSavedFilters` | 変更通知 | `:144-153` |

### 保存時クリーニング

`Add` 時 (`:308-314`) に `SearchingInAllAssets/InAssetsOnly/InPackagesOnly` 状態なら `folders` を消す → 「全体検索の Saved Filter は特定フォルダに紐付けない」というセマンティクス。

### Hierarchy フラグ

`m_AllowHierarchy = false` 固定 (`:47`)。ネスト保存は将来用で実質オフ。

### 検証

`ProjectBrowser.ValidateFilter` (`ProjectBrowser.cs:1523-1545`) で `FolderBrowsing`/`SearchingInFolders` 系の Saved Filter は対象フォルダが消えていれば自動削除する。

---

## 6. UI 表示 (検索チップ化)

### 重要な発見: ProjectBrowser は検索フィールド内に chip を描画しない

`ProjectBrowser.SearchField()` (`ProjectBrowser.cs:2449-2495`) は単なる `EditorGUI.ToolbarSearchField(...)` を呼ぶだけで、検索文字列はプレーンな 1 行テキスト。チップ風 UI は無く、`t:Texture2D l:Architecture` のような prefix 文字列がそのまま入力される。

### 関連 UI 要素

| 要素 | 役割 | 場所 |
| --- | --- | --- |
| `m_SearchFieldText` | テキストフィールド表示用 string (`m_SearchFilter.FilterToSearchFieldString()` で同期) | `ProjectBrowser.cs:117`, `:484`, `:548`, `:891` 他 |
| Search debounce | `searchUpdateDelaySeconds` 後に `m_SearchFilter.SearchFieldStringToFilter` を呼ぶ | `ProjectBrowser.cs:2491-2499` |
| `m_SearchAreaMenu` (`ExposablePopupMenu`) | 検索範囲 chip (All / In Assets / In Packages / Selected folders) | `ProjectBrowser.cs:616-662` |
| `m_BreadCrumbs` | フォルダパスのパンくず | `ProjectBrowser.cs:699` |
| `TypeListCallback` | Type chip ポップアップ (Wrench メニュー) → classNames を編集して FilterToSearchFieldString で再生成 | `ProjectBrowser.cs:876-895` |
| `AssetLabelListCallback` | Label chip ポップアップ | `ProjectBrowser.cs:897-915` |
| `LogTypeListCallback` | ImportLog chip ポップアップ | `ProjectBrowser.cs:917-935` |

つまり「chip 化」は Type/Label を選ぶ PopupList が **正解の検索フィールド文字列を生成し直す**方式。`FilterToSearchFieldString` (`SearchFilter.cs:320-347`) が唯一の formatter。

### SearchableEditorWindow との連携

`SearchableEditorWindow.cs:13-47` `CreateFilter(searchString, SearchMode)`:
- `SearchMode.All` で `SearchUtility.ParseSearchString` が `false` を返したら (= prefix がひとつもない)、nameFilter / classNames / assetLabels / assetBundleNames 全部に文字列を流し込み、`showAllHits = true` で OR 検索化する (`SearchableEditorWindow.cs:23-29`)。
- 個別モード (`Name`/`Type`/`Label`/`AssetBundleName`) は該当フィールドにだけ入れる (`:32-43`)。

`SearchableEditorWindow` は SceneHierarchy / ProjectBrowser の親クラスとして「グローバル検索同期」を提供 (`:271-294`):
- `SetSearchFilter(string, mode, setAll=true, delayed)` で「同じ `m_HierarchyType` の他のウインドウ」に伝播。
- `SearchForReferencesToInstanceID` (`:200-223`) → SceneHierarchy に `ref:` クエリを流し込む。

---

## 7. ProjectBrowser の検索切替挙動

### SetSearch エントリポイント

```csharp
// ProjectBrowser.cs:537-551
public void SetSearch(string searchString)        => SetSearch(SearchFilter.CreateSearchFilterFromString(searchString));
public void SetSearch(SearchFilter searchFilter)  { m_SearchFilter = searchFilter; m_SearchFieldText = ...; TopBarSearchSettingsChanged(); }
```

### ShowFolderContents (フォルダ切替)

`ProjectBrowser.cs:1007-1027` — 2-column ビューでフォルダクリック時:
1. `m_SearchFilter.ClearSearch()` で検索条件のみ消去 (folders 以外も)
2. `m_SearchFilter.folders = new[] { folderPath }` で対象フォルダ設定
3. `skipHidden` 同期
4. `FolderTree` 選択 → `FolderTreeSelectionChanged`

→ **フォルダブラウズと検索は同じ SearchFilter で表現** され、`folders` と検索 token は混在可。

### 検索エリア切替 (All / In Assets / In Packages / SubFolders)

`SetSearchViewState(state)` (`ProjectBrowser.cs:564-588`) で `m_SearchFilter.searchArea` を変えて `InitListArea()` 再実行。

`SearchButtonClickedCallback` (`:602-614`) が popup menu のラジオボタン化。`m_LastLocalAssetsSearchArea` で「最後に選んだローカル area」を記憶 (`:612`)。

### 検索フィールド入力フロー

```
ユーザー入力 → m_SearchFieldText 更新 (ProjectBrowser.cs:2488)
            → EditorApplication.CallDelayed(UpdateSearchDelayed, searchUpdateDelaySeconds)
            → UpdateSearchDelayed (`:2497-2503`)
                → m_SearchFilter.SearchFieldStringToFilter(m_SearchFieldText)
                    → ClearSearch + SearchUtility.ParseSearchString
                → SyncFilterGUI() — Type/Label popup の選択状態を再同期
                → TopBarSearchSettingsChanged()
                    → InitSearchMenu() + InitListArea()
```

`SearchableEditorWindow.SearchFieldGUI` 側 (`:300-380`) は debounce 250ms (`k_SearchTimerDelaySecs = 0.250f`)。

---

## 8. Isuzu ProjectBrowser に再現すべき仕様

### 必須レベル (公式と同じ DSL を提供する場合)

- `t:<Type>` — 型フィルタ。複数指定で AND
- `l:<Label>` — Label フィルタ
- `a:all` / `a:assets` / `a:packages` — 検索範囲
- `nameFilter` (prefix なし) — 部分一致

これらは `AssetDatabase.FindAssets(filter)` (`AssetDatabaseSearching.cs:13-29`) が **そのまま受け付ける**。`FindAssets` は内部で `SearchUtility.ParseSearchString` を呼ぶので、Isuzu 側で DSL を再パースする必要はなく、**ユーザー入力をそのまま `AssetDatabase.FindAssets` に渡せば 7 割の機能は自動で得られる**。

### 推奨レベル (実装コストが低い)

- `b:<bundle>` — `FindAssets` が処理してくれる
- `glob:<pattern>` — `FindAssets` 経由なら自動。独自実装する場合は `GlobSearchUtilities.GlobToRegex` 同等の `**/`, `**`, `*`, `?`, `[...]`, `(a|b)` 展開 + `^(.+/)?{re}/?$` ラップ
- `i:errors|warnings|all` — ImportLog API が必要

### 任意レベル (UX を上げる)

- Type/Label の **chip 風ポップアップ** (Wrench メニュー的) — 実装するなら `FilterToSearchFieldString` 相当の formatter を 1 関数で書く。`{prefix}{value}` を空白区切りで連結するだけ
- 検索範囲ラジオボタン (All / Assets / Packages / SubFolders)
- フォルダ選択と検索の同居 (= `m_Folders` + nameFilter)

### AssetDatabase.FindAssets で代替できない機能

- **`ref:<id>:<path>`** — instanceID 直指定の参照検索は `HierarchyProperty` 経由の低レベル API でしか動かない (`SearchUtility.cs:148-194` が `LoadMainAssetAtPath` で id 解決し、後段の native HierarchyProperty が消費する)。Isuzu 側で再現する場合は `AssetDatabase.GetDependencies` を逆引きする実装が必要 → コスト重。**初版では未対応で良い**。
- `v:` (VCS state) / `s:` (soft lock) — VCS バックエンドが要る。スコープ外。
- `sceneHandles` — Scene 検索専用。ProjectBrowser では不要。
- `assetorigin.productid:` — AssetStore 連携。スコープ外。

### Saved Search を残すかどうか

公式 `SavedSearchFilters` は:
- ScriptableSingleton + PreferencesFolder 保存 (= ユーザー単位)
- BinaryFormatter による DeepClone
- TreeView UI を別途構築

**判断**: 初版では **捨てる**。理由:
1. プロジェクト固有規約 (CLAUDE.md) で「永続データは `ProjectSettings/` に JSON 保存」と定義されており、`PreferencesFolder` 流は規約違反
2. BinaryFormatter は .NET 8 以降では obsolete。JSON で再設計すべき
3. Favorites 相当機能は HierarchyFavorites が既にあり、ツール間で機能が重複しやすい
4. 必要になれば `ProjectSettings/IsuzuProjectBrowser.json` に `[{name, query, area, folders}]` を持つだけで十分

### 推奨実装フロー

1. **第 1 段**: 検索フィールド 1 本 → `AssetDatabase.FindAssets(text, currentFolderArray)` で結果を流す。これだけで `t:` `l:` `b:` `glob:` `a:` が動く
2. **第 2 段**: Type / Label の popup chip を追加 → 内部で classNames/assetLabels の配列を持ち、`{nameFilter} t:Foo t:Bar l:X` の形に formatter で文字列化して FindAssets に渡す
3. **第 3 段**: 検索範囲ラジオ (All / Assets / Packages / SubFolders) を追加 → `searchInFolders` 引数を切替
4. **第 4 段** (任意): `i:errors` などのインポートログ chip

### `FilterToSearchFieldString` の最小実装イメージ

```csharp
// Isuzu 版 (Saved Search を捨てて folders/refs は別管理にする前提)
public static string FormatQuery(string nameFilter, IEnumerable<string> types, IEnumerable<string> labels, IEnumerable<string> bundles)
{
    var sb = new StringBuilder();
    if (!string.IsNullOrEmpty(nameFilter)) sb.Append(nameFilter);
    foreach (var t in types ?? Array.Empty<string>())   { if (sb.Length > 0) sb.Append(' '); sb.Append("t:").Append(t); }
    foreach (var l in labels ?? Array.Empty<string>())  { if (sb.Length > 0) sb.Append(' '); sb.Append("l:").Append(l); }
    foreach (var b in bundles ?? Array.Empty<string>()) { if (sb.Length > 0) sb.Append(' '); sb.Append("b:").Append(b); }
    return sb.ToString();
}
```

これを `AssetDatabase.FindAssets(query, folders)` に渡せば公式と同じ挙動になる。

---

## 9. その他のメモ

- `SearchFilter.Split` (`SearchFilter.cs:386-398`) は他所でも使われる汎用 token 分割。クォート保護付き。
- `SearchUtility.RemoveUnwantedWhitespaces` (`SearchUtility.cs:10-14`) は `t: Foo` (colon の後の空白) を `t:Foo` に矯正する。ユーザビリティのため Isuzu 版でも入れたい。
- ProjectBrowser の検索フィールドは **Esc 二回**で完全クリア (`SearchableEditorWindow.cs:336-337`, `:363-369`)。
- 同期検索は `SearchService.SceneSearch` が override されている場合のみ起動 (`SearchableEditorWindow.cs:131-165`)。Isuzu 版でカスタムサーチエンジンを足す予定が無ければ無視可。

---

# キーポイント 5 行サマリ

1. **DSL は SearchUtility.ParseSearchString が一手に担う** (`SearchUtility.cs:24-84`)。`t:` `l:` `a:` `b:` `ref:` `glob:` `i:` のみ実装、`v:` `s:` はコメントだけで未実装。
2. **`AssetDatabase.FindAssets(string)` が内部で同じパーサを呼ぶ** (`AssetDatabaseSearching.cs:18-29`) ので、ユーザー入力をそのまま渡せば DSL の大半は自動で動く ─ Isuzu 側で再実装不要。
3. **Glob は `**/` → `(.+/)?`, `**` → `.*`, `*` → `[^/]*`, `?` → `[^/]`, `(a|b)` 対応** を `^(.+/)?…/?$` で囲んだ regex (`GlobSearchUtilities.cs:14-48`)。
4. **検索フィールドは chip 描画なし**。`FilterToSearchFieldString` (`SearchFilter.cs:320-347`) で `t:Foo l:Bar` 形式の文字列を生成し、Type/Label の popup (`ProjectBrowser.cs:876-915`) がそれを書き換える方式。
5. **SavedSearchFilters はユーザー Preferences に BinaryFormatter で保存** (`SavedSearchFilter.cs:36`, `:503-529`)。プロジェクト規約 (`ProjectSettings/` に JSON) と衝突するので Isuzu 版では捨て、必要になれば JSON で再設計するのが筋。
