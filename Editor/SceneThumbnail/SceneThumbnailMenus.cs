using System.Collections.Generic;
using System.Linq;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;

namespace IsuzuUtilityTools.SceneThumbnail
{
    internal static class SceneThumbnailMenus
    {
        #region Capture Current Scene

        [MenuItem("Assets/Scene Thumbnail/Capture Current Scene", false, 1000)]
        private static void CaptureCurrentScene()
        {
            var scene = SceneManager.GetActiveScene();

            if (string.IsNullOrEmpty(scene.path))
            {
                EditorUtility.DisplayDialog(
                    "Scene Thumbnail",
                    "現在のシーンが保存されていません。先にシーンを保存してください。",
                    "OK"
                );
                return;
            }

            var resolution = SceneThumbnailSettings.Instance.ThumbnailResolution;
            var scenePath = scene.path;

            // Camera.RenderはOnGUI/MenuItem中に呼べないため、delayCallで遅延実行
            SceneThumbnailCapture.CaptureCurrentSceneAsync(resolution, texture =>
            {
                if (texture == null)
                {
                    Debug.LogWarning("[SceneThumbnail] キャプチャに失敗しました。シーンにカメラがあることを確認してください。");
                    return;
                }

                var guid = AssetDatabase.AssetPathToGUID(scenePath);
                SceneThumbnailCache.Instance.SaveThumbnail(guid, texture);
                UnityEngine.Object.DestroyImmediate(texture);

                EditorApplication.RepaintProjectWindow();
                Debug.Log($"[SceneThumbnail] Captured thumbnail for: {scenePath}");
            });
        }

        #endregion

        #region Generate for Selected

        [MenuItem("Assets/Scene Thumbnail/Generate for Selected Scenes", false, 1001)]
        private static void GenerateForSelected()
        {
            var scenePaths = GetSelectedScenePaths();

            if (scenePaths.Length == 0)
            {
                return;
            }

            SceneThumbnailCapture.CaptureScenesAsync(scenePaths);
        }

        [MenuItem("Assets/Scene Thumbnail/Generate for Selected Scenes", true)]
        private static bool GenerateForSelectedValidation()
        {
            return GetSelectedScenePaths().Length > 0;
        }

        #endregion

        #region Delete Thumbnail

        [MenuItem("Assets/Scene Thumbnail/Delete Thumbnail", false, 1020)]
        private static void DeleteSelectedThumbnails()
        {
            var guids = GetSelectedSceneGuids();

            foreach (var guid in guids)
            {
                SceneThumbnailCache.Instance.DeleteThumbnail(guid);
            }

            EditorApplication.RepaintProjectWindow();
            Debug.Log($"[SceneThumbnail] Deleted {guids.Length} thumbnail(s).");
        }

        [MenuItem("Assets/Scene Thumbnail/Delete Thumbnail", true)]
        private static bool DeleteSelectedThumbnailsValidation()
        {
            return GetSelectedSceneGuids().Any(guid => SceneThumbnailCache.Instance.HasThumbnail(guid));
        }

        #endregion

        #region Generate All

        [MenuItem("Assets/Scene Thumbnail/Generate All Scene Thumbnails", false, 1050)]
        private static void GenerateAll()
        {
            var sceneGuids = AssetDatabase.FindAssets("t:SceneAsset");
            var scenePaths = sceneGuids
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToArray();

            if (scenePaths.Length == 0)
            {
                EditorUtility.DisplayDialog(
                    "Scene Thumbnail",
                    "プロジェクト内にシーンが見つかりません。",
                    "OK"
                );
                return;
            }

            var confirm = EditorUtility.DisplayDialog(
                "Scene Thumbnail",
                $"{scenePaths.Length}個のシーンのサムネイルを生成します。\n現在のシーンが一時的に閉じられます。",
                "生成",
                "キャンセル"
            );

            if (!confirm)
            {
                return;
            }

            SceneThumbnailCapture.CaptureScenesAsync(scenePaths);
        }

        #endregion

        #region Utilities

        private static string[] GetSelectedScenePaths()
        {
            var paths = new List<string>();

            foreach (var guid in Selection.assetGUIDs)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);

                if (!string.IsNullOrEmpty(path) && path.EndsWith(".unity"))
                {
                    paths.Add(path);
                }
            }

            return paths.ToArray();
        }

        private static string[] GetSelectedSceneGuids()
        {
            var guids = new List<string>();

            foreach (var guid in Selection.assetGUIDs)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);

                if (!string.IsNullOrEmpty(path) && path.EndsWith(".unity"))
                {
                    guids.Add(guid);
                }
            }

            return guids.ToArray();
        }

        #endregion
    }
}
