using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    internal static class HierarchyMemoDrawer
    {
        private const float IconSize = 14f;
        private const float IconPadding = 4f;

        internal static void Draw(int instanceID, GameObject go, Rect selectionRect, float rightOffset)
        {
            var globalId = HierarchyEnhancerDrawer.ResolveGlobalObjectId(instanceID, go);

            if (string.IsNullOrEmpty(globalId))
            {
                return;
            }

            if (!HierarchyMemoDatabase.Instance.HasMemo(globalId))
            {
                return;
            }

            var iconRect = new Rect(
                selectionRect.xMax - IconSize - IconPadding - rightOffset,
                selectionRect.y + (selectionRect.height - IconSize) / 2f,
                IconSize,
                IconSize
            );

            // メモアイコン描画
            var iconContent = EditorGUIUtility.IconContent("d_TextAsset Icon");
            GUI.Label(iconRect, iconContent);

            var e = Event.current;

            // クリックでポップアップ表示
            if (e.type == EventType.MouseDown && e.button == 0 && iconRect.Contains(e.mousePosition))
            {
                var memo = HierarchyMemoDatabase.Instance.GetMemo(globalId);
                PopupWindow.Show(iconRect, new HierarchyMemoPopup(globalId, memo));
                e.Use();
            }

            // ホバーでツールチップ
            if (e.type == EventType.Repaint && iconRect.Contains(e.mousePosition))
            {
                var memo = HierarchyMemoDatabase.Instance.GetMemo(globalId);

                if (memo != null && !string.IsNullOrEmpty(memo.Memo))
                {
                    var tooltipContent = new GUIContent(memo.Memo);
                    var tooltipStyle = HierarchyEnhancerStyles.MemoTooltipStyle;
                    var tooltipSize = tooltipStyle.CalcSize(tooltipContent);
                    tooltipSize.x = Mathf.Min(tooltipSize.x, 250f);
                    tooltipSize.y = tooltipStyle.CalcHeight(tooltipContent, tooltipSize.x) + 8f;

                    var tooltipRect = new Rect(
                        e.mousePosition.x + 10,
                        e.mousePosition.y + 10,
                        tooltipSize.x,
                        tooltipSize.y
                    );

                    EditorGUI.DrawRect(tooltipRect, new Color(0.15f, 0.15f, 0.15f, 0.95f));
                    GUI.Label(tooltipRect, tooltipContent, tooltipStyle);
                }
            }
        }
    }
}
