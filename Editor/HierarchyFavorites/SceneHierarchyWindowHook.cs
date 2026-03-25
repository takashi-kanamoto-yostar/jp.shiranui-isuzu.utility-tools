using System;
using System.Reflection;
using System.Runtime.CompilerServices;

using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

using MonoHook;

namespace IsuzuUtilityTools.HierarchyFavorites
{
    /// <summary>
    /// MonoHookでSceneHierarchyWindow.OnGUIを差し替え、
    /// Favoritesパネル分だけ描画領域を縮小してからオリジナルを呼び出す。
    /// </summary>
    [InitializeOnLoad]
    internal static class SceneHierarchyWindowHook
    {
        private static MethodHook _hook;
        private static FieldInfo _mPosField;

        static SceneHierarchyWindowHook()
        {
            // EditorWindow.m_Pos フィールドをキャッシュ
            _mPosField = typeof(EditorWindow).GetField(
                "m_Pos", BindingFlags.Instance | BindingFlags.NonPublic);

            if (_mPosField == null)
            {
                Debug.LogWarning("[HierarchyFavorites] EditorWindow.m_Pos field not found");
                return;
            }

            // SceneHierarchyWindow.OnGUI を取得
            var windowType = typeof(Editor).Assembly.GetType("UnityEditor.SceneHierarchyWindow");
            if (windowType == null)
            {
                Debug.LogWarning("[HierarchyFavorites] SceneHierarchyWindow type not found");
                return;
            }

            var srcMethod = windowType.GetMethod(
                "OnGUI", BindingFlags.Instance | BindingFlags.NonPublic);
            if (srcMethod == null)
            {
                Debug.LogWarning("[HierarchyFavorites] SceneHierarchyWindow.OnGUI method not found");
                return;
            }

            var replacement = new Action<EditorWindow>(ReplacementOnGUI).Method;
            var proxy = new Action<EditorWindow>(ProxyOnGUI).Method;

            _hook = new MethodHook(srcMethod, replacement, proxy);
            _hook.Install();

            // イベント登録
            EditorSceneManager.sceneOpened += (_, _) => HierarchyFavoritesPanel.MarkDirty();
            EditorSceneManager.sceneClosed += _ => HierarchyFavoritesPanel.MarkDirty();
            EditorApplication.hierarchyChanged += HierarchyFavoritesPanel.MarkDirty;
            HierarchyFavoritesSettings.OnSettingsChanged += HierarchyFavoritesPanel.MarkDirty;
        }

        private static void ReplacementOnGUI(EditorWindow window)
        {
            var settings = HierarchyFavoritesSettings.Instance;
            float panelHeight = settings.PanelHeight;
            float handleHeight = HierarchyFavoritesPanel.HandleHeight;
            float totalReserved = panelHeight + handleHeight;

            // 1. m_Pos.height を一時的に縮小
            var originalPos = (Rect)_mPosField.GetValue(window);
            var reducedPos = originalPos;
            reducedPos.height -= totalReserved;

            // 最低限の高さを確保（ツールバー等の描画に必要）
            if (reducedPos.height < 80f)
            {
                reducedPos.height = 80f;
            }

            _mPosField.SetValue(window, reducedPos);

            // 2. オリジナルのOnGUIを呼び出し（TreeViewは縮小されたheightで描画される）
            ProxyOnGUI(window);

            // 3. m_Pos を復元
            _mPosField.SetValue(window, originalPos);

            // 4. Favoritesパネルを描画
            HierarchyFavoritesPanel.DrawPanel(window, originalPos, totalReserved);
        }

        [MethodImpl(MethodImplOptions.NoOptimization)]
        private static void ProxyOnGUI(EditorWindow window)
        {
            // MonoHookが実行時にこのメソッドを書き換えてオリジナルコードへジャンプする。
            // ダミーコード：最低10バイトのILが必要。
            Debug.Log("proxy" + window.ToString());
            Debug.Log("proxy" + window.ToString());
        }
    }
}
