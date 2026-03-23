using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace IsuzuUtilityTools.SceneThumbnail
{
    internal static class SceneThumbnailCapture
    {
        private const int DefaultResolution = 256;
        private const int BatchDelayFrames = 5;

        /// <summary>
        /// Captures a thumbnail for the active scene via delayed callback.
        /// Camera.Render must not be called during OnGUI (D3D12 command buffer conflict).
        /// </summary>
        internal static void CaptureCurrentSceneAsync(int resolution, Action<Texture2D> onCaptured)
        {
            // delayCallで次フレームに遅延させ、描画パイプライン外でCamera.Renderを呼ぶ
            EditorApplication.delayCall += () =>
            {
                var texture = CaptureCurrentSceneImmediate(resolution);
                onCaptured?.Invoke(texture);
            };
        }

        /// <summary>
        /// Immediately captures a thumbnail. Must be called outside OnGUI/Repaint.
        /// </summary>
        private static Texture2D CaptureCurrentSceneImmediate(int resolution)
        {
            var camera = FindSceneCamera();

            if (camera != null)
            {
                return CaptureFromCamera(camera, resolution);
            }

            // フォールバック: SceneViewカメラ
            var sceneView = SceneView.lastActiveSceneView;

            if (sceneView != null && sceneView.camera != null)
            {
                return CaptureFromSceneView(sceneView, resolution);
            }

            Debug.LogWarning("[SceneThumbnail] No camera found for capture.");
            return null;
        }

        /// <summary>
        /// Captures a thumbnail from a specific camera using RenderTexture.
        /// </summary>
        private static Texture2D CaptureFromCamera(Camera camera, int resolution)
        {
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;

            var rt = RenderTexture.GetTemporary(resolution, resolution, 24, RenderTextureFormat.ARGB32);

            try
            {
                camera.targetTexture = rt;
                camera.Render();

                RenderTexture.active = rt;
                var tex = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, resolution, resolution), 0, 0);
                tex.Apply();

                return tex;
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>
        /// Captures a thumbnail from the SceneView camera.
        /// </summary>
        private static Texture2D CaptureFromSceneView(SceneView sceneView, int resolution)
        {
            var camera = sceneView.camera;
            var previousActive = RenderTexture.active;

            var rt = RenderTexture.GetTemporary(resolution, resolution, 24, RenderTextureFormat.ARGB32);

            try
            {
                var previousTarget = camera.targetTexture;

                camera.targetTexture = rt;
                camera.Render();

                RenderTexture.active = rt;
                var tex = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, resolution, resolution), 0, 0);
                tex.Apply();

                camera.targetTexture = previousTarget;
                return tex;
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>
        /// Batch-captures thumbnails for multiple scenes.
        /// </summary>
        internal static void CaptureScenesAsync(string[] scenePaths, Action onComplete = null)
        {
            if (scenePaths == null || scenePaths.Length == 0)
            {
                onComplete?.Invoke();
                return;
            }

            // 現在のシーンを保存
            var currentScene = SceneManager.GetActiveScene();
            var currentScenePath = currentScene.path;
            var isDirty = currentScene.isDirty;

            if (isDirty)
            {
                var save = EditorUtility.DisplayDialog(
                    "シーンの保存",
                    "現在のシーンに未保存の変更があります。保存しますか？",
                    "保存して続行",
                    "キャンセル"
                );

                if (!save)
                {
                    onComplete?.Invoke();
                    return;
                }

                EditorSceneManager.SaveScene(currentScene);
            }

            var resolution = SceneThumbnailSettings.Instance.ThumbnailResolution;
            var queue = new Queue<string>(scenePaths);
            var total = scenePaths.Length;
            var processed = 0;

            void ProcessNext()
            {
                if (queue.Count == 0)
                {
                    EditorUtility.ClearProgressBar();

                    // 元のシーンに復帰
                    if (!string.IsNullOrEmpty(currentScenePath))
                    {
                        EditorSceneManager.OpenScene(currentScenePath, OpenSceneMode.Single);
                    }

                    EditorApplication.RepaintProjectWindow();
                    onComplete?.Invoke();
                    return;
                }

                var scenePath = queue.Dequeue();
                processed++;

                var progress = (float)processed / total;
                var cancel = EditorUtility.DisplayCancelableProgressBar(
                    "サムネイル生成",
                    $"({processed}/{total}) {scenePath}",
                    progress
                );

                if (cancel)
                {
                    EditorUtility.ClearProgressBar();

                    if (!string.IsNullOrEmpty(currentScenePath))
                    {
                        EditorSceneManager.OpenScene(currentScenePath, OpenSceneMode.Single);
                    }

                    onComplete?.Invoke();
                    return;
                }

                try
                {
                    EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[SceneThumbnail] Failed to open scene {scenePath}: {e.Message}");
                    EditorApplication.delayCall += ProcessNext;
                    return;
                }

                // 描画完了を待つためにdelayCallをチェーン
                var framesWaited = 0;

                void WaitAndCapture()
                {
                    framesWaited++;

                    if (framesWaited < BatchDelayFrames)
                    {
                        EditorApplication.delayCall += WaitAndCapture;
                        return;
                    }

                    var texture = CaptureCurrentSceneImmediate(resolution);

                    if (texture != null)
                    {
                        var guid = AssetDatabase.AssetPathToGUID(scenePath);
                        SceneThumbnailCache.Instance.SaveThumbnail(guid, texture);
                        UnityEngine.Object.DestroyImmediate(texture);
                    }
                    else
                    {
                        Debug.LogWarning($"[SceneThumbnail] No camera found in scene: {scenePath}");
                    }

                    EditorApplication.delayCall += ProcessNext;
                }

                EditorApplication.delayCall += WaitAndCapture;
            }

            ProcessNext();
        }

        internal static Texture2D ScaleTexture(Texture2D source, int targetWidth, int targetHeight)
        {
            var rt = RenderTexture.GetTemporary(targetWidth, targetHeight, 0, RenderTextureFormat.ARGB32);
            var previousActive = RenderTexture.active;

            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;

                var result = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
                result.ReadPixels(new Rect(0, 0, targetWidth, targetHeight), 0, 0);
                result.Apply();

                return result;
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static Camera FindSceneCamera()
        {
            var main = Camera.main;

            if (main != null)
            {
                return main;
            }

            return UnityEngine.Object.FindFirstObjectByType<Camera>();
        }
    }
}
