using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.FolderComment
{
    [InitializeOnLoad]
    internal sealed class FolderCommentManager
    {
        private static FolderCommentManager instance;

        internal static FolderCommentManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new FolderCommentManager();
                }

                return instance;
            }
        }

        private readonly FolderCommentDatabase database = new();
        private bool initialized;

        static FolderCommentManager()
        {
            EditorApplication.delayCall += () => Instance.Initialize();
        }

        private FolderCommentManager()
        {
        }

        private void Initialize()
        {
            if (this.initialized)
            {
                return;
            }

            this.database.Load();
            this.initialized = true;
        }

        internal FolderCommentData GetComment(string guid)
        {
            return this.database.GetComment(guid);
        }

        internal void SetComment(string guid, string title, string comment, Color? color = null)
        {
            var existing = this.database.GetComment(guid);

            if (existing != null)
            {
                existing.UpdateComment(title, comment, color);
            }
            else
            {
                var data = new FolderCommentData(guid, title, comment, color);
                this.database.SetComment(data);
            }

            this.database.Save();
            EditorApplication.RepaintProjectWindow();
        }

        internal bool RemoveComment(string guid)
        {
            var result = this.database.RemoveComment(guid);

            if (result)
            {
                this.database.Save();
                EditorApplication.RepaintProjectWindow();
            }

            return result;
        }

        internal void ClearAllComments()
        {
            this.database.ClearAll();
            this.database.Save();
            EditorApplication.RepaintProjectWindow();
        }
    }
}
