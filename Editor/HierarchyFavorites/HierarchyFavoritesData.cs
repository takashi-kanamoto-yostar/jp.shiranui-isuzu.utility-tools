using System;

using UnityEngine;

namespace IsuzuUtilityTools.HierarchyFavorites
{
    [Serializable]
    internal sealed class HierarchyFavoriteEntry
    {
        [SerializeField] private string globalObjectId;
        [SerializeField] private string sceneGuid;
        [SerializeField] private string scenePath;
        [SerializeField] private string displayName;
        [SerializeField] private string hierarchyPath;
        [SerializeField] private int sortOrder;
        [SerializeField] private Color markerColor = new(0.3f, 0.7f, 1f, 1f);

        internal string GlobalObjectId => this.globalObjectId;
        internal string SceneGuid => this.sceneGuid;
        internal string ScenePath => this.scenePath;

        internal string DisplayName
        {
            get => this.displayName;
            set => this.displayName = value;
        }

        internal string HierarchyPath
        {
            get => this.hierarchyPath;
            set => this.hierarchyPath = value;
        }

        internal int SortOrder
        {
            get => this.sortOrder;
            set => this.sortOrder = value;
        }

        internal Color MarkerColor
        {
            get => this.markerColor;
            set => this.markerColor = value;
        }

        internal HierarchyFavoriteEntry(string globalObjectId, string sceneGuid, string scenePath,
            string displayName, string hierarchyPath, int sortOrder)
        {
            this.globalObjectId = globalObjectId;
            this.sceneGuid = sceneGuid;
            this.scenePath = scenePath;
            this.displayName = displayName;
            this.hierarchyPath = hierarchyPath;
            this.sortOrder = sortOrder;
        }
    }
}
