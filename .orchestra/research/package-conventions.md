# ProjectBrowser ツール実装時の規約・パターンガイド

`jp.shiranui-isuzu.utility-tools` パッケージは、ツール群を統一的に管理するための明確な規約を定めています。新規 ProjectBrowser ツール実装時に従うべき構成・命名・パターンを以下にまとめます。

## フォルダ構成とアセンブリ

ツールは必ず `Editor/<ToolName>/` 配下に専用フォルダを置きます。HierarchyFavorites、FolderComment、ColoredConsole などが実例です。ランタイムが必要な場合のみ `Runtime/<ToolName>/` を切ります。すべてのツールは単一の asmdef (`Editor/IsuzuUtilityTools.Editor.asmdef`) に統合され、ツールごとに分けません (file:Editor/IsuzuUtilityTools.Editor.asmdef:1-18)。共通ユーティリティは `Editor/Shared/` に配置します。

## 名前空間と命名規約

名前空間は `IsuzuUtilityTools.<ToolName>` を厳守します (例: `IsuzuUtilityTools.ProjectBrowser`)。CODING_STANDARDS.md に従い、クラスは PascalCase、private フィールドは camelCase、定数は PascalCase。すべてのインスタンスメンバにアクセスする際は必ず `this.` を付与します (file:CODING_STANDARDS.md:45-59)。Settings クラスや Window クラスは sealed で修飾します。

## 永続化パターン: ProjectSettings JSON

ProjectBrowser の設定は `ProjectSettings/<ToolName>Settings.json` に保存します。FolderCommentSettings が標準実装例で (file:Editor/FolderComment/FolderCommentSettings.cs:1-79)、シングルトンパターンで Instance プロパティを提供、JsonUtility による Load/Save を実装。SettingsProvider 属性で Project Settings UI に統合し、`EditorApplication.RepaintProjectWindow()` で UI 更新を通知します。

## EditorWindow 実装パターン

EditorWindow を実装するツールは `<ToolName>Window` クラスで sealed class を定義。`[MenuItem]` 属性で Window メニューに登録します。ProfilerExporterWindow (file:Editor/ProfilerExporter/ProfilerExporterWindow.cs:40-45)、ColoredConsoleWindow (file:Editor/ColoredConsole/ColoredConsoleWindow.cs:30-34) が参考になります。メニューパス例: `"Window/Isuzu Utility Tools/<ToolName>"` または `"IsuzuUtilityTools/<ToolName>"`。UI は IMGUI で実装され、複雑なレイアウトは ReorderableList を活用 (file:Editor/HierarchyFavorites/HierarchyFavoritesPanel.cs:15-60)。

## ファイル分割パターン

ツール内で複数責務を分ける場合、ファイルを細分化します:
- `<ToolName>Window.cs`: EditorWindow 本体
- `<ToolName>Settings.cs`: 設定管理・永続化
- `<ToolName>Database.cs`: データベース/キャッシュ管理
- `<ToolName>Data.cs`: シリアライズ対象の data 型 (file:Editor/FolderComment/FolderCommentData.cs:1-68)
- `<ToolName>Menus.cs`: MenuItem メソッド集約 (file:Editor/HierarchyFavorites/HierarchyFavoritesMenus.cs:1-50)
- `<ToolName>Drawer.cs`: UI 描画ロジック (HierarchyFavoritesPanel など)
- `<ToolName>Styles.cs`: GUI リソース管理 (色、フォント、GUIStyle)

## GUI リソース最適化

EditorWindow の内部に `private static class Styles` をネストし、GUIStyle や GUIContent をキャッシュします。Color は static readonly で定義; GUIStyle は lazy 初期化 (`??=`) で domain reload 対応。OnGUI 内での毎フレーム `new GUIStyle()` は禁止 (file:unity-editor-optimization.md)。

## データベース・Manager パターン

状態保持が必要なツールは `<ToolName>Database.cs` で シングルトン Database を実装し、Instance プロパティで公開します。GUID ベースの Entry 管理 (FolderComment、HierarchyFavorites)、変更イベント `OnDataChanged` などの通知機構を含めます。

## コーディング規約のポイント

CODING_STANDARDS.md (file:CODING_STANDARDS.md:1-319) で指定:
- Null チェックは `== null` / `!= null` (`is null` 禁止)
- var 優先、明示的型は型が不明瞭な場合のみ
- LINQ はメソッド構文 (クエリ構文禁止)
- 属性は複数行で; フィールド属性は同一行に複数可
- using 順序: System → UnityEngine/Editor → プロジェクト固有、各グループを空行で区切る

ProjectBrowser 実装時は既存ツール (特に SceneThumbnailWindow、HierarchyFavoritesPanel) を参考に、同一の規約に従うことでコード一貫性と保守性を確保できます。
