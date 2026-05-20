namespace IsuzuUtilityTools.ProjectBrowser
{
    internal static class AssetColumns
    {
        internal const string Icon = "icon";
        internal const string Name = "name";
        internal const string Type = "type";
        internal const string Comment = "comment";
        internal const string FullType = "fullType";
        internal const string Size = "size";
        internal const string Modified = "modified";
        internal const string Created = "created";
        internal const string Directory = "directory";
        internal const string Path = "path";
        internal const string Extension = "ext";
        internal const string Labels = "labels";
        internal const string Bundle = "bundle";
        internal const string Resolution = "resolution";
        internal const string Format = "format";
        internal const string ColorSpace = "colorSpace";
        internal const string Duration = "duration";
        internal const string FrameRate = "frameRate";
        internal const string Channels = "channels";
        internal const string SampleRate = "sampleRate";
        internal const string Shader = "shader";
        internal const string RenderQueue = "renderQueue";
        internal const string Vertices = "vertices";
        internal const string Triangles = "triangles";
        internal const string Objects = "objects";
        internal const string Components = "components";
        internal const string ScriptClass = "scriptClass";
        internal const string Guid = "guid";

        internal static readonly string[] ListDefaults = { Icon, Name, Type, Size };
        internal static readonly string[] MultiColumnDefaults =
        {
            Icon,
            Name,
            Type,
            Comment,
            Extension,
            Resolution,
            Format,
            ColorSpace,
            Duration,
            FrameRate,
            Channels,
            SampleRate,
            Vertices,
            Triangles,
            Shader,
            RenderQueue,
            Objects,
            Components,
            ScriptClass,
            Size,
            Modified,
            Created,
            Labels,
            Bundle,
            Directory,
            Guid,
            Path,
            FullType,
        };
    }

    internal enum ProjectBrowserViewMode
    {
        Grid = 0,
        List = 1,
        MultiColumn = 2,
    }

    internal enum AssetSortMode
    {
        ExplorerFoldersFirst = 0,  // フォルダを先頭、その後ファイル名順 (Windows Explorer 風)
        NameAscending = 1,
        NameDescending = 2,
        TypeAscending = 3,
        SizeDescending = 4,
        ModifiedDescending = 5,
    }
}
