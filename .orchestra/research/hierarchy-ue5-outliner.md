# UE5 World Outliner 機能調査

Unityの代替Hierarchyツール設計のための参考情報。

## MVP必須機能

| 機能 | 詳細 |
|------|------|
| ツリー表示 | Level内のActorをツリー表示、Attach (親子化) 対応 |
| 検索 | テキスト検索 (部分一致、`-`除外、`+`完全、`"句"`、空白AND) |
| Key:Value検索 | `t:Type`, `tag:Tag`, `l:Layer` (Unity QuickSearch互換) |
| フォルダ | 右クリック→Create Folder、D&Dで投入・ネスト、折りたたみ |
| フォルダ可視性 | 目アイコンで表示/非表示、子に伝播 |
| 行可視性 | 行ごとの目アイコン (Hidden in Editor) |
| 行ロック | Lockアイコン (選択不可化) |
| カラム | Name + Visibility + Type (Class) |
| ソート | ヘッダクリックでソート |
| コンテキストメニュー | Rename / Delete / Duplicate / Cut/Copy/Paste / Move to Folder / Create Folder Here / Frame in Viewport |

## Nice-to-have (Phase 2)

- フォルダ色付け
- カラム追加 (Layer / Tag / ID Name)
- 検索フィルタプリセット
- 比較演算子 / 論理演算子 (`AND/OR/()`)

## Skip

- Source Control列
- Edit Blueprint連携

## Unity標準Hierarchyとの差別化ポイント

1. **「仮想フォルダ」** — GameObjectを増やさずに論理整理 (最大の差別化)
2. **Key:Value検索構文** — Unity Project Browser準拠で学習コスト低
3. **フォルダ単位のVisibility/Lock伝播** — Unity標準にない
4. **多カラム表示** — Type/Layer/Tag等を一目で

## 参考

- https://dev.epicgames.com/documentation/en-us/unreal-engine/outliner-in-unreal-engine
- https://dev.epicgames.com/documentation/en-us/unreal-engine/advanced-search-syntax-in-unreal-engine
