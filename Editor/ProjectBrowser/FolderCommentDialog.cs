using System;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal sealed class FolderCommentDialog : EditorWindow
    {
        private static readonly Color DefaultTitleColor = new(0.4f, 0.8f, 1f);

        private string folderGuid;
        private string folderPath;
        private string titleText;
        private string commentText;
        private Color titleColor = DefaultTitleColor;
        private Action onChanged;
        private Vector2 scrollPosition;

        internal static void Open(string folderGuid, Action onChanged = null)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return;
            }

            var window = CreateInstance<FolderCommentDialog>();
            window.folderGuid = folderGuid;
            window.folderPath = ProjectBrowserDatabase.GetFolderPath(folderGuid);
            window.onChanged = onChanged;
            window.titleContent = new GUIContent("Folder Comment", ProjectBrowserStyles.FolderIcon.image);
            window.minSize = new Vector2(360f, 260f);
            window.LoadCurrent();
            window.ShowUtility();
        }

        private void LoadCurrent()
        {
            var current = ProjectBrowserSettings.Instance.GetFolderComment(this.folderGuid);
            if (current == null)
            {
                this.titleText = string.Empty;
                this.commentText = string.Empty;
                this.titleColor = DefaultTitleColor;
                return;
            }

            this.titleText = current.Title ?? string.Empty;
            this.commentText = current.Comment ?? string.Empty;
            this.titleColor = current.TitleColor;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(6f);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Folder", EditorStyles.boldLabel);
                var pathText = string.IsNullOrEmpty(this.folderPath) ? this.folderGuid : this.folderPath;
                EditorGUILayout.SelectableLabel(pathText, EditorStyles.wordWrappedMiniLabel, GUILayout.Height(34f));
            }

            EditorGUILayout.Space(6f);

            this.scrollPosition = EditorGUILayout.BeginScrollView(this.scrollPosition);
            this.titleText = EditorGUILayout.TextField("Title", this.titleText ?? string.Empty);
            this.titleColor = EditorGUILayout.ColorField("Title Color", this.titleColor);
            EditorGUILayout.LabelField("Comment");
            this.commentText = EditorGUILayout.TextArea(
                this.commentText ?? string.Empty,
                GUILayout.MinHeight(90f),
                GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space(6f);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!this.HasExistingComment()))
                {
                    if (GUILayout.Button("Delete", GUILayout.Width(80f)))
                    {
                        this.DeleteComment();
                    }
                }

                GUILayout.FlexibleSpace();

                if (GUILayout.Button("Cancel", GUILayout.Width(80f)))
                {
                    this.Close();
                }

                if (GUILayout.Button("Save", GUILayout.Width(80f)))
                {
                    this.SaveComment();
                }
            }
        }

        private bool HasExistingComment()
        {
            return ProjectBrowserSettings.Instance.GetFolderComment(this.folderGuid) != null;
        }

        private void SaveComment()
        {
            ProjectBrowserSettings.Instance.SetFolderComment(
                this.folderGuid,
                this.titleText,
                this.commentText,
                this.titleColor);
            this.NotifyChangedAndClose();
        }

        private void DeleteComment()
        {
            ProjectBrowserSettings.Instance.RemoveFolderComment(this.folderGuid);
            this.NotifyChangedAndClose();
        }

        private void NotifyChangedAndClose()
        {
            this.onChanged?.Invoke();
            EditorApplication.RepaintProjectWindow();
            this.Close();
        }
    }
}
