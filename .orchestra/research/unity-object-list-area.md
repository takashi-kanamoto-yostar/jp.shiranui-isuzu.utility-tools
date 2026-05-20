# Unity ObjectListArea 完全仕様

調査対象:
- `H:/Unity Projects/UnitySource/Editor/Mono/ObjectListArea.cs` (1435 行)
- `H:/Unity Projects/UnitySource/Editor/Mono/ObjectListLocalGroup.cs` (1671 行) — `partial class ObjectListArea` の中の `protected class LocalGroup : Group`
- `H:/Unity Projects/UnitySource/Editor/Mono/ObjectListGroup.cs` (251 行) — `protected abstract class Group`
- `H:/Unity Projects/UnitySource/Editor/Mono/GUI/VerticalGrid.cs` — レイアウト計算
- `H:/Unity Projects/UnitySource/Editor/Mono/AssetDatabase/AssetPreview.bindings.cs`
- `H:/Unity Projects/UnitySource/Editor/Mono/AssetPreviewUpdater.cs`
- `H:/Unity Projects/UnitySource/Editor/Mono/ProjectBrowser/ProjectBrowser.cs` (該当箇所のみ)

---

## 1. State 構造

### `ObjectListAreaState` (シリアライズ、Domain Reload を生き残る)
`ObjectListArea.cs:13-42`

| フィールド | 型 | 用途 | 行 |
|---|---|---|---|
| `m_SelectedInstanceIDs` | `List<int>` | 現在選択中のすべての instanceID。複数選択対応 | `ObjectListArea.cs:17` |
| `m_LastClickedInstanceID` | `int` | キーナビゲーション基点。Shift クリック範囲拡張の基準。選択集合とは別管理 | `ObjectListArea.cs:18` |
| `m_HadKeyboardFocusLastEvent` | `bool` | KeyboardFocus を取った瞬間に rename/選択をしないための前イベントフォーカス状態。Domain Reload を跨いで保持 | `ObjectListArea.cs:19` |
| `m_ExpandedInstanceIDs` | `List<int>` | サブアセット展開 (主に検索結果での sub-asset foldout)。フォルダは展開対象外 (`ObjectListLocalGroup.cs:676`) | `ObjectListArea.cs:22` |
| `m_RenameOverlay` | `RenameOverlay<int>` | 名前変更状態 (userData は instanceID)。`OnAwake` でクリア | `ObjectListArea.cs:25, 38-40` |
| `m_CreateAssetUtility` | `CreateAssetUtility` | 新規アセット作成中の状態。`OnAwake` で再生成 | `ObjectListArea.cs:28, 40` |
| `m_NewAssetIndexInList` | `int` (default -1) | 新規作成中アイテムのリスト挿入位置。-1 なら作成中ではない。`OnAwake` で -1 にリセット | `ObjectListArea.cs:29, 38` |
| `m_ScrollPosition` | `Vector2` | スクロール位置 (Domain Reload を跨いで保持) | `ObjectListArea.cs:32` |
| `m_GridSize` | `int` (default 64) | アイコンサイズ。`kListLineHeight = 16` のときリストモード | `ObjectListArea.cs:33` |

`OnAwake()` (`ObjectListArea.cs:35-41`) は Unity 起動/閉じ時にクリアすべき揮発状態 (NewAsset/Rename/Create) のみリセットし、Selection・Expanded・Scroll・GridSize は維持する。

### ObjectListArea (一時状態。シリアライズされない)
`ObjectListArea.cs:75-150`

| フィールド | 型 | 用途 | 行 |
|---|---|---|---|
| `m_State` | `ObjectListAreaState` | 上記永続状態への参照 | `ObjectListArea.cs:76` |
| `m_SelectionOffset` | `int` | キーボード矢印の保留オフセット (`HandleKeyboard` で設定→ `DoOffsetSelection` で反映) | `ObjectListArea.cs:83` |
| `m_Ping` | `PingData` | Ping アニメーション状態 | `ObjectListArea.cs:88` |
| `m_pingIndex` | `int` | Ping 対象アイテムの list index (位置再計算に使用) | `ObjectListArea.cs:120` |
| `m_KeyboardControlID` | `int` | 親 EditorWindow が割り当てる Control ID。`HandleKeyboard` の対象判定 | `ObjectListArea.cs:101` |
| `m_AllowRenameOnMouseUp` | `bool` | MouseDown でフォーカスを獲得した瞬間に Rename を始めないためのフラグ | `ObjectListArea.cs:103, 357, 371` |
| `m_TotalRect` / `m_VisibleRect` | `Rect` | 描画全域 / スクロールバーを除いた可視幅 | `ObjectListArea.cs:117-118, 1064-1066` |
| `m_FrameLastClickedItem` | `bool` | grid size 変更後に最後にクリックしたアイテムを Frame する遅延フラグ | `ObjectListArea.cs:128, 397-406, 432` |
| `m_LocalAssets` | `LocalGroup` | プロジェクト内アセット用のグループ (常に 1 つ) | `ObjectListArea.cs:111, 157` |
| `m_Groups` | `List<Group>` | 全グループ。現在は LocalGroup のみだが Group ヘッダ/折り畳みは Group 抽象に残る | `ObjectListArea.cs:114, 159-161` |

### LocalGroup 専用
`ObjectListLocalGroup.cs:28-95`

| フィールド | 型 | 用途 | 行 |
|---|---|---|---|
| `m_FilteredHierarchy` | `FilteredHierarchy` | アセット問合せ結果。`UpdateFilter`/`RefreshVisibleItems` で更新 | `ObjectListLocalGroup.cs:55, 1170-1185` |
| `m_DragSelection` | `List<int>` | ドラッグ開始時に一時保存される選択。`DragExited`/`MouseUp` でクリア | `ObjectListLocalGroup.cs:39, 327, 463` |
| `m_DropTargetControlID` | `int` | ドロップ視覚化に使う controlID | `ObjectListLocalGroup.cs:40, 416, 781-783` |
| `m_LastRenderedAssetInstanceIDs` / `m_LastRenderedAssetDirtyCounts` | `List<int>` | 描画後に DirtyCount を覚え、`OnInspectorUpdate` で `IsAnyLastRenderedAssetsDirty()` の比較に使う。プレビュー再生成のトリガー | `ObjectListLocalGroup.cs:51-52, 274-292`、`ObjectListArea.cs:1266-1275` |
| `m_ItemFader` | `ItemFader` | sub-asset 展開時のフェードイン | `ObjectListLocalGroup.cs:70, 1624-1668` |
| `m_AssetPreviewIgnoreList` | `List<Type>` | プレビュー生成を抑制する型集合 (DefaultAsset/MonoScript/SceneAsset/AnimationClip/AnimatorController/TextAsset/Shader/LightingSettings/LightmapParameters) | `ObjectListLocalGroup.cs:42, 102-116` |
| `m_AssetExtensionsPreviewIgnoreList` | `List<string>` | プレビューを抑制する拡張子 (`.index`, `.vfx`) | `ObjectListLocalGroup.cs:43, 114-115` |
| `k_ListModeLeftPadding = 13` | const | List モードのアイコン左パディング | `ObjectListLocalGroup.cs:58` |
| `k_ListModeLeftPaddingForSubAssets = 28` | const | サブアセット行のインデント | `ObjectListLocalGroup.cs:59` |
| `k_ListModeVersionControlOverlayPadding = 14` | const | VCS オーバーレイ用の左余白 | `ObjectListLocalGroup.cs:60`、`ObjectListArea.cs:85` |
| `k_IconWidth = 16f` | const | List モードのアイコン幅 | `ObjectListLocalGroup.cs:62` |
| `k_SpaceBetweenIconAndText = 2f` | const | List モードのアイコン↔ラベル間隔 | `ObjectListLocalGroup.cs:63` |

`ItemCount` の計算 (`ObjectListLocalGroup.cs:75-84`): `projectItemCount + activeBuiltinList.Length + (showNone ? 1 : 0) + (newAssetIndexInList != -1 ? 1 : 0)`。

---

## 2. Icon/List 切替

### 閾値
`ObjectListArea.cs:1108-1114, 1116-1121`

- `kListLineHeight = 16` (`ObjectListArea.cs:119`)
- `IsListMode()`:
  - `allowMultiSelect == true` (= ProjectBrowser) のとき: `gridSize == 16` のみで List 判定
  - `allowMultiSelect == false` (= ObjectSelector) のとき: `gridSize == 16` または `!CanShowThumbnails()` で List 判定
- `Reflow()`:
  - `gridSize < 20` → `m_MinGridSize` (16) にスナップ
  - `20 <= gridSize < m_MinIconSize (32)` → `m_MinIconSize` にスナップ (= 連続的にスクラブしても 17〜31 はアイコン最小値 32 にクランプ)
- `m_MinGridSize = 16`, `m_MinIconSize = 32`, `m_MaxGridSize = 96` (`ObjectListArea.cs:122-124`)

### zoom (Ctrl/Cmd + ScrollWheel)
`ObjectListArea.cs:672-687`
- `EditorGUI.actionKey && ScrollWheel` で `gridSize += sign * 7`、`Clamp(min, max)`
- 「下に行く」操作で `< m_MinIconSize` ならリストモード (`m_MinGridSize`) にスナップし、「上に行く」操作なら `m_MinIconSize` (32) にスナップ — 行きと帰りで挙動が非対称
- `gridSize` セッタ (`ObjectListArea.cs:425-436`) が呼ばれると `m_FrameLastClickedItem = true` を立て、次フレームでクリック中のアイテムへ自動で再フレーム

### レイアウト計算
`ObjectListArea.cs:1185-1215` (`UpdateGroupSizes`)

- **List モード**:
  - `m_Grid.fixedWidth = m_VisibleRect.width`
  - `itemSize = (visibleWidth, kListLineHeight=16)`
  - 全マージン = 0, vertical/horizontal spacing = 0
  - `InitNumRowsAndColumns(itemCount, itemsWantedShown)`
- **アイコン (Grid) モード**:
  - `m_Grid.fixedWidth = m_TotalRect.width` (※ totalRect)
  - `itemSize = (gridSize, gridSize + 14)` → +14 はラベル行 `Styles.resultsGridLabel.fixedHeight` の確保
  - `topMargin = bottomMargin = 10`, `leftMargin = rightMargin = 10`
  - `verticalSpacing = 15`, `minHorizontalSpacing = 12`
  - `InitNumRowsAndColumns(itemCount, CalcRows(itemsWantedShown))`
- スクロールバー出現時は `fixedWidth -= kSpaceForScrollBar (13)` で再計算 (`ObjectListArea.cs:1159-1177`)
- `CalcRect(idx, yOffset)` — `VerticalGrid.cs:82-101`. `column = idx % columns` の単純グリッド (Default は中央寄せ: `leftMargin + hSpacing*0.5 + col*(itemSize.x + hSpacing)`)

### 表示可能数とプレビューキャッシュ
`ObjectListArea.cs:1179-1181`:
```
int maxVisibleItems = GetMaxNumVisibleItems();
AssetPreview.SetPreviewTextureCacheSize(maxVisibleItems * 2 + 30, GetAssetPreviewManagerID());
```
→ 可視数×2 + 余裕 30 をプレビューキャッシュサイズに設定。グリッドモードでのみ実行。

---

## 3. AssetPreview 非同期 API

`AssetPreview.bindings.cs`:

| API | 用途 |
|---|---|
| `GetAssetPreview(instanceID, clientID)` | 非同期取得。準備中は `null` を返し裏で生成キューに積まれる。サブシステムが完了通知すると `HasAnyNewPreviewTexturesAvailable` が true |
| `GetAssetPreviewFromGUID(guid, clientID)` | GUID 版 (instanceID 取得済みでない場合) |
| `HasAssetPreview(instanceID, clientID)` | プレビュー保持確認 |
| `IsLoadingAssetPreview(instanceID, clientID)` | 個別アイテムの読込中フラグ |
| `IsLoadingAssetPreviews(clientID)` | クライアント全体で何かしらロード中か。**`true` の間はクライアント側で `Repaint()` を回し続ける必要あり** |
| `HasAnyNewPreviewTexturesAvailable(clientID)` | 新しく到達したテクスチャがあるか |
| `SetPreviewTextureCacheSize(size, clientID)` | クライアントごとのキャッシュ枠 (= LRU 保持数) |
| `ClearTemporaryAssetPreviews()` | グローバルな一時プレビュークリア (Dirty 検出時に呼ぶ) |
| `DeletePreviewTextureManagerByID(clientID)` | クライアント破棄時に必須 (`ObjectListArea.cs:477-480` の `OnDestroy` で実施) |
| `GetMiniTypeThumbnail(Object/Type)` | Editor の型アイコン (フォールバック用) |
| `GetMiniThumbnail(Object)` | 上記の `Texture2D` 強制キャスト版 |
| `AssetPreviewUpdater.CreatePreview(obj, subAssets, path, w, h)` | 内部用。`CustomEditorAttributes.FindCustomEditorType` → `editor.RenderStaticPreview` → DestroyImmediate(editor)。`Editor` クラスそのままの場合は null |

### Unity 本家の使い方シーケンス (`ObjectListLocalGroup.cs:807-885` の `DrawItem` Grid モード)

1. `ShouldGetAssetPreview(assetReference)` で IgnoreList 確認 (型・拡張子)。`ObjectListLocalGroup.cs:1288-1297`
2. true の場合、`AssetPreview.GetAssetPreview(instanceID, managerID)` を呼ぶ
   - `instanceID == 0` のときは `GetAssetPreviewFromGUID(guid, managerID)`
3. 戻り値が `null` の場合の段階的フォールバック:
   - `filterItem.icon` (FilteredHierarchy が既に持つキャッシュ済み小アイコン)
   - それも null なら `AssetPreview.GetMiniTypeThumbnail(EditorUtility.InstanceIDToObject(instanceID))`
4. グリッドモードでプレビューが返ったときだけ Drop Shadow (`Styles.textureIconDropShadow`) を描く (`ObjectListLocalGroup.cs:867-868, 943-947`)
5. 描画末尾で `if (!ListMode && AssetPreview.IsLoadingAssetPreviews(managerID)) m_Owner.Repaint();` (`ObjectListLocalGroup.cs:264-265`) — 読込中は GUI を回し続ける
6. 各 instanceID の Dirty 状態を `AddDirtyStateFor` で記録 (`ObjectListLocalGroup.cs:274-278, 898`)
7. `OnInspectorUpdate`: 0.77 秒に 1 度 `IsAnyLastRenderedAssetsDirty()` をチェックし dirty なら `AssetPreview.ClearTemporaryAssetPreviews()` + `Repaint()` (`ObjectListArea.cs:1266-1275`)

### 破棄
`ObjectListArea.cs:477-480` `OnDestroy()` で `AssetPreview.DeletePreviewTextureManagerByID(managerID)`。`managerID = m_Owner.GetInstanceID()` (`:1305-1308`)。

### プレビュー対象外の型 (Isuzu でも踏襲推奨)
`ObjectListLocalGroup.cs:102-116`:
- `DefaultAsset` (フォルダ/DLL/PDF/不明バイナリ)
- `MonoScript`, `SceneAsset`, `AnimationClip`, `Animations.AnimatorController`
- `TextAsset`, `Shader`, `LightingSettings`, `LightmapParameters`
- 拡張子: `.index`, `.vfx`
- 公開 API: `AddTypetoAssetPreviewIgnoreList(Type)` (`ObjectListLocalGroup.cs:120-126`)

---

## 4. 選択ロジック (Shift/Ctrl) — TreeView との差異

ObjectListArea は TreeView を使わず、自前で 2D グリッドの選択処理を持つ。基本方針:
- 選択集合は `m_SelectedInstanceIDs` (List)、Shift/Ctrl の基点は `m_LastClickedInstanceID`。
- 範囲拡張は線形の `instanceIDs[]` (= グリッドを行優先でフラット化したもの) 上で計算する。
- ロジック本体は `InternalEditorUtility.GetNewSelection(...)` に委譲。

### `LocalGroup.GetNewSelection`
`ObjectListLocalGroup.cs:1157-1168`
```
GetAssetReferences(out instanceIDs, out guids);   // None → results → newAsset → builtins の順でフラット化
return InternalEditorUtility.GetNewSelection(
    ref clickedAssetReference,
    instanceIDs, guids,
    selectedInstanceIDs,        // 現在の選択
    lastClickedInstanceID,      // 基点
    beginOfDrag,                // true: ドラッグ開始時(現選択を維持)
    useShiftAsActionKey,        // キー操作のときは Shift=追加, false: マウスでは Shift=範囲
    allowMultiselection
);
```
→ ネイティブ実装が「Shift = 範囲拡張」「Ctrl/Cmd = トグル」を解釈する。

### マウス: `HandleMouseWithDragging`
`ObjectListLocalGroup.cs:332-471`

主要分岐:
- **MouseDown (button 0)**:
  - DoubleClick: `GetNewSelection(beginOfDrag:false, useShiftAsActionKey:false)` → `SetSelection(doubleClicked:true)` → `m_DragSelection.Clear`
  - SingleClick:
    1. まず `GetNewSelection(beginOfDrag:false)` で「クリック後の選択」を計算
    2. 既に「クリック対象 instanceID == hotControl 対象」の場合は `GetNewSelection(beginOfDrag:true)` で再計算 (= 既存選択を維持してドラッグ準備)
    3. `m_DragSelection = newSelection`, `DragAndDropDelay` を controlID に紐づけて記録 (`mouseDownPosition` を保存)
    4. それ以外 (= 別アイテムへのクリック) は通常選択
  - `GUIUtility.hotControl = controlID`
- **MouseDown (button 1)**: 右クリック。`evt.Use()` せず ContextClick 待ち。`assetReference.instanceID == 0` (None) なら選択クリア
- **MouseDrag**: `DragAndDropDelay.CanStartDrag()` が true になった瞬間 `StartDrag(...)` → `hotControl = 0`
- **MouseUp**: 
  - ホットコントロール内かつ rect 内かつ「ラベル領域」をクリックしていれば `BeginRename(0.5f)` 開始 (シングル選択かつ修飾キーなし時)
  - そうでなければ `GetNewSelection(beginOfDrag:false)` で再選択
  - `m_AllowRenameOnMouseUp` フラグでフォーカス獲得直後の MouseUp では rename しない (`ObjectListArea.cs:357, 371, 449`)

### キーボードでの選択拡張
- 矢印キーは `HandleKeyboard` で `m_SelectionOffset` を蓄積 (§7) → `DoOffsetSelection` → `SetSelectedAssetByIdx`
- `SetSelectedAssetByIdx` (`ObjectListArea.cs:891-910`):
  ```
  if (IsLocalAssetsCurrentlySelected())
      newSelection = GetNewSelection(ref ar, beginOfDrag:false, useShiftAsActionKey:true);
  else
      newSelection = GetNewSelection(ref ar, beginOfDrag:false, useShiftAsActionKey:false);
  ```
  → キーボードナビゲーション時は `useShiftAsActionKey = true` を渡し、ネイティブ側で Shift+矢印を「拡張」として解釈する。

### `lastClickedInstanceID` の更新タイミング
- `InitSelection` (`ObjectListArea.cs:652-670`): 「現在選択に含まれていなければ最後の要素を採用」「空選択なら 0」
- `SetSelectedAssetByIdx` の末尾 (`ObjectListArea.cs:908`): キーナビ後に必ず明示的に上書き
- `BeginPing/Frame` 等では更新しない

### TreeView との差異
| 観点 | TreeView | ObjectListArea |
|---|---|---|
| データ構造 | 階層 (`TreeViewItem.parent/children`) | 線形 (`FilteredHierarchy.results` を行優先でフラット化) |
| Shift 範囲 | 親子を含む可視行範囲 | フラット配列の index 範囲 |
| Ctrl トグル | TreeViewController が管理 | `InternalEditorUtility.GetNewSelection` がネイティブで判定 |
| 矢印キー | Up/Down 1 行 | Up/Down は `m_Grid.columns` 分動く (2D グリッド) |
| LeftArrow | 折り畳み | List モードのみ折り畳み (sub-asset)、Icon モードでは Alt 必須 (`IsPreviewIconExpansionModifierPressed`) |
| Rename フィールド | 行差し替え | List mode はそのまま、Icon mode は `Styles.miniRenameField` |

---

## 5. Ping / Frame

### Ping
`ObjectListArea.cs:1311-1397` (`BeginPing`), `:1399-1402` (`EndPing`), `:1404-1417` (`HandlePing`), `:1419-1433` (`CalculatePingPosition`)

- `BeginPing(instanceID)`:
  - `index = m_LocalAssets.IndexOf(instanceID)` で位置確認。-1 なら何もしない
  - `HierarchyProperty` で name を取得 (パッケージ配下なら `PackageManager.PackageInfo.FindForAssetPath` 経由で再取得)
  - `m_Ping.isPinging = true; m_pingIndex = index;`
  - List モード: スタイル = `Styles.ping`, label.image = `hierarchyProperty.icon`, ContentRect 幅 = `label幅 + vcPadding + iconWidth(16)`。サブアセットなら `k_ListModeLeftPaddingForSubAssets(28)` をオフセット、メイン representation なら `k_ListModeLeftPadding(13)`
  - Icon モード: スタイル = `Styles.miniPing`, ContentRect 幅 = `CalcSizeWithConstraints(GUIContent(name), sizeUsedForCroppingName) + padding.horizontal`
  - `ContentRect.x/y = CalculatePingPosition()` で目的アイテムの位置を計算
- `CalculatePingPosition`:
  - List: `(k_LeftPaddingForPinging, gridRect.y)`
  - Icon: アイテム下部のラベル位置中央: `(gridRect.center.x - width/2 + style.padding.left - 3, gridRect.yMax - resultsGridLabel.fixedHeight + 2)`
- `HandlePing`: Icon モードのときは毎フレーム `CalculatePingPosition` を更新 (リサイズ追従)。`m_Ping.HandlePing()` でアニメーション再生。再生中は `Repaint()` を継続
- `m_Ping` の中身は `PingData` (時間補間・縮小/拡大アニメ・スタイル切替) — `HandlePing` がアニメーションを駆動

### Frame
`ObjectListArea.cs:925-958`

```
public bool Frame(int instanceID, bool frame, bool ping)
{
    // 新規作成中アイテム位置 or LocalGroup.IndexOf で index 取得
    // サブアセットなら mainAsset を ExpandedInstanceIDs に追加 (Reveal)
    if (index != -1) {
        if (frame) {
            Rect r = m_Grid.CalcRect(index, 0);
            CenterRect(AdjustRectForFraming(r));  // 上下に label の高さ分余裕を追加してから中央寄せ
            Repaint();
        }
        if (ping) BeginPing(instanceID);
        return true;
    }
    return false;
}
```
- `Reveal` (`:912-922`): サブアセットの場合のみ親アセットを `m_ExpandedInstanceIDs` に追加
- `AdjustRectForFraming`: `r.height += labelHeight*2; r.y -= labelHeight;` — ラベル分の上下マージンを追加
- `CenterRect` / `ScrollToPosition` (`:1237-1264`): viewport の中央に来るよう `m_State.m_ScrollPosition.y` を更新し、はみ出さないようクランプ

### 再フレームの遅延
gridSize が変わった後に最後にクリックされたアイテムを再 Frame するため、`m_FrameLastClickedItem` フラグを立てて次の Repaint で実行する仕組み:
`ObjectListArea.cs:397-406` `FrameLastClickedItemIfWanted`
```
if (m_FrameLastClickedItem && Repaint event) {
    if (selected count > 0 && timeSinceLastDraw < 0.2)
        Frame(m_State.m_LastClickedInstanceID, true, false);
}
```
0.2 秒以内に描画された (= 直前まで可視だった) ものだけを対象とする。

---

## 6. Drag start (遅延起動)

### `DragAndDropDelay` 経由の遅延
`ObjectListLocalGroup.cs:359-361, 388-400, 481-1484`

```
case EventType.MouseDown:
    // ... 選択処理 ...
    DragAndDropDelay delay = (DragAndDropDelay)GUIUtility.GetStateObject(
        typeof(DragAndDropDelay), controlID);
    delay.mouseDownPosition = Event.current.mousePosition;
    GUIUtility.hotControl = controlID;
    break;

case EventType.MouseDrag:
    if (GUIUtility.hotControl == controlID) {
        var delay = (DragAndDropDelay)GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID);
        if (delay.CanStartDrag()) {                // 距離閾値 (≈6px) を越えたら true
            StartDrag(assetReference.instanceID, m_DragSelection);
            GUIUtility.hotControl = 0;
        }
        evt.Use();
    }
    break;
```

- `DragAndDropDelay` は IMGUI 標準 (`UnityEditor.DragAndDropDelay`)。`mouseDownPosition` からマウスが一定距離 (≒6 px) 動いてから `CanStartDrag()` が true になる。
- `StartDrag` (`ObjectListLocalGroup.cs:1481-1484`): `ProjectWindowUtil.StartDrag(draggedInstanceID, m_DragSelection)` に委譲 → DragAndDrop のセットアップとシステムドラッグ開始
- `controlID = instanceID + 100000000` で生成 (`:1491-1494`) — 各アイテムに一意な ControlID
- ドラッグ中、ドロップ先側 (`HandleMouseWithDragging` の `DragUpdated`/`DragPerform` ケース, `:401-428`):
  - `DragAndDrop.DropOnProjectBrowserWindow(dragToInstanceID, path, perform)` で結果取得
  - `DragAndDropVisualMode.Rejected` の `perform` 時は `evt.Use()` だけ
  - `None` 以外なら `m_DropTargetControlID = controlID` を立て、`AcceptDrag` 実行
- アイテム上にホバーしていない空白部分のドラッグは `Group.HandleUnusedDragEvents` (`ObjectListLocalGroup.cs:294-330`) — 単一フォルダブラウジング時のみ受け入れ、検索結果や複数フォルダ表示中は拒否

---

## 7. Keyboard

`ObjectListArea.cs:701-793` (`HandleKeyboard`) + `:795-839` (`DoOffsetSelectionSpecialKeys`) + `:841-876` (`DoOffsetSelection`)

### 矢印キー
- 既に選択がある場合 (`IsLastClickedItemVisible`):
  - `UpArrow` → `offset = -columns` (1 行上)
  - `DownArrow` → `offset = +columns`
  - `LeftArrow` → `AllowLeftRightArrowNavigation()` が true なら `offset = -1`
  - `RightArrow` → 同 true で `offset = +1`
- `AllowLeftRightArrowNavigation` (`:694-699`): Grid モードかつ Alt 未押下のとき左右移動を許可。List モードは左右 = sub-asset の折り畳み (後述)
- 選択なしで矢印 → `SelectFirst()` (None 行をスキップして idx=0 or 1)

### Home / End / PageUp / PageDown
- `Home` → `offset = kHome (int.MinValue)`: 強制的に index=0 へ
- `End` → `offset = kEnd (int.MaxValue)`: `maxIndex - currentIdx` を offset 化
- `PageUp/PageDown` → 行数換算
  - **OS 別分岐** (`:802-829`):
    - **OSX**: ScrollPosition を ±totalHeight 動かすだけで、選択は変えない (macOS の Finder 風挙動)
    - **その他 (Windows/Linux)**: `m_TotalRect.height / itemHeight` 行ぶん選択を移動

### Enter / KeypadEnter
`ProjectBrowser.cs:1044-1056` (`ListAreaKeyboardCallback` 経由)
- **OSX**: `BeginRename(0f)` を試みる (macOS では Enter = rename, Cmd+Down = Open)
- **Win/Linux**: `OpenListAreaSelection()` を実行 — フォルダ全選択ならフォルダを開く、それ以外はアセット OpenAsset

### F2
- **非 OSX のみ**: `m_ListArea.BeginRename(0f)` (`ProjectBrowser.cs:1079-1085`)

### Backspace
- **非 OSX かつ TwoColumn 表示時のみ**: `ShowParentFolderOfCurrentlySelected()` で親フォルダへ移動 (`ProjectBrowser.cs:1072-1078, 1090-1106`)

### Cmd/Ctrl + UpArrow / DownArrow (OSX 専用)
- `Cmd+Down`: `OpenListAreaSelection()` (Finder の Cmd+↓ 相当)
- `Cmd+Up`: `ShowParentFolderOfCurrentlySelected()` (Finder の Cmd+↑ 相当)
- (`ProjectBrowser.cs:1058-1071`)

### Tab
`ObjectListArea.cs:378-387`
- フォーカスを取ったかつ選択が空なら、リスト先頭を `Selection.activeInstanceID` に設定して初期選択を作る

### LeftArrow / RightArrow (List モード / Alt+Icon モード)
`ObjectListLocalGroup.cs:716-742` (`DrawItem` 内の KeyDown ハンドリング)
- **LeftArrow**: 
  - 展開中ならフォールド (`toggleState = true`)
  - 未展開なら `SelectAndFrameParentOf` で親アセットへ
- **RightArrow**:
  - 未展開ならフォールド開く (`toggleState = true`)
- `ListMode || m_Owner.IsPreviewIconExpansionModifierPressed() (= Alt)` のときのみ動作

### 文字キーによる Find Next
`ObjectListLocalGroup.cs:1496-1540` (`DoCharacterOffsetSelection`)
- `Shift + 文字キー` で、同じ文字始まりのアイテムを巡回選択 (Windows Explorer の 1 文字インクリメンタルサーチに相当)
- `allowFindNextShortcut` フラグで有効化制御 (`ObjectListArea.cs:789-791`)

### Ctrl/Cmd + ScrollWheel (Zoom)
§2 参照。`HandleZoomScrolling` で `gridSize` を +/- 7 ずつ調整。

---

## 8. 検索結果表示 (グループ化)

### グループ抽象
`ObjectListGroup.cs:10-249` — `protected abstract class Group`
- 各グループは `m_Grid` (VerticalGrid)、`m_Height`、`Visible` (EditorPrefs で永続化)、`ItemsAvailable`/`ItemsWantedShown` を持つ
- `DrawHeader` で折り畳み foldout + タイトル + Item count (右寄せ) を描画
- `Draw(yOffset, scrollPos, ref rowsInUse)` — 可視行のみ `DrawInternal` (`:110-160`)
  - `FirstVisibleRow`/`IsInView` でカリング
  - `endItem = min(itemCount, rows*columns)`
  - 可視行数を `rowsInUse` に累積して次グループへ持ち越す (グループ間でビューポートを公平に割り当てるため)

### LocalGroup ヘッダ抑制
`ObjectListLocalGroup.cs:139-142, 144-173`
- `GetHeaderHeight() => 0f` — LocalGroup はヘッダを描かない (= プロジェクトブラウザでは「Assets」ヘッダなし)
- ただし `m_Owner.drawLocalAssetHeader` が設定されていれば差し替え可

### サブアセット展開
- `m_ExpandedInstanceIDs` (§1) に親 instanceID を登録 → `m_FilteredHierarchy.RefreshVisibleItems(m_ExpandedInstanceIDs)` でサブアセットを result に挿入 (`ObjectListLocalGroup.cs:528-534`)
- Icon モードでは展開 foldout (`Styles.subAssetExpandButton` 系) を右上に描画 (`ObjectListLocalGroup.cs:695-713, 1018-1031`)
- Icon モードで `isFolderBrowsing` 中は `DrawSubAssetBackground` (`:607-659`) でサブアセット行に背景タイル (`Styles.subAssetBg/Middle/CloseEnded/OpenEnded`) を描画
- 展開時は `m_ItemFader.Start(subAssetInstanceIDs)` で順次フェードイン (`:752`, `:1632-1640`)

### 最大件数到達警告
`ObjectListArea.cs:1056-1058, 1097-1100`
- `m_LocalAssets.projectItemCount >= FilteredHierarchy.maxSearchAddCount` のとき:
  - コンテンツ高さに +45 確保
  - リスト末尾に "NOTE: Maximum item count is reached, not all items are shown. Narrow your search." を `EditorStyles.centeredGreyMiniLabel` で描画

### 検索フィルタ (`SearchFilter`) と状態
- `SearchFilter.GetState()` の取りうる値: `EmptySearchFilter`, `FolderBrowsing`, `SearchingInAllAssets`, ... 
- `FolderBrowsing` のとき: サブアセット背景描画と single-folder drop を許可
- 検索中: builtin はフィルタを通す (Folder browsing 中は builtin 非表示) — `ObjectListLocalGroup.cs:1187-1243`

---

## 9. Isuzu の AssetView / AssetTile に置き換えるべき点

### 既に整っているもの (`AssetView.cs`, `AssetTile.cs`, `ThumbnailCache.cs`, `AssetEntryFormatter.cs`)
- グリッド/リスト切替の概念
- アセットアイコン取得とラベル省略
- ピン操作 / フレーム操作の API

### 本仕様から取り込むべき/不足している可能性のあるポイント

1. **永続状態の分離** — `ObjectListAreaState` 相当を Domain Reload 跨ぎでシリアライズ (`m_SelectedInstanceIDs`, `m_LastClickedInstanceID`, `m_ExpandedInstanceIDs`, `m_ScrollPosition`, `m_GridSize` の 5 セット)。`m_HadKeyboardFocusLastEvent` も保持しないとフォーカス遷移時に意図しない Rename が走る。

2. **`m_LastClickedInstanceID` を選択集合と独立に管理** — Shift 範囲拡張時のアンカーとして必須。`SetSelectedAssetByIdx` の末尾で必ず明示更新する (`ObjectListArea.cs:908`)。

3. **`useShiftAsActionKey` のマウス/キーボード切替** — マウス Shift クリック時は範囲拡張、キーボード Shift+矢印時はネイティブ `InternalEditorUtility.GetNewSelection(useShiftAsActionKey:true)` を呼ぶ (`ObjectListArea.cs:891-910`)。同じ「Shift」でも文脈で動作を変える。

4. **`DragAndDropDelay` を介した遅延ドラッグ** — MouseDown では `delay.mouseDownPosition` を記録するだけ。MouseDrag で `CanStartDrag()` が真になってから `ProjectWindowUtil.StartDrag` を呼ぶ。これをやらないと「クリックでドラッグが暴発」してアイテムが選択しにくくなる (`ObjectListLocalGroup.cs:359-361, 388-400`)。

5. **`m_AllowRenameOnMouseUp` フラグ** — フォーカス獲得直後の MouseDown では rename しないため `false` にリセット (`ObjectListArea.cs:357, 371`)。MouseUp で 1 件選択かつ修飾キーなしのときだけ `BeginRename(0.5f)`。

6. **gridSize 変更時の自動再フレーム** — gridSize セッタで `m_FrameLastClickedItem = true` を立て、次 Repaint で `Frame(m_LastClickedInstanceID, true, false)` (`ObjectListArea.cs:425-436, 397-406`)。zoom 操作後にアイテムが画面外に飛ばない UX を保証。

7. **プレビュー読込中の継続 Repaint** — Grid モードで `AssetPreview.IsLoadingAssetPreviews(managerID)` が true の間は毎フレーム `Repaint()` を呼ぶ (`ObjectListLocalGroup.cs:264-265`)。これを忘れるとプレビューが出ない。

8. **プレビューキャッシュサイズの動的設定** — Reflow 末尾で `AssetPreview.SetPreviewTextureCacheSize(maxVisibleItems*2 + 30, managerID)` (`ObjectListArea.cs:1179-1181`)。固定値だとスクロール時に LRU が暴れる。

9. **`AssetPreview.DeletePreviewTextureManagerByID(managerID)` を `OnDestroy` で必須実行** — 漏れるとネイティブ側のキューにジョブが残り続けてリソースリーク (`ObjectListArea.cs:477-480`)。`managerID = m_Owner.GetInstanceID()` で各 EditorWindow ごとに独立クライアントを持つ設計。

10. **DirtyCount ベースのプレビュー更新** — 描画中の instanceID に対し `EditorUtility.GetDirtyCount(id)` を保存し、`OnInspectorUpdate` (0.77s 間隔) で変化を検出して `AssetPreview.ClearTemporaryAssetPreviews()` 実行 (`ObjectListLocalGroup.cs:274-292`, `ObjectListArea.cs:1266-1275`)。マテリアル等の編集が即時にサムネイルへ反映される。

11. **プレビュー対象外型リスト** — `MonoScript`/`SceneAsset`/`AnimationClip`/`Shader` 等は `GetAssetPreview` を呼ばず即フォールバック (`ObjectListLocalGroup.cs:102-116, 1288-1297`)。これをやらないとスクリプトだらけのプロジェクトで CPU が燃える (Unity 自身が明記、`:99-101`)。

12. **線形フラット化された `instanceIDs[]`** — Shift 範囲計算は `[None] + projectAssets + [newAsset] + builtins` の順で平坦化 (`GetAssetReferences`, `ObjectListLocalGroup.cs:1123-1154`)。インデックスベースの選択拡張は必ずこの順序を守る。

13. **ControlID 規約** — `controlID = instanceID + 100_000_000` (`ObjectListLocalGroup.cs:1491-1494`)。`GUIUtility.GetStateObject(typeof(DragAndDropDelay), controlID)` でアイテム毎に独立した状態を持てる。

14. **OS 別キー分岐** — Enter/F2/Backspace/PageUp/PageDown/Cmd+矢印が OSX と Win/Linux で挙動が異なる (§7)。Isuzu 側でも `Application.platform == RuntimePlatform.OSXEditor` で分岐すべき。

15. **Ping の List/Icon モード別実装** — List モードはアイコン+ラベル全体、Icon モードはラベルだけがプリッ拡大する別スタイル (`Styles.ping` / `Styles.miniPing`)。座標は `CalculatePingPosition` で毎フレーム再計算 (`ObjectListArea.cs:1311-1433`)。

16. **gridSize スナップ** — 17〜31 は許容しない (List or 32 にスナップ)。`HandleZoomScrolling` で方向別に丸める。連続スクラブ時の UX のため (`ObjectListArea.cs:672-687, 1116-1121`)。

17. **サブアセット (sub-asset) の展開専用 m_ExpandedInstanceIDs** — フォルダは展開対象外 (`hasChildren && !isFolder`)。展開リストにあるとき `FilteredHierarchy.RefreshVisibleItems(expanded)` で結果に挿入される (`ObjectListLocalGroup.cs:676, 528-534, 1184`)。Isuzu の AssetView がフォルダ展開を ProjectBrowser 風にやるなら別の保存リストにする。

18. **`drawLocalAssetHeader` フック** — LocalGroup 自身はヘッダを描かないが、親 (ProjectBrowser) が breadcrumb 等を流し込めるよう `Func<Rect,float>` フックが用意されている (`ObjectListArea.cs:147, 165-167`)。Isuzu のパンくず描画はここに乗せると整合する。

19. **Tab で初期選択** — `evt.keyCode == Tab && !hasKeyboardFocus && !IsShowingAny(GetSelection())` のとき先頭アイテムを Selection.activeInstanceID にセット (`ObjectListArea.cs:378-387`)。アクセシビリティのため。

20. **`maxSearchAddCount` 警告** — `FilteredHierarchy.maxSearchAddCount` (デフォルト 1000 程度) を越えた検索結果は切り詰める。底部にグレー注釈を出す (`ObjectListArea.cs:1056-1058, 1097-1100`)。

---

## 補足: 関連ファイル一覧 (Isuzu 側)

既存実装:
- `Editor/ProjectBrowser/AssetView.cs`
- `Editor/ProjectBrowser/AssetTile.cs`
- `Editor/ProjectBrowser/ThumbnailCache.cs`
- `Editor/ProjectBrowser/AssetEntryFormatter.cs`
- `Editor/ProjectBrowser/ProjectBrowserWindow.cs`

参照を推奨する Unity 本家ファイル (絶対パス):
- `H:/Unity Projects/UnitySource/Editor/Mono/ObjectListArea.cs`
- `H:/Unity Projects/UnitySource/Editor/Mono/ObjectListLocalGroup.cs`
- `H:/Unity Projects/UnitySource/Editor/Mono/ObjectListGroup.cs`
- `H:/Unity Projects/UnitySource/Editor/Mono/GUI/VerticalGrid.cs`
- `H:/Unity Projects/UnitySource/Editor/Mono/AssetDatabase/AssetPreview.bindings.cs`
- `H:/Unity Projects/UnitySource/Editor/Mono/AssetPreviewUpdater.cs`
- `H:/Unity Projects/UnitySource/Editor/Mono/ProjectBrowser/ProjectBrowser.cs` (`InitListArea`, `ListAreaKeyboardCallback`, `ShowParentFolderOfCurrentlySelected`, `OpenListAreaSelection`)
