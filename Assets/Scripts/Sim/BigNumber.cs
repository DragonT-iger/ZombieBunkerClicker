using System;

namespace ZBD.Sim
{
    /// <summary>
    /// idle 게임용 큰 수. 1000진 지수(Tier)를 사용한다.
    /// Tier 0은 일반 숫자, 1은 a, 2는 b, 27은 aa다.
    /// </summary>
    [Serializable]
    public struct BigNumber : IComparable<BigNumber>, IEquatable<BigNumber>
    {
        const double TierBase = 1000d;

        public double Mantissa;
        public int Tier;

        public static readonly BigNumber Zero = new BigNumber(0d);
        public static readonly BigNumber One = new BigNumber(1d);

        public BigNumber(double value)
        {
            Mantissa = value;
            Tier = 0;
            NormalizeInPlace();
        }

        public BigNumber(double mantissa, int tier)
        {
            Mantissa = mantissa;
            Tier = Math.Max(0, tier);
            NormalizeInPlace();
        }

        public bool IsZero => Mantissa == 0d;

        public BigNumber Normalized()
        {
            var value = this;
            value.NormalizeInPlace();
            return value;
        }

        public static BigNumber Pow(double value, int exponent)
        {
            if (exponent == 0) return One;
            if (value <= 0d) throw new ArgumentOutOfRangeException(nameof(value));

            double tierValue = Math.Log(value) * exponent / Math.Log(TierBase);
            if (double.IsPositiveInfinity(tierValue) || tierValue >= int.MaxValue)
                return new BigNumber(999.999999999999d, int.MaxValue);

            int tier = Math.Max(0, (int)Math.Floor(tierValue));
            double mantissa = Math.Pow(TierBase, tierValue - tier);
            return new BigNumber(mantissa, tier);
        }

        public static BigNumber Min(BigNumber a, BigNumber b) => a <= b ? a : b;
        public static BigNumber Max(BigNumber a, BigNumber b) => a >= b ? a : b;

        /// <summary>두 양수의 비율. UI 게이지처럼 0~1 근처의 값이 필요한 경우 사용.</summary>
        public static double Ratio(BigNumber numerator, BigNumber denominator)
        {
            numerator = numerator.Normalized();
            denominator = denominator.Normalized();
            if (denominator.IsZero) return 0d;

            int tierDelta = numerator.Tier - denominator.Tier;
            if (tierDelta > 102) return double.PositiveInfinity;
            if (tierDelta < -102) return 0d;
            return numerator.Mantissa / denominator.Mantissa * Math.Pow(TierBase, tierDelta);
        }

        public BigNumber Ceiling()
        {
            var value = Normalized();
            if (value.Tier == 0) value.Mantissa = Math.Ceiling(value.Mantissa);
            return value;
        }

        public int CompareTo(BigNumber other)
        {
            BigNumber a = Normalized();
            BigNumber b = other.Normalized();
            int signA = Math.Sign(a.Mantissa);
            int signB = Math.Sign(b.Mantissa);
            if (signA != signB) return signA.CompareTo(signB);
            if (signA == 0) return 0;

            int tierCompare = a.Tier.CompareTo(b.Tier);
            if (tierCompare != 0) return signA > 0 ? tierCompare : -tierCompare;
            return a.Mantissa.CompareTo(b.Mantissa);
        }

        public bool Equals(BigNumber other) => CompareTo(other) == 0;
        public override bool Equals(object obj) => obj is BigNumber other && Equals(other);

        public override int GetHashCode()
        {
            BigNumber value = Normalized();
            unchecked
            {
                return (value.Mantissa.GetHashCode() * 397) ^ value.Tier;
            }
        }

        public override string ToString() => NumberFormat.Compact(this);

        public static implicit operator BigNumber(int value) => new BigNumber(value);
        public static implicit operator BigNumber(long value) => new BigNumber(value);
        public static implicit operator BigNumber(double value) => new BigNumber(value);

        public static BigNumber operator +(BigNumber a, BigNumber b)
        {
            a = a.Normalized();
            b = b.Normalized();
            if (a.IsZero) return b;
            if (b.IsZero) return a;

            int tier = Math.Max(a.Tier, b.Tier);
            double left = ScaleDown(a.Mantissa, tier - a.Tier);
            double right = ScaleDown(b.Mantissa, tier - b.Tier);
            return new BigNumber(left + right, tier);
        }

        public static BigNumber operator -(BigNumber value) => new BigNumber(-value.Mantissa, value.Tier);
        public static BigNumber operator -(BigNumber a, BigNumber b) => a + -b;

        public static BigNumber operator *(BigNumber a, BigNumber b)
        {
            a = a.Normalized();
            b = b.Normalized();
            if (a.IsZero || b.IsZero) return Zero;
            long tier = (long)a.Tier + b.Tier;
            return new BigNumber(a.Mantissa * b.Mantissa,
                tier >= int.MaxValue ? int.MaxValue : (int)tier);
        }

        public static BigNumber operator *(BigNumber value, double multiplier) =>
            new BigNumber(value.Mantissa * multiplier, value.Tier);

        public static BigNumber operator *(double multiplier, BigNumber value) => value * multiplier;

        public static BigNumber operator /(BigNumber value, double divisor)
        {
            if (divisor == 0d) throw new DivideByZeroException();
            return new BigNumber(value.Mantissa / divisor, value.Tier);
        }

        public static bool operator ==(BigNumber a, BigNumber b) => a.Equals(b);
        public static bool operator !=(BigNumber a, BigNumber b) => !a.Equals(b);
        public static bool operator <(BigNumber a, BigNumber b) => a.CompareTo(b) < 0;
        public static bool operator >(BigNumber a, BigNumber b) => a.CompareTo(b) > 0;
        public static bool operator <=(BigNumber a, BigNumber b) => a.CompareTo(b) <= 0;
        public static bool operator >=(BigNumber a, BigNumber b) => a.CompareTo(b) >= 0;

        static double ScaleDown(double mantissa, int tiers)
        {
            if (tiers <= 0) return mantissa;
            if (tiers > 102) return 0d;
            return mantissa / Math.Pow(TierBase, tiers);
        }

        void NormalizeInPlace()
        {
            if (double.IsNaN(Mantissa) || double.IsInfinity(Mantissa))
                throw new ArgumentException("가수는 유한한 숫자여야 합니다.");
            if (Tier < 0) Tier = 0;
            if (Mantissa == 0d)
            {
                Tier = 0;
                return;
            }

            double abs = Math.Abs(Mantissa);
            while (abs >= TierBase && Tier < int.MaxValue)
            {
                Mantissa /= TierBase;
                Tier++;
                abs /= TierBase;
            }

            while (abs < 1d && Tier > 0)
            {
                Mantissa *= TierBase;
                Tier--;
                abs *= TierBase;
            }
        }
    }
}
