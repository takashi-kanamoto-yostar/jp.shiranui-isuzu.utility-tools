# Unity RenameOverlay 完全マニュアル

調査対象 Unity ソース: `H:\Unity Projects\UnitySource\` (Unity 6.x)
RenameOverlay は `internal class` のため直接参照不可。**自前で互換 API を実装するか、Reflection で呼ぶか、ロジックを真似た自前ミニ実装を作るのが選択肢**。本マニュアルは 3 つ目 (自前ミニ実装) を組むための完全仕様書。

---

## 0. 全体像 (1 枚絵)

```
EditorWindow.OnGUI                       <- EditorWindow side
  ├─ tree/list.OnEvent()                 -> RenameOverlay.OnEvent()
  │    │ (controlID 確保, focus 予約, delay 中の入力で Cancel)
  │    ↓
  ├─ tree/list.OnGUI(rect, ...)
  │    ├─ 各行描画ループ
  │    │   ├─ IsRenaming(item.id) なら label を "" にして空欄を描く
  │    │   └─ editFieldRect = GetRenameRect(rowRect, ...)
  │    │       (Repaint イベント時にセット)
  │    └─ DoRenameOverlay()              -> RenameOverlay.OnGUI(style)
  │         │  - Esc/Enter で EndRename
  │         │  - rect 外クリックで EndRename(true)
  │         │  - 内部で EditorGUI.DoTextField
  │         └─ false が返ったら EndRename() コールバック
  └─ window LostFocus -> EndRename(true)
```

重要原則 (RenameOverlay.cs:14-17 のコメント原文より):
- **OnEvent() は OnGUI のなるべく早く** 呼ぶ (controlID 確保 / フォーカス予約 / delay 入力監視)
- **OnGUI(style) は遅く** 呼ぶ (描画が他 UI の上に来るように) ただし非 Repaint イベントでは「他の UI に keyboardControl を奪われる前」に処理したいので、`TreeViewGUI` のように **BeginRowGUI (非 Repaint) と EndRowGUI (Repaint) の両方で呼ぶ** のが正解パターン (`TreeViewGUI.cs:299-300, 334-335`)。

---

## 1. 状態遷移とフィールド

### 1.1 フィールド一覧 (RenameOverlay.cs:23-49)

| フィールド | 型 | 役割 |
|---|---|---|
| `m_Name` | string | 編集中の現在値。`name` プロパティで公開 (`:54`) |
| `m_OriginalName` | string | リネーム開始時の元名前。`originalName` で公開 (`:55`) |
| `m_UserData` | TValue (= int / instanceID) | 呼び出し側がリネーム対象を識別するための値 (`:57`) |
| `m_UserAcceptedRename` | bool | Enter / 外側クリックで `true`、Esc で `false` (`:56`) |
| `m_EditFieldRect` | Rect | テキスト欄の描画矩形。**毎フレーム呼び出し側がセットする** (`:59`) |
| `m_IsWaitingForDelay` | bool | `BeginRename(name,user,delay>0)` 後、`delay` 経過前は true。**この間は OnGUI が何も描かず、入力が来たら Cancel 扱いで EndRename** (`:200-204`) |
| `m_IsRenaming` | bool | リネームセッションが生きているか。`IsRenaming()` (`:175-178`) |
| `m_OriginalEventType` | EventType | TextField が `Used` に書き換える前の元イベント。**rect 外クリック検出に使う** (`:197, 265`) |
| `m_IsRenamingFilename` | bool | ファイル名 (Asset) を編集中なら true。**禁止文字をイベントレベルで食う** ためのフラグ (`:287-289, 304-340`) |
| `m_TrimLeadingAndTrailingWhitespace` | bool | EndRename 時に前後空白をトリム + Tooltip 表示 (`:123-132`) |
| `m_ClientGUIView` | GUIView | コールバック後に Repaint させるための呼び出し元 View (`:86, 142-146`) |
| `m_TextFieldControlID` | int | OnEvent で確保するテキスト欄の controlID。OnGUI 内で `GUIUtility.keyboardControl` を強制的にこれに揃える (`:193, 294-295`) |
| `k_RenameOverlayFocusName` | const string | "RenameOverlayField"。`GUI.SetNextControlName` + `EditorGUI.FocusTextInControl` 用のフォーカス名 (`:51, 191-192, 172`) |

### 1.2 状態遷移

```
[Idle]
  │ BeginRename(name, userData, delay)     -> m_IsRenaming=true, m_IsWaitingForDelay = (delay>0)
  │                                            (:79-92)
  ▼
[WaitingForDelay] (delay>0 のときのみ)
  │  EditorApplication.CallDelayed(delay) -> BeginRenameInternalCallback (:88-89)
  │    └─ s_RecycledEditor.text = m_Name;  s_RecycledEditor.SelectAll(); (:97-98)
  │    └─ m_IsWaitingForDelay = false
  │    └─ Undo.undoRedoEvent += UndoRedoWasPerformed (:103-104)
  │  入力 (MouseDown / KeyDown) が来たら -> EndRename(false) して return false (:200-204)
  ▼
[Editing]
  │  OnGUI で TextField 描画 + キー入力処理
  │     - Esc            -> EndRename(false)            (:249-254)
  │     - Enter/KPEnter  -> EndRename(true)             (:255-260)
  │     - MouseDown 外側 -> EndRename(true)  (受理)     (:265-269)
  │     - Undo/Redo      -> EndRename(false)            (:163-168, 231-236)
  │     - GUIView LostFocus -> 呼び出し側が EndRename(true) する (TreeViewController.cs:611-614 / ProjectBrowser.cs:1257-1262)
  ▼
[EndRename]
   - EditorGUIUtility.editingTextField = false
   - EditorGUIUtility.renameWasCompleted = true
   - isRenamingFilename なら InternalEditorUtility.RemoveInvalidCharsFromFileName
   - trimLeadingAndTrailingWhitespace なら m_Name = m_Name.Trim()
   - m_UserAcceptedRename = acceptChanges
   - RepaintClientView()  (呼び出し側に「終わった」と気づかせるため)
   - (:107-140)
   ▼
[呼び出し側の RenameEnded]
   - 値を読む: name / originalName / userData / userAcceptedRename
   - 実際の rename を実行 (ObjectNames.SetNameSmartWithInstanceID / 自前)
   - 最後に Clear() (:148-161)
```

### 1.3 isWaitingForDelay の意義 (2 度クリック検出)

ファイラ系 UI で「選択済み行をもう一度クリック」したらリネームを開始する典型動作のため、`delay` (慣例: 0.5f) で待ち、その間に **MouseDown / KeyDown が来たら "二度押し" ではなくダブルクリック扱い** として `EndRename(false)` する仕掛け (`:200-204`)。
**TreeView は `IsRenaming(id)` 判定で `!isWaitingForDelay` も AND している** ため、delay 中は空欄を描かない (`TreeViewGUI.cs:600`)。

---

## 2. 呼び出し側プロトコル

### 2.1 BeginRename の前提

- すでに `m_IsRenaming` が立っていると **何もせず false を返す** (`:74-77`)。つまり 1 セッション 1 オーバーレイ。
- 呼び出し側は事前に Frame (スクロール追従) しておくのが安全。`ObjectListArea.BeginNamingNewAsset` が `Frame(instanceID, true, false)` してから `BeginRename` する (`ObjectListArea.cs:508-509`)。
- 単一選択が前提。TreeView は「可視&選択された行が複数」なら拒否する (`TreeViewController.cs:998-1010`)。
- GameObject の場合、`HideFlags.NotEditable` を弾く (`GameObjectTreeViewGUI.cs:349-353`)。

```csharp
public bool BeginRename(string name, TValue userData, float delay) // :72
```

### 2.2 OnEvent の戻り値の意味

- `OnEvent` は **GUIUtility.GetControlID** を 2 回呼ぶ (1 つはフォーカス用 Passive、1 つは TextField 用 Keyboard) ため、**GetControlID の発行順序が変わると即崩壊する**。だから呼び出し側はフレーム中の **GetControlID 列のどの位置で呼ぶか** を固定化する必要がある (Unity 本体は OnGUI 冒頭で呼んでいる: `ProjectBrowser.cs:2005-2008`)。
- `OnEvent()` の戻り値 `false` は **delay 中の入力で Cancel された** ことを意味する (`:200-204`)。Unity 本体はこの戻り値を見ていない (`TreeViewController.cs:986`)。

### 2.3 後処理 (RenameEnded コールバック)

Unity に明示的な `RenameEnded` イベントは無い。代わりに **OnGUI が `false` を返したら呼び出し側が手動で RenameEnded() を呼ぶ** プロトコル (`TreeViewGUI.cs:621-626`, `ObjectListArea.cs:596-607`)。

呼び出し側で必ずやること (順序固定):

1. `name = string.IsNullOrEmpty(overlay.name) ? overlay.originalName : overlay.name;` (`AssetsTreeViewGUI.cs:96`, `ObjectListArea.cs:548`, `GameObjectTreeViewGUI.cs:362`)
2. `instanceID = overlay.userData` を取り出す。
3. `if (overlay.userAcceptedRename)` のときだけ実際のリネームを実行する。
4. `if (overlay.HasKeyboardFocus()) GUIUtility.keyboardControl = m_KeyboardControlID;` で **キーフォーカスを自分の view ID に戻す** (`ObjectListArea.cs:569-570`, `TreeViewGUI.cs:609-613`)。これを忘れるとフォーカスがフロート状態になる。
5. `overlay.Clear()` で状態を完全リセット (`ObjectListArea.cs:591`, `TreeViewGUI.cs:634`)。

### 2.4 LostFocus / 二重 BeginRename 対策

- EditorWindow の `OnLostFocus()` で `EndRename(true)` を呼ぶ (`ProjectBrowser.cs:1257-1262`)。
- TreeViewController は描画フェーズで `!m_GUIView.hasFocus && state.renameOverlay.IsRenaming()` を見て `EndNameEditing(true)` する保険を追加している (`TreeViewController.cs:610-614`)。
- 新規 BeginRename の前に必ず `EndRenaming()` する (`ProjectBrowser.cs:2832`)。

---

## 3. UI / レイアウト

### 3.1 描画矩形の決定

- `editFieldRect` は **呼び出し側が毎フレーム計算してセット** する (`TreeViewGUI.cs:380-384`)。

```csharp
if (isRenamingThisItem && Event.current.type == EventType.Repaint)
    GetRenameOverlay().editFieldRect = GetRenameRect(rect, row, item);
```

- 計算ルール (TreeViewGUI 標準, `:359-369`): 行 rect の x + (foldout インデント) + (アイコン幅 + アイコン後の余白)。アイコンが無いならアイコン分は加算しない。

```csharp
float offset = GetContentIndent(item) + extraSpaceBeforeIconAndLabel;
if (GetIconForItem(item) != null)
    offset += k_SpaceBetweenIconAndText + k_IconWidth + iconTotalPadding;
return new Rect(rowRect.x + offset, rowRect.y, rowRect.width - offset, rowRect.height);
```

- ObjectListArea (グリッド/リスト) は `ObjectListLocalGroup.cs:1044-1058` で list/grid モードに応じて label rect を細かく調整してからセット。

### 3.2 スタイル参照

- デフォルト: `"PR TextField"` (`:284-285`)。テキスト高さを行に合わせるため `fontSize = lineStyle.fontSize` を上書き (`TreeViewGUI.cs:137-145`)。
- グリッドモードは `Styles.miniRenameField` (`ObjectListArea.cs:600`)。
- `padding.left` 分だけ rect.xMin を負に押し戻して「テキスト位置がラベルと一致するように」している (`:298-299`)。

### 3.3 リネーム中は元ラベルを描かない

```csharp
if (isRenamingThisItem) { selected = false; label = ""; } // TreeViewGUI.cs:386-391
```

選択ハイライトも消して、テキスト欄の背景だけが見えるようにする。

### 3.4 スクロール追従

オーバーレイ自身はスクロール追従しない。**呼び出し側が `Frame(instanceID)` で対象をビュー内に保つ** (`ObjectListArea.cs:508`)。スクロール中の `editFieldRect` は Repaint 毎に再計算されるので、結果的に追従する。

### 3.5 描画が他 UI の上に来るための呼び出し順

`TreeViewGUI` の流儀:

```csharp
public virtual void BeginRowGUI() {
    if (Event.current.type != EventType.Repaint)
        DoRenameOverlay();          // 入力処理 (TextField が他 UI から keyboardControl を奪われる前)
}
public virtual void EndRowGUI() {
    DrawDraggingInsertionMarkerIfNeeded();
    if (Event.current.type == EventType.Repaint)
        DoRenameOverlay();          // 描画 (一番最後 = 最前面)
}
```
(`TreeViewGUI.cs:290-339`)

---

## 4. 新規作成パス (CreateAsset + EndNameEditAction)

### 4.1 起点

`ProjectWindowUtil.StartNameEditingIfProjectWindowExists(instanceID, endAction, pathName, icon, resourceFile, selectAssetBeingCreated)` (`ProjectWindowUtil.cs:709-737`)
- Project Browser が存在しない場合は **即時** `EndNameEditAction(endAction, instanceID, "Assets/"+pathName, resourceFile, true)` を呼んでデフォルト名でファイル作成だけ行う (`:730-735`)。
- 存在する場合は `pb.BeginPreimportedNameEditing(...)` (`:726`)。

### 4.2 ProjectBrowser 側

`ProjectBrowser.BeginPreimportedNameEditing` (`ProjectBrowser.cs:2826-`):

1. `EndRenaming()` で進行中のリネームを終わらせる (`:2832`)。
2. `m_ListAreaState.m_CreateAssetUtility.BeginNewAssetCreation(instanceID, endAction, pathName, icon, resourceFile, selectAssetBeingCreated)`
   - `CreateAssetUtility` が `m_EndAction / m_InstanceID / m_Path / m_Icon / m_ResourceFile` を保持 (`CreateAssetUtility.cs:76-112`)。
   - パスは `AssetDatabase.GetUniquePathNameAtSelectedPath` でユニーク化される。
3. `ShowFolderContents(folder, true)` で当該フォルダを開く。
4. `m_ListArea.BeginNamingNewAsset(originalName, instanceID, isCreatingNewFolder)` -> 内部で `GetRenameOverlay().BeginRename(newAssetName, instanceID, 0f)` (`ObjectListArea.cs:503-517`)。

### 4.3 fake item

リネーム中に **まだディスク上に存在しないファイルの行** を見せるための仕掛け。`AssetsTreeViewGUI.SyncFakeItem` (`:118-130`) で

```csharp
if (!m_TreeView.data.HasFakeItem() && GetCreateAssetUtility().IsCreatingNewAsset())
    m_TreeView.data.InsertFakeItem(instanceID, parentInstanceID, originalName, icon);
```

`SyncFakeItem` は `TreeViewGUI.BeginRowGUI` の冒頭で毎フレーム呼ばれる (`TreeViewGUI.cs:296`)。

### 4.4 RenameEnded (新規作成版)

`AssetsTreeViewGUI.RenameEnded` (`:94-116`) / `ObjectListArea.RenameEnded` (`:545-586`):

```csharp
if (userAccepted) {
    if (isCreating)  GetCreateAssetUtility().EndNewAssetCreation(name);
    else             ObjectNames.SetNameSmartWithInstanceID(instanceID, name);
}
else if (isCreating) GetCreateAssetUtility().EndNewAssetCreationCanceled(name);
```

`CreateAssetUtility.EndNewAssetCreation(name)` は最終的に `ProjectWindowUtil.EndNameEditAction(endAction, instanceID, "<folder>/<name><ext>", resourceFile, true)` を呼び、これが `endAction.Action(...)` を実行してアセットを物理生成 (`CreateAssetUtility.cs:115-126`, `ProjectWindowUtil.cs:322-333`)。
`Cancelled` 時は `endAction.Cancelled(...)` (デフォルト実装は `Selection.activeObject = null`)。

### 4.5 EndNameEditAction の定義

`ProjectWindowUtil.cs:43-57`:

```csharp
public abstract class EndNameEditAction : ScriptableObject
{
    public abstract void Action(int instanceId, string pathName, string resourceFile);
    public virtual void Cancelled(int instanceId, string pathName, string resourceFile) {}
    public virtual void CleanUp() { DestroyImmediate(this); }
}
```

自前ツールから呼ぶときは `ScriptableObject.CreateInstance<MyEndAction>()` で渡す。Unity の `DoCreateFolder`, `DoCreateNewAsset`, `DoCreateScene`, `DoCreatePrefab` などが参考 (`ProjectWindowUtil.cs:59-260`)。

---

## 5. 複数行 / カスタム描画モードは可能か

**不可**。
- `m_EditFieldRect` は単一 `Rect`、`m_TextFieldControlID` も単一 int (`:30, 69`)。
- `DoTextField` は `EditorGUI.s_RecycledEditor` 1 個に固定されており (`:301`)、`BeginRenameInternalCallback` は `EditorGUI.s_RecycledEditor.text = m_Name; SelectAll();` でグローバルエディタを初期化する (`:97-98`)。複数同時編集すると競合する。
- TextField の中身は `EditorGUI.DoTextField(...)` の戻り値で 1 行のみ。`MultilineTextField` 呼び出し経路は無い。

カスタム描画したい場合は `OnGUI(GUIStyle textFieldStyle)` でスタイルを差し替える程度。**それ以上の自由度が要るなら RenameOverlay を流用せず、自前の `TextField + controlID` 実装にする** べき。

---

## 6. Isuzu に実装するための擬似コード

> **前提**: RenameOverlay は internal。
> 候補 A: `internal class` だが `EditorGUI.s_RecycledEditor` も internal なので、Reflection は壊れやすい。
> 候補 B: **自前ミニ実装** (推奨。仕様は本マニュアル通り)。
>
> 以下のコードは「Isuzu 名前空間で独立した `IsuzuRenameOverlay<T>` を実装する」前提の擬似コード。Unity 側 RenameOverlay の API シグネチャと一致させているので、後で Reflection 版に差し替えるのも容易。

### 6.1 共通: IsuzuRenameOverlay<T> 擬似コード

```csharp
namespace IsuzuUtilityTools.Shared
{
    [System.Serializable]
    internal sealed class IsuzuRenameOverlay<T>
    {
        // Fields (RenameOverlay.cs:23-44 に対応)
        [SerializeField] bool   m_IsRenaming;
        [SerializeField] bool   m_UserAcceptedRename;
        [SerializeField] string m_Name;
        [SerializeField] string m_OriginalName;
        [SerializeField] T      m_UserData;
        [SerializeField] Rect   m_EditFieldRect;
        [SerializeField] bool   m_IsWaitingForDelay;
        [SerializeField] bool   m_IsRenamingFilename;
        [SerializeField] bool   m_TrimWhitespace;
        EventType m_OriginalEventType = EventType.Ignore;
        EditorWindow m_ClientWindow;

        const string k_FocusName = "IsuzuRenameOverlayField";
        static readonly int s_TextFieldHash = "IsuzuRenameField".GetHashCode();
        int m_TextFieldControlID;

        public string name => m_Name;
        public string originalName => m_OriginalName;
        public bool userAcceptedRename => m_UserAcceptedRename;
        public T    userData => m_UserData;
        public bool isWaitingForDelay => m_IsWaitingForDelay;
        public Rect editFieldRect { get => m_EditFieldRect; set => m_EditFieldRect = value; }
        public bool isRenamingFilename { get => m_IsRenamingFilename; set => m_IsRenamingFilename = value; }
        public bool trimLeadingAndTrailingWhitespace { get => m_TrimWhitespace; set => m_TrimWhitespace = value; }

        public bool IsRenaming() => m_IsRenaming;
        public bool HasKeyboardFocus() => GUI.GetNameOfFocusedControl() == k_FocusName;

        public bool BeginRename(string name, T userData, float delay)
        {
            if (m_IsRenaming) return false;
            m_Name = m_OriginalName = name;
            m_UserData = userData;
            m_UserAcceptedRename = false;
            m_IsRenaming = true;
            m_IsWaitingForDelay = delay > 0f;
            m_EditFieldRect = default;
            m_ClientWindow = EditorWindow.focusedWindow;

            if (delay > 0f) EditorApplication.CallDelayed(BeginRenameInternal, delay);
            else            BeginRenameInternal();
            return true;
        }

        void BeginRenameInternal()
        {
            // RenameOverlay は EditorGUI.s_RecycledEditor.text/SelectAll を触るが
            // 我々は触れないので、初回 OnGUI 時に GUIUtility.keyboardControl=ID で SelectAll を発火させる
            m_IsWaitingForDelay = false;
            m_ClientWindow?.Repaint();
        }

        public void EndRename(bool acceptChanges)
        {
            if (!m_IsRenaming) return;
            EditorGUIUtility.editingTextField = false;
            if (m_IsRenamingFilename)
                m_Name = InternalEditorUtility.RemoveInvalidCharsFromFileName(m_Name, true);
            if (m_TrimWhitespace) m_Name = m_Name?.Trim();
            m_IsRenaming = false;
            m_IsWaitingForDelay = false;
            m_UserAcceptedRename = acceptChanges;
            m_ClientWindow?.Repaint();
        }

        public void Clear()
        {
            m_IsRenaming = m_IsWaitingForDelay = m_UserAcceptedRename = false;
            m_Name = m_OriginalName = "";
            m_EditFieldRect = default;
            m_UserData = default;
            m_OriginalEventType = EventType.Ignore;
        }

        // OnGUI 冒頭で必ず呼ぶ
        public bool OnEvent()
        {
            if (!m_IsRenaming) return true;
            if (!m_IsWaitingForDelay)
            {
                GUIUtility.GetControlID(84895748, FocusType.Passive);
                GUI.SetNextControlName(k_FocusName);
                EditorGUI.FocusTextInControl(k_FocusName);
                m_TextFieldControlID = GUIUtility.GetControlID(s_TextFieldHash, FocusType.Keyboard, m_EditFieldRect);
            }
            m_OriginalEventType = Event.current.type;
            if (m_IsWaitingForDelay &&
                (m_OriginalEventType == EventType.MouseDown || m_OriginalEventType == EventType.KeyDown))
            {
                EndRename(false);
                return false;
            }
            return true;
        }

        // 描画。継続するなら true、終わったら false
        public bool OnGUI(GUIStyle style = null)
        {
            if (m_IsWaitingForDelay) return true;
            if (!m_IsRenaming) return false;
            if (m_EditFieldRect.width <= 0 || m_EditFieldRect.height <= 0 || m_TextFieldControlID == 0)
            {
                HandleUtility.Repaint();
                return true;
            }
            Event evt = Event.current;
            if (evt.type == EventType.KeyDown)
            {
                if (evt.keyCode == KeyCode.Escape) { evt.Use(); EndRename(false); return false; }
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                                                   { evt.Use(); EndRename(true);  return false; }
            }
            if (m_OriginalEventType == EventType.MouseDown &&
                (Event.current.type == EventType.Used || !m_EditFieldRect.Contains(Event.current.mousePosition)))
            {
                EndRename(true);
                return false;
            }

            if (GUIUtility.keyboardControl != m_TextFieldControlID)
                GUIUtility.keyboardControl = m_TextFieldControlID;

            GUI.SetNextControlName(k_FocusName);
            style ??= EditorStyles.textField;
            m_Name = EditorGUI.TextField(m_EditFieldRect, m_Name, style);

            if (evt.type == EventType.ScrollWheel) evt.Use();
            return true;
        }
    }
}
```

### 6.2 OriginalHierarchy 用 (GameObject Rename) 擬似コード

```csharp
// HierarchyEnhancerDrawer の項目描画フック内
static IsuzuRenameOverlay<int> s_RenameOverlay = new IsuzuRenameOverlay<int>();

[InitializeOnLoadMethod]
static void Init()
{
    EditorApplication.hierarchyWindowItemOnGUI -= OnItemGUI;
    EditorApplication.hierarchyWindowItemOnGUI += OnItemGUI;
}

static void OnItemGUI(int instanceID, Rect selectionRect)
{
    // 1) OnEvent はウィンドウ単位で呼びたいが、Hierarchy には先回りフックが無いので
    //    最初の項目で 1 回だけ呼ぶ
    if (Event.current.type != EventType.Repaint && !s_OnEventCalledThisFrame)
    {
        s_RenameOverlay.OnEvent();
        s_OnEventCalledThisFrame = true;
        EditorApplication.delayCall += () => s_OnEventCalledThisFrame = false;
    }

    GameObject go = EditorUtility.InstanceIDToObject(instanceID) as GameObject;
    if (go == null) return;

    bool isRenamingThis = s_RenameOverlay.IsRenaming()
                       && s_RenameOverlay.userData == instanceID
                       && !s_RenameOverlay.isWaitingForDelay;

    if (isRenamingThis && Event.current.type == EventType.Repaint)
    {
        // Hierarchy のラベル矩形 (アイコン分オフセット)
        var rect = selectionRect;
        rect.x += 16f; rect.width -= 16f;
        s_RenameOverlay.editFieldRect = rect;
    }

    if (isRenamingThis)
    {
        // 既存ラベルを白で塗りつぶし
        EditorGUI.DrawRect(selectionRect, EditorStyles.toolbar.normal.textColor); // 適宜
        if (!s_RenameOverlay.OnGUI())
        {
            RenameEnded();
        }
    }
}

static void RenameEnded()
{
    if (s_RenameOverlay.userAcceptedRename)
    {
        var go = EditorUtility.InstanceIDToObject(s_RenameOverlay.userData) as GameObject;
        if (go != null)
        {
            Undo.RecordObject(go, "Rename GameObject");
            go.name = string.IsNullOrEmpty(s_RenameOverlay.name)
                ? s_RenameOverlay.originalName : s_RenameOverlay.name;
        }
    }
    s_RenameOverlay.Clear();
    EditorApplication.RepaintHierarchyWindow();
}

// F2 / "選択行をもう一度クリック" でリネーム開始
public static void BeginRenameSelected()
{
    var go = Selection.activeGameObject;
    if (go == null) return;
    s_RenameOverlay.BeginRename(go.name, go.GetInstanceID(), 0f);
    EditorApplication.RepaintHierarchyWindow();
}
```

ポイント:
- Hierarchy 標準のラベル描画と被るため、`isRenamingThis` の行は **背景塗りつぶし -> OnGUI** の順にする。
- Unity 標準のリネーム (F2) と競合する場合は `s_RenameOverlay.IsRenaming()` のとき `Event.current.Use()` で奪い取る。
- LostFocus に相当するフックは `EditorApplication.update` で `EditorWindow.focusedWindow` を監視する形で代用。

### 6.3 ProjectBrowser 用 (Asset Rename) 擬似コード

```csharp
static IsuzuRenameOverlay<int> s_AssetRename = new IsuzuRenameOverlay<int>
{
    isRenamingFilename = true,                   // 禁止文字対策
    trimLeadingAndTrailingWhitespace = true,
};

[InitializeOnLoadMethod]
static void Init()
{
    EditorApplication.projectWindowItemOnGUI -= OnItemGUI;
    EditorApplication.projectWindowItemOnGUI += OnItemGUI;
}

static void OnItemGUI(string guid, Rect rect)
{
    // OnEvent をフレーム 1 回 (省略: hierarchy と同じテク)
    EnsureOnEventCalled();

    int instanceID = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
        AssetDatabase.GUIDToAssetPath(guid))?.GetInstanceID() ?? 0;
    bool renaming = s_AssetRename.IsRenaming()
                 && s_AssetRename.userData == instanceID
                 && !s_AssetRename.isWaitingForDelay;
    if (!renaming) return;

    if (Event.current.type == EventType.Repaint)
    {
        // Asset 行も同様にラベル矩形を計算
        var r = rect; r.xMin += 18f;
        s_AssetRename.editFieldRect = r;
        EditorGUI.DrawRect(r, new Color(0,0,0,0.6f));
    }
    if (!s_AssetRename.OnGUI())
        AssetRenameEnded();
}

static void AssetRenameEnded()
{
    if (s_AssetRename.userAcceptedRename)
    {
        string newName = string.IsNullOrEmpty(s_AssetRename.name)
            ? s_AssetRename.originalName : s_AssetRename.name;
        // ObjectNames.SetNameSmartWithInstanceID と等価
        var path = AssetDatabase.GetAssetPath(s_AssetRename.userData);
        AssetDatabase.RenameAsset(path, newName);
    }
    s_AssetRename.Clear();
    EditorApplication.RepaintProjectWindow();
}
```

注意: `projectWindowItemOnGUI` は Unity が描いた **後** に呼ばれる。標準のラベル文字列が見えてしまうので **背景で塗りつぶす** か、`Event.current.Use()` で標準処理を抑制したいなら自前 ProjectWindow を用意する。

### 6.4 CreateAsset 直後の Rename (Project Browser)

新規アセット作成はそのまま Unity の `ProjectWindowUtil.StartNameEditingIfProjectWindowExists` に乗せるのが最も堅い (`ProjectWindowUtil.cs:709`)。
独自実装したい場合は以下のフロー (`CreateAssetUtility` 等価):

```csharp
internal sealed class IsuzuCreateAssetUtility
{
    EndNameEditAction m_EndAction;
    int    m_InstanceID;
    string m_Path;
    Texture2D m_Icon;
    string m_ResourceFile;

    public bool Begin(int instanceID, EndNameEditAction endAction, string pathName, Texture2D icon, string resourceFile)
    {
        m_Path = AssetDatabase.GenerateUniqueAssetPath(pathName);   // CreateAssetUtility.cs:90
        if (string.IsNullOrEmpty(m_Path)) return false;
        m_InstanceID = instanceID; m_EndAction = endAction; m_Icon = icon; m_ResourceFile = resourceFile;
        return true;
    }

    public void End(string nameOnly, bool accepted)
    {
        string folder = System.IO.Path.GetDirectoryName(m_Path).Replace('\\','/');
        string ext    = System.IO.Path.GetExtension(m_Path);
        string final  = folder + "/" + nameOnly + (nameOnly.EndsWith(ext,StringComparison.OrdinalIgnoreCase) ? "" : ext);
        final = AssetDatabase.GenerateUniqueAssetPath(final);

        try
        {
            if (accepted) m_EndAction?.Action(m_InstanceID, final, m_ResourceFile);
            else          m_EndAction?.Cancelled(m_InstanceID, final, m_ResourceFile);
        }
        finally
        {
            if (m_EndAction != null) UnityEngine.Object.DestroyImmediate(m_EndAction); // CleanUp()
            m_EndAction = null; m_Path = null;
        }
    }
}

// 使い方
void CreateNewAssetWithRename<TEndAction>(string filename, Texture2D icon) where TEndAction : EndNameEditAction
{
    var endAction = ScriptableObject.CreateInstance<TEndAction>();
    s_CreateUtil.Begin(0, endAction, filename, icon, null);
    s_AssetRename.BeginRename(System.IO.Path.GetFileNameWithoutExtension(s_CreateUtil.path), instanceID:0, delay:0f);
}

// RenameEnded で
if (s_CreateUtil.IsCreating)
    s_CreateUtil.End(s_AssetRename.name, s_AssetRename.userAcceptedRename);
else if (s_AssetRename.userAcceptedRename)
    AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(s_AssetRename.userData), s_AssetRename.name);
```

ポイント:
- `EndNameEditAction.CleanUp()` は `DestroyImmediate(this)` (`ProjectWindowUtil.cs:53-56`) なので必ず呼ぶ。
- 「fake item」はカスタム ProjectBrowser を持たない以上、表示できない。**作成完了までは行が無い** ことを受け入れるか、**先に空の placeholder を `AssetDatabase.CreateAsset` してから rename** する 2 段階方式にする (Unity が新規アセットでやっているのは前者の擬似版)。

---

## 7. キーポイント 5 行サマリ

1. **必ず `OnEvent()` を OnGUI 冒頭で呼ぶ**。controlID/フォーカス予約と delay 中の入力検出が動かない (`RenameOverlay.cs:182-207`)。
2. **`editFieldRect` は呼び出し側が毎フレーム Repaint 時にセット**、リネーム中は元ラベルを描かず空欄にする (`TreeViewGUI.cs:380-391`)。
3. **OnGUI(style) は描画レイヤ最後に呼んで最前面化**、Enter/Esc/外側 MouseDown/Undo で自動終了し、false が返ったら呼び出し側が `RenameEnded()` を実行する (`RenameOverlay.cs:209-277`, `TreeViewGUI.cs:621-626`)。
4. **EndRename 後の必須クリーンアップ**: `name=空ならoriginalName` フォールバック → `userAcceptedRename` で実リネーム → `HasKeyboardFocus` ならフォーカスを window 側 controlID に戻す → `Clear()` (`ObjectListArea.cs:545-594`)。
5. **新規アセット作成は `ProjectWindowUtil.StartNameEditingIfProjectWindowExists` + `EndNameEditAction` のペアに乗せる**。自前で組むなら `CreateAssetUtility` 相当の状態保持クラスを用意し、RenameEnded で `EndAction.Action(...)` or `Cancelled(...)` を呼んで `CleanUp()` で `DestroyImmediate` する (`ProjectWindowUtil.cs:322-333`, `CreateAssetUtility.cs:115-134`)。
