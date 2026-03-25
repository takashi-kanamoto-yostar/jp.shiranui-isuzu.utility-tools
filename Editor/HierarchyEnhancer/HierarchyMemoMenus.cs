using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    internal static class HierarchyMemoMenus
    {
        [MenuItem("GameObject/メモを追加・編集", false, 51)]
        private static void AddOrEditMemo()
        {
            var go = Selection.activeGameObject;

            if (go == null)
            {
                return;
            }

            var id = GlobalObjectId.GetGlobalObjectIdSlow(go);
            var idString = id.ToString();
            var existing = HierarchyMemoDatabase.Instance.GetMemo(idString);

            HierarchyMemoEditorWindow.ShowWindow(idString, go.name, existing);
        }

        [MenuItem("GameObject/メモを追加・編集", true)]
        private static bool AddOrEditMemoValidate()
        {
            return Selection.activeGameObject != null;
        }

        [MenuItem("GameObject/メモを削除", false, 52)]
        private static void RemoveMemo()
        {
            var go = Selection.activeGameObject;

            if (go == null)
            {
                return;
            }

            var id = GlobalObjectId.GetGlobalObjectIdSlow(go);
            HierarchyMemoDatabase.Instance.RemoveMemo(id.ToString());
            EditorApplication.RepaintHierarchyWindow();
        }

        [MenuItem("GameObject/メモを削除", true)]
        private static bool RemoveMemoValidate()
        {
            if (Selection.activeGameObject == null)
            {
                return false;
            }

            var id = GlobalObjectId.GetGlobalObjectIdSlow(Selection.activeGameObject);
            return HierarchyMemoDatabase.Instance.HasMemo(id.ToString());
        }
    }

    /// <summary>
    /// MenuItem から安全に開けるメモ編集ウィンドウ。
    /// PopupWindow は IMGUI コンテキスト外から開けないため、ユーティリティウィンドウを使用。
    /// </summary>
    internal sealed class HierarchyMemoEditorWindow : EditorWindow
    {
        private string globalObjectId;
        private string objectName;
        private string memoText;

        internal static void ShowWindow(string globalObjectId, string objectName, HierarchyMemoData existing)
        {
            var window = GetWindow<HierarchyMemoEditorWindow>(true, $"メモ - {objectName}");
            window.globalObjectId = globalObjectId;
            window.objectName = objectName;
            window.memoText = existing?.Memo ?? string.Empty;
            window.minSize = new Vector2(300, 150);
            window.maxSize = new Vector2(400, 200);
            window.ShowUtility();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField($"対象: {this.objectName}", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            this.memoText = EditorGUILayout.TextArea(this.memoText, GUILayout.Height(70));

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("保存"))
            {
                this.SaveMemo();
                this.Close();
            }

            if (GUILayout.Button("削除"))
            {
                HierarchyMemoDatabase.Instance.RemoveMemo(this.globalObjectId);
                EditorApplication.RepaintHierarchyWindow();
                this.Close();
            }

            if (GUILayout.Button("キャンセル"))
            {
                this.Close();
            }

            EditorGUILayout.EndHorizontal();
        }

        private void SaveMemo()
        {
            if (string.IsNullOrEmpty(this.memoText))
            {
                HierarchyMemoDatabase.Instance.RemoveMemo(this.globalObjectId);
            }
            else
            {
                var existing = HierarchyMemoDatabase.Instance.GetMemo(this.globalObjectId);

                if (existing != null)
                {
                    existing.UpdateMemo(this.memoText);
                    HierarchyMemoDatabase.Instance.SetMemo(existing);
                }
                else
                {
                    var data = new HierarchyMemoData(this.globalObjectId, this.memoText);
                    HierarchyMemoDatabase.Instance.SetMemo(data);
                }
            }

            EditorApplication.RepaintHierarchyWindow();
        }
    }
}
