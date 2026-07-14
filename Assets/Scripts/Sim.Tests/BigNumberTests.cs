using NUnit.Framework;
using ZBD.Sim;

namespace ZBD.Sim.Tests
{
    public class BigNumberTests
    {
        [Test]
        public void Constructor_NormalizesAcrossAlphabetTiers()
        {
            var value = new BigNumber(1_500_000d);

            Assert.AreEqual(1.5d, value.Mantissa, 0.000001d);
            Assert.AreEqual(2, value.Tier);
            Assert.AreEqual("1.5b", NumberFormat.Compact(value));
        }

        [Test]
        public void Addition_AlignsDifferentTiers()
        {
            BigNumber result = new BigNumber(2d, 2) + new BigNumber(500d, 1);

            Assert.AreEqual(new BigNumber(2.5d, 2), result);
        }

        [Test]
        public void Subtraction_AndComparison_WorkAcrossTiers()
        {
            BigNumber result = new BigNumber(1d, 2) - new BigNumber(250d, 1);

            Assert.AreEqual(new BigNumber(750d, 1), result);
            Assert.IsTrue(new BigNumber(1d, 3) > new BigNumber(999d, 2));
        }

        [Test]
        public void Multiplication_NormalizesResult()
        {
            BigNumber result = new BigNumber(500d, 1) * 4d;

            Assert.AreEqual(new BigNumber(2d, 2), result);
        }

        [Test]
        public void Pow_BuildsGeometricValuesWithoutPrimitiveOverflow()
        {
            BigNumber result = BigNumber.Pow(1000d, 28);

            Assert.AreEqual(new BigNumber(1d, 28), result);
            Assert.AreEqual("1ab", NumberFormat.Compact(result));
        }

        [Test]
        public void Ratio_ReturnsUiFriendlyFraction()
        {
            double ratio = BigNumber.Ratio(new BigNumber(250d, 5), new BigNumber(1d, 6));

            Assert.AreEqual(0.25d, ratio, 0.000001d);
        }
    }
}
