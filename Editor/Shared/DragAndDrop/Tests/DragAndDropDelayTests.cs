using NUnit.Framework;

using UnityEngine;

using IsuzuUtilityTools.Shared.DragAndDrop;

namespace IsuzuUtilityTools.Tests.DragAndDrop
{
    /// <summary>
    /// Verifies the 6 px drag threshold mirrors Unity's internal
    /// <c>DragAndDropDelay</c> (strict <c>&gt; 6</c>, distance, not axis).
    /// </summary>
    [TestFixture]
    public sealed class DragAndDropDelayTests
    {
        [Test]
        public void Distance5_BelowThreshold_CannotStartDrag()
        {
            var delay = new DragAndDropDelay { MouseDownPosition = Vector2.zero };
            Assert.IsFalse(delay.CanStartDrag(new Vector2(5f, 0f)));
        }

        [Test]
        public void Distance6Exactly_OnBoundary_CannotStartDrag()
        {
            // Unity uses strict `> 6`, so a distance of exactly 6 is still "no drag".
            var delay = new DragAndDropDelay { MouseDownPosition = Vector2.zero };
            Assert.IsFalse(delay.CanStartDrag(new Vector2(6f, 0f)));
        }

        [Test]
        public void Distance6_01_JustOverThreshold_StartsDrag()
        {
            var delay = new DragAndDropDelay { MouseDownPosition = Vector2.zero };
            Assert.IsTrue(delay.CanStartDrag(new Vector2(6.01f, 0f)));
        }

        [Test]
        public void Distance100_StartsDrag()
        {
            var delay = new DragAndDropDelay { MouseDownPosition = Vector2.zero };
            Assert.IsTrue(delay.CanStartDrag(new Vector2(100f, 0f)));
        }

        [Test]
        public void DiagonalDistance_UsesEuclideanNotAxis()
        {
            // (4,4) -> distance ~5.66, below threshold.
            var delay = new DragAndDropDelay { MouseDownPosition = Vector2.zero };
            Assert.IsFalse(delay.CanStartDrag(new Vector2(4f, 4f)));

            // (5,5) -> distance ~7.07, above threshold.
            Assert.IsTrue(delay.CanStartDrag(new Vector2(5f, 5f)));
        }

        [Test]
        public void NegativeDirection_DistanceIsAbsolute()
        {
            var delay = new DragAndDropDelay { MouseDownPosition = Vector2.zero };
            Assert.IsFalse(delay.CanStartDrag(new Vector2(-6f, 0f)));
            Assert.IsTrue(delay.CanStartDrag(new Vector2(-7f, 0f)));
        }

        [Test]
        public void NonZeroMouseDownPosition_RelativeDistance()
        {
            var delay = new DragAndDropDelay { MouseDownPosition = new Vector2(100f, 200f) };
            Assert.IsFalse(delay.CanStartDrag(new Vector2(105f, 200f)));
            Assert.IsTrue(delay.CanStartDrag(new Vector2(107f, 200f)));
        }

        [Test]
        public void DragOffsetConstant_Is6f()
        {
            Assert.AreEqual(6f, DragAndDropDelay.DragOffset);
        }
    }
}
