using NUnit.Framework;
using ZBD.Sim;

namespace ZBD.Sim.Tests
{
    public class NumberFormatTests
    {
        [TestCase(0, "0")]
        [TestCase(999, "999")]
        [TestCase(1000, "1a")]
        [TestCase(1234, "1.23a")]
        [TestCase(12345, "12.3a")]
        [TestCase(123456, "123a")]
        [TestCase(999999, "999a")]
        [TestCase(1000000, "1b")]
        [TestCase(1000000000, "1c")]
        [TestCase(-1234, "-1.23a")]
        public void Compact_FormatsWithAlphabetTiers(long value, string expected)
        {
            Assert.AreEqual(expected, NumberFormat.Compact(value));
        }

        [Test]
        public void Compact_RollsOverToDoubleLetters_AfterZ()
        {
            Assert.AreEqual("1z", NumberFormat.Compact(new BigNumber(1d, 26)));
            Assert.AreEqual("1aa", NumberFormat.Compact(new BigNumber(1d, 27)));
            Assert.AreEqual("10ab", NumberFormat.Compact(new BigNumber(10d, 28)));
        }

        [Test]
        public void Compact_TruncatesInsteadOfRounding()
        {
            // 1999 → 1.99a (2a로 반올림하지 않는다)
            Assert.AreEqual("1.99a", NumberFormat.Compact(1999));
        }
    }
}
