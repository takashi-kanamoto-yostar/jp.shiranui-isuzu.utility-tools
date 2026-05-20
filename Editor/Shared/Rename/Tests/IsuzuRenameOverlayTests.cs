using NUnit.Framework;

using UnityEngine;

using IsuzuUtilityTools.Shared.Rename;

namespace IsuzuUtilityTools.Tests.Rename
{
    /// <summary>
    /// Tests the public state machine of <see cref="IsuzuRenameOverlay{T}"/>. Full
    /// OnGUI behaviour requires an active IMGUI event loop and is exercised by
    /// the smoke tests; here we cover state transitions reachable from the public
    /// API (Begin / EndRename / Clear, plus the property surface).
    /// </summary>
    [TestFixture]
    public sealed class IsuzuRenameOverlayTests
    {
        private IsuzuRenameOverlay<int> overlay;

        [SetUp]
        public void SetUp()
        {
            this.overlay = new IsuzuRenameOverlay<int>();
        }

        [Test]
        public void NewOverlay_IsNotRenaming()
        {
            Assert.IsFalse(this.overlay.IsRenaming);
            Assert.IsFalse(this.overlay.UserAcceptedRename);
            Assert.AreEqual(0, this.overlay.UserData);
        }

        [Test]
        public void BeginRename_FromIdle_EntersRenamingState()
        {
            var ok = this.overlay.BeginRename(42, "Original", delay: 0f);
            Assert.IsTrue(ok);
            Assert.IsTrue(this.overlay.IsRenaming);
            Assert.AreEqual(42, this.overlay.UserData);
            Assert.AreEqual("Original", this.overlay.OriginalName);
            Assert.AreEqual("Original", this.overlay.Name);
            Assert.IsFalse(this.overlay.UserAcceptedRename);
        }

        [Test]
        public void BeginRename_Twice_SecondCallReturnsFalse()
        {
            this.overlay.BeginRename(1, "A", 0f);
            var ok = this.overlay.BeginRename(2, "B", 0f);
            Assert.IsFalse(ok);
            // First session is preserved.
            Assert.AreEqual(1, this.overlay.UserData);
            Assert.AreEqual("A", this.overlay.OriginalName);
        }

        [Test]
        public void BeginRename_NullName_BecomesEmptyString()
        {
            this.overlay.BeginRename(1, null, 0f);
            Assert.AreEqual(string.Empty, this.overlay.OriginalName);
            Assert.AreEqual(string.Empty, this.overlay.Name);
        }

        [Test]
        public void BeginRename_WithDelay_SetsIsWaitingForDelay()
        {
            this.overlay.BeginRename(1, "A", 0.18f);
            Assert.IsTrue(this.overlay.IsWaitingForDelay);
        }

        [Test]
        public void BeginRename_NoDelay_ClearsIsWaitingForDelay()
        {
            this.overlay.BeginRename(1, "A", 0f);
            Assert.IsFalse(this.overlay.IsWaitingForDelay);
        }

        [Test]
        public void EndRename_Accept_SetsUserAcceptedRenameAndExitsRenaming()
        {
            this.overlay.BeginRename(1, "A", 0f);
            this.overlay.EndRename(accepted: true);
            Assert.IsFalse(this.overlay.IsRenaming);
            Assert.IsTrue(this.overlay.UserAcceptedRename);
        }

        [Test]
        public void EndRename_Cancel_ExitsRenamingWithUserAcceptedFalse()
        {
            this.overlay.BeginRename(1, "A", 0f);
            this.overlay.EndRename(accepted: false);
            Assert.IsFalse(this.overlay.IsRenaming);
            Assert.IsFalse(this.overlay.UserAcceptedRename);
        }

        [Test]
        public void EndRename_OnIdleOverlay_NoOp()
        {
            // No exception, no state change.
            this.overlay.EndRename(true);
            Assert.IsFalse(this.overlay.IsRenaming);
            Assert.IsFalse(this.overlay.UserAcceptedRename);
        }

        [Test]
        public void Clear_ResetsAllState()
        {
            this.overlay.BeginRename(42, "Original", 0f);
            this.overlay.EditFieldRect = new Rect(0, 0, 100, 20);
            this.overlay.EndRename(true);
            this.overlay.Clear();

            Assert.IsFalse(this.overlay.IsRenaming);
            Assert.IsFalse(this.overlay.UserAcceptedRename);
            Assert.AreEqual(string.Empty, this.overlay.Name);
            Assert.AreEqual(string.Empty, this.overlay.OriginalName);
            Assert.AreEqual(0, this.overlay.UserData);
            Assert.AreEqual(default(Rect), this.overlay.EditFieldRect);
        }

        [Test]
        public void EditFieldRect_GetSet_RoundTrips()
        {
            var rect = new Rect(5, 10, 200, 18);
            this.overlay.EditFieldRect = rect;
            Assert.AreEqual(rect, this.overlay.EditFieldRect);
        }

        [Test]
        public void TrimLeadingAndTrailingWhitespace_TrimsOnEndRename()
        {
            this.overlay.TrimLeadingAndTrailingWhitespace = true;
            this.overlay.BeginRename(1, "  spaced  ", 0f);
            this.overlay.EndRename(true);
            Assert.AreEqual("spaced", this.overlay.Name);
        }

        [Test]
        public void TrimLeadingAndTrailingWhitespace_DisabledKeepsOriginal()
        {
            this.overlay.TrimLeadingAndTrailingWhitespace = false;
            this.overlay.BeginRename(1, "  spaced  ", 0f);
            this.overlay.EndRename(true);
            Assert.AreEqual("  spaced  ", this.overlay.Name);
        }

        [Test]
        public void IsRenamingFilename_FlagRoundTrips()
        {
            this.overlay.IsRenamingFilename = true;
            Assert.IsTrue(this.overlay.IsRenamingFilename);
            this.overlay.IsRenamingFilename = false;
            Assert.IsFalse(this.overlay.IsRenamingFilename);
        }

        [Test]
        public void Generic_StringIdentifier_Works()
        {
            var stringOverlay = new IsuzuRenameOverlay<string>();
            stringOverlay.BeginRename("guid-abc", "OldName", 0f);
            Assert.AreEqual("guid-abc", stringOverlay.UserData);
            stringOverlay.EndRename(true);
            stringOverlay.Clear();
            Assert.IsNull(stringOverlay.UserData);
        }

        [Test]
        public void HasKeyboardFocus_NoFocusedControl_ReturnsFalse()
        {
            // Outside an IMGUI event GUI.GetNameOfFocusedControl returns empty.
            Assert.IsFalse(this.overlay.HasKeyboardFocus());
        }

        [Test]
        public void BeginRename_ConvenienceOverload_UsesDefaultDelay()
        {
            // Default delay (0.18s) is > 0, so the overlay enters the wait phase.
            this.overlay.BeginRename(7, "Hello");
            Assert.IsTrue(this.overlay.IsRenaming);
            Assert.IsTrue(this.overlay.IsWaitingForDelay);
        }
    }
}
