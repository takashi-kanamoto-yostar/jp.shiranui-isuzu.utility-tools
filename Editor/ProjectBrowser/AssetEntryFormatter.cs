using System;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal static class AssetEntryFormatter
    {
        internal static string FormatSize(long bytes)
        {
            if (bytes < 0)
            {
                return string.Empty;
            }

            if (bytes < 1024)
            {
                return $"{bytes} B";
            }

            if (bytes < 1024 * 1024)
            {
                return $"{bytes / 1024.0:F1} KB";
            }

            if (bytes < 1024L * 1024 * 1024)
            {
                return $"{bytes / (1024.0 * 1024.0):F1} MB";
            }

            return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
        }

        internal static string FormatModified(long ticks)
        {
            return FormatTimestamp(ticks);
        }

        internal static string FormatCreated(long ticks)
        {
            return FormatTimestamp(ticks);
        }

        internal static string FormatDuration(float seconds)
        {
            if (seconds <= 0f)
            {
                return string.Empty;
            }

            var totalSeconds = (int)Math.Round(seconds);
            var minutes = totalSeconds / 60;
            var remainingSeconds = totalSeconds % 60;
            return $"{minutes}:{remainingSeconds:00}";
        }

        internal static string FormatSampleRate(int sampleRate)
        {
            return sampleRate <= 0 ? string.Empty : $"{sampleRate / 1000.0:F1} kHz";
        }

        internal static string FormatFrameRate(float frameRate)
        {
            return frameRate <= 0f ? string.Empty : $"{frameRate:F1}";
        }

        internal static string FormatPositiveInt(int value)
        {
            return value <= 0 ? string.Empty : value.ToString();
        }

        internal static string DirectoryPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return string.Empty;
            }

            var lastSlash = assetPath.LastIndexOf('/');
            return lastSlash < 0 ? string.Empty : assetPath.Substring(0, lastSlash);
        }

        private static string FormatTimestamp(long ticks)
        {
            if (ticks <= 0)
            {
                return string.Empty;
            }

            try
            {
                var utc = new DateTime(ticks, DateTimeKind.Utc);
                return utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            }
            catch
            {
                return string.Empty;
            }
        }

        internal static string ShortTypeName(string fullTypeName)
        {
            if (string.IsNullOrEmpty(fullTypeName))
            {
                return string.Empty;
            }

            var lastDot = fullTypeName.LastIndexOf('.');
            return lastDot < 0 ? fullTypeName : fullTypeName.Substring(lastDot + 1);
        }
    }
}
