using System;
using System.IO;
using System.Linq;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal sealed class SourcesPanel : VisualElement
    {
        private const string SectionHeaderClass = "isuzu-pb-sources-section-header";
        private const string FavoriteRowDragOverClass = "isuzu-pb-favorite-row--dragover";

        private readonly ProjectBrowserWindow window;
        private readonly Foldout favoritesFoldout;
        private readonly VisualElement favoritesContainer;
        private readonly Foldout treeFoldout;
        private readonly FolderTreeView folderTreeView;
        private readonly Foldout collectionsFoldout;
        private readonly VisualElement collectionsContainer;

        private string favoriteDragGuid;
        private string renamingCollectionId;

        internal event Action<string> OnFolderSelected;
        internal event Action<LocalStaticCollection> OnCollectionSelected;

        internal FolderTreeView FolderTree => this.folderTreeView;

        internal SourcesPanel(ProjectBrowserWindow window)
        {
            this.window = window;
            this.style.flexDirection = FlexDirection.Column;
            this.style.flexGrow = 1;

            // Favorites
            this.favoritesFoldout = new Foldout { text = "Favorites", value = true };
            this.favoritesFoldout.AddToClassList(SectionHeaderClass);
            this.favoritesFoldout.style.flexShrink = 0;
            this.ApplyFoldoutHeaderStyle(this.favoritesFoldout);
            this.favoritesContainer = new VisualElement();
            this.favoritesContainer.style.flexDirection = FlexDirection.Column;
            this.favoritesContainer.style.minHeight = 60;
            this.favoritesFoldout.Add(this.favoritesContainer);
            this.Add(this.favoritesFoldout);

            // Folder Tree (残りスペースを埋める)
            this.treeFoldout = new Foldout { text = "Folders", value = true };
            this.treeFoldout.AddToClassList(SectionHeaderClass);
            this.treeFoldout.style.flexGrow = 1;
            this.treeFoldout.style.flexShrink = 1;
            this.treeFoldout.style.minHeight = 60;
            this.ApplyFoldoutHeaderStyle(this.treeFoldout);
            this.folderTreeView = new FolderTreeView(window);
            this.folderTreeView.OnFolderSelected += this.HandleTreeFolderSelected;
            this.folderTreeView.style.flexGrow = 1;
            this.treeFoldout.Add(this.folderTreeView);
            this.Add(this.treeFoldout);

            // Collections
            this.collectionsFoldout = new Foldout { text = "Collections", value = true };
            this.collectionsFoldout.AddToClassList(SectionHeaderClass);
            this.collectionsFoldout.style.flexShrink = 0;
            this.ApplyFoldoutHeaderStyle(this.collectionsFoldout);

            // ヘッダに「+」ボタン (Toggle の右端に絶対配置で中央揃え)
            var addCollectionButton = new Button(this.CreateNewCollection)
            {
                text = "+"
            };
            addCollectionButton.tooltip = "New Collection";
            addCollectionButton.style.position = Position.Absolute;
            addCollectionButton.style.right = 4;
            addCollectionButton.style.top = 3;
            addCollectionButton.style.width = 18;
            addCollectionButton.style.height = 16;
            addCollectionButton.style.paddingLeft = 0;
            addCollectionButton.style.paddingRight = 0;
            addCollectionButton.style.paddingTop = 0;
            addCollectionButton.style.paddingBottom = 0;
            addCollectionButton.style.marginLeft = 0;
            addCollectionButton.style.marginRight = 0;
            addCollectionButton.style.marginTop = 0;
            addCollectionButton.style.marginBottom = 0;
            addCollectionButton.style.unityTextAlign = TextAnchor.MiddleCenter;
            addCollectionButton.style.fontSize = 12;
            addCollectionButton.style.unityFontStyleAndWeight = FontStyle.Bold;
            addCollectionButton.RegisterCallback<MouseDownEvent>(evt => evt.StopPropagation());

            // Foldout の Toggle 内に絶対配置で追加 (Toggle が relative なら中央右端)
            this.collectionsFoldout.schedule.Execute(() =>
            {
                var toggle = this.collectionsFoldout.Q<Toggle>();
                if (toggle != null && addCollectionButton.parent == null)
                {
                    toggle.style.position = Position.Relative;
                    toggle.Add(addCollectionButton);
                }
            });

            this.collectionsContainer = new VisualElement();
            this.collectionsContainer.style.flexDirection = FlexDirection.Column;
            this.collectionsContainer.style.minHeight = 60;
            this.collectionsFoldout.Add(this.collectionsContainer);
            this.collectionsFoldout.AddManipulator(new ContextualMenuManipulator(this.BuildCollectionsContextMenu));
            this.Add(this.collectionsFoldout);

            this.RebuildFavorites();
            this.RebuildCollections();
        }

        internal void Rebuild()
        {
            this.folderTreeView?.Rebuild();
            this.RebuildFavorites();
            this.RebuildCollections();
        }

        internal void SelectFolder(string folderGuid)
        {
            this.folderTreeView?.SelectFolder(folderGuid);
        }

        private void RebuildFavorites()
        {
            this.favoritesContainer.Clear();

            var favorites = ProjectBrowserSettings.Instance.Favorites
                .OrderBy(f => f.Order)
                .ToList();

            if (favorites.Count == 0)
            {
                var emptyLabel = new Label("(None)");
                emptyLabel.AddToClassList("isuzu-pb-empty");
                this.favoritesContainer.Add(emptyLabel);
                return;
            }

            for (var i = 0; i < favorites.Count; i++)
            {
                var entry = favorites[i];
                var guid = entry.Guid;
                var path = ProjectBrowserDatabase.GetFolderPath(guid);
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.paddingLeft = 8;
                row.style.paddingTop = 2;
                row.style.paddingBottom = 2;
                row.style.height = 20;
                row.userData = guid;

                var icon = new VisualElement();
                icon.style.width = 16;
                icon.style.height = 16;
                icon.style.marginRight = 4;
                icon.pickingMode = PickingMode.Ignore;
                var iconTex = ProjectBrowserStyles.FavoriteOnIcon?.image as Texture2D;
                if (iconTex != null)
                {
                    icon.style.backgroundImage = Background.FromTexture2D(iconTex);
                }
                row.Add(icon);

                var label = new Label(Path.GetFileName(path));
                label.style.color = ProjectBrowserStyles.Foreground;
                label.style.unityTextAlign = TextAnchor.MiddleLeft;
                label.style.flexGrow = 1;
                label.pickingMode = PickingMode.Ignore;
                row.Add(label);

                row.RegisterCallback<MouseDownEvent>(evt =>
                {
                    if (evt.button == 0 && evt.clickCount == 1)
                    {
                        this.OnFolderSelected?.Invoke(guid);
                        this.window?.NavigateToFolder(guid);
                        evt.StopPropagation();
                    }
                });

                // 並べ替え用 PointerEvent
                row.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (evt.button == 0)
                    {
                        this.favoriteDragGuid = guid;
                        row.CapturePointer(evt.pointerId);
                    }
                });

                row.RegisterCallback<PointerMoveEvent>(evt =>
                {
                    if (string.IsNullOrEmpty(this.favoriteDragGuid))
                    {
                        return;
                    }

                    var hovered = (row.userData as string) ?? string.Empty;
                    if (this.favoriteDragGuid != hovered)
                    {
                        row.AddToClassList(FavoriteRowDragOverClass);
                        row.style.backgroundColor = ProjectBrowserStyles.Hover;
                    }
                });

                row.RegisterCallback<PointerLeaveEvent>(evt =>
                {
                    row.RemoveFromClassList(FavoriteRowDragOverClass);
                    row.style.backgroundColor = new StyleColor(StyleKeyword.Null);
                });

                row.RegisterCallback<PointerUpEvent>(evt =>
                {
                    if (!string.IsNullOrEmpty(this.favoriteDragGuid))
                    {
                        var targetGuid = row.userData as string;
                        if (!string.IsNullOrEmpty(targetGuid) && targetGuid != this.favoriteDragGuid)
                        {
                            this.ReorderFavorite(this.favoriteDragGuid, targetGuid);
                        }

                        row.RemoveFromClassList(FavoriteRowDragOverClass);
                        row.style.backgroundColor = new StyleColor(StyleKeyword.Null);
                        row.ReleasePointer(evt.pointerId);
                        this.favoriteDragGuid = null;
                    }
                });

                row.AddManipulator(new ContextualMenuManipulator(menuEvt =>
                {
                    menuEvt.menu.AppendAction("Remove from Favorites",
                        _ => ProjectBrowserSettings.Instance.RemoveFavorite(guid));
                }));

                this.favoritesContainer.Add(row);
            }
        }

        private void ReorderFavorite(string fromGuid, string toGuid)
        {
            var settings = ProjectBrowserSettings.Instance;
            var ordered = settings.Favorites.OrderBy(f => f.Order).ToList();
            var fromIndex = ordered.FindIndex(f => f.Guid == fromGuid);
            var toIndex = ordered.FindIndex(f => f.Guid == toGuid);

            if (fromIndex < 0 || toIndex < 0 || fromIndex == toIndex)
            {
                return;
            }

            var moved = ordered[fromIndex];
            ordered.RemoveAt(fromIndex);
            ordered.Insert(toIndex, moved);

            for (var i = 0; i < ordered.Count; i++)
            {
                ordered[i].Order = i;
            }

            settings.NotifyChanged();
        }

        private void RebuildCollections()
        {
            this.collectionsContainer.Clear();

            var collections = ProjectBrowserSettings.Instance.Collections;

            if (collections == null || collections.Count == 0)
            {
                var emptyLabel = new Label("(None)");
                emptyLabel.AddToClassList("isuzu-pb-empty");
                this.collectionsContainer.Add(emptyLabel);
                return;
            }

            foreach (var collection in collections)
            {
                var capturedId = collection.Id;
                var capturedCollection = collection;

                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.paddingLeft = 8;
                row.style.paddingTop = 2;
                row.style.paddingBottom = 2;
                row.style.height = 20;

                if (this.renamingCollectionId == capturedId)
                {
                    // インライン編集モード
                    var textField = new TextField { value = collection.Name };
                    textField.style.flexGrow = 1;
                    textField.RegisterCallback<KeyDownEvent>(keyEvt =>
                    {
                        if (keyEvt.keyCode == KeyCode.Return || keyEvt.keyCode == KeyCode.KeypadEnter)
                        {
                            this.CommitCollectionRename(capturedCollection, textField.value);
                            keyEvt.StopPropagation();
                        }
                        else if (keyEvt.keyCode == KeyCode.Escape)
                        {
                            this.renamingCollectionId = null;
                            this.RebuildCollections();
                            keyEvt.StopPropagation();
                        }
                    });
                    textField.RegisterCallback<FocusOutEvent>(_ =>
                    {
                        this.CommitCollectionRename(capturedCollection, textField.value);
                    });
                    row.Add(textField);
                    textField.Focus();
                }
                else
                {
                    var label = new Label(collection.Name);
                    label.style.color = ProjectBrowserStyles.Foreground;
                    label.style.unityTextAlign = TextAnchor.MiddleLeft;
                    label.style.flexGrow = 1;
                    label.pickingMode = PickingMode.Ignore;
                    row.Add(label);
                }

                row.RegisterCallback<MouseDownEvent>(evt =>
                {
                    if (evt.button == 0 && evt.clickCount == 1 && this.renamingCollectionId != capturedId)
                    {
                        this.OnCollectionSelected?.Invoke(capturedCollection);
                        this.window?.ViewCollection(capturedCollection);
                        evt.StopPropagation();
                    }
                });

                // F8.3: アセット D&D 受け入れ
                row.RegisterCallback<DragEnterEvent>(_ =>
                {
                    row.style.backgroundColor = ProjectBrowserStyles.Selection;
                });
                row.RegisterCallback<DragLeaveEvent>(_ =>
                {
                    row.style.backgroundColor = new StyleColor(StyleKeyword.Null);
                });
                row.RegisterCallback<DragUpdatedEvent>(evt =>
                {
                    if (this.HasAcceptableDragData())
                    {
                        DragAndDrop.visualMode = DragAndDropVisualMode.Link;
                        evt.StopPropagation();
                    }
                });
                row.RegisterCallback<DragPerformEvent>(evt =>
                {
                    if (!this.HasAcceptableDragData())
                    {
                        return;
                    }

                    this.AddDraggedAssetsToCollection(capturedCollection);
                    DragAndDrop.AcceptDrag();
                    row.style.backgroundColor = new StyleColor(StyleKeyword.Null);
                    evt.StopPropagation();
                });
                row.RegisterCallback<DragExitedEvent>(_ =>
                {
                    row.style.backgroundColor = new StyleColor(StyleKeyword.Null);
                });

                row.AddManipulator(new ContextualMenuManipulator(menuEvt =>
                {
                    menuEvt.menu.AppendAction("Rename", _ =>
                    {
                        this.renamingCollectionId = capturedId;
                        this.RebuildCollections();
                    });
                    menuEvt.menu.AppendAction("Delete", _ =>
                    {
                        if (EditorUtility.DisplayDialog("Delete Collection", $"Delete \"{capturedCollection.Name}\"?", "Delete", "Cancel"))
                        {
                            ProjectBrowserSettings.Instance.RemoveCollection(capturedId);
                        }
                    });
                }));

                this.collectionsContainer.Add(row);
            }
        }

        private void CommitCollectionRename(LocalStaticCollection collection, string newName)
        {
            if (collection == null)
            {
                return;
            }

            this.renamingCollectionId = null;

            if (!string.IsNullOrWhiteSpace(newName) && newName != collection.Name)
            {
                collection.Name = newName.Trim();
                ProjectBrowserSettings.Instance.NotifyChanged();
            }
            else
            {
                this.RebuildCollections();
            }
        }

        private void CreateNewCollection()
        {
            var index = ProjectBrowserSettings.Instance.Collections.Count + 1;
            var newCollection = ProjectBrowserSettings.Instance.CreateCollection($"New Collection {index}");
            this.renamingCollectionId = newCollection.Id;
            this.RebuildCollections();
        }

        private void HandleTreeFolderSelected(string folderGuid)
        {
            this.OnFolderSelected?.Invoke(folderGuid);
        }

        private void BuildCollectionsContextMenu(ContextualMenuPopulateEvent evt)
        {
            evt.menu.AppendAction("New Collection", _ => this.CreateNewCollection());
        }

        private void ApplyFoldoutHeaderStyle(Foldout foldout)
        {
            // Foldout 内の Toggle Label を確実に視認できる色に設定 (USS 上書き)
            foldout.schedule.Execute(() =>
            {
                var toggle = foldout.Q<Toggle>();
                if (toggle == null)
                {
                    return;
                }

                toggle.style.height = 22;
                toggle.style.backgroundColor = new Color(0.164f, 0.164f, 0.164f);
                toggle.style.borderBottomWidth = 1;
                toggle.style.borderBottomColor = new Color(0.067f, 0.067f, 0.067f);

                var label = toggle.Q<Label>();
                if (label != null)
                {
                    label.style.color = new Color(0.6f, 0.6f, 0.6f);
                    label.style.unityFontStyleAndWeight = FontStyle.Bold;
                    label.style.fontSize = 11;
                    label.style.flexGrow = 1;
                    label.style.marginLeft = 2;
                }
            });
        }

        private bool HasAcceptableDragData()
        {
            if (DragAndDrop.paths != null && DragAndDrop.paths.Length > 0)
            {
                foreach (var path in DragAndDrop.paths)
                {
                    if (!string.IsNullOrEmpty(path) && (path.StartsWith("Assets") || path.StartsWith("Packages")))
                    {
                        return true;
                    }
                }
            }

            if (DragAndDrop.objectReferences != null && DragAndDrop.objectReferences.Length > 0)
            {
                return true;
            }

            return false;
        }

        private void AddDraggedAssetsToCollection(LocalStaticCollection collection)
        {
            if (collection == null)
            {
                return;
            }

            var added = false;

            if (DragAndDrop.paths != null)
            {
                foreach (var path in DragAndDrop.paths)
                {
                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }

                    var guid = AssetDatabase.AssetPathToGUID(path);
                    if (string.IsNullOrEmpty(guid))
                    {
                        continue;
                    }

                    if (!collection.AssetGuids.Contains(guid))
                    {
                        collection.AssetGuids.Add(guid);
                        added = true;
                    }
                }
            }

            if (DragAndDrop.objectReferences != null)
            {
                foreach (var obj in DragAndDrop.objectReferences)
                {
                    if (obj == null)
                    {
                        continue;
                    }

                    var path = AssetDatabase.GetAssetPath(obj);
                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }

                    var guid = AssetDatabase.AssetPathToGUID(path);
                    if (!string.IsNullOrEmpty(guid) && !collection.AssetGuids.Contains(guid))
                    {
                        collection.AssetGuids.Add(guid);
                        added = true;
                    }
                }
            }

            if (added)
            {
                ProjectBrowserSettings.Instance.NotifyChanged();
            }
        }
    }
}
