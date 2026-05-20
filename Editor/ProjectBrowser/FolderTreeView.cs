using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal sealed class FolderTreeView : VisualElement
    {
        private const string TreeRowClass = "isuzu-pb-tree-folder-row";
        private const string ColorBarClass = "isuzu-pb-tree-folder-row__color-bar";
        private const int ItemHeight = 20;

        private readonly ProjectBrowserWindow window;
        private readonly TreeView treeView;
        private readonly Dictionary<int, string> idToGuid = new();
        private readonly Dictionary<string, int> guidToId = new();

        internal event Action<string> OnFolderSelected;

        internal FolderTreeView(ProjectBrowserWindow window)
        {
            this.window = window;
            this.style.flexGrow = 1;

            this.treeView = new TreeView
            {
                fixedItemHeight = ItemHeight,
                selectionType = SelectionType.Single,
                reorderable = false,
                style = { flexGrow = 1 },
                makeItem = this.MakeItem,
                bindItem = this.BindItem,
                unbindItem = this.UnbindItem,
            };

            this.treeView.selectionChanged += this.HandleSelectionChanged;
            this.Add(this.treeView);

            this.Rebuild();
        }

        internal void Rebuild()
        {
            this.idToGuid.Clear();
            this.guidToId.Clear();

            var rootItems = this.BuildTreeData();
            this.treeView.SetRootItems(rootItems);
            this.treeView.Rebuild();

            this.ApplyExpandedState();
            this.ApplySelectionFromState();
        }

        internal void SelectFolder(string folderGuid)
        {
            if (string.IsNullOrEmpty(folderGuid))
            {
                return;
            }

            if (!this.guidToId.TryGetValue(folderGuid, out var id))
            {
                return;
            }

            this.ExpandAncestors(folderGuid);
            this.treeView.SetSelectionByIdWithoutNotify(new[] { id });
            this.treeView.schedule.Execute(() => this.treeView.ScrollToItemById(id));
            this.SaveExpandedState();
        }

        private List<TreeViewItemData<string>> BuildTreeData()
        {
            var rootGuids = ProjectBrowserDatabase.GetRootFolderGuids();
            var result = new List<TreeViewItemData<string>>();

            foreach (var rootGuid in rootGuids)
            {
                if (!ProjectBrowserSettings.Instance.ShowPackages)
                {
                    var path = ProjectBrowserDatabase.GetFolderPath(rootGuid);
                    if (path != null && path.StartsWith("Packages"))
                    {
                        continue;
                    }
                }

                result.Add(this.BuildItem(rootGuid));
            }

            return result;
        }

        private TreeViewItemData<string> BuildItem(string folderGuid)
        {
            var id = this.GetOrAssignId(folderGuid);
            var subGuids = ProjectBrowserDatabase.GetSubFolderGuids(folderGuid);

            if (subGuids == null || subGuids.Count == 0)
            {
                return new TreeViewItemData<string>(id, folderGuid);
            }

            var children = new List<TreeViewItemData<string>>(subGuids.Count);
            foreach (var subGuid in subGuids)
            {
                children.Add(this.BuildItem(subGuid));
            }

            return new TreeViewItemData<string>(id, folderGuid, children);
        }

        private int GetOrAssignId(string guid)
        {
            if (this.guidToId.TryGetValue(guid, out var existing))
            {
                return existing;
            }

            var id = this.guidToId.Count + 1;
            this.guidToId[guid] = id;
            this.idToGuid[id] = guid;
            return id;
        }

        private VisualElement MakeItem()
        {
            var row = new VisualElement();
            row.AddToClassList(TreeRowClass);

            // D&D の panel.Pick で拾えるよう明示的に Position 設定 + 行全体を埋める
            row.pickingMode = PickingMode.Position;
            row.style.flexGrow = 1;
            row.style.height = ItemHeight;

            var colorBar = new VisualElement();
            colorBar.AddToClassList(ColorBarClass);
            colorBar.style.display = DisplayStyle.None;
            colorBar.pickingMode = PickingMode.Ignore;
            colorBar.name = "color-bar";
            row.Add(colorBar);

            // UE5 風: ゴールデンカラーのフォルダアイコン
            var icon = new VisualElement();
            icon.AddToClassList("isuzu-pb-tree-folder-row__icon");
            icon.pickingMode = PickingMode.Ignore;
            icon.name = "folder-icon";
            row.Add(icon);

            var label = new Label();
            label.AddToClassList("isuzu-pb-tree-folder-row__label");
            label.pickingMode = PickingMode.Ignore;
            label.name = "folder-label";
            row.Add(label);

            row.AddManipulator(new ContextualMenuManipulator(evt => this.BuildContextMenu(evt, row)));

            return row;
        }

        private void BindItem(VisualElement element, int index)
        {
            var id = this.treeView.GetIdForIndex(index);
            if (!this.idToGuid.TryGetValue(id, out var guid))
            {
                return;
            }

            element.userData = guid;

            var path = ProjectBrowserDatabase.GetFolderPath(guid);
            var displayName = string.IsNullOrEmpty(path) ? "?" : Path.GetFileName(path);
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = path;
            }

            var label = element.Q<Label>("folder-label");
            if (label != null)
            {
                label.text = displayName;
            }

            var comment = ProjectBrowserSettings.Instance.GetFolderComment(guid);
            var tooltip = comment?.TooltipText ?? string.Empty;
            element.tooltip = tooltip;
            if (label != null)
            {
                label.tooltip = tooltip;
            }

            var icon = element.Q<VisualElement>("folder-icon");
            if (icon != null)
            {
                // Unity 特殊アイコン優先 (Editor/Resources/Plugins/Scenes 等で個別の色付きアイコン)
                Texture2D iconTex = null;
                if (!string.IsNullOrEmpty(path))
                {
                    iconTex = AssetDatabase.GetCachedIcon(path) as Texture2D;
                }
                if (iconTex == null)
                {
                    iconTex = ProjectBrowserStyles.FolderIcon?.image as Texture2D;
                }

                if (iconTex != null)
                {
                    icon.style.backgroundImage = Background.FromTexture2D(iconTex);
                    // Unity の特殊アイコンは独自配色のため tint を解除、汎用フォルダのみゴールド
                    var isSpecial = iconTex != ProjectBrowserStyles.FolderIcon?.image;
                    icon.style.unityBackgroundImageTintColor = isSpecial
                        ? Color.white
                        : (StyleColor)ProjectBrowserStyles.FolderColorPresets[1]; // ゴールド寄り
                }
            }

            var colorBar = element.Q<VisualElement>("color-bar");
            if (colorBar != null)
            {
                var color = ProjectBrowserSettings.Instance.GetFolderColor(guid);
                if (color != null)
                {
                    colorBar.style.display = DisplayStyle.Flex;
                    colorBar.style.backgroundColor = color.Value;
                }
                else
                {
                    colorBar.style.display = DisplayStyle.None;
                }
            }
        }

        private void UnbindItem(VisualElement element, int index)
        {
            element.userData = null;

            var label = element.Q<Label>("folder-label");
            if (label != null)
            {
                label.text = string.Empty;
                label.tooltip = string.Empty;
            }

            element.tooltip = string.Empty;

            var colorBar = element.Q<VisualElement>("color-bar");
            if (colorBar != null)
            {
                colorBar.style.display = DisplayStyle.None;
            }
        }

        private void HandleSelectionChanged(IEnumerable<object> selectedItems)
        {
            if (selectedItems == null)
            {
                return;
            }

            var first = selectedItems.FirstOrDefault() as string;
            if (string.IsNullOrEmpty(first))
            {
                return;
            }

            this.OnFolderSelected?.Invoke(first);
            this.SaveExpandedState();
        }

        private void ApplyExpandedState()
        {
            if (this.window == null)
            {
                return;
            }

            var expanded = this.window.State.ExpandedFolderGuids;
            if (expanded == null || expanded.Count == 0)
            {
                return;
            }

            // ExpandItem 経由でイベント (HandleSelectionChanged → SaveExpandedState) が
            // 同じリストを書き換える可能性があるため、必ずスナップショットを取ってからイテレート
            var snapshot = expanded.ToArray();
            foreach (var guid in snapshot)
            {
                if (this.guidToId.TryGetValue(guid, out var id))
                {
                    this.treeView.ExpandItem(id);
                }
            }
        }

        private void ApplySelectionFromState()
        {
            if (this.window == null)
            {
                return;
            }

            var currentGuid = this.window.State.CurrentFolderGuid;
            if (string.IsNullOrEmpty(currentGuid))
            {
                return;
            }

            this.SelectFolder(currentGuid);
        }

        private void ExpandAncestors(string folderGuid)
        {
            var ancestors = new List<string>();
            var current = ProjectBrowserDatabase.GetParentFolderGuid(folderGuid);

            while (!string.IsNullOrEmpty(current))
            {
                ancestors.Add(current);
                current = ProjectBrowserDatabase.GetParentFolderGuid(current);
            }

            for (var i = ancestors.Count - 1; i >= 0; i--)
            {
                if (this.guidToId.TryGetValue(ancestors[i], out var id))
                {
                    this.treeView.ExpandItem(id);
                }
            }
        }

        private void SaveExpandedState()
        {
            if (this.window == null)
            {
                return;
            }

            var expanded = this.window.State.ExpandedFolderGuids;
            expanded.Clear();

            foreach (var kvp in this.idToGuid)
            {
                if (this.treeView.IsExpanded(kvp.Key))
                {
                    expanded.Add(kvp.Value);
                }
            }
        }

        private void BuildContextMenu(ContextualMenuPopulateEvent evt, VisualElement row)
        {
            var guid = row.userData as string;
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }

            var path = ProjectBrowserDatabase.GetFolderPath(guid);
            var settings = ProjectBrowserSettings.Instance;

            if (settings.IsFavorite(guid))
            {
                evt.menu.AppendAction("Remove from Favorites", _ => settings.RemoveFavorite(guid));
            }
            else
            {
                evt.menu.AppendAction("Add to Favorites", _ => settings.AddFavorite(guid));
            }

            evt.menu.AppendSeparator();

            evt.menu.AppendAction("Folder Comment/Edit...", _ => FolderCommentDialog.Open(guid));
            evt.menu.AppendAction(
                "Folder Comment/Clear",
                _ => settings.RemoveFolderComment(guid),
                settings.GetFolderComment(guid) != null
                    ? DropdownMenuAction.Status.Normal
                    : DropdownMenuAction.Status.Disabled);

            evt.menu.AppendSeparator();

            var presets = ProjectBrowserStyles.FolderColorPresets;
            for (var i = 0; i < presets.Length; i++)
            {
                var color = presets[i];
                var indexLocal = i + 1;
                evt.menu.AppendAction($"カラーラベル/色 {indexLocal}", _ => settings.SetFolderColor(guid, color));
            }
            evt.menu.AppendAction("カラーラベル/色なし", _ => settings.SetFolderColor(guid, null));

            evt.menu.AppendSeparator();

            evt.menu.AppendAction("New Folder", _ =>
            {
                if (string.IsNullOrEmpty(path))
                {
                    return;
                }

                AssetDatabase.CreateFolder(path, "New Folder");
                AssetDatabase.Refresh();
            });

            evt.menu.AppendAction("Rename", _ =>
            {
                ProjectBrowserAssetOperations.Rename(
                    this.window,
                    guid,
                    () => this.window?.RefreshAssetView(),
                    renamedGuid => this.window?.AssetView?.SetSelectionByGuid(renamedGuid));
            });

            evt.menu.AppendAction("削除", _ =>
            {
                if (string.IsNullOrEmpty(path))
                {
                    return;
                }

                ProjectBrowserAssetOperations.Delete(new[] { guid }, () => this.window?.RefreshAssetView());
            });

            evt.menu.AppendSeparator();

            evt.menu.AppendAction("Show in Explorer", _ =>
            {
                if (!string.IsNullOrEmpty(path))
                {
                    EditorUtility.RevealInFinder(path);
                }
            });
        }
    }
}
