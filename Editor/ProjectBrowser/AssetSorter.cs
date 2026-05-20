using System.Collections.Generic;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal static class AssetSorter
    {
        internal static void Sort(List<AssetEntry> entries, AssetSortMode mode)
        {
            if (entries == null || entries.Count <= 1)
            {
                return;
            }

            switch (mode)
            {
                case AssetSortMode.ExplorerFoldersFirst:
                    entries.Sort(CompareExplorerStyle);
                    break;
                case AssetSortMode.NameAscending:
                    entries.Sort((a, b) => CompareName(a, b, ascending: true));
                    break;
                case AssetSortMode.NameDescending:
                    entries.Sort((a, b) => CompareName(a, b, ascending: false));
                    break;
                case AssetSortMode.TypeAscending:
                    entries.Sort(CompareType);
                    break;
                case AssetSortMode.SizeDescending:
                    entries.Sort(CompareSizeDescending);
                    break;
                case AssetSortMode.ModifiedDescending:
                    entries.Sort(CompareModifiedDescending);
                    break;
            }
        }

        internal static string GetDisplayName(AssetSortMode mode)
        {
            switch (mode)
            {
                case AssetSortMode.ExplorerFoldersFirst: return "Folders First (Explorer)";
                case AssetSortMode.NameAscending: return "Name (A → Z)";
                case AssetSortMode.NameDescending: return "Name (Z → A)";
                case AssetSortMode.TypeAscending: return "Type";
                case AssetSortMode.SizeDescending: return "Size (Largest)";
                case AssetSortMode.ModifiedDescending: return "Modified (Newest)";
                default: return mode.ToString();
            }
        }

        private static int CompareExplorerStyle(AssetEntry a, AssetEntry b)
        {
            // フォルダを先頭にし、その中で名前順
            if (a.IsFolder != b.IsFolder)
            {
                return a.IsFolder ? -1 : 1;
            }

            return CompareNamesInvariant(a.Name, b.Name);
        }

        private static int CompareName(AssetEntry a, AssetEntry b, bool ascending)
        {
            var result = CompareNamesInvariant(a.Name, b.Name);
            return ascending ? result : -result;
        }

        private static int CompareType(AssetEntry a, AssetEntry b)
        {
            // フォルダ先頭、その後タイプ名で昇順、同タイプは名前順
            if (a.IsFolder != b.IsFolder)
            {
                return a.IsFolder ? -1 : 1;
            }

            var typeCompare = string.Compare(a.TypeName ?? string.Empty, b.TypeName ?? string.Empty, System.StringComparison.OrdinalIgnoreCase);
            if (typeCompare != 0)
            {
                return typeCompare;
            }

            return CompareNamesInvariant(a.Name, b.Name);
        }

        private static int CompareSizeDescending(AssetEntry a, AssetEntry b)
        {
            // フォルダは後ろに (サイズが 0 のため)
            if (a.IsFolder != b.IsFolder)
            {
                return a.IsFolder ? 1 : -1;
            }

            var sizeCompare = b.Size.CompareTo(a.Size);
            if (sizeCompare != 0)
            {
                return sizeCompare;
            }

            return CompareNamesInvariant(a.Name, b.Name);
        }

        private static int CompareModifiedDescending(AssetEntry a, AssetEntry b)
        {
            var modCompare = b.LastModifiedTicks.CompareTo(a.LastModifiedTicks);
            if (modCompare != 0)
            {
                return modCompare;
            }

            return CompareNamesInvariant(a.Name, b.Name);
        }

        private static int CompareNamesInvariant(string a, string b)
        {
            return string.Compare(a ?? string.Empty, b ?? string.Empty, System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
