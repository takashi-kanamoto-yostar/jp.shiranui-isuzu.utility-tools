using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEngine.SceneManagement;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    internal enum NodeKind
    {
        Scene,
        Folder,
        Header,
        GameObject,
    }

    internal enum HierarchyNodeAccent
    {
        Default,
        Scene,
        Folder,
        Light,
        Camera,
        Mesh,
        Volume,
    }

    /// <summary>
    /// Runtime tree node used by the MultiColumnTreeView. Not serialized.
    /// </summary>
    internal sealed class HierarchyNode
    {
        internal NodeKind Kind;
        internal string Id;
        internal string Name;
        internal GameObject GameObject;
        internal Scene Scene;
        internal string FolderId;
        internal string TypeDisplayName;
        internal string TagDisplayName;
        internal string LayerDisplayName;
        internal string TypeSearchText;
        internal HierarchyNodeAccent Accent;
        internal readonly List<HierarchyNode> Children = new();
        internal HierarchyNode Parent;
    }

    [Serializable]
    internal sealed class VirtualFolder
    {
        [SerializeField] private string folderId;
        [SerializeField] private string name;
        [SerializeField] private string parentFolderId;
        [SerializeField] private string sceneGuid;
        [SerializeField] private bool expanded = true;
        [SerializeField] private List<string> members = new();

        internal string FolderId
        {
            get => this.folderId;
            set => this.folderId = value;
        }

        internal string Name
        {
            get => this.name;
            set => this.name = value;
        }

        internal string ParentFolderId
        {
            get => this.parentFolderId;
            set => this.parentFolderId = value;
        }

        internal string SceneGuid
        {
            get => this.sceneGuid;
            set => this.sceneGuid = value;
        }

        internal bool Expanded
        {
            get => this.expanded;
            set => this.expanded = value;
        }

        internal List<string> Members => this.members;

        internal VirtualFolder()
        {
        }

        internal VirtualFolder(string folderId, string name, string parentFolderId, string sceneGuid)
        {
            this.folderId = folderId;
            this.name = name;
            this.parentFolderId = parentFolderId;
            this.sceneGuid = sceneGuid;
        }
    }

    [Serializable]
    internal sealed class ColumnState
    {
        [SerializeField] private string key;
        [SerializeField] private bool visible = true;
        [SerializeField] private float width;

        internal string Key
        {
            get => this.key;
            set => this.key = value;
        }

        internal bool Visible
        {
            get => this.visible;
            set => this.visible = value;
        }

        internal float Width
        {
            get => this.width;
            set => this.width = value;
        }

        internal ColumnState()
        {
        }

        internal ColumnState(string key, bool visible, float width)
        {
            this.key = key;
            this.visible = visible;
            this.width = width;
        }
    }

    [Serializable]
    internal sealed class OriginalHierarchyData
    {
        [SerializeField] private List<VirtualFolder> folders = new();
        [SerializeField] private List<ColumnState> columns = new();

        internal List<VirtualFolder> Folders => this.folders;
        internal List<ColumnState> Columns => this.columns;
    }

    internal static class HierarchyHeaderUtility
    {
        internal const string DefaultPrefix = "[Folder]";

        private static readonly string[] HeaderPrefixes =
        {
            "[Folder]",
            "[Header]",
            "# ",
        };

        internal static bool IsHeaderName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            foreach (var prefix in HeaderPrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        internal static string GetDisplayName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return string.Empty;
            }

            foreach (var prefix in HeaderPrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    var displayName = name.Substring(prefix.Length).Trim();
                    return string.IsNullOrEmpty(displayName) ? "Header" : displayName;
                }
            }

            return name;
        }

        internal static string EnsureHeaderName(string name)
        {
            var safeName = string.IsNullOrWhiteSpace(name) ? "Header" : name.Trim();

            return IsHeaderName(safeName)
                ? safeName
                : $"{DefaultPrefix} {safeName}";
        }
    }
}
