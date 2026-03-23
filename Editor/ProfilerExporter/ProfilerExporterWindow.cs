using System;
using System.Collections.Generic;

using UnityEditor;
using UnityEngine;

namespace IsuzuUtilityTools.ProfilerExporter
{
    /// <summary>
    /// Export range options
    /// </summary>
    internal enum ExportRange
    {
        AllFrames,
        CustomRange
    }

    /// <summary>
    /// EditorWindow for exporting Unity Profiler data to CSV/JSON
    /// </summary>
    internal sealed class ProfilerExporterWindow : EditorWindow
    {
        // Components
        private readonly ProfilerDataCollector collector = new();
        private readonly ProfilerDataExporter exporter = new();

        // UI state
        private ExportFormat exportFormat = ExportFormat.CSV;
        private ExportRange exportRange = ExportRange.AllFrames;
        private int customStartFrame;
        private int customEndFrame;
        private bool includeHierarchy = true;
        private bool includeThreads = true;

        // Cached frame range
        private int cachedFirstFrame;
        private int cachedLastFrame;
        private int cachedFrameCount;

        [MenuItem("IsuzuUtilityTools/Export Profiler Data", priority = 25)]
        public static void ShowWindow()
        {
            var window = GetWindow<ProfilerExporterWindow>("Profiler Data Exporter");
            window.minSize = new Vector2(400, 300);
        }

        private void OnEnable()
        {
            this.RefreshFrameRange();
        }

        private void OnFocus()
        {
            this.RefreshFrameRange();
        }

        private void RefreshFrameRange()
        {
            var (first, last) = this.collector.GetFrameRange();
            this.cachedFirstFrame = first;
            this.cachedLastFrame = last;
            this.cachedFrameCount = this.collector.GetFrameCount();

            // Initialize custom range to full range
            if (this.customStartFrame == 0 && this.customEndFrame == 0 && this.cachedFrameCount > 0)
            {
                this.customStartFrame = first;
                this.customEndFrame = last;
            }
        }

        private void OnGUI()
        {
            this.DrawHeader();
            EditorGUILayout.Space(10);

            this.DrawFormatSelection();
            EditorGUILayout.Space(10);

            this.DrawRangeSelection();
            EditorGUILayout.Space(10);

            this.DrawOptions();
            EditorGUILayout.Space(10);

            this.DrawStatus();
            EditorGUILayout.Space(10);

            this.DrawExportButton();
        }

        private void DrawHeader()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Profiler Data Exporter", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Export Unity Profiler data to CSV or JSON format", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndVertical();
        }

        private void DrawFormatSelection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Export Format", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Toggle(this.exportFormat == ExportFormat.CSV, "CSV", EditorStyles.miniButtonLeft))
            {
                this.exportFormat = ExportFormat.CSV;
            }

            if (GUILayout.Toggle(this.exportFormat == ExportFormat.JSON, "JSON", EditorStyles.miniButtonRight))
            {
                this.exportFormat = ExportFormat.JSON;
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private void DrawRangeSelection()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Export Range", EditorStyles.boldLabel);

            // All frames option
            var allFramesLabel = this.cachedFrameCount > 0
                ? $"All Frames ({this.cachedFirstFrame} - {this.cachedLastFrame})"
                : "All Frames";

            var newExportRangeAll = EditorGUILayout.Toggle(allFramesLabel, this.exportRange == ExportRange.AllFrames);
            if (newExportRangeAll && this.exportRange != ExportRange.AllFrames)
            {
                this.exportRange = ExportRange.AllFrames;
            }

            // Custom range option
            EditorGUILayout.BeginHorizontal();

            var newExportRangeCustom = EditorGUILayout.Toggle("Custom Range", this.exportRange == ExportRange.CustomRange);
            if (newExportRangeCustom && this.exportRange != ExportRange.CustomRange)
            {
                this.exportRange = ExportRange.CustomRange;
            }

            using (new EditorGUI.DisabledScope(this.exportRange != ExportRange.CustomRange))
            {
                EditorGUILayout.LabelField("Start:", GUILayout.Width(40));
                this.customStartFrame = EditorGUILayout.IntField(this.customStartFrame, GUILayout.Width(60));

                EditorGUILayout.LabelField("End:", GUILayout.Width(30));
                this.customEndFrame = EditorGUILayout.IntField(this.customEndFrame, GUILayout.Width(60));
            }

            EditorGUILayout.EndHorizontal();

            // Clamp custom range
            if (this.cachedFrameCount > 0)
            {
                this.customStartFrame = Mathf.Clamp(this.customStartFrame, this.cachedFirstFrame, this.cachedLastFrame);
                this.customEndFrame = Mathf.Clamp(this.customEndFrame, this.customStartFrame, this.cachedLastFrame);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawOptions()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Options", EditorStyles.boldLabel);

            this.includeHierarchy = EditorGUILayout.Toggle("Include Marker Hierarchy", this.includeHierarchy);
            this.includeThreads = EditorGUILayout.Toggle("Include Thread Information", this.includeThreads);

            EditorGUILayout.EndVertical();
        }

        private void DrawStatus()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            if (this.collector.HasData)
            {
                EditorGUILayout.LabelField($"Status: {this.cachedFrameCount} frames available");

                var (startFrame, endFrame) = this.GetExportRange();
                var exportFrameCount = endFrame - startFrame + 1;
                EditorGUILayout.LabelField($"Will export: {exportFrameCount} frames", EditorStyles.miniLabel);
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "No Profiler data available.\n\n" +
                    "To record profiler data:\n" +
                    "1. Open Window > Analysis > Profiler\n" +
                    "2. Play your scene\n" +
                    "3. Stop playback to capture the data",
                    MessageType.Warning);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawExportButton()
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            using (new EditorGUI.DisabledScope(!this.collector.HasData))
            {
                if (GUILayout.Button("Export...", GUILayout.Width(150), GUILayout.Height(30)))
                {
                    this.Export();
                }
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            // Refresh button
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Refresh", GUILayout.Width(80)))
            {
                this.RefreshFrameRange();
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private (int start, int end) GetExportRange()
        {
            if (this.exportRange == ExportRange.AllFrames)
            {
                return (this.cachedFirstFrame, this.cachedLastFrame);
            }
            else
            {
                return (this.customStartFrame, this.customEndFrame);
            }
        }

        private void Export()
        {
            var extension = this.exportFormat == ExportFormat.CSV ? "csv" : "json";
            var defaultName = $"profiler_data_{DateTime.Now:yyyyMMdd_HHmmss}";

            var filePath = EditorUtility.SaveFilePanel(
                "Export Profiler Data",
                "",
                defaultName,
                extension);

            if (string.IsNullOrEmpty(filePath))
                return;

            try
            {
                var (startFrame, endFrame) = this.GetExportRange();
                var totalFrames = endFrame - startFrame + 1;

                // Collect data with progress bar
                var frames = new List<FrameData>();

                EditorUtility.DisplayProgressBar("Exporting Profiler Data", "Collecting frame data...", 0f);

                frames = this.collector.CollectFrames(
                    startFrame,
                    endFrame,
                    this.includeHierarchy,
                    this.includeThreads,
                    progress => EditorUtility.DisplayProgressBar(
                        "Exporting Profiler Data",
                        $"Collecting frame {(int)(progress * totalFrames)} / {totalFrames}",
                        progress * 0.8f)); // 80% for collection

                // Export data
                EditorUtility.DisplayProgressBar("Exporting Profiler Data", "Writing file...", 0.9f);

                var options = new ExportOptions
                {
                    IncludeHierarchy = this.includeHierarchy,
                    IncludeThreads = this.includeThreads
                };

                if (this.exportFormat == ExportFormat.CSV)
                {
                    this.exporter.ExportToCsv(frames, filePath, options);
                }
                else
                {
                    this.exporter.ExportToJson(frames, filePath, options);
                }

                EditorUtility.DisplayProgressBar("Exporting Profiler Data", "Complete!", 1f);

                // Show success dialog
                EditorUtility.DisplayDialog(
                    "Export Complete",
                    $"Exported {frames.Count} frames to:\n{filePath}",
                    "OK");

                // Reveal in file explorer
                EditorUtility.RevealInFinder(filePath);
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog(
                    "Export Failed",
                    $"Failed to export profiler data:\n\n{e.Message}",
                    "OK");

                Debug.LogException(e);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }
    }
}
