using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Wraps <see cref="SceneVisibilityManager"/> with folder/scene propagation for the
    /// Original Hierarchy window. The window owns one instance and disposes it on close.
    /// </summary>
    internal sealed class HierarchyVisibilityController
    {
        private readonly List<GameObject> scratchGameObjects = new();

        private bool initialized;
        private bool suppressEvent;

        /// <summary>
        /// Fired after a toggle completes or when Unity raises a visibility change.
        /// Coalesced so a single propagated toggle fires exactly once.
        /// </summary>
        internal event Action VisibilityChanged;

        /// <summary>
        /// Subscribes to <see cref="SceneVisibilityManager"/> events. Safe to call multiple times.
        /// </summary>
        internal void Initialize()
        {
            if (this.initialized)
            {
                return;
            }

            SceneVisibilityManager.visibilityChanged += this.OnVisibilityChanged;
            SceneVisibilityManager.pickingChanged += this.OnVisibilityChanged;

            this.initialized = true;
        }

        /// <summary>
        /// Unsubscribes from <see cref="SceneVisibilityManager"/> events.
        /// </summary>
        internal void Dispose()
        {
            if (!this.initialized)
            {
                return;
            }

            SceneVisibilityManager.visibilityChanged -= this.OnVisibilityChanged;
            SceneVisibilityManager.pickingChanged -= this.OnVisibilityChanged;

            this.initialized = false;
        }

        /// <summary>
        /// Toggles visibility on the node. GameObject nodes toggle directly; Folder/Scene nodes
        /// propagate to every descendant GameObject. When descendants disagree, the controller
        /// hides everything (more restrictive direction).
        /// </summary>
        internal void ToggleVisibility(HierarchyNode node)
        {
            if (node == null)
            {
                return;
            }

            var manager = SceneVisibilityManager.instance;

            if (manager == null)
            {
                return;
            }

            if (node.Kind == NodeKind.GameObject)
            {
                var go = node.GameObject;

                if (go == null)
                {
                    return;
                }

                if (manager.IsHidden(go, false))
                {
                    this.RunSuppressed(() => manager.Show(go, false));
                }
                else
                {
                    this.RunSuppressed(() => manager.Hide(go, false));
                }

                this.RaiseVisibilityChanged();
                return;
            }

            // Folder / Scene: 配下のGameObjectを一括処理
            this.scratchGameObjects.Clear();
            CollectDescendantGameObjects(node, this.scratchGameObjects);

            if (this.scratchGameObjects.Count == 0)
            {
                return;
            }

            var allHidden = AllHidden(manager, this.scratchGameObjects);

            this.RunSuppressed(() =>
            {
                foreach (var go in this.scratchGameObjects)
                {
                    if (go == null)
                    {
                        continue;
                    }

                    if (allHidden)
                    {
                        // 全て隠れている → 全て表示
                        manager.Show(go, false);
                    }
                    else
                    {
                        // 混在 or 全て表示 → Hide側に揃える
                        manager.Hide(go, false);
                    }
                }
            });

            this.scratchGameObjects.Clear();
            this.RaiseVisibilityChanged();
        }

        /// <summary>
        /// Toggles picking-disabled (lock) state on the node. GameObject nodes toggle directly;
        /// Folder/Scene nodes propagate to every descendant GameObject. Mixed descendants are
        /// locked (more restrictive direction).
        /// </summary>
        internal void ToggleLock(HierarchyNode node)
        {
            if (node == null)
            {
                return;
            }

            var manager = SceneVisibilityManager.instance;

            if (manager == null)
            {
                return;
            }

            if (node.Kind == NodeKind.GameObject)
            {
                var go = node.GameObject;

                if (go == null)
                {
                    return;
                }

                if (manager.IsPickingDisabled(go, false))
                {
                    this.RunSuppressed(() => manager.EnablePicking(go, false));
                }
                else
                {
                    this.RunSuppressed(() => manager.DisablePicking(go, false));
                }

                this.RaiseVisibilityChanged();
                return;
            }

            this.scratchGameObjects.Clear();
            CollectDescendantGameObjects(node, this.scratchGameObjects);

            if (this.scratchGameObjects.Count == 0)
            {
                return;
            }

            var allLocked = AllLocked(manager, this.scratchGameObjects);

            this.RunSuppressed(() =>
            {
                foreach (var go in this.scratchGameObjects)
                {
                    if (go == null)
                    {
                        continue;
                    }

                    if (allLocked)
                    {
                        manager.EnablePicking(go, false);
                    }
                    else
                    {
                        manager.DisablePicking(go, false);
                    }
                }
            });

            this.scratchGameObjects.Clear();
            this.RaiseVisibilityChanged();
        }

        /// <summary>
        /// Returns true when the node is hidden in the Scene View. Folder/Scene nodes report
        /// true only when every descendant GameObject is hidden.
        /// </summary>
        internal bool IsHidden(HierarchyNode node)
        {
            if (node == null)
            {
                return false;
            }

            var manager = SceneVisibilityManager.instance;

            if (manager == null)
            {
                return false;
            }

            if (node.Kind == NodeKind.GameObject)
            {
                var go = node.GameObject;
                return go != null && manager.IsHidden(go, false);
            }

            this.scratchGameObjects.Clear();
            CollectDescendantGameObjects(node, this.scratchGameObjects);

            var result = this.scratchGameObjects.Count > 0
                && AllHidden(manager, this.scratchGameObjects);

            this.scratchGameObjects.Clear();
            return result;
        }

        /// <summary>
        /// Returns true when the node is picking-disabled. Folder/Scene nodes report true only
        /// when every descendant GameObject is locked.
        /// </summary>
        internal bool IsLocked(HierarchyNode node)
        {
            if (node == null)
            {
                return false;
            }

            var manager = SceneVisibilityManager.instance;

            if (manager == null)
            {
                return false;
            }

            if (node.Kind == NodeKind.GameObject)
            {
                var go = node.GameObject;
                return go != null && manager.IsPickingDisabled(go, false);
            }

            this.scratchGameObjects.Clear();
            CollectDescendantGameObjects(node, this.scratchGameObjects);

            var result = this.scratchGameObjects.Count > 0
                && AllLocked(manager, this.scratchGameObjects);

            this.scratchGameObjects.Clear();
            return result;
        }

        private void OnVisibilityChanged()
        {
            // 自前の propagate 中は外部購読者への通知を遅延し、最後に1回だけ発火する
            if (this.suppressEvent)
            {
                return;
            }

            this.VisibilityChanged?.Invoke();
        }

        private void RunSuppressed(Action action)
        {
            if (action == null)
            {
                return;
            }

            this.suppressEvent = true;

            try
            {
                action.Invoke();
            }
            finally
            {
                this.suppressEvent = false;
            }
        }

        private void RaiseVisibilityChanged()
        {
            // propagate 期間に Unity からのコールバックが来ていれば1回に統合する
            this.VisibilityChanged?.Invoke();
        }

        private static void CollectDescendantGameObjects(HierarchyNode node, List<GameObject> buffer)
        {
            if (node == null)
            {
                return;
            }

            if (node.Kind == NodeKind.GameObject || node.Kind == NodeKind.Header)
            {
                if (node.GameObject != null)
                {
                    buffer.Add(node.GameObject);
                }

                // GameObject ノード配下の Children も含める (Transform 子)
            }

            var children = node.Children;

            if (children == null)
            {
                return;
            }

            for (var i = 0; i < children.Count; i++)
            {
                CollectDescendantGameObjects(children[i], buffer);
            }
        }

        private static bool AllHidden(SceneVisibilityManager manager, List<GameObject> targets)
        {
            for (var i = 0; i < targets.Count; i++)
            {
                var go = targets[i];

                if (go == null)
                {
                    continue;
                }

                if (!manager.IsHidden(go, false))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool AllLocked(SceneVisibilityManager manager, List<GameObject> targets)
        {
            for (var i = 0; i < targets.Count; i++)
            {
                var go = targets[i];

                if (go == null)
                {
                    continue;
                }

                if (!manager.IsPickingDisabled(go, false))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
