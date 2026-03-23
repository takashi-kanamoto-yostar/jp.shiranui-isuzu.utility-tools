using System;

using UnityEngine;

namespace IsuzuUtilityTools.FolderComment
{
    [Serializable]
    internal sealed class FolderCommentData
    {
        [SerializeField] private string guid;
        [SerializeField] private string title;
        [SerializeField] private string comment;
        [SerializeField] private Color titleColor = new(0.4f, 0.8f, 1f);
        [SerializeField] private long createdTimeStamp;
        [SerializeField] private long modifiedTimeStamp;

        internal string Guid => this.guid;

        internal string Title
        {
            get => this.title;
            set => this.title = value;
        }

        internal string Comment
        {
            get => this.comment;
            set => this.comment = value;
        }

        internal Color TitleColor
        {
            get => this.titleColor;
            set => this.titleColor = value;
        }

        internal DateTime CreatedTime =>
            DateTimeOffset.FromUnixTimeMilliseconds(this.createdTimeStamp).LocalDateTime;

        internal DateTime ModifiedTime =>
            DateTimeOffset.FromUnixTimeMilliseconds(this.modifiedTimeStamp).LocalDateTime;

        internal FolderCommentData(string guid, string title, string comment, Color? color = null)
        {
            this.guid = guid;
            this.title = title;
            this.comment = comment;
            this.titleColor = color ?? new Color(0.4f, 0.8f, 1f);

            var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            this.createdTimeStamp = now;
            this.modifiedTimeStamp = now;
        }

        internal void UpdateComment(string title, string comment, Color? color = null)
        {
            this.title = title;
            this.comment = comment;

            if (color.HasValue)
            {
                this.titleColor = color.Value;
            }

            this.modifiedTimeStamp = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        }
    }
}
