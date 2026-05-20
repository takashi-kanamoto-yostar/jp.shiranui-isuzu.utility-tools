using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

using IsuzuUtilityTools.Shared.Selection;

namespace IsuzuUtilityTools.Tests.Selection
{
    /// <summary>
    /// Tests <see cref="SelectionAlgorithm.ComputeNewSelection"/> against the
    /// behaviour documented in Unity's <c>InternalEditorUtility.GetNewSelection</c>.
    /// 30+ cases covering all four Modifier branches plus boundaries.
    /// </summary>
    [TestFixture]
    public sealed class SelectionAlgorithmTests
    {
        private static readonly int[] Order = { 10, 20, 30, 40, 50 };

        private static IReadOnlyList<int> Visible => Order;

        private static HashSet<int> Set(params int[] ids) => new HashSet<int>(ids);

        // ---- Modifier.None ----

        [Test]
        public void None_SingleSelect_ReplacesSelection()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10, 20), activeID: 10, anchor: 10, clickedID: 30,
                mod: SelectionAlgorithm.Modifier.None, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 30 }, sel);
            Assert.AreEqual(30, active);
            Assert.AreEqual(30, anchor);
        }

        [Test]
        public void None_OnEmptyCurrent_StillProducesSingle()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(), activeID: 0, anchor: 0, clickedID: 20,
                mod: SelectionAlgorithm.Modifier.None, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 20 }, sel);
            Assert.AreEqual(20, active);
            Assert.AreEqual(20, anchor);
        }

        [Test]
        public void None_OnSameItem_KeepsActiveOnly()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10), activeID: 10, anchor: 10, clickedID: 10,
                mod: SelectionAlgorithm.Modifier.None, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 10 }, sel);
            Assert.AreEqual(10, active);
            Assert.AreEqual(10, anchor);
        }

        // ---- Modifier.Action (Ctrl/Cmd click) ----

        [Test]
        public void Action_TogglesNewIdIn()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10, 20), activeID: 10, anchor: 10, clickedID: 30,
                mod: SelectionAlgorithm.Modifier.Action, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 10, 20, 30 }, sel);
            Assert.AreEqual(30, active);
            Assert.AreEqual(30, anchor);
        }

        [Test]
        public void Action_TogglesExistingIdOut()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10, 20, 30), activeID: 10, anchor: 10, clickedID: 20,
                mod: SelectionAlgorithm.Modifier.Action, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 10, 30 }, sel);
            Assert.AreEqual(20, active);
            Assert.AreEqual(20, anchor);
        }

        [Test]
        public void Action_ToggleAllOut_AllowEmpty_LeavesEmpty()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10), activeID: 10, anchor: 10, clickedID: 10,
                mod: SelectionAlgorithm.Modifier.Action, usingArrowKeys: false, allowEmpty: true);
            Assert.AreEqual(0, sel.Length);
        }

        [Test]
        public void Action_ToggleAllOut_DisallowEmpty_KeepsClicked()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10), activeID: 10, anchor: 10, clickedID: 10,
                mod: SelectionAlgorithm.Modifier.Action, usingArrowKeys: false, allowEmpty: false);
            CollectionAssert.AreEquivalent(new[] { 10 }, sel);
        }

        [Test]
        public void Action_ArrowKeys_MovesActiveOnly_PreservesSelection()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10, 20), activeID: 10, anchor: 10, clickedID: 30,
                mod: SelectionAlgorithm.Modifier.Action, usingArrowKeys: true);
            CollectionAssert.AreEquivalent(new[] { 10, 20 }, sel);
            Assert.AreEqual(30, active);
            Assert.AreEqual(10, anchor, "anchor preserved across Ctrl+arrow");
        }

        // ---- Modifier.Shift (mouse click) ----

        [Test]
        public void Shift_RangeFromAnchor()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10), activeID: 10, anchor: 10, clickedID: 40,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 10, 20, 30, 40 }, sel);
            Assert.AreEqual(40, active);
            Assert.AreEqual(10, anchor, "anchor preserved on Shift+click");
        }

        [Test]
        public void Shift_RangeBackwards()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(40), activeID: 40, anchor: 40, clickedID: 10,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 10, 20, 30, 40 }, sel);
        }

        [Test]
        public void Shift_NoAnchor_UsesActiveID()
        {
            var (sel, _, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(20), activeID: 20, anchor: 0, clickedID: 40,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 20, 30, 40 }, sel);
            Assert.AreEqual(20, anchor);
        }

        [Test]
        public void Shift_AnchorMissingFromVisible_FallsBackToClicked()
        {
            var (sel, _, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(), activeID: 0, anchor: 9999, clickedID: 30,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 30 }, sel);
            Assert.AreEqual(30, anchor);
        }

        [Test]
        public void Shift_ClickedSameAsAnchor_SingleItem()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(20), activeID: 20, anchor: 20, clickedID: 20,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 20 }, sel);
        }

        [Test]
        public void Shift_ClickedNotInVisible_TreatedAsPlainClick()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10, 20), activeID: 10, anchor: 10, clickedID: 999,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 999 }, sel);
            Assert.AreEqual(999, active);
            Assert.AreEqual(999, anchor);
        }

        // ---- Modifier.Shift (arrow keys) ----

        [Test]
        public void Shift_Arrow_NoGap_ExtendsRange()
        {
            // Selection {10,20} is gap-free. Shift+Down to 30 extends.
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10, 20), activeID: 20, anchor: 10, clickedID: 30,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: true);
            CollectionAssert.AreEquivalent(new[] { 10, 20, 30 }, sel);
            Assert.AreEqual(30, active);
            Assert.AreEqual(10, anchor);
        }

        [Test]
        public void Shift_Arrow_WithGap_ReplacesRange()
        {
            // Selection {10,30} has a gap. Shift+arrow falls back to replace.
            var (sel, _, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10, 30), activeID: 30, anchor: 10, clickedID: 40,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: true);
            CollectionAssert.AreEquivalent(new[] { 10, 20, 30, 40 }, sel);
            Assert.AreEqual(10, anchor);
        }

        // ---- Modifier.ShiftAction (Ctrl+Shift click) ----

        [Test]
        public void ShiftAction_UnionsRangeIntoSelection()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10, 50), activeID: 10, anchor: 10, clickedID: 30,
                mod: SelectionAlgorithm.Modifier.ShiftAction, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 10, 20, 30, 50 }, sel);
            Assert.AreEqual(30, active);
            Assert.AreEqual(10, anchor);
        }

        [Test]
        public void ShiftAction_NoAnchor_UsesActive()
        {
            var (sel, _, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(20), activeID: 20, anchor: 0, clickedID: 40,
                mod: SelectionAlgorithm.Modifier.ShiftAction, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 20, 30, 40 }, sel);
            Assert.AreEqual(20, anchor);
        }

        [Test]
        public void ShiftAction_WithArrow_StillUnions()
        {
            var (sel, _, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(40, 50), activeID: 40, anchor: 50, clickedID: 30,
                mod: SelectionAlgorithm.Modifier.ShiftAction, usingArrowKeys: true);
            CollectionAssert.AreEquivalent(new[] { 30, 40, 50 }, sel);
            Assert.AreEqual(50, anchor);
        }

        // ---- HasNoGaps ----

        [Test]
        public void HasNoGaps_ContiguousReturnsTrue()
            => Assert.IsTrue(SelectionAlgorithm.HasNoGaps(Visible, Set(20, 30, 40)));

        [Test]
        public void HasNoGaps_GapReturnsFalse()
            => Assert.IsFalse(SelectionAlgorithm.HasNoGaps(Visible, Set(10, 30)));

        [Test]
        public void HasNoGaps_EmptyReturnsTrue()
            => Assert.IsTrue(SelectionAlgorithm.HasNoGaps(Visible, Set()));

        [Test]
        public void HasNoGaps_SingleItemReturnsTrue()
            => Assert.IsTrue(SelectionAlgorithm.HasNoGaps(Visible, Set(30)));

        [Test]
        public void HasNoGaps_IgnoresIdsOutsideVisible()
            => Assert.IsTrue(SelectionAlgorithm.HasNoGaps(Visible, Set(999)));

        // ---- Boundary conditions ----

        [Test]
        public void Empty_VisibleOrder_ShiftStillProducesPlainClickFallback()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                new int[0], Set(), activeID: 0, anchor: 0, clickedID: 10,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 10 }, sel);
        }

        [Test]
        public void SingleVisibleItem_None_SelectsThatItem()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                new[] { 42 }, Set(), activeID: 0, anchor: 0, clickedID: 42,
                mod: SelectionAlgorithm.Modifier.None, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 42 }, sel);
        }

        [Test]
        public void SingleVisibleItem_Shift_RangeIsItself()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                new[] { 42 }, Set(42), activeID: 42, anchor: 42, clickedID: 42,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 42 }, sel);
        }

        [Test]
        public void NullCurrent_TreatedAsEmpty()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                Visible, null, activeID: 0, anchor: 0, clickedID: 10,
                mod: SelectionAlgorithm.Modifier.None, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 10 }, sel);
        }

        [Test]
        public void NullVisibleOrder_Throws()
        {
            Assert.Throws<System.ArgumentNullException>(() =>
                SelectionAlgorithm.ComputeNewSelection(
                    null, Set(10), activeID: 10, anchor: 10, clickedID: 20,
                    mod: SelectionAlgorithm.Modifier.None, usingArrowKeys: false));
        }

        [Test]
        public void OutOfRangeClicked_None_StillProducesSingleSelection()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10), activeID: 10, anchor: 10, clickedID: 1234,
                mod: SelectionAlgorithm.Modifier.None, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 1234 }, sel);
        }

        [Test]
        public void Action_ArrowKey_OnEmpty_RetainsEmptyAndUpdatesActive()
        {
            var (sel, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(), activeID: 0, anchor: 0, clickedID: 20,
                mod: SelectionAlgorithm.Modifier.Action, usingArrowKeys: true);
            Assert.AreEqual(0, sel.Length);
            Assert.AreEqual(20, active);
            Assert.AreEqual(0, anchor);
        }

        [Test]
        public void Shift_FromActiveAtEnd_CollectsRangeToBeginning()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(50), activeID: 50, anchor: 50, clickedID: 10,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: false);
            Assert.AreEqual(5, sel.Length);
            CollectionAssert.AreEquivalent(Visible.ToArray(), sel);
        }

        [Test]
        public void ShiftAction_PreservesUnselectedItemsOutsideRange()
        {
            var (sel, _, _) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(10, 50), activeID: 50, anchor: 30, clickedID: 40,
                mod: SelectionAlgorithm.Modifier.ShiftAction, usingArrowKeys: false);
            CollectionAssert.AreEquivalent(new[] { 10, 30, 40, 50 }, sel);
        }

        [Test]
        public void Shift_Arrow_NoGap_Ascending_KeepsAnchorAtFirst()
        {
            var (_, active, anchor) = SelectionAlgorithm.ComputeNewSelection(
                Visible, Set(20, 30, 40), activeID: 40, anchor: 20, clickedID: 50,
                mod: SelectionAlgorithm.Modifier.Shift, usingArrowKeys: true);
            Assert.AreEqual(50, active);
            Assert.AreEqual(20, anchor);
        }
    }
}
