# Requirements: オリジナルHierarchyウィンドウ

## ゴール

Unity標準Hierarchyの代替として、UE5 World Outliner相当の使いやすさを持つ独自Hierarchyウィンドウを作成する。`MultiColumnHeaderList` 形式の多カラム表示を採用し、**仮想フォルダ** (GameObjectを増やさない論理整理) を最大の差別化機能とする。

## MVP機能要件

### M1. ウィンドウ基盤
- `Window > Isuzu > Hierarchy` メニューから開ける `EditorWindow`
- UI Toolkitベース (IMGUI不使用)
- レイアウト: Toolbar (上) + MultiColumnTreeView (中央) + StatusBar (下)
- カラーパレット・USS変数は ProjectBrowser のスタイル基準を踏襲

### M2. シーン階層表示
- マルチシーン対応 (`SceneManager.sceneCount`)。各シーンをルートノードとして表示
- 各シーン配下にRoot GameObject群をツリー表示
- 展開状態を保持
- `EditorApplication.hierarchyChanged` で自動更新 (debounce 50ms)
- `EditorSceneManager.sceneOpened/sceneClosed/activeSceneChangedInEditMode/newSceneCreated` を購読

### M3. 多カラム表示
- **必須カラム**: Visibility (アイコン) / Lock (アイコン) / Name (アイコン+ラベル) / Tag / Layer
- カラム幅はユーザーがドラッグでリサイズ可能
- カラム表示/非表示のトグル (右クリックヘッダー)

### M4. 仮想フォルダ
- 空白部分の右クリック → "Create Folder"。フォルダはツリーノードとして表示
- D&Dで GameObject / 他フォルダを移動可能
- フォルダ展開/折りたたみ
- フォルダ削除 (中身は削除しない=ルートに戻る)
- 永続化: `ProjectSettings/IsuzuOriginalHierarchy.json` に保存
- ID管理: `GlobalObjectId` ベース。シーン保存前はInstanceIDフォールバック → 保存時にGlobalObjectIdへ昇格
- シーンアンロード中は遅延解決 (`sceneGuid`保持)

### M5. Visibility / Lock
- 各行のVisibility列クリックで `SceneVisibilityManager.Hide()/Show()` トグル
- 各行のLock列クリックで `SceneVisibilityManager.DisablePicking()` トグル
- **フォルダの場合は配下全Itemに伝播**
- 状態アイコンを表示

### M6. 検索フィルタ
- Toolbarに検索ボックス
- `UnityEditor.Search.QueryEngine<GameObject>` を採用
- サポートする構文: `t:Type` (Component型) / `tag:Tag` / `l:Layer` (LayerName) / 部分一致テキスト
- 検索一致 → 一致ノードのみ表示 (祖先は展開維持)
- フォルダ内に一致がある場合はフォルダも表示

### M7. ドラッグ&ドロップ
- TreeView内: GameObject並び替え、親変更 (`Undo.SetTransformParent`)
- TreeView内: 仮想フォルダへの所属移動
- Scene Viewへドロップ: `DragAndDrop.objectReferences` で連携
- Project Viewからのドロップ (将来検討、MVPでは省略可)

### M8. コンテキストメニュー
- Rename / Delete / Duplicate (Unity標準のMenuCommand相当)
- Create Empty (子に追加)
- Create Folder Here (仮想フォルダ)
- Move to Folder (サブメニュー)
- Frame in SceneView (`F`キー相当)
- 標準 Cut / Copy / Paste

### M9. 選択同期
- Unity標準の `Selection.activeGameObject` / `Selection.objects` と完全双方向同期
- Hierarchyで選択 → Inspector更新
- Inspectorまたは標準Hierarchyで選択 → 自Hierarchyもハイライト

### M10. 永続化
- 保存先: `ProjectSettings/IsuzuOriginalHierarchy.json`
- 保存内容:
  - フォルダ定義 (folderId, name, parentId, sceneGuid, expanded, members)
  - カラム表示状態 (visible, width)
  - ツリー展開状態 (任意。シーン依存)
- `JsonUtility.ToJson()` で書き込み

## 非機能要件

- **パフォーマンス**: 1シーン10,000 GameObject まで実用速度 (60fps相当)
- **動作環境**: Unity 6.1 (URP17)、Windows
- **名前空間**: `IsuzuUtilityTools.OriginalHierarchy`
- **asmdef**: 既存パッケージasmdefを使用 (追加しない)
- **依存**: 標準UnityEditor + UI Toolkit のみ。外部パッケージ不要

## Out of Scope (Phase 2 以降)

- フォルダ色付け
- ピン留め (お気に入り) — `HierarchyFavorites` ツールが既存
- カラム追加 (Layer/Tag以外の任意プロパティ)
- 保存済みフィルタプリセット
- 比較演算子 / AND/OR/() 演算子付き検索
- Source Control状態列
- Prefab Stage対応 (Phase 2)
- Undoスタックへのフォルダ操作統合 (Phase 2)

## 成功基準

1. ウィンドウを開いて全シーンのGameObjectがツリー表示される
2. 仮想フォルダを作成し、複数GameObjectを所属させてシーン再オープン後も維持される
3. 検索 `t:Light` でLightコンポーネント所持のGameObjectのみ表示される
4. Visibility/Lockトグルがフォルダ単位で配下に伝播する
5. Unity標準HierarchyとSelectionが双方向同期する
