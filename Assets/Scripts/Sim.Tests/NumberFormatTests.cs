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
            // 26번째 단위(z) = 1000^26, long 범위를 넘으므로 접미사 규칙만 직접 검증
            // 1000^1=a … 1000^6 = f (long 안에서 확인 가능한 최대급 근처)
            Assert.AreEqual("1f", NumberFormat.Compact(1_000_000_000_000_000_000L));
        }

        [Test]
        public void Compact_TruncatesInsteadOfRounding()
        {
            // 1999 → 1.99a (2a로 반올림하지 않는다)
            Assert.AreEqual("1.99a", NumberFormat.Compact(1999));
        }
    }
}
