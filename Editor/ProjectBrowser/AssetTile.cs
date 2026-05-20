using System;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal sealed class AssetTile : VisualElement
    {
        private const string TileClass = "isuzu-pb-asset-tile";
        private const string TileSelectedClass = "isuzu-pb-asset-tile--selected";
        private const string TilePingClass = "isuzu-pb-asset-tile--ping";
        private const string TileFolderClass = "isuzu-pb-asset-tile--folder";
        private const string TileCutClass = "isuzu-pb-asset-tile--cut";
        private const string ThumbnailAreaClass = "isuzu-pb-asset-tile__thumbnail-area";
        private const string ThumbnailClass = "isuzu-pb-asset-tile__thumbnail";
        private const string InfoClass = "isuzu-pb-asset-tile__info";
        private const string NameClass = "isuzu-pb-asset-tile__name";
        private const string TypeTagClass = "isuzu-pb-asset-tile__type-tag";
        private const string TypeBadgeClass = "isuzu-pb-asset-tile__type-badge";
        private const string ColorBarClass = "isuzu-pb-asset-tile__color-bar";

        private readonly VisualElement thumbnailArea;
        private readonly VisualElement thumbnailElement;
        private readonly VisualElement infoSection;
        private readonly VisualElement typeBadge;
        private readonly VisualElement colorBar;
        private readonly Label nameLabel;
        private readonly Label typeTagLabel;

        private string currentGuid;
        private float thumbnailSize = 64f;

        internal string CurrentGuid => this.currentGuid;

        internal event Action<AssetTile, IMouseEvent> OnTileClicked;
        internal event Action<AssetTile> OnTileDoubleClicked;
        internal event Action<AssetTile, IMouseEvent> OnTileContextClicked;

        internal AssetTile()
        {
            this.AddToClassList(TileClass);
            this.style.position = Position.Relative;

            this.colorBar = new VisualElement();
            this.colorBar.AddToClassList(ColorBarClass);
            this.colorBar.style.display = DisplayStyle.None;
            this.colorBar.pickingMode = PickingMode.Ignore;
            this.Add(this.colorBar);

            // サムネイルエリア (UE5 のように上部に固定領域)
            this.thumbnailArea = new VisualElement();
            this.thumbnailArea.AddToClassList(ThumbnailAreaClass);
            this.thumbnailArea.pickingMode = PickingMode.Ignore;
            this.Add(this.thumbnailArea);

            this.thumbnailElement = new VisualElement();
            this.thumbnailElement.AddToClassList(ThumbnailClass);
            this.thumbnailElement.pickingMode = PickingMode.Ignore;
            this.thumbnailArea.Add(this.thumbnailElement);

            this.typeBadge = new VisualElement();
            this.typeBadge.AddToClassList(TypeBadgeClass);
            this.typeBadge.style.display = DisplayStyle.None;
            this.typeBadge.pickingMode = PickingMode.Ignore;
            this.thumbnailArea.Add(this.typeBadge);

            // 情報セクション (UE5 のように名前+Type タグを下部に)
            this.infoSection = new VisualElement();
            this.infoSection.AddToClassList(InfoClass);
            this.infoSection.pickingMode = PickingMode.Ignore;
            this.Add(this.infoSection);

            this.nameLabel = new Label();
            this.nameLabel.AddToClassList(NameClass);
            this.nameLabel.pickingMode = PickingMode.Ignore;
            this.infoSection.Add(this.nameLabel);

            this.typeTagLabel = new Label();
            this.typeTagLabel.AddToClassList(TypeTagClass);
            this.typeTagLabel.pickingMode = PickingMode.Ignore;
            this.typeTagLabel.style.display = DisplayStyle.None;
            this.infoSection.Add(this.typeTagLabel);

            this.RegisterCallback<MouseDownEvent>(this.HandleMouseDown);
        }

        // AssetView.TilePadding と一致させる: タイル内左右パディング合計
        internal const float TilePaddingTotal = 8f;

        internal void SetThumbnailSize(float size)
        {
            this.thumbnailSize = Mathf.Clamp(size, 32f, 128f);

            // タイル幅 = thumbnailSize + 内側パディング (左右合計)
            // サムネイル領域 = タイル幅と同じ、高さ = thumbnailSize + 上下パディング (=幅と同じ)
            var tileWidth = this.thumbnailSize + TilePaddingTotal;
            this.style.width = tileWidth;
            this.thumbnailArea.style.width = tileWidth;
            this.thumbnailArea.style.height = tileWidth;
            this.thumbnailElement.style.width = this.thumbnailSize;
            this.thumbnailElement.style.height = this.thumbnailSize;
        }

        internal void Bind(AssetEntry entry)
        {
            if (entry == null)
            {
                this.Unbind();
                return;
            }

            this.currentGuid = entry.Guid;
            this.nameLabel.text = entry.Name;

            // フォルダ判定で modifier クラスを切り替え (ゴールド tint 適用)
            if (entry.IsFolder)
            {
                this.AddToClassList(TileFolderClass);
            }
            else
            {
                this.RemoveFromClassList(TileFolderClass);
            }

            // 初期サムネイル (キャッシュかミニサムネイル)
            var initial = ThumbnailCache.GetCachedOrMini(entry.Guid);
            this.ApplyThumbnail(initial);

            // 非同期更新リクエスト
            var requestedGuid = entry.Guid;
            ThumbnailCache.RequestPreview(requestedGuid, (g, tex) =>
            {
                if (this.currentGuid != g)
                {
                    return;
                }

                this.ApplyThumbnail(tex);
            });

            // フォルダ色バー
            this.UpdateColorBar(entry);

            // 型バッジ (フォルダ以外)
            this.UpdateTypeBadge(entry);

            // Type タグ (UE5 風、フォルダ以外で表示)
            this.UpdateTypeTag(entry);
        }

        private void UpdateTypeTag(AssetEntry entry)
        {
            this.tooltip = string.Empty;
            this.typeTagLabel.tooltip = string.Empty;
            this.typeTagLabel.style.color = new StyleColor();

            if (entry.IsFolder)
            {
                var comment = ProjectBrowserSettings.Instance.GetFolderComment(entry.Guid);
                if (comment != null)
                {
                    var displayText = comment.DisplayText;
                    if (!string.IsNullOrEmpty(displayText))
                    {
                        this.typeTagLabel.text = displayText;
                        this.typeTagLabel.tooltip = comment.TooltipText;
                        this.typeTagLabel.style.color = comment.TitleColor;
                        this.tooltip = comment.TooltipText;
                        this.typeTagLabel.style.display = DisplayStyle.Flex;
                        return;
                    }
                }

                this.typeTagLabel.text = string.Empty;
                this.typeTagLabel.style.display = DisplayStyle.None;
                return;
            }

            var shortType = ShortenTypeName(entry.TypeName);
            if (string.IsNullOrEmpty(shortType))
            {
                this.typeTagLabel.text = string.Empty;
                this.typeTagLabel.style.display = DisplayStyle.None;
                return;
            }

            this.typeTagLabel.text = shortType;
            this.typeTagLabel.style.display = DisplayStyle.Flex;
        }

        private static string ShortenTypeName(string fullTypeName)
        {
            if (string.IsNullOrEmpty(fullTypeName))
            {
                return string.Empty;
            }

            var lastDot = fullTypeName.LastIndexOf('.');
            return lastDot < 0 ? fullTypeName : fullTypeName.Substring(lastDot + 1);
        }

        internal void Unbind()
        {
            this.currentGuid = null;
            this.nameLabel.text = string.Empty;
            this.typeTagLabel.text = string.Empty;
            this.typeTagLabel.tooltip = string.Empty;
            this.typeTagLabel.style.color = new StyleColor();
            this.typeTagLabel.style.display = DisplayStyle.None;
            this.tooltip = string.Empty;
            this.thumbnailElement.style.backgroundImage = new StyleBackground();
            this.colorBar.style.display = DisplayStyle.None;
            this.typeBadge.style.display = DisplayStyle.None;
            this.RemoveFromClassList(TileFolderClass);
            this.SetSelected(false);
            this.SetPinged(false);
        }

        internal void SetSelected(bool selected)
        {
            if (selected)
            {
                this.AddToClassList(TileSelectedClass);
            }
            else
            {
                this.RemoveFromClassList(TileSelectedClass);
            }
        }

        internal void SetPinged(bool pinged)
        {
            if (pinged)
            {
                this.AddToClassList(TilePingClass);
            }
            else
            {
                this.RemoveFromClassList(TilePingClass);
            }
        }

        /// <summary>
        /// Toggles the cut-state fade overlay. Matches Unity's official Project Browser
        /// 50% alpha treatment for assets sitting on the cut clipboard.
        /// </summary>
        internal void SetCut(bool cut)
        {
            if (cut)
            {
                this.AddToClassList(TileCutClass);
                this.style.opacity = 0.5f;
            }
            else
            {
                this.RemoveFromClassList(TileCutClass);
                this.style.opacity = new StyleFloat(StyleKeyword.Null);
            }
        }

        private void ApplyThumbnail(Texture2D tex)
        {
            if (tex == null)
            {
                this.thumbnailElement.style.backgroundImage = new StyleBackground();
                return;
            }

            this.thumbnailElement.style.backgroundImage = Background.FromTexture2D(tex);
        }

        private void UpdateColorBar(AssetEntry entry)
        {
            Color? color = null;

            if (entry.IsFolder)
            {
                color = ProjectBrowserSettings.Instance.GetFolderColor(entry.Guid);
            }
            else
            {
                var parentPath = GetParentPath(entry.Path);
                if (!string.IsNullOrEmpty(parentPath))
                {
                    var parentGuid = AssetDatabase.AssetPathToGUID(parentPath);
                    if (!string.IsNullOrEmpty(parentGuid))
                    {
                        color = ProjectBrowserSettings.Instance.GetFolderColor(parentGuid);
                    }
                }
            }

            if (color == null)
            {
                this.colorBar.style.display = DisplayStyle.None;
                return;
            }

            this.colorBar.style.display = DisplayStyle.Flex;
            this.colorBar.style.backgroundColor = color.Value;
        }

        private void UpdateTypeBadge(AssetEntry entry)
        {
            if (entry.IsFolder)
            {
                this.typeBadge.style.display = DisplayStyle.None;
                return;
            }

            Texture badgeTex = null;

            if (!string.IsNullOrEmpty(entry.TypeName))
            {
                var type = Type.GetType($"{entry.TypeName}, UnityEngine")
                           ?? Type.GetType($"{entry.TypeName}, UnityEditor")
                           ?? Type.GetType(entry.TypeName);

                if (type != null)
                {
                    var content = EditorGUIUtility.ObjectContent(null, type);
                    if (content != null)
                    {
                        badgeTex = content.image;
                    }
                }
            }

            var badgeTex2D = badgeTex as Texture2D;
            if (badgeTex2D == null)
            {
                this.typeBadge.style.display = DisplayStyle.None;
                return;
            }

            this.typeBadge.style.display = DisplayStyle.Flex;
            this.typeBadge.style.backgroundImage = Background.FromTexture2D(badgeTex2D);
        }

        private void HandleMouseDown(MouseDownEvent evt)
        {
            if (evt.button == 1)
            {
                this.OnTileContextClicked?.Invoke(this, evt);
                evt.StopPropagation();
                return;
            }

            if (evt.button == 0)
            {
                if (evt.clickCount == 2)
                {
                    this.OnTileDoubleClicked?.Invoke(this);
                    evt.StopPropagation();
                }
                else
                {
                    // 左クリックの単発: 選択処理は AssetView へ伝播させる必要があるため、
                    // 通知のみ行い StopPropagation しない (D&D のドラッグ開始検出に必要)
                    this.OnTileClicked?.Invoke(this, evt);
                }
            }
        }

        private static string GetParentPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            var lastSlash = path.LastIndexOf('/');
            return lastSlash < 0 ? string.Empty : path.Substring(0, lastSlash);
        }
    }
}
