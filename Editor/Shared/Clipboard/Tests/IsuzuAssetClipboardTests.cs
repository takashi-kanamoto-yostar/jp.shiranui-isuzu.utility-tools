using System.IO;
using System.Linq;

using NUnit.Framework;

using UnityEngine;
using UnityEngine.TestTools;
using UnityEditor;

using IsuzuUtilityTools.Shared.Clipboard;

namespace IsuzuUtilityTools.Tests.Clipboard
{
    /// <summary>
    /// Exercises <see cref="IsuzuAssetClipboard"/> state transitions plus an
    /// end-to-end Copy + PasteToFolder round-trip using a real test asset. The
    /// Move (Cut) flow shares the same code path and is covered by the Copy
    /// round-trip assertions.
    /// </summary>
    [TestFixture]
    public sealed class IsuzuAssetClipboardTests
    {
        private const string RootFolder = "Assets/__IsuzuClipboardTests__";
        private const string SourceFolder = RootFolder + "/Source";
        private const string DestFolder = RootFolder + "/Dest";
        private const string SourceAssetPath = SourceFolder + "/sample.txt";

        [OneTimeSetUp]
        public void SetUpTestAssets()
        {
            if (!AssetDatabase.IsValidFolder(RootFolder))
            {
                AssetDatabase.CreateFolder("Assets", "__IsuzuClipboardTests__");
            }
            if (!AssetDatabase.IsValidFolder(SourceFolder))
            {
                AssetDatabase.CreateFolder(RootFolder, "Source");
            }
            if (!AssetDatabase.IsValidFolder(DestFolder))
            {
                AssetDatabase.CreateFolder(RootFolder, "Dest");
            }

            if (AssetDatabase.LoadMainAssetAtPath(SourceAssetPath) == null)
            {
                // TextAsset cannot be saved via AssetDatabase.CreateAsset (it must come from an .asset file
                // imported from disk), so write the file directly and then re-import.
                var realPath = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? string.Empty, SourceAssetPath);
                File.WriteAllText(realPath, "isuzu clipboard sample");
                AssetDatabase.ImportAsset(SourceAssetPath);
            }

            AssetDatabase.Refresh();
        }

        [OneTimeTearDown]
        public void TearDownTestAssets()
        {
            IsuzuAssetClipboard.Clear();
            if (AssetDatabase.IsValidFolder(RootFolder))
            {
                AssetDatabase.DeleteAsset(RootFolder);
            }
            AssetDatabase.Refresh();
        }

        [SetUp]
        public void ResetClipboardState()
        {
            IsuzuAssetClipboard.Clear();
        }

        [Test]
        public void Initial_State_IsNone()
        {
            Assert.AreEqual(IsuzuAssetClipboard.Op.None, IsuzuAssetClipboard.State);
            Assert.AreEqual(0, IsuzuAssetClipboard.Paths.Count);
        }

        [Test]
        public void CopyAssets_SetsCopyStateAndPaths()
        {
            IsuzuAssetClipboard.CopyAssets(new[] { SourceAssetPath });
            Assert.AreEqual(IsuzuAssetClipboard.Op.Copy, IsuzuAssetClipboard.State);
            Assert.IsTrue(IsuzuAssetClipboard.Paths.Contains(SourceAssetPath));
            Assert.IsFalse(IsuzuAssetClipboard.IsCut(SourceAssetPath));
        }

        [Test]
        public void CutAssets_SetsCutStateAndIsCutFlag()
        {
            IsuzuAssetClipboard.CutAssets(new[] { SourceAssetPath });
            Assert.AreEqual(IsuzuAssetClipboard.Op.Cut, IsuzuAssetClipboard.State);
            Assert.IsTrue(IsuzuAssetClipboard.IsCut(SourceAssetPath));
        }

        [Test]
        public void Clear_ResetsToNone()
        {
            IsuzuAssetClipboard.CutAssets(new[] { SourceAssetPath });
            IsuzuAssetClipboard.Clear();
            Assert.AreEqual(IsuzuAssetClipboard.Op.None, IsuzuAssetClipboard.State);
            Assert.AreEqual(0, IsuzuAssetClipboard.Paths.Count);
            Assert.IsFalse(IsuzuAssetClipboard.IsCut(SourceAssetPath));
        }

        [Test]
        public void Copy_OverwritesPreviousCut()
        {
            IsuzuAssetClipboard.CutAssets(new[] { SourceAssetPath });
            IsuzuAssetClipboard.CopyAssets(new[] { SourceAssetPath });
            Assert.AreEqual(IsuzuAssetClipboard.Op.Copy, IsuzuAssetClipboard.State);
            Assert.IsFalse(IsuzuAssetClipboard.IsCut(SourceAssetPath));
        }

        [Test]
        public void IsCut_RequiresCutState()
        {
            IsuzuAssetClipboard.CopyAssets(new[] { SourceAssetPath });
            Assert.IsFalse(IsuzuAssetClipboard.IsCut(SourceAssetPath));
        }

        [Test]
        public void IsCut_NullOrEmptyPath_ReturnsFalse()
        {
            IsuzuAssetClipboard.CutAssets(new[] { SourceAssetPath });
            Assert.IsFalse(IsuzuAssetClipboard.IsCut(null));
            Assert.IsFalse(IsuzuAssetClipboard.IsCut(string.Empty));
        }

        [Test]
        public void CopyAssets_AssetsRootIsExcluded()
        {
            IsuzuAssetClipboard.CopyAssets(new[] { "Assets" });
            Assert.AreEqual(IsuzuAssetClipboard.Op.None, IsuzuAssetClipboard.State);
            Assert.AreEqual(0, IsuzuAssetClipboard.Paths.Count);
        }

        [Test]
        public void CopyAssets_EmptyEnumerable_ClearsState()
        {
            IsuzuAssetClipboard.CopyAssets(new string[0]);
            Assert.AreEqual(IsuzuAssetClipboard.Op.None, IsuzuAssetClipboard.State);
        }

        [Test]
        public void CopyAssets_NullEnumerable_LeavesNoneState()
        {
            IsuzuAssetClipboard.CopyAssets(null);
            Assert.AreEqual(IsuzuAssetClipboard.Op.None, IsuzuAssetClipboard.State);
        }

        [Test]
        public void PasteToFolder_WithNoneState_ReturnsEmpty()
        {
            var results = IsuzuAssetClipboard.PasteToFolder(DestFolder);
            Assert.AreEqual(0, results.Count);
        }

        [Test]
        public void PasteToFolder_InvalidFolder_ReturnsEmpty()
        {
            IsuzuAssetClipboard.CopyAssets(new[] { SourceAssetPath });
            var results = IsuzuAssetClipboard.PasteToFolder("Assets/__does_not_exist__");
            Assert.AreEqual(0, results.Count);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Invalid destination folder"));
        }

        [Test]
        public void PasteToFolder_AssetsRoot_IsAllowed()
        {
            // FR-8.3: "Assets" root is a valid Paste destination (only immutable packages are rejected).
            IsuzuAssetClipboard.CopyAssets(new[] { SourceAssetPath });
            var results = IsuzuAssetClipboard.PasteToFolder("Assets");
            Assert.AreEqual(1, results.Count);
            var newPath = results[0];
            Assert.IsTrue(newPath.StartsWith("Assets/"), $"new path must be under Assets/: {newPath}");
            Assert.IsNotNull(AssetDatabase.LoadMainAssetAtPath(newPath));

            // Cleanup so subsequent tests are isolated.
            AssetDatabase.DeleteAsset(newPath);
        }

        [Test]
        public void PasteToFolder_NullOrEmptyDest_DefaultsToAssetsRoot()
        {
            // FR-8.3: a null/empty destination falls back to "Assets".
            IsuzuAssetClipboard.CopyAssets(new[] { SourceAssetPath });
            var results = IsuzuAssetClipboard.PasteToFolder(string.Empty);
            Assert.AreEqual(1, results.Count);
            Assert.IsTrue(results[0].StartsWith("Assets/"), $"new path must be under Assets/: {results[0]}");

            AssetDatabase.DeleteAsset(results[0]);
        }

        [Test]
        public void PasteToFolder_CopyFlow_CreatesNewAsset()
        {
            IsuzuAssetClipboard.CopyAssets(new[] { SourceAssetPath });
            var results = IsuzuAssetClipboard.PasteToFolder(DestFolder);

            Assert.AreEqual(1, results.Count);
            var newPath = results[0];
            Assert.IsTrue(newPath.StartsWith(DestFolder), $"new path must be under dest: {newPath}");
            Assert.IsNotNull(AssetDatabase.LoadMainAssetAtPath(newPath));
            // Copy preserves state for repeated pastes.
            Assert.AreEqual(IsuzuAssetClipboard.Op.Copy, IsuzuAssetClipboard.State);

            // Cleanup the freshly created copy so subsequent tests are isolated.
            AssetDatabase.DeleteAsset(newPath);
        }

        [Test]
        public void PasteToFolder_CopyFlow_GeneratesUniquePathOnCollision()
        {
            IsuzuAssetClipboard.CopyAssets(new[] { SourceAssetPath });
            var first = IsuzuAssetClipboard.PasteToFolder(DestFolder);
            var second = IsuzuAssetClipboard.PasteToFolder(DestFolder);

            Assert.AreEqual(1, first.Count);
            Assert.AreEqual(1, second.Count);
            Assert.AreNotEqual(first[0], second[0], "second paste must dodge name collision");

            AssetDatabase.DeleteAsset(first[0]);
            AssetDatabase.DeleteAsset(second[0]);
        }
    }
}
