using System.Globalization;
using System.Threading;

using NUnit.Framework;

using IsuzuUtilityTools.ModalTransform;

namespace IsuzuUtilityTools.Tests.ModalTransform
{
    [TestFixture]
    internal sealed class NumericInputBufferTests
    {
        private NumericInputBuffer buffer;

        [SetUp]
        public void SetUp()
        {
            this.buffer = new NumericInputBuffer();
        }

        private void Type(string keys)
        {
            foreach (var c in keys)
            {
                this.buffer.Append(c);
            }
        }

        [Test]
        public void EmptyBufferHasNoValue()
        {
            Assert.IsFalse(this.buffer.HasInput);
            Assert.IsFalse(this.buffer.TryGetValue(out _));
        }

        [Test]
        public void DigitsParse()
        {
            this.Type("5");

            Assert.IsTrue(this.buffer.HasInput);
            Assert.IsTrue(this.buffer.TryGetValue(out var value));
            Assert.AreEqual(5f, value, 1e-5f);
        }

        [Test]
        public void TrailingDecimalPointParses()
        {
            this.Type("5.");

            Assert.IsTrue(this.buffer.TryGetValue(out var value));
            Assert.AreEqual(5f, value, 1e-5f);
        }

        [Test]
        public void FractionParses()
        {
            this.Type("5.25");

            Assert.IsTrue(this.buffer.TryGetValue(out var value));
            Assert.AreEqual(5.25f, value, 1e-5f);
        }

        [Test]
        public void LeadingDecimalPointParses()
        {
            this.Type(".5");

            Assert.IsTrue(this.buffer.TryGetValue(out var value));
            Assert.AreEqual(0.5f, value, 1e-5f);
        }

        [Test]
        public void LoneMinusIsNotAValue()
        {
            this.Type("-");

            Assert.IsTrue(this.buffer.HasInput, "A lone minus must still show in the HUD.");
            Assert.IsFalse(this.buffer.TryGetValue(out _));
        }

        [Test]
        public void LoneDecimalPointIsNotAValue()
        {
            this.Type(".");

            Assert.IsTrue(this.buffer.HasInput);
            Assert.IsFalse(this.buffer.TryGetValue(out _));
        }

        [Test]
        public void MinusThenDecimalPointIsNotAValue()
        {
            this.Type("-.");

            Assert.IsFalse(this.buffer.TryGetValue(out _));
        }

        [Test]
        public void MinusSignApplies()
        {
            this.Type("-5");

            Assert.IsTrue(this.buffer.TryGetValue(out var value));
            Assert.AreEqual(-5f, value, 1e-5f);
        }

        [Test]
        public void MinusTogglesSignFromAnyCaretPosition()
        {
            this.Type("5");
            this.buffer.Append('-');
            Assert.IsTrue(this.buffer.TryGetValue(out var negated));
            Assert.AreEqual(-5f, negated, 1e-5f);

            this.buffer.Append('-');
            Assert.IsTrue(this.buffer.TryGetValue(out var restored));
            Assert.AreEqual(5f, restored, 1e-5f);
        }

        [Test]
        public void SecondDecimalPointIsIgnored()
        {
            this.Type("5.2.5");

            Assert.AreEqual("5.25", this.buffer.Text);
            Assert.IsTrue(this.buffer.TryGetValue(out var value));
            Assert.AreEqual(5.25f, value, 1e-5f);
        }

        [Test]
        public void CommaIsAcceptedAsDecimalPoint()
        {
            this.Type("5,25");

            Assert.AreEqual("5.25", this.buffer.Text);
        }

        [Test]
        public void BackspaceRemovesLastCharacter()
        {
            this.Type("5.25");

            Assert.IsTrue(this.buffer.Backspace());
            Assert.AreEqual("5.2", this.buffer.Text);
        }

        [Test]
        public void BackspaceOnEmptyBufferReportsNothingRemoved()
        {
            Assert.IsFalse(this.buffer.Backspace());
        }

        [Test]
        public void BackspaceEmptiesBufferAndClearsHasInput()
        {
            this.Type("5");

            Assert.IsTrue(this.buffer.Backspace());
            Assert.IsFalse(this.buffer.HasInput);
        }

        [Test]
        public void ClearDiscardsEverything()
        {
            this.Type("-5.25");
            this.buffer.Clear();

            Assert.IsFalse(this.buffer.HasInput);
            Assert.AreEqual(string.Empty, this.buffer.Text);
        }

        [Test]
        public void NonNumericCharactersAreRejected()
        {
            Assert.IsFalse(this.buffer.Append('x'));
            Assert.IsFalse(this.buffer.Append('e'));
            Assert.IsFalse(this.buffer.Append(' '));
            Assert.IsFalse(this.buffer.HasInput);
        }

        [Test]
        public void ParsingIsCultureInvariant()
        {
            var previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                // ドイツ語ロケールでは小数点がカンマなので、ここで文化依存のパースをしていれば落ちる。
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                this.Type("5.25");

                Assert.IsTrue(this.buffer.TryGetValue(out var value));
                Assert.AreEqual(5.25f, value, 1e-5f);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Test]
        public void DisplayStringCarriesCaret()
        {
            this.Type("5.");

            Assert.AreEqual("5.|", this.buffer.ToDisplayString());
        }
    }
}
