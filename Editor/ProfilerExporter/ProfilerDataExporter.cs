using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace IsuzuUtilityTools.ProfilerExporter
{
    /// <summary>
    /// Export format options
    /// </summary>
    public enum ExportFormat
    {
        CSV,
        JSON
    }

    /// <summary>
    /// Export options
    /// </summary>
    public class ExportOptions
    {
        public bool IncludeHierarchy = true;
        public bool IncludeThreads = true;
    }

    /// <summary>
    /// Exports profiler data to CSV or JSON format
    /// </summary>
    internal sealed class ProfilerDataExporter
    {
        /// <summary>
        /// Exports frame data to CSV format
        /// </summary>
        public void ExportToCsv(List<FrameData> frames, string filePath, ExportOptions options)
        {
            var sb = new StringBuilder();

            // Write header
            sb.AppendLine("FrameIndex,FrameTimeMs,FrameStartTimeNs,ThreadName,ThreadGroup,MarkerName,MarkerTimeMs,MarkerDepth");

            // Write data rows
            foreach (var frame in frames)
            {
                foreach (var thread in frame.Threads)
                {
                    this.WriteMarkersToCSV(sb, frame, thread, thread.Markers, options.IncludeHierarchy);
                }
            }

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        private void WriteMarkersToCSV(StringBuilder sb, FrameData frame, ThreadData thread, List<MarkerData> markers, bool includeHierarchy)
        {
            foreach (var marker in markers)
            {
                // Escape CSV fields
                var threadName = this.EscapeCsvField(thread.Name);
                var threadGroup = this.EscapeCsvField(thread.GroupName);
                var markerName = this.EscapeCsvField(marker.Name);

                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0},{1:F4},{2},{3},{4},{5},{6:F4},{7}",
                    frame.Index,
                    frame.TimeMs,
                    frame.StartTimeNs,
                    threadName,
                    threadGroup,
                    markerName,
                    marker.TimeMs,
                    marker.Depth
                ));

                // Recursively write children if hierarchy is included
                if (includeHierarchy && marker.Children.Count > 0)
                {
                    this.WriteMarkersToCSV(sb, frame, thread, marker.Children, includeHierarchy);
                }
            }
        }

        private string EscapeCsvField(string field)
        {
            if (string.IsNullOrEmpty(field))
                return "";

            // If field contains comma, quote, or newline, wrap in quotes and escape quotes
            if (field.Contains(",") || field.Contains("\"") || field.Contains("\n"))
            {
                return "\"" + field.Replace("\"", "\"\"") + "\"";
            }

            return field;
        }

        /// <summary>
        /// Exports frame data to JSON format
        /// </summary>
        public void ExportToJson(List<FrameData> frames, string filePath, ExportOptions options)
        {
            var sb = new StringBuilder();

            sb.AppendLine("{");

            // Export info
            sb.AppendLine("  \"exportInfo\": {");
            sb.AppendLine($"    \"exportDate\": \"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\",");
            sb.AppendLine($"    \"frameCount\": {frames.Count},");
            sb.AppendLine($"    \"includeHierarchy\": {options.IncludeHierarchy.ToString().ToLower()},");
            sb.AppendLine($"    \"includeThreads\": {options.IncludeThreads.ToString().ToLower()}");
            sb.AppendLine("  },");

            // Frames array
            sb.AppendLine("  \"frames\": [");

            for (var i = 0; i < frames.Count; i++)
            {
                var frame = frames[i];
                var isLastFrame = i == frames.Count - 1;

                this.WriteFrameToJson(sb, frame, options, isLastFrame, "    ");
            }

            sb.AppendLine("  ]");
            sb.AppendLine("}");

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        private void WriteFrameToJson(StringBuilder sb, FrameData frame, ExportOptions options, bool isLast, string indent)
        {
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}  \"index\": {frame.Index},");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}  \"timeMs\": {1:F4},", indent, frame.TimeMs));
            sb.AppendLine($"{indent}  \"startTimeNs\": {frame.StartTimeNs},");

            // Threads array
            sb.AppendLine($"{indent}  \"threads\": [");

            for (var t = 0; t < frame.Threads.Count; t++)
            {
                var thread = frame.Threads[t];
                var isLastThread = t == frame.Threads.Count - 1;

                this.WriteThreadToJson(sb, thread, options, isLastThread, indent + "    ");
            }

            sb.AppendLine($"{indent}  ]");
            sb.AppendLine($"{indent}}}{(isLast ? "" : ",")}");
        }

        private void WriteThreadToJson(StringBuilder sb, ThreadData thread, ExportOptions options, bool isLast, string indent)
        {
            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}  \"name\": {this.EscapeJsonString(thread.Name)},");
            sb.AppendLine($"{indent}  \"groupName\": {this.EscapeJsonString(thread.GroupName)},");

            // Markers array
            sb.AppendLine($"{indent}  \"markers\": [");

            for (var m = 0; m < thread.Markers.Count; m++)
            {
                var marker = thread.Markers[m];
                var isLastMarker = m == thread.Markers.Count - 1;

                this.WriteMarkerToJson(sb, marker, options, isLastMarker, indent + "    ");
            }

            sb.AppendLine($"{indent}  ]");
            sb.AppendLine($"{indent}}}{(isLast ? "" : ",")}");
        }

        private void WriteMarkerToJson(StringBuilder sb, MarkerData marker, ExportOptions options, bool isLast, string indent)
        {
            var hasChildren = options.IncludeHierarchy && marker.Children.Count > 0;

            sb.AppendLine($"{indent}{{");
            sb.AppendLine($"{indent}  \"name\": {this.EscapeJsonString(marker.Name)},");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}  \"timeMs\": {1:F4},", indent, marker.TimeMs));

            if (hasChildren)
            {
                sb.AppendLine($"{indent}  \"depth\": {marker.Depth},");
                sb.AppendLine($"{indent}  \"children\": [");

                for (var c = 0; c < marker.Children.Count; c++)
                {
                    var child = marker.Children[c];
                    var isLastChild = c == marker.Children.Count - 1;

                    this.WriteMarkerToJson(sb, child, options, isLastChild, indent + "    ");
                }

                sb.AppendLine($"{indent}  ]");
            }
            else
            {
                sb.AppendLine($"{indent}  \"depth\": {marker.Depth}");
            }

            sb.AppendLine($"{indent}}}{(isLast ? "" : ",")}");
        }

        private string EscapeJsonString(string value)
        {
            if (value == null)
                return "null";

            var sb = new StringBuilder();
            sb.Append('"');

            foreach (var c in value)
            {
                switch (c)
                {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (c < ' ')
                        {
                            sb.Append($"\\u{(int)c:X4}");
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }

            sb.Append('"');
            return sb.ToString();
        }
    }
}
