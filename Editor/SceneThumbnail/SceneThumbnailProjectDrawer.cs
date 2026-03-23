using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.SceneThumbnail
{
    [InitializeOnLoad]
    internal static class SceneThumbnailProjectDrawer
    {
        private static Texture2D staleIcon;

        static SceneThumbnailProjectDrawer()
        {
            EditorApplication.projectWindowItemOnGUI -= OnProjectWindowItemGUI;
            EditorApplication.projectWindowItemOnGUI += OnProjectWindowItemGUI;
        }

        private static void OnProjectWindowItemGUI(string guid, Rect selectionRect)
        {
            if (!SceneThumbnailSettings.Instance.EnableProjectOverlay)
            {
                return;
            }

            var path = AssetDatabase.GUIDToAssetPath(guid);

            if (string.IsNullOrEmpty(path) || !path.EndsWith(".unity"))
            {
                return;
            }

            var thumbnail = SceneThumbnailCache.Instance.GetThumbnail(guid);

            if (thumbnail == null)
            {
                return;
            }

            var isListView = IsListView(selectionRect);

            if (isListView)
            {
                DrawListView(thumbnail, guid, selectionRect);
            }
            else
            {
                DrawIconView(thumbnail, guid, selectionRect);
            }
        }

        private static void DrawIconView(Texture2D thumbnail, string guid, Rect selectionRect)
        {
            // アイコンビュー: アイコン領域にサムネイルを描画
            // selectionRect の上部が正方形アイコン、下部がラベル
            var iconSize = selectionRect.width;
            var iconRect = new Rect(
                selectionRect.x,
                selectionRect.y,
                iconSize,
                iconSize
            );

            GUI.DrawTexture(iconRect, thumbnail, ScaleMode.ScaleToFit);

            if (SceneThumbnailSettings.Instance.ShowStaleIndicator && SceneThumbnailCache.Instance.IsThumbnailStale(guid))
            {
                DrawStaleIndicator(iconRect);
            }
        }

        private static void DrawListView(Texture2D thumbnail, string guid, Rect selectionRect)
        {
            // リストビュー: 行左端のアイコンを差し替え
            var iconSize = selectionRect.height;
            var iconRect = new Rect(
                selectionRect.x,
                selectionRect.y,
                iconSize,
                iconSize
            );

            GUI.DrawTexture(iconRect, thumbnail, ScaleMode.ScaleToFit);

            if (SceneThumbnailSettings.Instance.ShowStaleIndicator && SceneThumbnailCache.Instance.IsThumbnailStale(guid))
            {
                DrawStaleIndicator(iconRect);
            }
        }

        private static void DrawStaleIndicator(Rect iconRect)
        {
            // 右下に小さな警告マーク
            var indicatorSize = Mathf.Max(iconRect.width * 0.25f, 8f);
            var indicatorRect = new Rect(
                iconRect.xMax - indicatorSize - 1f,
                iconRect.yMax - indicatorSize - 1f,
                indicatorSize,
                indicatorSize
            );

            if (staleIcon == null)
            {
                staleIcon = EditorGUIUtility.IconContent("console.warnicon.sml").image as Texture2D;
            }

            if (staleIcon != null)
            {
                GUI.DrawTexture(indicatorRect, staleIcon, ScaleMode.ScaleToFit);
            }
        }

        private static bool IsListView(Rect rect)
        {
            return rect.height <= 21f;
        }
    }
}
