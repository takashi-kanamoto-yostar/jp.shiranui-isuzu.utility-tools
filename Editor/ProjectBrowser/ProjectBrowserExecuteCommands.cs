using System.Collections.Generic;
using System.Linq;

using UnityEngine.UIElements;
using UnityEditor;

using IsuzuUtilityTools.EditorShared;
using IsuzuUtilityTools.Shared.Clipboard;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// EditMenu (<c>EventCommandNames.*</c>) command receiver bridging the legacy UI
    /// Toolkit <see cref="ValidateCommandEvent"/> / <see cref="ExecuteCommandEvent"/>
    /// surface to the new <see cref="IsuzuAssetClipboard"/> + AssetView helpers. This is
    /// the single canonical entry point for command routing — both KeyDownEvent fallback
    /// and ValidateCommand / ExecuteCommand callbacks funnel through here.
    /// </summary>
    internal static class ProjectBrowserExecuteCommands
    {
        public const string Cut = EditorCommandRouter.Cut;
        public const string Copy = EditorCommandRouter.Copy;
        public const string Paste = EditorCommandRouter.Paste;
        public const string Duplicate = EditorCommandRouter.Duplicate;
        public const string SoftDelete = EditorCommandRouter.SoftDelete;
        public const string Delete = EditorCommandRouter.Delete;
        public const string Rename = EditorCommandRouter.Rename;
        public const string SelectAll = EditorCommandRouter.SelectAll;
        public const string Find = EditorCommandRouter.Find;
        public const string FrameSelected = EditorCommandRouter.FrameSelected;

        /// <summary>
        /// Funnel for both <see cref="ValidateCommandEvent"/> and
        /// <see cref="ExecuteCommandEvent"/>: stops propagation when the command is
        /// applicable, and executes it on <c>ExecuteCommand</c>. Returns <c>true</c> when
        /// the event was consumed.
        /// </summary>
        internal static bool Handle(EventBase evt, ProjectBrowserWindow window)
        {
            if (evt == null || window == null)
            {
                return false;
            }

            switch (evt)
            {
                case ValidateCommandEvent validate:
                    if (!CanHandle(validate.commandName, window, validate.target))
                    {
                        return false;
                    }
                    EditorCommandRouter.Stop(validate);
                    return true;

                case ExecuteCommandEvent execute:
                    if (!Execute(execute.commandName, window, execute.target))
                    {
                        return false;
                    }
                    EditorCommandRouter.Stop(execute);
                    return true;

                case KeyDownEvent keyDown:
                    {
                        var commandName = EditorCommandRouter.GetCommandName(keyDown, false);
                        if (!Execute(commandName, window, keyDown.target))
                        {
                            return false;
                        }
                        EditorCommandRouter.Stop(keyDown);
                        return true;
                    }
            }

            return false;
        }

        internal static bool CanHandle(string commandName, ProjectBrowserWindow window, object target = null)
        {
            if (window == null || string.IsNullOrEmpty(commandName))
            {
                return false;
            }

            if (EditorCommandRouter.IsTextInputTarget(target))
            {
                return false;
            }

            var view = window.AssetView;
            switch (commandName)
            {
                case Find:
                    return true;
                case SelectAll:
                    return view != null && view.EntryCount > 0;
                case Paste:
                    return IsuzuAssetClipboard.State != IsuzuAssetClipboard.Op.None;
                case Rename:
                    return view != null && view.SelectedGuids.Count == 1;
                case Cut:
                case Copy:
                case Duplicate:
                case SoftDelete:
                case Delete:
                case FrameSelected:
                    return view != null && view.SelectedGuids.Count > 0;
            }
            return false;
        }

        internal static bool Execute(string commandName, ProjectBrowserWindow window, object target = null)
        {
            if (!CanHandle(commandName, window, target))
            {
                return false;
            }
            var view = window.AssetView;
            switch (commandName)
            {
                case Find:
                    window.FocusSearchBox();
                    return true;
                case SelectAll:
                    view.SelectAll();
                    return true;
                case Cut:
                    {
                        var paths = SelectedPaths(window);
                        IsuzuAssetClipboard.CutAssets(paths);
                        window.Repaint();
                        return true;
                    }
                case Copy:
                    {
                        var paths = SelectedPaths(window);
                        IsuzuAssetClipboard.CopyAssets(paths);
                        window.Repaint();
                        return true;
                    }
                case Paste:
                    {
                        var destFolder = CurrentFolderPath(window);
                        var pasted = IsuzuAssetClipboard.PasteToFolder(destFolder);
                        if (pasted.Count > 0)
                        {
                            window.RefreshAssetView();
                            var guids = pasted
                                .Select(AssetDatabase.AssetPathToGUID)
                                .Where(g => !string.IsNullOrEmpty(g))
                                .ToList();
                            view.SetSelectionByGuids(guids);
                        }
                        return true;
                    }
                case Duplicate:
                    {
                        // Duplicate = same-folder Copy. We don't go through the
                        // clipboard for this; AssetDatabase.CopyAsset directly so the
                        // user's existing clipboard state is preserved.
                        ProjectBrowserAssetOperations.Duplicate(
                            view.SelectedGuids.ToList(),
                            window.RefreshAssetView,
                            guids => view.SetSelectionByGuids(guids));
                        return true;
                    }
                case Rename:
                    view.BeginRenameActiveItem();
                    return true;
                case SoftDelete:
                case Delete:
                    {
                        var confirm = commandName == Delete;
                        ProjectBrowserAssetOperations.Delete(
                            view.SelectedGuids.ToList(),
                            window.RefreshAssetView,
                            confirm);
                        return true;
                    }
                case FrameSelected:
                    view.FrameActive();
                    return true;
            }
            return false;
        }

        private static List<string> SelectedPaths(ProjectBrowserWindow window)
        {
            var view = window.AssetView;
            var result = new List<string>(view.SelectedGuids.Count);
            foreach (var g in view.SelectedGuids)
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (!string.IsNullOrEmpty(p))
                {
                    result.Add(p);
                }
            }
            return result;
        }

        private static string CurrentFolderPath(ProjectBrowserWindow window)
        {
            return AssetCreator.EnsureFolder(window.State.CurrentFolderGuid);
        }
    }
}
