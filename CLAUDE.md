# Isuzu Utility Tools

自身用の便利ツール群をまとめたUnityパッケージ。

## ツール追加の規約

- ツールごとに `Editor/<ToolName>/`、ランタイムが必要なら `Runtime/<ToolName>/` にフォルダを切る
- 名前空間は `IsuzuUtilityTools.<ToolName>` (例: `IsuzuUtilityTools.FolderComment`)
- asmdefはパッケージで1つ（ツールごとに分けない）。全ツールが同一アセンブリに入る
- Editor専用ツールでもRuntime側にデータ型が必要になる場合は `Runtime/<ToolName>/` に置く
- 永続データは `ProjectSettings/` にJSON保存（Assets以下を汚さない）

## 設計思想

- 不要な抽象化を避け、必要最小限の構成にする
- 外部リポジトリを参考にする場合、Factory/Interface等の過剰パターンは削ぎ落としてシンプルにする
- ツール間の依存は極力避ける。共通ユーティリティが必要なら `Editor/Shared/` や `Runtime/Shared/` に置く

## コーディング規約

`CODING_STANDARDS.md` を参照
