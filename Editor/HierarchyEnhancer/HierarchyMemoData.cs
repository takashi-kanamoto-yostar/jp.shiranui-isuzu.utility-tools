using System;

using UnityEngine;

namespace IsuzuUtilityTools.HierarchyEnhancer
{
    [Serializable]
    internal sealed class HierarchyMemoData
    {
        [SerializeField] private string globalObjectId;
        [SerializeField] private string memo;
        [SerializeField] private long createdTimeStamp;
        [SerializeField] private long modifiedTimeStamp;

        internal string GlobalObjectId => this.globalObjectId;

        internal string Memo
        {
            get => this.memo;
            set => this.memo = value;
        }

        internal DateTime CreatedTime =>
            DateTimeOffset.FromUnixTimeMilliseconds(this.createdTimeStamp).LocalDateTime;

        internal DateTime ModifiedTime =>
            DateTimeOffset.FromUnixTimeMilliseconds(this.modifiedTimeStamp).LocalDateTime;

        internal HierarchyMemoData(string globalObjectId, string memo)
        {
            this.globalObjectId = globalObjectId;
            this.memo = memo;

            var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            this.createdTimeStamp = now;
            this.modifiedTimeStamp = now;
        }

        internal void UpdateMemo(string memo)
        {
            this.memo = memo;
            this.modifiedTimeStamp = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        }
    }
}
