# Unity 6.1 / URP17 — カスタムProject Browser技術選定レポート

Unity 6.1 で大規模アセットを扱う Project Browser 風 EditorWindow を作る際の API 選定をまとめる。前提は C# 9+、UI Toolkit 主軸、Editor 専用。

## 1. UIフレームワーク: UI Toolkit を主、IMGUI を局所併用

**推奨:** UI Toolkit (`EditorWindow.rootVisualElement` + UXML/USS) をベースに、内部実装が IMGUI で固定されている要素 (`ObjectField` のピッカー、一部の `PropertyDrawer`) のみ `IMGUIContainer` でブリッジ。

**理由:** UI Toolkit は OnGUI のように毎フレーム再描画せず、必要時のみ再レイアウトする差分更新型。CSS 風の `:hover` / `:selected` 疑似状態、UI Builder によるレイアウト編集、UI Debugger によるツリー検証など、保守性が IMGUI を大幅に上回る。10,000 件のリストでも仮想化が効くため 60fps が現実的。

**リスク/落とし穴:** Unity 6 でも標準 Project / Hierarchy / Inspector の本体は依然 `IMGUIContainer` で構成されている。これは UI Toolkit で再現困難な機能 (特に `ObjectField` のドロップダウン、Drag&Drop の一部ハンドリング、`SerializedProperty` の自動表示) が残っているため。完全置換を狙わず、`IMGUIContainer` を逃げ道として確保する設計が安全。

## 2. AssetDatabase 列挙 & 監視

**推奨 (列挙):**
- 起動時の全列挙は `AssetDatabase.FindAssets("t:Object", new[]{"Assets"})` + `GUIDToAssetPath`。`GetAllAssetPaths` は Packages 配下も含み件数が膨張するためフィルタ用途には不向き。
- インタラクティブ検索は `UnityEditor.Search.SearchService.Request("t:texture foo", SearchFlags.Synchronous)` に委譲。QuickSearch のインデックスを利用でき、`p:`, `t:`, `l:`, `ref:` などのトークン構文がそのまま使える。

**推奨 (監視):**
- ファイル追加/削除/移動は `AssetPostprocessor.OnPostprocessAllAssets(imported, deleted, moved, movedFrom, didDomainReload)` 一択。インポート完了後に確実に呼ばれ、内部で `AssetDatabase` 操作も可能。
- 保存検知は `AssetModificationProcessor.OnWillSaveAssets`。VCS 連携や「保存前にメタ更新」用途で、列挙キャッシュ無効化には `OnPostprocessAllAssets` の方が適切。
- ドメインリロード越しの状態復元には `OnPostprocessAllAssets` の `didDomainReload == true` 分岐で初期化フックを兼用するのが定石。

**リスク:** `OnPostprocessAllAssets` は static メソッド限定、かつ大量移動時に 1 回で巨大配列が来る。差分マージは O(1) 想定で書くこと。`AssetModificationProcessor` は UI Toolkit の `.uxml`/`.uss` 保存時に呼ばれないバグ報告あり (Issue Tracker)、信頼源にしない。

## 3. サムネイル取得

**推奨:**
1. まず `AssetDatabase.GetCachedIcon(path)` を試す (即時、メインスレッド安全、Sprite/Prefab の小アイコンに有効)。
2. 大きいプレビューは `AssetPreview.GetAssetPreview(obj)`。返り値 null の間は `AssetPreview.IsLoadingAssetPreview(instanceID)` でポーリングし、`EditorApplication.update` でリペイント要求。
3. 型アイコンのフォールバックに `AssetPreview.GetMiniThumbnail(obj)` / `GetMiniTypeThumbnail(type)`。
4. キャッシュサイズは `AssetPreview.SetPreviewTextureCacheSize(N)` で 数千〜1万 に拡張 (デフォルト 100 は明らかに不足)。

**理由:** `AssetPreview` は非同期生成で、初回呼び出しでは null が返る仕様。ポーリングと再描画フックがセットで必要。サイズキャッシュを増やさないと、グリッドをスクロールするたびに同じプレビューが再生成されチラつく。

**リスク:** UI Toolkit の `Image.image` に直接 `Texture2D` を渡すと、内部で破棄された一時テクスチャを参照したまま `MissingReferenceException` を起こすケースがある。VisualElement に対しては `image.style.backgroundImage = new StyleBackground(tex)` を毎回新規 `StyleBackground` で代入し、`Background.FromTexture2D(tex)` を経由する経路が安全。

## 4. ドラッグ&ドロップ

**推奨:** UI Toolkit の `MouseDownEvent` → `MouseMoveEvent` で閾値超過を検知 → `DragAndDrop.PrepareStartDrag()` → `objectReferences` / `paths` をセット → `DragAndDrop.StartDrag(title)`。受け側は `DragUpdatedEvent` / `DragPerformEvent` を購読し、`DragAndDrop.visualMode = DragAndDropVisualMode.Copy` を設定。

**理由:** `DragAndDrop.objectReferences` と `paths` の両方を設定しておけば、Hierarchy / SceneView / Inspector / 既存 Project ウィンドウすべてが受け取れる。Unity 6 から UI Toolkit のドラッグイベントと従来 `DragAndDrop` クラスが完全に相互運用するようになり、ハイブリッド構成が公式パターン化された。

**リスク:** SceneView へのプレハブドロップは `objectReferences` に `GameObject` 参照 (プレハブアセット) が入っていることが必須。`paths` だけだと SceneView が無視する。逆に Hierarchy は `paths` でも動作。両方常に設定するのが無難。`MouseLeaveWindowEvent` を逃すと UI Toolkit 側のドラッグ状態が残る事故が報告されているため、`DragExitedEvent` で必ずクリーンアップ。

## 5. コンテキストメニュー

**推奨:** カスタム項目は `GenericMenu` + `ShowAsContext()`。**標準 Project 右クリックメニュー (Create サブメニュー、Show in Explorer 等) を再現する場合は `EditorUtility.DisplayPopupMenu(rect, "Assets/", null)`** を使い、`Selection.activeObject` を事前にセットしておく。

**理由:** Create メニューは `[MenuItem("Assets/Create/...")]` 経由でサードパーティが追加した項目を含むため、`GenericMenu` で手動再現するとエコシステム互換が壊れる。`"Assets/"` パスを `DisplayPopupMenu` に渡すと Unity が項目ツリーをそのまま流用してくれる。

**リスク:** `DisplayPopupMenu` は `MenuCommand` の `context` を渡せるが、複数選択時の挙動は内部実装依存。多くのメニュー項目は `Selection.objects` を読むので、メニュー表示前に必ず `Selection.objects = [...]` を更新する必要がある。

## 6. 検索・フィルタ

**推奨:** `UnityEditor.Search.SearchService` ベース。独自 Provider を `[SearchItemProvider]` 属性で登録 (`SearchProvider` の `fetchItems` を IEnumerator で実装し、`SearchAction` でクリック動作)。クエリ式パーサは `QueryEngine<T>` を流用可能で、`t:`, `l:`, `dir:` などのフィルタを手書きせず宣言できる。

**理由:** Unity 6 では QuickSearch が `com.unity.search` として標準化済み。SearchProvider を 1 つ作れば、自前 EditorWindow からも Spotlight 風グローバル検索からも同じデータが引ける。インクリメンタル/非同期結果にも対応。

**リスク:** SearchProvider の `fetchItems` は本来非同期想定 (`IEnumerator` で `null` を yield して次フレーム継続) だが、Synchronous 呼び出しで全件展開するとエディタが固まる。グリッド側ページングと噛み合わせるべし。

## 7. 永続化

**推奨:** `ProjectSettings/IsuzuProjectBrowser.json` に `EditorJsonUtility.ToJson(obj, prettyPrint:true)` で保存。トップレベルは `[Serializable] class Settings { List<FavoriteEntry> favorites; List<TagEntry> tags; int viewMode; }` のような POCO。

**理由:** `EditorJsonUtility` は `[SerializeReference]` と `UnityEngine.Object` 参照 (GUID 化はしないが instanceID 経由) を扱える唯一の組み合わせ。`JsonUtility` だと dict 不可。`SerializableDictionary<K,V>` はパッケージごとに実装が乱立しがちなので、`List<KeyValuePair>` + 起動時に Dictionary 化が最も移植性が高い。

**リスク:** `ProjectSettings/` は Library と違い VCS 管理対象なので、ユーザー個別設定 (最近開いたフォルダ等) は `UserSettings/` 配下に分離するか `EditorPrefs` に逃がす。Assets 配下に置くと .meta が増えるので避ける (CLAUDE.md 規約とも一致)。

## 8. パフォーマンス: 数万件アセットでの仮想化

**推奨:**
- リスト/詳細ビュー: `ListView` (`virtualizationMethod = FixedHeight`、`fixedItemHeight = 18` 等)。
- グリッド/タイルビュー: `ListView` を 1 行 = N タイル のラッパー要素として運用。各行を「N 個のタイルを横並びにした VisualElement」として `bindItem` に渡し、ウィンドウ幅変化時に N を再計算 → `RefreshItems()`。
- 列付き表示: `MultiColumnListView` (`FixedHeight` 限定で 60fps、`DynamicHeight` は全件 `bindItem` 呼び出しの落とし穴あり)。

**理由:** UI Toolkit の `ListView` は 10,000 件で実 VisualElement 47 個 / 12MB / 60fps を達成 (公式ベンチマーク)。同条件で非仮想化は 8fps / 300MB+。`MultiColumnListView` は横方向仮想化未対応なので、純粋なグリッドビューを `flex-direction: row` で組むと仮想化が壊れる — 必ず「行のリスト」として縦方向に流す。

**リスク:** `DynamicHeight` を選ぶと `bindItem` が全件呼ばれる挙動が現存。プレビューロードをトリガーするコードを `bindItem` に書くとサムネ要求が爆発するので、`FixedHeight` 一択。

## 9. 既存OSS実装の参考

- `Unity-Technologies/AssetBundles-Browser`: 古典的 IMGUI 実装。TreeView (`UnityEditor.IMGUI.Controls.TreeView`) の使い方と Drag&Drop 統合の参考になる。
- `baba-s/awesome-unity-open-source-on-github` 配下の Project Window 系: `EditorApplication.projectWindowItemOnGUI` を使ったオーバーレイ拡張が中心で、独立ウィンドウは少数派。完全代替は事実上 Unity アセットストア有償 (Project+, Selection Utility 等) に寄っている。
- `unity3d-rainbow-folders` パターン: フォルダ → アイコン マップを ScriptableObject に持ち `projectWindowItemOnGUI` で重ねる方式。自前 Browser でも同じデータソースを共有すると統一感が出る。

教訓: フル代替実装は OSS 圏では稀で、標準 Project Window へのオーバーレイ拡張が主流。独立 EditorWindow を作るなら「補助 Browser (お気に入り/タグ/最近)」に絞り、標準を置き換えない設計が現実的。

## 結論

UI Toolkit + `ListView` (`FixedHeight`) を骨格に、検索は `SearchService`、監視は `OnPostprocessAllAssets`、サムネは `AssetPreview` + キャッシュ拡張、ドラッグは `DragAndDrop` + UI Toolkit イベント、メニューは `DisplayPopupMenu("Assets/")` で標準互換、永続化は `ProjectSettings/*.json` + `EditorJsonUtility`。IMGUI は `IMGUIContainer` でのピンポイント併用に限定。完全な標準 Project Browser 置換は狙わず、補助 Browser として設計するのが最も費用対効果が高い。
