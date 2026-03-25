using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    internal sealed class HierarchyMemoPopup : PopupWindowContent
    {
        private readonly string globalObjectId;
        private string memoText;

        internal HierarchyMemoPopup(string globalObjectId, HierarchyMemoData existingMemo)
        {
            this.globalObjectId = globalObjectId;
            this.memoText = existingMemo?.Memo ?? string.Empty;
        }

        public override Vector2 GetWindowSize() => new(300, 130);

        public override void OnGUI(Rect rect)
        {
            EditorGUILayout.LabelField("メモ", EditorStyles.boldLabel);
            EditorGUILayout.Space(2);

            this.memoText = EditorGUILayout.TextArea(this.memoText, GUILayout.Height(60));

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("保存"))
            {
                this.SaveMemo();
                this.editorWindow.Close();
            }

            if (GUILayout.Button("削除"))
            {
                HierarchyMemoDatabase.Instance.RemoveMemo(this.globalObjectId);
                EditorApplication.RepaintHierarchyWindow();
                this.editorWindow.Close();
            }

            if (GUILayout.Button("キャンセル"))
            {
                this.editorWindow.Close();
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
