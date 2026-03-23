using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace IsuzuUtilityTools.SceneThumbnail
{
    /// <summary>
    /// Scene thumbnail capture using SceneView rendering.
    /// Avoids Camera.Render() which causes D3D12 crashes in the Editor.
    /// Instead, aligns SceneView camera to the scene's main camera and captures
    /// after natural rendering completes.
    /// </summary>
    internal static class SceneThumbnailCapture
    {
        private const int DefaultResolution = 256;
        private const int CaptureWaitFrames = 10;
        private const int BatchDelayFrames = 15;

        /// <summary>
        /// Captures a thumbnail for the active scene via SceneView rendering.
        /// </summary>
        internal static void CaptureCurrentSceneAsync(int resolution, Action<Texture2D> onCaptured)
        {
            var sceneView = GetOrCreateSceneView();

            if (sceneView == null)
            {
                Debug.LogWarning("[SceneThumbnail] SceneView is not available.");
                onCaptured?.Invoke(null);
                return;
            }

            // シーンのメインカメラを探してSceneViewのカメラ位置を合わせる
            AlignSceneViewToMainCamera(sceneView);
            sceneView.Repaint();

            // 自然描画を待ってからキャプチャ
            WaitFramesThenCapture(sceneView, resolution, CaptureWaitFrames, onCaptured);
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

                var sceneView = GetOrCreateSceneView();

                if (sceneView == null)
                {
                    Debug.LogWarning($"[SceneThumbnail] SceneView not available for: {scenePath}");
                    EditorApplication.delayCall += ProcessNext;
                    return;
                }

                AlignSceneViewToMainCamera(sceneView);
                sceneView.Repaint();

                // SceneViewの描画完了を待ってからキャプチャ
                WaitFramesThenCapture(sceneView, resolution, BatchDelayFrames, texture =>
                {
                    if (texture != null)
                    {
                        var guid = AssetDatabase.AssetPathToGUID(scenePath);
                        SceneThumbnailCache.Instance.SaveThumbnail(guid, texture);
                        UnityEngine.Object.DestroyImmediate(texture);
                    }
                    else
                    {
                        Debug.LogWarning($"[SceneThumbnail] Failed to capture: {scenePath}");
                    }

                    EditorApplication.delayCall += ProcessNext;
                });
            }

            ProcessNext();
        }

        /// <summary>
        /// Waits for the specified number of editor update frames, then captures from SceneView.
        /// Uses EditorApplication.update to count actual editor frames.
        /// </summary>
        private static void WaitFramesThenCapture(SceneView sceneView, int resolution, int framesToWait, Action<Texture2D> onCaptured)
        {
            var framesRemaining = framesToWait;

            void OnUpdate()
            {
                framesRemaining--;

                if (framesRemaining > 0)
                {
                    return;
                }

                EditorApplication.update -= OnUpdate;

                var texture = CaptureFromSceneView(sceneView, resolution);
                onCaptured?.Invoke(texture);
            }

            EditorApplication.update += OnUpdate;
        }

        /// <summary>
        /// Captures the SceneView's rendered output by rendering to a temporary RenderTexture
        /// through the SceneView's own rendering pipeline (not Camera.Render).
        /// </summary>
        private static Texture2D CaptureFromSceneView(SceneView sceneView, int resolution)
        {
            if (sceneView == null || sceneView.camera == null)
            {
                return null;
            }

            try
            {
                // SceneViewを強制的に再描画してフレームバッファを更新
                sceneView.Repaint();

                // SceneViewの現在のカメラからRTを経由してキャプチャ
                var camera = sceneView.camera;
                var rt = RenderTexture.GetTemporary(resolution, resolution, 24, RenderTextureFormat.ARGB32);
                var previousActive = RenderTexture.active;

                try
                {
                    // Graphicsを使ってSceneViewカメラのレンダリング結果をBlitでコピー
                    // camera.activeTextureがnullの場合は直接描画を試みる
                    if (camera.activeTexture != null)
                    {
                        Graphics.Blit(camera.activeTexture, rt);
                    }
                    else if (camera.targetTexture != null)
                    {
                        Graphics.Blit(camera.targetTexture, rt);
                    }
                    else
                    {
                        // SceneViewのカメラは内部RTに描画している場合がある
                        // Handles.DrawCameraを使用してEditor描画パイプラインを経由する
                        RenderTexture.active = rt;
                        GL.Clear(true, true, Color.black);
                        camera.targetTexture = rt;

                        // Handles.DrawCameraはEditor描画パイプラインを使用するため
                        // D3D12でも安全
                        Handles.DrawCamera(new Rect(0, 0, resolution, resolution), camera, DrawCameraMode.Textured);
                        camera.targetTexture = null;
                    }

                    RenderTexture.active = rt;
                    var tex = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, resolution, resolution), 0, 0);
                    tex.Apply();

                    return tex;
                }
                finally
                {
                    RenderTexture.active = previousActive;
                    RenderTexture.ReleaseTemporary(rt);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[SceneThumbnail] Capture failed: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// Aligns the SceneView camera to match the scene's main camera position and orientation.
        /// </summary>
        private static void AlignSceneViewToMainCamera(SceneView sceneView)
        {
            var camera = FindSceneCamera();

            if (camera == null)
            {
                // カメラがない場合はFrameAllで全体を表示
                sceneView.FrameAll();
                return;
            }

            var transform = camera.transform;
            sceneView.in2DMode = false;

            // SceneViewのカメラをメインカメラの位置・回転・FOVに合わせる
            sceneView.AlignViewToObject(transform);

            // カメラの設定をSceneViewに反映
            sceneView.cameraSettings.fieldOfView = camera.fieldOfView;
            sceneView.cameraSettings.nearClip = camera.nearClipPlane;
            sceneView.cameraSettings.farClip = camera.farClipPlane;
        }

        private static SceneView GetOrCreateSceneView()
        {
            var sceneView = SceneView.lastActiveSceneView;

            if (sceneView != null)
            {
                return sceneView;
            }

            // SceneViewがない場合は作成を試みる
            SceneView.GetWindow<SceneView>();
            return SceneView.lastActiveSceneView;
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
