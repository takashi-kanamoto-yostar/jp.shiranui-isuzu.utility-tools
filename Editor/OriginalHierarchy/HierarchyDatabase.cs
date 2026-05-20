using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Owns the in-memory representation of the hierarchy for the currently active
    /// <see cref="UnityEditor.SceneManagement.Stage"/>. Listens to
    /// <see cref="EditorApplication.hierarchyChanged"/> and rebuilds the tree on a
    /// short debounce so consumers see at most one refresh per editor tick.
    /// </summary>
    internal sealed class HierarchyDatabase
    {
        private const double DebounceSeconds = 0.05;

        private static readonly Type VolumeComponentType =
            Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime");

        private readonly HierarchyStageBridge stageBridge;
        private readonly List<HierarchyNode> rootNodes = new();
        private readonly Dictionary<int, HierarchyNode> instanceIdToNode = new();
        private readonly List<int> visibleOrder = new(256);

        private bool refreshScheduled;
        private bool initialized;
        private double scheduledRefreshTime;

        /// <summary>One root node per scene in the active Stage.</summary>
        public IReadOnlyList<HierarchyNode> RootNodes => this.rootNodes;

        /// <summary>
        /// Visible-order instance ids (depth-first pre-order, scene roots first).
        /// Rebuilt on every <see cref="Refresh"/>; consumers may rebuild a
        /// filtered/collapsed order on their side.
        /// </summary>
        public IReadOnlyList<int> AllInstanceIds => this.visibleOrder;

        /// <summary>Fires once per refresh, on the editor's update tick.</summary>
        public event Action Changed;

        public HierarchyDatabase(HierarchyStageBridge stageBridge)
        {
            this.stageBridge = stageBridge ?? throw new ArgumentNullException(nameof(stageBridge));
        }

        /// <summary>Subscribes to editor events. Idempotent.</summary>
        public void Initialize()
        {
            if (this.initialized)
            {
                return;
            }

            EditorApplication.hierarchyChanged += this.ScheduleRefresh;
            Undo.undoRedoPerformed += this.ScheduleRefresh;
            this.stageBridge.StageChanged += this.ScheduleRefresh;

            this.initialized = true;
            this.Refresh();
        }

        /// <summary>Symmetric counterpart of <see cref="Initialize"/>.</summary>
        public void Dispose()
        {
            if (!this.initialized)
            {
                return;
            }

            EditorApplication.hierarchyChanged -= this.ScheduleRefresh;
            Undo.undoRedoPerformed -= this.ScheduleRefresh;
            this.stageBridge.StageChanged -= this.ScheduleRefresh;

            if (this.refreshScheduled)
            {
                EditorApplication.update -= this.TickScheduledRefresh;
                this.refreshScheduled = false;
            }

            this.initialized = false;
        }

        /// <summary>Eagerly rebuilds the tree and fires <see cref="Changed"/>.</summary>
        public void Refresh()
        {
            this.rootNodes.Clear();
            this.instanceIdToNode.Clear();
            this.visibleOrder.Clear();

            foreach (var scene in this.stageBridge.EnumerateScenes())
            {
                var sceneNode = this.BuildSceneNode(scene);
                this.rootNodes.Add(sceneNode);
            }

            this.Changed?.Invoke();
        }

        /// <summary>Returns the node for <paramref name="instanceId"/> or null.</summary>
        public HierarchyNode FindByInstanceId(int instanceId)
            => this.instanceIdToNode.TryGetValue(instanceId, out var node) ? node : null;

        /// <summary>
        /// Returns the asset GUID (saved scenes) or a session-stable handle id
        /// (unsaved scenes). Useful for persisting virtual folder ownership.
        /// </summary>
        public static string GetSceneId(Scene scene)
        {
            if (!scene.IsValid())
            {
                return string.Empty;
            }
            if (!string.IsNullOrEmpty(scene.path))
            {
                var guid = AssetDatabase.AssetPathToGUID(scene.path);
                if (!string.IsNullOrEmpty(guid))
                {
                    return guid;
                }
            }
            return $"scene:{scene.handle}";
        }

        private void ScheduleRefresh()
        {
            this.scheduledRefreshTime = EditorApplication.timeSinceStartup + DebounceSeconds;
            if (this.refreshScheduled)
            {
                return;
            }
            this.refreshScheduled = true;
            EditorApplication.update += this.TickScheduledRefresh;
        }

        private void TickScheduledRefresh()
        {
            if (EditorApplication.timeSinceStartup < this.scheduledRefreshTime)
            {
                return;
            }
            EditorApplication.update -= this.TickScheduledRefresh;
            this.refreshScheduled = false;
            if (!this.initialized)
            {
                return;
            }
            this.Refresh();
        }

        private HierarchyNode BuildSceneNode(Scene scene)
        {
            var sceneId = GetSceneId(scene);
            var sceneNode = new HierarchyNode
            {
                Kind = NodeKind.Scene,
                Id = string.IsNullOrEmpty(sceneId) ? $"scene:{scene.handle}" : sceneId,
                Name = GetSceneDisplayName(scene),
                Scene = scene,
                TypeDisplayName = scene.IsValid() && !scene.isLoaded ? "Unloaded Scene" : "World",
                TypeSearchText = "Scene World",
                Accent = HierarchyNodeAccent.Scene,
            };
            this.visibleOrder.Add(scene.handle);

            if (!scene.isLoaded)
            {
                return sceneNode;
            }

            GameObject[] roots;
            try
            {
                roots = scene.GetRootGameObjects();
            }
            catch (ArgumentException)
            {
                return sceneNode;
            }

            foreach (var root in roots)
            {
                if (root == null)
                {
                    continue;
                }
                var node = this.BuildGameObjectNode(root.transform, sceneNode);
                sceneNode.Children.Add(node);
            }
            return sceneNode;
        }

        private HierarchyNode BuildGameObjectNode(Transform transform, HierarchyNode parent)
        {
            var go = transform.gameObject;
            var isHeader = HierarchyHeaderUtility.IsHeaderName(go.name);
            var node = new HierarchyNode
            {
                Kind = isHeader ? NodeKind.Header : NodeKind.GameObject,
                Id = $"go:{go.GetInstanceID()}",
                Name = isHeader ? HierarchyHeaderUtility.GetDisplayName(go.name) : go.name,
                GameObject = go,
                Parent = parent,
                TypeDisplayName = isHeader ? "Header" : "GameObject",
                TagDisplayName = isHeader ? string.Empty : go.tag,
                LayerDisplayName = isHeader ? string.Empty : LayerMask.LayerToName(go.layer),
                TypeSearchText = isHeader ? "Header GameObject" : "GameObject",
                Accent = isHeader ? HierarchyNodeAccent.Folder : HierarchyNodeAccent.Default,
            };
            PopulateGameObjectMetadata(node, go, isHeader);

            this.instanceIdToNode[go.GetInstanceID()] = node;
            this.visibleOrder.Add(go.GetInstanceID());

            var childCount = transform.childCount;
            for (var i = 0; i < childCount; i++)
            {
                var child = transform.GetChild(i);
                if (child == null)
                {
                    continue;
                }
                var childNode = this.BuildGameObjectNode(child, node);
                node.Children.Add(childNode);
            }
            return node;
        }

        // Reflection cache for Scene.loadingState (internal, see
        // UnitySource/Runtime/Export/SceneManager/Scene.cs:24).
        // Values: NotLoaded=0, Loading=1, Loaded=2, Unloading=3.
        private static System.Reflection.PropertyInfo sceneLoadingStateProperty;
        private static bool sceneLoadingStateInitialized;

        private static int GetSceneLoadingStateRef(Scene scene)
        {
            if (!sceneLoadingStateInitialized)
            {
                sceneLoadingStateInitialized = true;
                try
                {
                    sceneLoadingStateProperty = typeof(Scene).GetProperty(
                        "loadingState",
                        System.Reflection.BindingFlags.Instance
                        | System.Reflection.BindingFlags.NonPublic);
                }
                catch
                {
                    sceneLoadingStateProperty = null;
                }
            }
            if (sceneLoadingStateProperty == null)
            {
                // Fallback: only distinguish loaded vs not-loaded via the
                // public isLoaded flag — loading / unloading are transient
                // anyway and harmless to mislabel for one frame.
                return scene.isLoaded ? 2 : 0;
            }
            try
            {
                var value = sceneLoadingStateProperty.GetValue(scene, null);
                return value is int i ? i : (int)value;
            }
            catch
            {
                return scene.isLoaded ? 2 : 0;
            }
        }

        // Mirrors GameObjectTreeViewGUI.OnContentGUI (UnitySource line 695-709):
        // "*" suffix when the scene is dirty, then a loadingState marker so
        // the user can tell at a glance which scenes are loaded.
        private static string GetSceneDisplayName(Scene scene)
        {
            string baseName;
            if (!string.IsNullOrEmpty(scene.name))
            {
                baseName = scene.name;
            }
            else if (!string.IsNullOrEmpty(scene.path))
            {
                baseName = Path.GetFileNameWithoutExtension(scene.path);
            }
            else
            {
                baseName = "Untitled";
            }

            var label = baseName;
            if (scene.IsValid())
            {
                if (scene.isDirty)
                {
                    label += "*";
                }
                switch (GetSceneLoadingStateRef(scene))
                {
                    case 0: // NotLoaded
                        label += " (not loaded)";
                        break;
                    case 1: // Loading
                        label += " (is loading)";
                        break;
                    case 3: // Unloading
                        label += " (is unloading)";
                        break;
                }
            }
            return label;
        }

        private static void PopulateGameObjectMetadata(HierarchyNode node, GameObject go, bool isHeader)
        {
            if (node == null || go == null)
            {
                return;
            }
            var components = go.GetComponents<Component>();
            var searchText = new StringBuilder(node.TypeSearchText ?? string.Empty);
            var primaryTypeName = isHeader ? "Header" : "GameObject";
            var foundPrimary = false;
            var hasLight = false;
            var hasCamera = false;
            var hasRenderer = false;
            var hasVolume = false;

            foreach (var component in components)
            {
                if (component == null)
                {
                    continue;
                }
                var type = component.GetType();
                searchText.Append(' ');
                searchText.Append(type.Name);
                if (!string.IsNullOrEmpty(type.FullName))
                {
                    searchText.Append(' ');
                    searchText.Append(type.FullName);
                }
                if (!foundPrimary && component is not Transform)
                {
                    primaryTypeName = type.Name;
                    foundPrimary = true;
                }
                hasLight |= component is Light;
                hasCamera |= component is Camera;
                hasRenderer |= component is Renderer;
                hasVolume |= VolumeComponentType != null && VolumeComponentType.IsInstanceOfType(component);
            }

            node.TypeDisplayName = isHeader ? "Header" : primaryTypeName;
            node.TypeSearchText = searchText.ToString();

            if (isHeader)
            {
                node.Accent = HierarchyNodeAccent.Folder;
                return;
            }
            if (hasLight)
            {
                node.Accent = HierarchyNodeAccent.Light;
            }
            else if (hasCamera)
            {
                node.Accent = HierarchyNodeAccent.Camera;
            }
            else if (hasRenderer)
            {
                node.Accent = HierarchyNodeAccent.Mesh;
            }
            else if (hasVolume)
            {
                node.Accent = HierarchyNodeAccent.Volume;
            }
            else
            {
                node.Accent = HierarchyNodeAccent.Default;
            }
        }
    }
}
