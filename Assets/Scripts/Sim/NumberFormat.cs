using System.Globalization;

namespace ZBD.Sim
{
    /// <summary>
    /// idle 게임식 큰 수 축약 표기. 1,000배마다 알파벳이 하나 올라간다:
    /// 1000 = 1a, 10^6 = 1b, 10^9 = 1c … z 다음은 aa, ab처럼 자리를 늘린다.
    /// 유효숫자 3자리로 반올림 없이 잘라 표시한다 (12345 → "12.3a").
    /// </summary>
    public static class NumberFormat
    {
        public static string Compact(BigNumber value)
        {
            value = value.Normalized();
            if (value.Mantissa < 0d) return "-" + Compact(-value);
            if (value.Tier == 0) return FormatDigits(value.Mantissa);
            return FormatDigits(value.Mantissa) + Suffix(value.Tier);
        }

        public static string Compact(long value)
        {
            return Compact(new BigNumber(value));
        }

        static string FormatDigits(double value)
        {
            if (value >= 100d) return System.Math.Floor(value).ToString("0", CultureInfo.InvariantCulture);
            if (value >= 10d)
                return (System.Math.Floor(value * 10d) / 10d).ToString("0.#", CultureInfo.InvariantCulture);
            return (System.Math.Floor(value * 100d) / 100d).ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>tier(1부터) → a, b, … z, aa, ab … (엑셀 열 이름과 같은 방식).</summary>
        static string Suffix(int tier)
        {
            string suffix = "";
            int i = tier - 1;
            while (i >= 0)
            {
                suffix = (char)('a' + i % 26) + suffix;
                i = i / 26 - 1;
            }
            return suffix;
        }
    }
}
