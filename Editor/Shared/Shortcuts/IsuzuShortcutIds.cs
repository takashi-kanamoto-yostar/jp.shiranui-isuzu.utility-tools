namespace IsuzuUtilityTools.Shared.Shortcuts
{
    /// <summary>
    /// Centralized string constants for every <c>[Shortcut]</c> ID registered by the
    /// package. Using a single source avoids drift between attribute and code
    /// references, and lets the Shortcuts Manager display them under the
    /// <c>IsuzuTools/</c> root.
    /// </summary>
    public static class IsuzuShortcutIds
    {
        // --- OriginalHierarchy ---
        public const string OriginalHierarchyPrefix = "IsuzuTools/OriginalHierarchy/";
        public const string OriginalHierarchyRename = OriginalHierarchyPrefix + "Rename";
        public const string OriginalHierarchyFrame = OriginalHierarchyPrefix + "Frame";
        public const string OriginalHierarchyExpandAll = OriginalHierarchyPrefix + "ExpandAll";
        public const string OriginalHierarchyCollapseAll = OriginalHierarchyPrefix + "CollapseAll";
        public const string OriginalHierarchySetAsDefaultParent = OriginalHierarchyPrefix + "SetAsDefaultParent";
        public const string OriginalHierarchyToggleActive = OriginalHierarchyPrefix + "ToggleActive";

        // --- ProjectBrowser ---
        public const string ProjectBrowserPrefix = "IsuzuTools/ProjectBrowser/";
        public const string ProjectBrowserRename = ProjectBrowserPrefix + "Rename";
        public const string ProjectBrowserOpen = ProjectBrowserPrefix + "Open";
        public const string ProjectBrowserFrame = ProjectBrowserPrefix + "Frame";
        public const string ProjectBrowserGoToParent = ProjectBrowserPrefix + "GoToParent";
        public const string ProjectBrowserHistoryBack = ProjectBrowserPrefix + "HistoryBack";
        public const string ProjectBrowserHistoryForward = ProjectBrowserPrefix + "HistoryForward";
        public const string ProjectBrowserNewFolder = ProjectBrowserPrefix + "NewFolder";
        public const string ProjectBrowserDelete = ProjectBrowserPrefix + "Delete";
        public const string ProjectBrowserDeletePermanent = ProjectBrowserPrefix + "DeletePermanent";
        public const string ProjectBrowserDuplicate = ProjectBrowserPrefix + "Duplicate";

        // --- ModalTransform ---
        public const string ModalTransformPrefix = "IsuzuTools/ModalTransform/";
        public const string ModalTransformTranslate = ModalTransformPrefix + "Translate";
        public const string ModalTransformRotate = ModalTransformPrefix + "Rotate";
        public const string ModalTransformScale = ModalTransformPrefix + "Scale";
        public const string ModalTransformToggleMode = ModalTransformPrefix + "ToggleMode";
    }
}
