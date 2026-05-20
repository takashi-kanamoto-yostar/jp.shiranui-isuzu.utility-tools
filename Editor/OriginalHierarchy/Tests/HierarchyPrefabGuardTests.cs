using NUnit.Framework;

using UnityEngine;
using UnityEditor;

using IsuzuUtilityTools.OriginalHierarchy;

namespace IsuzuUtilityTools.Tests.OriginalHierarchy
{
    /// <summary>
    /// Tests <see cref="HierarchyPrefabGuard"/> by creating a real prefab on disk,
    /// instantiating it into a temporary scene, and asserting reparent / delete /
    /// duplicate guard rails for the outermost root vs an inner child.
    /// </summary>
    [TestFixture]
    public sealed class HierarchyPrefabGuardTests
    {
        private const string TestFolder = "Assets/__IsuzuPrefabGuardTests__";
        private const string PrefabPath = TestFolder + "/Guarded.prefab";

        private GameObject prefabAsset;
        private GameObject instance;
        private GameObject instanceChild;

        [OneTimeSetUp]
        public void CreatePrefab()
        {
            if (!AssetDatabase.IsValidFolder(TestFolder))
            {
                AssetDatabase.CreateFolder("Assets", "__IsuzuPrefabGuardTests__");
            }

            var temp = new GameObject("Root");
            var child = new GameObject("Child");
            child.transform.SetParent(temp.transform);

            this.prefabAsset = PrefabUtility.SaveAsPrefabAsset(temp, PrefabPath);
            Object.DestroyImmediate(temp);
        }

        [OneTimeTearDown]
        public void DeletePrefab()
        {
            if (this.instance != null)
            {
                Object.DestroyImmediate(this.instance);
            }
            if (AssetDatabase.IsValidFolder(TestFolder))
            {
                AssetDatabase.DeleteAsset(TestFolder);
            }
        }

        [SetUp]
        public void InstantiatePrefab()
        {
            this.instance = (GameObject)PrefabUtility.InstantiatePrefab(this.prefabAsset);
            this.instanceChild = this.instance.transform.GetChild(0).gameObject;
        }

        [TearDown]
        public void DestroyInstance()
        {
            if (this.instance != null)
            {
                Object.DestroyImmediate(this.instance);
                this.instance = null;
                this.instanceChild = null;
            }
        }

        [Test]
        public void IsInnerPrefabChild_Root_ReturnsFalse()
        {
            Assert.IsFalse(HierarchyPrefabGuard.IsInnerPrefabChild(this.instance));
        }

        [Test]
        public void IsInnerPrefabChild_InnerChild_ReturnsTrue()
        {
            Assert.IsTrue(HierarchyPrefabGuard.IsInnerPrefabChild(this.instanceChild));
        }

        [Test]
        public void IsInnerPrefabChild_NullGameObject_ReturnsFalse()
        {
            Assert.IsFalse(HierarchyPrefabGuard.IsInnerPrefabChild(null));
        }

        [Test]
        public void CanReparent_Root_ToNullParent_Allowed()
        {
            Assert.IsTrue(HierarchyPrefabGuard.CanReparent(this.instance, null));
        }

        // The reject paths below open a modal dialog (EditorUtility.DisplayDialog) when
        // CanReparent/CanDelete/CanDuplicate return false. Running them automatically would
        // block the test runner waiting for OK, so they are marked Explicit (manual run).
        [Test, Explicit("Opens modal dialog on reject; run manually.")]
        public void CanReparent_InnerChild_Rejected()
        {
            Assert.IsFalse(HierarchyPrefabGuard.CanReparent(this.instanceChild, null));
        }

        [Test]
        public void CanReparent_NullGameObject_Rejected()
        {
            Assert.IsFalse(HierarchyPrefabGuard.CanReparent(null, this.instance));
        }

        [Test]
        public void CanDelete_Root_Allowed()
        {
            Assert.IsTrue(HierarchyPrefabGuard.CanDelete(this.instance));
        }

        [Test, Explicit("Opens modal dialog on reject; run manually.")]
        public void CanDelete_InnerChild_Rejected()
        {
            Assert.IsFalse(HierarchyPrefabGuard.CanDelete(this.instanceChild));
        }

        [Test]
        public void CanDuplicate_Root_Allowed()
        {
            Assert.IsTrue(HierarchyPrefabGuard.CanDuplicate(this.instance));
        }

        [Test, Explicit("Opens modal dialog on reject; run manually.")]
        public void CanDuplicate_InnerChild_Rejected()
        {
            Assert.IsFalse(HierarchyPrefabGuard.CanDuplicate(this.instanceChild));
        }

        [Test]
        public void CanReparent_PlainGameObject_NotPrefab_Allowed()
        {
            var go = new GameObject("Plain");
            try
            {
                Assert.IsTrue(HierarchyPrefabGuard.CanReparent(go, null));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
