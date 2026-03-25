using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.GitStatusOverlay
{
    [InitializeOnLoad]
    internal static class GitStatusOverlayDrawer
    {
        private static readonly Color ModifiedColor = new(0.4f, 0.7f, 1f, 1f);
        private static readonly Color AddedColor = new(0.4f, 1f, 0.4f, 1f);
        private static readonly Color UntrackedColor = new(1f, 0.85f, 0.3f, 1f);
        private static readonly Color DeletedColor = new(1f, 0.4f, 0.4f, 1f);
        private static readonly Color RenamedColor = new(0.4f, 1f, 1f, 1f);

        private static GUIStyle iconStyle;

        static GitStatusOverlayDrawer()
        {
            EditorApplication.projectWindowItemOnGUI -= OnProjectItemGUI;
            EditorApplication.projectWindowItemOnGUI += OnProjectItemGUI;
            EditorApplication.update -= OnUpdate;
            EditorApplication.update += OnUpdate;
        }

        private static void OnUpdate()
        {
            if (!GitStatusOverlaySettings.Instance.Enabled) return;
            GitStatusCache.UpdateIfNeeded();
        }

        private static void OnProjectItemGUI(string guid, Rect selectionRect)
        {
            if (!GitStatusOverlaySettings.Instance.Enabled) return;

            var assetPath = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(assetPath)) return;

            if (!GitStatusCache.TryGetStatus(assetPath, out var status))
            {
                // .metaファイルのステータスも確認
                if (!GitStatusCache.TryGetStatus(assetPath + ".meta", out status))
                {
                    return;
                }
            }

            DrawStatusIcon(selectionRect, status);
        }

        private static void DrawStatusIcon(Rect rect, GitFileStatus status)
        {
            if (iconStyle == null)
            {
                iconStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 10,
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(0, 0, 0, 0),
                };
            }

            var (label, color) = status switch
            {
                GitFileStatus.Modified => ("M", ModifiedColor),
                GitFileStatus.Added => ("+", AddedColor),
                GitFileStatus.Untracked => ("?", UntrackedColor),
                GitFileStatus.Deleted => ("×", DeletedColor),
                GitFileStatus.Renamed => ("→", RenamedColor),
                _ => ("", Color.white)
            };

            // アイコン表示位置: アイテムの右端
            var iconRect = new Rect(rect.xMax - 16, rect.y, 16, rect.height);

            // 背景
            var bgRect = new Rect(iconRect.x - 1, iconRect.y + 2, 18, iconRect.height - 4);
            EditorGUI.DrawRect(bgRect, new Color(color.r, color.g, color.b, 0.15f));

            // ラベル
            var prevColor = GUI.color;
            GUI.color = color;
            GUI.Label(iconRect, label, iconStyle);
            GUI.color = prevColor;
        }
    }
}
