using System;
using System.Collections.Generic;

using UnityEditor.Profiling;
using UnityEditorInternal;

namespace IsuzuUtilityTools.ProfilerExporter
{
    /// <summary>
    /// Data model for a single profiler marker
    /// </summary>
    [Serializable]
    public class MarkerData
    {
        public string Name;
        public double TimeMs;
        public int Depth;
        public List<MarkerData> Children = new();
    }

    /// <summary>
    /// Data model for a thread's profiler data
    /// </summary>
    [Serializable]
    public class ThreadData
    {
        public string Name;
        public string GroupName;
        public List<MarkerData> Markers = new();
    }

    /// <summary>
    /// Data model for a single frame's profiler data
    /// </summary>
    [Serializable]
    public class FrameData
    {
        public int Index;
        public double TimeMs;
        public ulong StartTimeNs;
        public List<ThreadData> Threads = new();
    }

    /// <summary>
    /// Collects profiler data from Unity's Profiler API
    /// </summary>
    internal sealed class ProfilerDataCollector
    {
        /// <summary>
        /// Checks if profiler data is available
        /// </summary>
        public bool HasData => ProfilerDriver.firstFrameIndex != -1 && ProfilerDriver.lastFrameIndex >= ProfilerDriver.firstFrameIndex;

        /// <summary>
        /// Gets the available frame range (first, last)
        /// </summary>
        public (int first, int last) GetFrameRange()
        {
            if (!this.HasData)
                return (-1, -1);

            return (ProfilerDriver.firstFrameIndex, ProfilerDriver.lastFrameIndex);
        }

        /// <summary>
        /// Gets the number of available frames
        /// </summary>
        public int GetFrameCount()
        {
            if (!this.HasData)
                return 0;

            return ProfilerDriver.lastFrameIndex - ProfilerDriver.firstFrameIndex + 1;
        }

        /// <summary>
        /// Collects frame data for the specified range
        /// </summary>
        /// <param name="startFrame">Start frame index</param>
        /// <param name="endFrame">End frame index</param>
        /// <param name="includeHierarchy">Whether to build marker hierarchy</param>
        /// <param name="includeThreads">Whether to include thread information</param>
        /// <param name="progressCallback">Progress callback (0.0 - 1.0)</param>
        /// <returns>List of collected frame data</returns>
        public List<FrameData> CollectFrames(
            int startFrame,
            int endFrame,
            bool includeHierarchy,
            bool includeThreads,
            Action<float> progressCallback = null)
        {
            var frames = new List<FrameData>();
            var totalFrames = endFrame - startFrame + 1;

            for (var frameIndex = startFrame; frameIndex <= endFrame; frameIndex++)
            {
                var progress = (float)(frameIndex - startFrame) / totalFrames;
                progressCallback?.Invoke(progress);

                var frameData = this.CollectSingleFrame(frameIndex, includeHierarchy, includeThreads);
                if (frameData != null)
                {
                    frames.Add(frameData);
                }
            }

            return frames;
        }

        private FrameData CollectSingleFrame(int frameIndex, bool includeHierarchy, bool includeThreads)
        {
            var frameData = new FrameData
            {
                Index = frameIndex
            };

            // Iterate threads until we find an invalid one
            // Unity doesn't always expose thread count directly, so we iterate until invalid
            const int maxThreads = 256; // Reasonable upper bound
            var foundValidThread = false;

            for (var threadIndex = 0; threadIndex < maxThreads; threadIndex++)
            {
                using var frameDataView = ProfilerDriver.GetRawFrameDataView(frameIndex, threadIndex);
                if (!frameDataView.valid)
                {
                    // If we haven't found any valid threads yet, continue searching
                    // Otherwise, we've likely reached the end
                    if (foundValidThread)
                        break;
                    continue;
                }

                foundValidThread = true;

                // Get frame timing from the main thread (thread index 0)
                if (threadIndex == 0)
                {
                    frameData.TimeMs = frameDataView.frameTimeMs;
                    frameData.StartTimeNs = frameDataView.frameStartTimeNs;
                }

                if (!includeThreads && threadIndex > 0)
                    continue;

                var threadData = new ThreadData
                {
                    Name = frameDataView.threadName,
                    GroupName = frameDataView.threadGroupName
                };

                // Collect markers
                this.CollectMarkersFromView(frameDataView, threadData, includeHierarchy);

                if (threadData.Markers.Count > 0)
                {
                    frameData.Threads.Add(threadData);
                }
            }

            return foundValidThread ? frameData : null;
        }

        private void CollectMarkersFromView(RawFrameDataView frameDataView, ThreadData threadData, bool includeHierarchy)
        {
            var sampleCount = frameDataView.sampleCount;
            if (sampleCount <= 0)
                return;

            if (includeHierarchy)
            {
                // Build hierarchical structure
                this.CollectMarkersHierarchical(frameDataView, threadData);
            }
            else
            {
                // Flat list
                this.CollectMarkersFlat(frameDataView, threadData);
            }
        }

        private void CollectMarkersFlat(RawFrameDataView frameDataView, ThreadData threadData)
        {
            for (var i = 0; i < frameDataView.sampleCount; i++)
            {
                var marker = new MarkerData
                {
                    Name = frameDataView.GetSampleName(i),
                    TimeMs = frameDataView.GetSampleTimeMs(i),
                    Depth = frameDataView.GetSampleChildrenCount(i) > 0 ? 0 : 1 // Simplified depth
                };

                threadData.Markers.Add(marker);
            }
        }

        private void CollectMarkersHierarchical(RawFrameDataView frameDataView, ThreadData threadData)
        {
            // RawFrameDataView stores samples in depth-first order
            // Each sample's GetSampleChildrenCount tells us how many children follow
            // We use a stack to track remaining children for each parent level

            var sampleCount = frameDataView.sampleCount;
            if (sampleCount <= 0)
                return;

            // Stack of (marker, remainingChildren)
            var parentStack = new Stack<(MarkerData marker, int remaining)>();
            var currentDepth = 0;

            for (var i = 0; i < sampleCount; i++)
            {
                // Pop completed parents from stack
                while (parentStack.Count > 0 && parentStack.Peek().remaining <= 0)
                {
                    parentStack.Pop();
                    currentDepth--;
                }

                var marker = new MarkerData
                {
                    Name = frameDataView.GetSampleName(i),
                    TimeMs = frameDataView.GetSampleTimeMs(i),
                    Depth = currentDepth
                };

                var childCount = frameDataView.GetSampleChildrenCount(i);

                // Add to parent or root
                if (parentStack.Count > 0)
                {
                    var parent = parentStack.Pop();
                    parent.marker.Children.Add(marker);
                    parentStack.Push((parent.marker, parent.remaining - 1));
                }
                else
                {
                    threadData.Markers.Add(marker);
                }

                // If this marker has children, push it to the stack
                if (childCount > 0)
                {
                    parentStack.Push((marker, childCount));
                    currentDepth++;
                }
            }
        }
    }
}
