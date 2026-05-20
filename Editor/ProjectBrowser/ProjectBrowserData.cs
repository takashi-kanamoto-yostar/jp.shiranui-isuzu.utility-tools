using System;
using System.Collections.Generic;

using UnityEngine;

namespace IsuzuUtilityTools.ProjectBrowser
{
    [Serializable]
    internal sealed class AssetEntry
    {
        [SerializeField] private string guid;
        [SerializeField] private string path;
        [SerializeField] private string name;
        [SerializeField] private string extension;
        [SerializeField] private string typeName;
        [SerializeField] private long size;
        [SerializeField] private long lastModifiedTicks;
        [SerializeField] private long createdTicks;
        [SerializeField] private string labels = string.Empty;
        [SerializeField] private string assetBundleName = string.Empty;
        [SerializeField] private string resolution = string.Empty;
        [SerializeField] private string format = string.Empty;
        [SerializeField] private string colorSpace = string.Empty;
        [SerializeField] private float durationSeconds;
        [SerializeField] private float frameRate;
        [SerializeField] private int channels;
        [SerializeField] private int sampleRate;
        [SerializeField] private string shaderName = string.Empty;
        [SerializeField] private int renderQueue;
        [SerializeField] private int vertexCount;
        [SerializeField] private int triangleCount;
        [SerializeField] private int objectCount;
        [SerializeField] private int componentCount;
        [SerializeField] private string scriptClass = string.Empty;
        [SerializeField] private bool isFolder;

        [NonSerialized] private bool richMetadataLoaded;

        internal string Guid => this.guid;
        internal string Path => this.path;
        internal string Name => this.name;
        internal string Extension => this.extension;
        internal string TypeName => this.typeName;
        internal long Size => this.size;
        internal long LastModifiedTicks => this.lastModifiedTicks;
        internal long CreatedTicks => this.createdTicks;
        internal string Labels => this.labels;
        internal string AssetBundleName => this.assetBundleName;
        internal string Resolution => this.resolution;
        internal string Format => this.format;
        internal string ColorSpace => this.colorSpace;
        internal float DurationSeconds => this.durationSeconds;
        internal float FrameRate => this.frameRate;
        internal int Channels => this.channels;
        internal int SampleRate => this.sampleRate;
        internal string ShaderName => this.shaderName;
        internal int RenderQueue => this.renderQueue;
        internal int VertexCount => this.vertexCount;
        internal int TriangleCount => this.triangleCount;
        internal int ObjectCount => this.objectCount;
        internal int ComponentCount => this.componentCount;
        internal string ScriptClass => this.scriptClass;
        internal bool IsFolder => this.isFolder;
        internal bool RichMetadataLoaded => this.richMetadataLoaded;

        internal AssetEntry(string guid, string path, string typeName, bool isFolder)
        {
            this.guid = guid;
            this.path = path;
            this.typeName = typeName ?? string.Empty;
            this.isFolder = isFolder;
            this.ApplyPath(path);
        }

        internal void UpdatePath(string newPath)
        {
            this.path = newPath;
            this.ApplyPath(newPath);
            this.ClearRichMetadata();
        }

        private void ApplyPath(string newPath)
        {
            if (string.IsNullOrEmpty(newPath))
            {
                this.name = string.Empty;
                this.extension = string.Empty;
                return;
            }

            // フォルダはファイル名そのまま (拡張子分割しない)。"com.unity.foo" → Name="com.unity.foo"
            if (this.isFolder)
            {
                this.name = System.IO.Path.GetFileName(newPath);
                this.extension = string.Empty;
                return;
            }

            this.name = System.IO.Path.GetFileNameWithoutExtension(newPath);
            this.extension = System.IO.Path.GetExtension(newPath);
        }

        internal void UpdateFileMetadata(long size, long lastModifiedTicks, long createdTicks)
        {
            this.size = size;
            this.lastModifiedTicks = lastModifiedTicks;
            this.createdTicks = createdTicks;
        }

        internal void UpdateRichMetadata(
            long size,
            long lastModifiedTicks,
            long createdTicks,
            string labels,
            string assetBundleName,
            string resolution,
            string format,
            string colorSpace,
            float durationSeconds,
            float frameRate,
            int channels,
            int sampleRate,
            string shaderName,
            int renderQueue,
            int vertexCount,
            int triangleCount,
            int objectCount,
            int componentCount,
            string scriptClass)
        {
            this.UpdateFileMetadata(size, lastModifiedTicks, createdTicks);
            this.labels = labels ?? string.Empty;
            this.assetBundleName = assetBundleName ?? string.Empty;
            this.resolution = resolution ?? string.Empty;
            this.format = format ?? string.Empty;
            this.colorSpace = colorSpace ?? string.Empty;
            this.durationSeconds = durationSeconds;
            this.frameRate = frameRate;
            this.channels = channels;
            this.sampleRate = sampleRate;
            this.shaderName = shaderName ?? string.Empty;
            this.renderQueue = renderQueue;
            this.vertexCount = vertexCount;
            this.triangleCount = triangleCount;
            this.objectCount = objectCount;
            this.componentCount = componentCount;
            this.scriptClass = scriptClass ?? string.Empty;
            this.richMetadataLoaded = true;
        }

        internal void MarkRichMetadataLoaded()
        {
            this.richMetadataLoaded = true;
        }

        private void ClearRichMetadata()
        {
            this.labels = string.Empty;
            this.assetBundleName = string.Empty;
            this.resolution = string.Empty;
            this.format = string.Empty;
            this.colorSpace = string.Empty;
            this.durationSeconds = 0f;
            this.frameRate = 0f;
            this.channels = 0;
            this.sampleRate = 0;
            this.shaderName = string.Empty;
            this.renderQueue = 0;
            this.vertexCount = 0;
            this.triangleCount = 0;
            this.objectCount = 0;
            this.componentCount = 0;
            this.scriptClass = string.Empty;
            this.richMetadataLoaded = false;
        }
    }

    [Serializable]
    internal sealed class FavoriteEntry
    {
        [SerializeField] private string guid;
        [SerializeField] private int order;

        internal string Guid
        {
            get => this.guid;
            set => this.guid = value;
        }

        internal int Order
        {
            get => this.order;
            set => this.order = value;
        }

        internal FavoriteEntry()
        {
        }

        internal FavoriteEntry(string guid, int order)
        {
            this.guid = guid;
            this.order = order;
        }
    }

    [Serializable]
    internal sealed class FolderColorEntry
    {
        [SerializeField] private string guid;
        [SerializeField] private Color color = Color.white;

        internal string Guid
        {
            get => this.guid;
            set => this.guid = value;
        }

        internal Color Color
        {
            get => this.color;
            set => this.color = value;
        }

        internal FolderColorEntry()
        {
        }

        internal FolderColorEntry(string guid, Color color)
        {
            this.guid = guid;
            this.color = color;
        }
    }

    [Serializable]
    internal sealed class FolderCommentEntry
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
            set => this.title = value ?? string.Empty;
        }

        internal string Comment
        {
            get => this.comment;
            set => this.comment = value ?? string.Empty;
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

        internal bool HasContent =>
            !string.IsNullOrWhiteSpace(this.title) || !string.IsNullOrWhiteSpace(this.comment);

        internal string DisplayText
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(this.title))
                {
                    return this.title.Trim();
                }

                if (string.IsNullOrWhiteSpace(this.comment))
                {
                    return string.Empty;
                }

                var trimmed = this.comment.Trim();
                var lineBreak = trimmed.IndexOfAny(new[] { '\r', '\n' });
                return lineBreak < 0 ? trimmed : trimmed.Substring(0, lineBreak);
            }
        }

        internal string TooltipText
        {
            get
            {
                var displayTitle = string.IsNullOrWhiteSpace(this.title) ? string.Empty : this.title.Trim();
                var displayComment = string.IsNullOrWhiteSpace(this.comment) ? string.Empty : this.comment.Trim();

                if (string.IsNullOrEmpty(displayTitle))
                {
                    return displayComment;
                }

                return string.IsNullOrEmpty(displayComment)
                    ? displayTitle
                    : $"{displayTitle}\n{displayComment}";
            }
        }

        internal FolderCommentEntry()
        {
        }

        internal FolderCommentEntry(
            string guid,
            string title,
            string comment,
            Color? color = null,
            long createdTimeStamp = 0,
            long modifiedTimeStamp = 0)
        {
            this.guid = guid;
            this.title = title ?? string.Empty;
            this.comment = comment ?? string.Empty;
            this.titleColor = color ?? new Color(0.4f, 0.8f, 1f);

            var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            this.createdTimeStamp = createdTimeStamp > 0 ? createdTimeStamp : now;
            this.modifiedTimeStamp = modifiedTimeStamp > 0 ? modifiedTimeStamp : now;
        }

        internal void Update(string title, string comment, Color? color = null)
        {
            this.title = title ?? string.Empty;
            this.comment = comment ?? string.Empty;

            if (color.HasValue)
            {
                this.titleColor = color.Value;
            }

            this.modifiedTimeStamp = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        }
    }

    [Serializable]
    internal sealed class LocalStaticCollection
    {
        [SerializeField] private string id;
        [SerializeField] private string name;
        [SerializeField] private List<string> assetGuids = new();

        internal string Id => this.id;

        internal string Name
        {
            get => this.name;
            set => this.name = value;
        }

        internal List<string> AssetGuids => this.assetGuids;

        internal LocalStaticCollection()
        {
        }

        internal LocalStaticCollection(string id, string name)
        {
            this.id = id;
            this.name = name;
        }
    }

    [Serializable]
    internal sealed class ViewState
    {
        [SerializeField] private string currentFolderGuid;
        [SerializeField] private float thumbnailScale = 64f;
        [SerializeField] private int viewMode;
        [SerializeField] private List<string> activeTypeFilters = new();
        [SerializeField] private string searchText = string.Empty;
        [SerializeField] private float sourcesPanelWidth = 240f;
        [SerializeField] private List<string> expandedFolderGuids = new();
        [SerializeField] private List<string> backHistoryGuids = new();
        [SerializeField] private List<string> forwardHistoryGuids = new();
        [SerializeField] private int sortMode; // AssetSortMode
        [SerializeField] private int lastClickedInstanceID; // FR-1.10: active/anchor 永続化 (Domain Reload を跨いで復元)

        internal string CurrentFolderGuid
        {
            get => this.currentFolderGuid;
            set => this.currentFolderGuid = value;
        }

        internal float ThumbnailScale
        {
            get => this.thumbnailScale;
            set => this.thumbnailScale = value;
        }

        internal int ViewMode
        {
            get => this.viewMode;
            set => this.viewMode = value;
        }

        internal List<string> ActiveTypeFilters => this.activeTypeFilters;

        internal string SearchText
        {
            get => this.searchText;
            set => this.searchText = value ?? string.Empty;
        }

        internal float SourcesPanelWidth
        {
            get => this.sourcesPanelWidth;
            set => this.sourcesPanelWidth = value;
        }

        internal List<string> ExpandedFolderGuids => this.expandedFolderGuids;
        internal List<string> BackHistoryGuids => this.backHistoryGuids;
        internal List<string> ForwardHistoryGuids => this.forwardHistoryGuids;

        internal int SortMode
        {
            get => this.sortMode;
            set => this.sortMode = value;
        }

        /// <summary>
        /// 直近クリック行の InstanceID。Shift 範囲選択の anchor / Selection.activeInstanceID と
        /// 同期するためのソース・オブ・トゥルース。FR-1.10 に従い [SerializeField] で永続化し、
        /// Domain Reload を跨いで復元する。
        /// </summary>
        internal int LastClickedInstanceID
        {
            get => this.lastClickedInstanceID;
            set => this.lastClickedInstanceID = value;
        }

        internal ViewState Clone()
        {
            var clone = new ViewState
            {
                currentFolderGuid = this.currentFolderGuid,
                thumbnailScale = this.thumbnailScale,
                viewMode = this.viewMode,
                searchText = this.searchText,
                sourcesPanelWidth = this.sourcesPanelWidth,
                sortMode = this.sortMode,
                lastClickedInstanceID = this.lastClickedInstanceID,
            };
            clone.activeTypeFilters.AddRange(this.activeTypeFilters);
            clone.expandedFolderGuids.AddRange(this.expandedFolderGuids);
            clone.backHistoryGuids.AddRange(this.backHistoryGuids);
            clone.forwardHistoryGuids.AddRange(this.forwardHistoryGuids);
            return clone;
        }
    }
}
