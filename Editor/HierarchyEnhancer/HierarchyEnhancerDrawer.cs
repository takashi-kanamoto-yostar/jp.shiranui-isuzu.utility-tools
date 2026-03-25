using System.Collections.Generic;

using UnityEngine;
using UnityEditor;

using IsuzuUtilityTools.HierarchyFavorites;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    [InitializeOnLoad]
    internal static class HierarchyEnhancerDrawer
    {
        // キャッシュ
        private static readonly Dictionary<int, GameObject> GameObjectCache = new();
        private static readonly Dictionary<int, string> GlobalIdCache = new();

        // ストライプ用行カウンター
        private static int rowIndex;
        private static float previousRowY = float.MaxValue;

        static HierarchyEnhancerDrawer()
        {
            EditorApplication.hierarchyWindowItemOnGUI -= OnHierarchyItemGUI;
            EditorApplication.hierarchyWindowItemOnGUI += OnHierarchyItemGUI;
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;
        }

        private static void OnHierarchyChanged()
        {
            GameObjectCache.Clear();
            GlobalIdCache.Clear();
        }

        private static void OnHierarchyItemGUI(int instanceID, Rect selectionRect)
        {
            var settings = HierarchyEnhancerSettings.Instance;

            // 新しい描画サイクルの検出（Y座標が前回より小さい = 先頭に戻った）
            if (selectionRect.y <= previousRowY)
            {
                rowIndex = 0;
            }

            previousRowY = selectionRect.y;
            rowIndex++;

            // GameObjectの解決
            var go = ResolveGameObject(instanceID);

            if (go == null)
            {
                return;
            }

            // 1. セパレーター判定（該当なら描画して他をスキップ）
            if (settings.EnableSeparator && HierarchySeparatorDrawer.IsSeparator(go))
            {
                HierarchySeparatorDrawer.Draw(go, selectionRect);
                return;
            }

            // 2. ストライプ行
            if (settings.EnableStripedRows)
            {
                DrawStripedBackground(selectionRect);
            }

            // 3. お気に入りカラーティント
            if (settings.EnableFavoriteColors)
            {
                DrawFavoriteTint(instanceID, go, selectionRect);
            }

            // 右側からの消費幅を追跡
            var rightOffset = 0f;

            // 4. Activeトグル（右端）
            if (settings.EnableActiveToggle)
            {
                rightOffset += HierarchyActiveToggleDrawer.Draw(go, selectionRect);
            }

            // 5. メモアイコン（トグルの左）
            if (settings.EnableMemo)
            {
                HierarchyMemoDrawer.Draw(instanceID, go, selectionRect, rightOffset);
            }
        }

        #region Striped Rows

        private static void DrawStripedBackground(Rect selectionRect)
        {
            if (rowIndex % 2 != 0)
            {
                return;
            }

            var stripeColor = EditorGUIUtility.isProSkin
                ? new Color(0f, 0f, 0f, 0.08f)
                : new Color(0f, 0f, 0f, 0.04f);

            var fullRect = new Rect(0, selectionRect.y, selectionRect.xMax + 100, selectionRect.height);
            EditorGUI.DrawRect(fullRect, stripeColor);
        }

        #endregion

        #region Favorite Color Tint

        private static void DrawFavoriteTint(int instanceID, GameObject go, Rect selectionRect)
        {
            var globalId = ResolveGlobalObjectId(instanceID, go);

            if (string.IsNullOrEmpty(globalId))
            {
                return;
            }

            var entry = HierarchyFavoritesDatabase.Instance.GetEntry(globalId);

            if (entry == null)
            {
                return;
            }

            var tintColor = entry.MarkerColor;
            tintColor.a = 0.15f;
            var fullRect = new Rect(0, selectionRect.y, selectionRect.xMax + 100, selectionRect.height);
            EditorGUI.DrawRect(fullRect, tintColor);
        }

        #endregion

        #region Cache Helpers

        private static GameObject ResolveGameObject(int instanceID)
        {
            if (GameObjectCache.TryGetValue(instanceID, out var cached))
            {
                return cached;
            }

            var go = EditorUtility.InstanceIDToObject(instanceID) as GameObject;
            GameObjectCache[instanceID] = go;
            return go;
        }

        internal static string ResolveGlobalObjectId(int instanceID, GameObject go)
        {
            if (GlobalIdCache.TryGetValue(instanceID, out var cached))
            {
                return cached;
            }

            var id = GlobalObjectId.GetGlobalObjectIdSlow(go);
            var idString = id.ToString();
            GlobalIdCache[instanceID] = idString;
            return idString;
        }

        #endregion
    }
}
