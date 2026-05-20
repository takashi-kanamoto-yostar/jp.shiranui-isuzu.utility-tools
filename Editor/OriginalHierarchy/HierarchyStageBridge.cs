using System;
using System.Collections.Generic;

using UnityEngine.SceneManagement;
using UnityEditor.SceneManagement;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Bridges Unity's public Prefab Stage events with the hierarchy database so
    /// that scene enumeration always reflects the current Stage (Main Stage vs
    /// Prefab Mode). Owns no state of its own beyond subscription lifetime.
    /// </summary>
    /// <remarks>
    /// Uses only public API surface (<see cref="PrefabStage"/> +
    /// <see cref="PrefabStageUtility"/> + <see cref="SceneManager"/>) — Unity's
    /// internal <c>StageNavigationManager</c> is not accessible from packages.
    /// </remarks>
    internal sealed class HierarchyStageBridge
    {
        private bool initialized;

        /// <summary>Fires after the active Stage changes (Prefab open / close).</summary>
        public event Action StageChanged;

        /// <summary>Subscribes to Prefab Stage open/close events. Idempotent.</summary>
        public void OnEnable()
        {
            if (this.initialized)
            {
                return;
            }

            PrefabStage.prefabStageOpened += this.HandlePrefabStageOpened;
            PrefabStage.prefabStageClosing += this.HandlePrefabStageClosing;
            this.initialized = true;
        }

        /// <summary>Symmetric counterpart of <see cref="OnEnable"/>.</summary>
        public void OnDisable()
        {
            if (!this.initialized)
            {
                return;
            }

            PrefabStage.prefabStageOpened -= this.HandlePrefabStageOpened;
            PrefabStage.prefabStageClosing -= this.HandlePrefabStageClosing;
            this.initialized = false;
        }

        /// <summary>
        /// Enumerates every <see cref="Scene"/> that should currently be shown.
        /// Main Stage returns every open scene; Prefab Mode returns the single
        /// preview scene that backs the open prefab.
        /// </summary>
        public IEnumerable<Scene> EnumerateScenes()
        {
            var prefab = PrefabStageUtility.GetCurrentPrefabStage();
            if (prefab != null)
            {
                yield return prefab.scene;
                yield break;
            }

            // Yield every scene in the SceneManager — including unloaded ones —
            // so the Hierarchy can show the scene header row with a "(not
            // loaded)" suffix exactly like Unity's built-in window. The data
            // source must check scene.isLoaded before walking its roots.
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid())
                {
                    continue;
                }
                yield return scene;
            }
        }

        /// <summary>True while a <see cref="PrefabStage"/> is currently open.</summary>
        public bool IsInPrefabMode => PrefabStageUtility.GetCurrentPrefabStage() != null;

        private void HandlePrefabStageOpened(PrefabStage stage)
            => this.StageChanged?.Invoke();

        private void HandlePrefabStageClosing(PrefabStage stage)
            => this.StageChanged?.Invoke();
    }
}
