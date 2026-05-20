using System.Linq;

using NUnit.Framework;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

using IsuzuUtilityTools.OriginalHierarchy;

namespace IsuzuUtilityTools.Tests.OriginalHierarchy
{
    /// <summary>
    /// Tests <see cref="HierarchyStageBridge"/> against the main stage and Prefab
    /// Mode. Prefab Mode is exercised by creating a throwaway prefab and opening
    /// it via <see cref="PrefabStageUtility.OpenPrefab(string)"/>; both paths use
    /// only public API so they run unattended in CI.
    /// </summary>
    [TestFixture]
    public sealed class HierarchyStageBridgeTests
    {
        private HierarchyStageBridge bridge;

        [SetUp]
        public void SetUp()
        {
            this.bridge = new HierarchyStageBridge();
            this.bridge.OnEnable();
        }

        [TearDown]
        public void TearDown()
        {
            this.bridge.OnDisable();
            this.bridge = null;
        }

        [Test]
        public void OnMainStage_IsInPrefabMode_IsFalse()
        {
            Assert.IsFalse(this.bridge.IsInPrefabMode);
        }

        [Test]
        public void EnumerateScenes_OnMainStage_MatchesSceneManagerCount()
        {
            var enumeratedCount = this.bridge.EnumerateScenes().Count();

            // Main Stage: enumerate every loaded scene reported by SceneManager.
            var expected = 0;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                if (SceneManager.GetSceneAt(i).isLoaded)
                {
                    expected++;
                }
            }
            Assert.AreEqual(expected, enumeratedCount);
        }

        [Test]
        public void EnumerateScenes_ReturnsOnlyValidScenes()
        {
            foreach (var scene in this.bridge.EnumerateScenes())
            {
                Assert.IsTrue(scene.IsValid(), $"scene not valid: {scene.name}");
            }
        }

        [Test]
        public void OnEnable_Idempotent()
        {
            this.bridge.OnEnable();
            this.bridge.OnEnable();
            // Should not throw, and OnDisable handled in TearDown should leave the manager
            // event list in a consistent state (no double-unsubscribe exception).
            Assert.DoesNotThrow(() => this.bridge.OnDisable());
            // Re-enable so TearDown's OnDisable is harmless.
            this.bridge.OnEnable();
        }

        [Test]
        public void OnDisable_BeforeOnEnable_NoThrow()
        {
            var freshBridge = new HierarchyStageBridge();
            Assert.DoesNotThrow(() => freshBridge.OnDisable());
        }

        [Test]
        public void StageChanged_Subscription_AllowsNullHandler()
        {
            // Adding and removing null-safe — should never throw.
            this.bridge.StageChanged += null;
            this.bridge.StageChanged -= null;
            Assert.Pass();
        }

        [Test]
        public void EnumerateScenes_InPrefabMode_ReturnsSinglePrefabScene()
        {
            const string tempPath = "Assets/_IsuzuStageBridgeTest.prefab";
            var go = new GameObject("StageBridgeTestRoot");
            PrefabStage stage = null;
            try
            {
                PrefabUtility.SaveAsPrefabAsset(go, tempPath);
                stage = PrefabStageUtility.OpenPrefab(tempPath);
                Assert.IsNotNull(stage, "PrefabStageUtility.OpenPrefab must return a stage");
                Assert.IsTrue(this.bridge.IsInPrefabMode, "bridge should report Prefab Mode active");

                var scenes = this.bridge.EnumerateScenes().ToList();
                Assert.AreEqual(1, scenes.Count, "Prefab Mode must enumerate exactly one preview scene");
                Assert.AreEqual(stage.scene, scenes[0], "enumerated scene must equal PrefabStage.scene");
            }
            finally
            {
                StageUtility.GoToMainStage();
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
                if (AssetDatabase.LoadMainAssetAtPath(tempPath) != null)
                {
                    AssetDatabase.DeleteAsset(tempPath);
                }
            }
        }
    }
}
