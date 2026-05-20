using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// 現在のフォルダを強制ターゲットにしてアセット作成を行うヘルパー。
    /// Unity 標準の Create メニューは Selection.activeObject に依存するため、
    /// 標準 Project Window の選択状態によって作成先が変わる問題を回避する。
    /// </summary>
    internal static class AssetCreator
    {
        internal static string EnsureFolder(string folderGuid)
        {
            var path = ProjectBrowserDatabase.GetFolderPath(folderGuid);
            if (string.IsNullOrEmpty(path))
            {
                path = "Assets";
            }

            // Packages 配下は書き込み不可なので Assets ルートにフォールバック
            if (path.StartsWith("Packages", System.StringComparison.OrdinalIgnoreCase))
            {
                path = "Assets";
            }

            return path;
        }

        internal static void PinSelection(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath))
            {
                return;
            }

            var folder = AssetDatabase.LoadAssetAtPath<Object>(folderPath);
            if (folder != null)
            {
                // 標準 Project Window へフォーカスを奪わずに Selection だけ更新
                Selection.objects = new Object[] { folder };
                Selection.activeObject = folder;
            }
        }

        internal static void ExecuteCreateMenu(string folderPath, string menuPath)
        {
            // Selection を強制設定してから標準メニュー実行 → 標準 ProjectBrowser でも
            // 必ず Selection を読むため意図したフォルダに作成される。
            PinSelection(folderPath);
            EditorApplication.delayCall += () => EditorApplication.ExecuteMenuItem(menuPath);
        }

        internal static void CreateFolder(string parentFolderPath)
        {
            parentFolderPath = NormalizeWritable(parentFolderPath);
            var newPath = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(parentFolderPath, "New Folder").Replace("\\", "/"));
            AssetDatabase.CreateFolder(parentFolderPath, Path.GetFileName(newPath));
            AssetDatabase.Refresh();
        }

        internal static void CreateScript(string parentFolderPath)
        {
            parentFolderPath = NormalizeWritable(parentFolderPath);
            PinSelection(parentFolderPath);
            // ProjectWindowUtil.CreateScriptAssetFromTemplateFile は内部 API。
            // 代わりに標準メニューを使う (Selection は固定済み)。
            EditorApplication.delayCall += () => EditorApplication.ExecuteMenuItem("Assets/Create/C# Script");
        }

        internal static void CreateScriptableObject<T>(string parentFolderPath, string defaultName) where T : ScriptableObject
        {
            parentFolderPath = NormalizeWritable(parentFolderPath);
            var asset = ScriptableObject.CreateInstance<T>();
            var path = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(parentFolderPath, $"{defaultName}.asset").Replace("\\", "/"));
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            IsuzuUtilityTools.UtilityPing.Ping(asset);
        }

        internal static void ImportFile(string parentFolderPath, string sourceFilePath)
        {
            if (string.IsNullOrEmpty(sourceFilePath) || !File.Exists(sourceFilePath))
            {
                return;
            }

            parentFolderPath = NormalizeWritable(parentFolderPath);
            var dest = AssetDatabase.GenerateUniqueAssetPath(
                Path.Combine(parentFolderPath, Path.GetFileName(sourceFilePath)).Replace("\\", "/"));

            try
            {
                File.Copy(sourceFilePath, dest);
                AssetDatabase.ImportAsset(dest);
                AssetDatabase.Refresh();
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[IsuzuProjectBrowser] Import failed: {e.Message}");
            }
        }

        internal static string NormalizeWritable(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath))
            {
                return "Assets";
            }

            if (folderPath.StartsWith("Packages", System.StringComparison.OrdinalIgnoreCase))
            {
                return "Assets";
            }

            return folderPath;
        }
    }
}
