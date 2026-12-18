using System;

namespace ZBD.Sim
{
    public enum UpgradeKind
    {
        Attack,      // 공격 데미지: 발사 1회 데미지 +1
        Wall,        // 벙커 체력: 벽 최대 HP 증가 (현재 HP도 함께 회복)
        Tick,        // 레드코인 상점의 영구 자동 실행 속도 (고철 TryBuy에서는 구매 불가)
        AttackSpeed, // 공격 속도: 초당 공격 횟수 선형 증가 (상한 있음)
        Crit,        // 치명타 확률: 발사가 치명타가 될 확률 증가 (상한 있음)
        CritDamage,  // 치명타 데미지: 치명타 시 데미지 배수 증가
        AmmoGather,  // 탄약 수집: 주기적 탄약 획득량 +1
        ScrapGain,   // 고철 수집: 수동 수집(탭) 1회 획득량 증가
        AmmoCap,     // 탄약 최대치: 탄약 보유 상한 증가
        Armor,       // 방어력: 좀비 공격 피해 % 감소 (상한 있음)
        Regen,       // 체력 재생: 주기적 벽 HP 회복량 증가
    }

    /// <summary>업그레이드 비용 계산과 구매. 순수 로직 — 유니티 비의존.</summary>
    public static class Upgrades
    {
        public static int LevelOf(in BunkerState s, UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Attack: return s.AttackLevel;
                case UpgradeKind.Wall: return s.WallLevel;
                case UpgradeKind.Tick: return s.RedCoinAutoSpeedLevel;
                case UpgradeKind.AttackSpeed: return s.AttackSpeedLevel;
                case UpgradeKind.Crit: return s.CritLevel;
                case UpgradeKind.CritDamage: return s.CritDamageLevel;
                case UpgradeKind.AmmoGather: return s.AmmoLevel;
                case UpgradeKind.ScrapGain: return s.ScrapLevel;
                case UpgradeKind.AmmoCap: return s.AmmoCapLevel;
                case UpgradeKind.Armor: return s.ArmorLevel;
                case UpgradeKind.Regen: return s.RegenLevel;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>실제 스탯에 적용되는 영구 시작 레벨 + 현재 런 레벨.</summary>
        public static int TotalLevelOf(in BunkerState s, UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Attack: return s.PermanentAttackLevel + s.AttackLevel;
                case UpgradeKind.Wall: return s.PermanentWallLevel + s.WallLevel;
                case UpgradeKind.Tick:
                    return Math.Min(SimBalance.MaxAutoLevel,
                        SimBalance.BaseAutoLevel + s.RedCoinAutoSpeedLevel);
                case UpgradeKind.AttackSpeed: return s.PermanentAttackSpeedLevel + s.AttackSpeedLevel;
                case UpgradeKind.Crit: return s.PermanentCritLevel + s.CritLevel;
                case UpgradeKind.CritDamage: return s.PermanentCritDamageLevel + s.CritDamageLevel;
                case UpgradeKind.AmmoGather: return s.PermanentAmmoLevel + s.AmmoLevel;
                case UpgradeKind.ScrapGain: return s.PermanentScrapLevel + s.ScrapLevel;
                case UpgradeKind.AmmoCap: return s.PermanentAmmoCapLevel + s.AmmoCapLevel;
                case UpgradeKind.Armor: return s.PermanentArmorLevel + s.ArmorLevel;
                case UpgradeKind.Regen: return s.PermanentRegenLevel + s.RegenLevel;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        public static int PermanentLevelOf(in BunkerState s, UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Attack: return s.PermanentAttackLevel;
                case UpgradeKind.Wall: return s.PermanentWallLevel;
                case UpgradeKind.Tick: return 0;
                case UpgradeKind.AttackSpeed: return s.PermanentAttackSpeedLevel;
                case UpgradeKind.Crit: return s.PermanentCritLevel;
                case UpgradeKind.CritDamage: return s.PermanentCritDamageLevel;
                case UpgradeKind.AmmoGather: return s.PermanentAmmoLevel;
                case UpgradeKind.ScrapGain: return s.PermanentScrapLevel;
                case UpgradeKind.AmmoCap: return s.PermanentAmmoCapLevel;
                case UpgradeKind.Armor: return s.PermanentArmorLevel;
                case UpgradeKind.Regen: return s.PermanentRegenLevel;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>고철 비용. 현재 런 레벨에 따라 기하급수적으로 증가한다.</summary>
        public static BigNumber Cost(in BunkerState s, UpgradeKind kind)
        {
            // 자동 실행 속도는 레드코인 상점 전용 업그레이드다.
            if (kind == UpgradeKind.Tick) return BigNumber.Zero;
            if (kind == UpgradeKind.ScrapGain)
                return (s.TapGain * SimBalance.ScrapUpgradeTapCount).Ceiling();

            int level = LevelOf(in s, kind);
            return (new BigNumber(BaseCost(kind)) * BigNumber.Pow(CostGrowth(kind), level)).Ceiling();
        }

        static int BaseCost(UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Attack: return SimBalance.AttackUpgradeBaseCost;
                case UpgradeKind.Wall: return SimBalance.WallUpgradeBaseCost;
                case UpgradeKind.AttackSpeed: return SimBalance.AttackSpeedUpgradeBaseCost;
                case UpgradeKind.Crit: return SimBalance.CritUpgradeBaseCost;
                case UpgradeKind.CritDamage: return SimBalance.CritDamageUpgradeBaseCost;
                case UpgradeKind.AmmoGather: return SimBalance.AmmoUpgradeBaseCost;
                case UpgradeKind.AmmoCap: return SimBalance.AmmoCapUpgradeBaseCost;
                case UpgradeKind.Armor: return SimBalance.ArmorUpgradeBaseCost;
                case UpgradeKind.Regen: return SimBalance.RegenUpgradeBaseCost;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        static double CostGrowth(UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Attack: return SimBalance.AttackUpgradeCostGrowth;
                case UpgradeKind.Wall: return SimBalance.WallUpgradeCostGrowth;
                case UpgradeKind.AttackSpeed: return SimBalance.AttackSpeedUpgradeCostGrowth;
                case UpgradeKind.Crit: return SimBalance.CritUpgradeCostGrowth;
                case UpgradeKind.CritDamage: return SimBalance.CritDamageUpgradeCostGrowth;
                case UpgradeKind.AmmoGather: return SimBalance.AmmoUpgradeCostGrowth;
                case UpgradeKind.AmmoCap: return SimBalance.AmmoCapUpgradeCostGrowth;
                case UpgradeKind.Armor: return SimBalance.ArmorUpgradeCostGrowth;
                case UpgradeKind.Regen: return SimBalance.RegenUpgradeCostGrowth;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>더 올릴 수 있는가 (간격류는 하한, 치명타는 확률 상한 도달 시 만렙).</summary>
        public static bool IsMaxed(in BunkerState s, UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Tick:
                    return TotalLevelOf(in s, UpgradeKind.Tick) >= SimBalance.MaxAutoLevel;
                case UpgradeKind.AttackSpeed: return s.AttackRate >= SimBalance.MaxAttackRate;
                case UpgradeKind.AmmoGather: return s.AmmoPerGather >= SimBalance.MaxAmmoPerGather;
                case UpgradeKind.AmmoCap: return s.MaxAmmo >= SimBalance.MaxAmmoCap;
                case UpgradeKind.Armor: return s.ArmorPercent >= SimBalance.ArmorPercentCap;
                case UpgradeKind.Crit: return s.CritChance >= SimBalance.CritChanceCap;
                default: return false;
            }
        }

        /// <summary>구매 시도. 성공하면 갱신된 상태와 true.</summary>
        public static bool TryBuy(ref BunkerState s, UpgradeKind kind)
        {
            // 일반 고철 상점에서는 자동 실행 속도를 구매할 수 없다.
            if (kind == UpgradeKind.Tick) return false;
            if (IsMaxed(in s, kind)) return false;

            BigNumber cost = Cost(in s, kind);
            if (s.Scrap < cost) return false;

            s.Scrap -= cost;
            ApplyLevel(ref s, kind);
            return true;
        }

        /// <summary>상점의 다음 수치 표시용. 실제 구매와 같은 레벨 증가를 복사본에만 적용한다.</summary>
        public static BunkerState PreviewLevel(BunkerState s, UpgradeKind kind)
        {
            if (kind != UpgradeKind.Tick && !IsMaxed(in s, kind)) ApplyLevel(ref s, kind);
            return s;
        }

        static void ApplyLevel(ref BunkerState s, UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Attack:
                    s.AttackLevel++;
                    break;
                case UpgradeKind.Wall:
                    s.WallLevel++;
                    s.WallHp = BigNumber.Min(s.MaxWallHp, s.WallHp + SimBalance.WallHpPerLevel);
                    break;
                case UpgradeKind.AttackSpeed:
                    s.AttackSpeedLevel++;
                    break;
                case UpgradeKind.Crit:
                    s.CritLevel++;
                    break;
                case UpgradeKind.CritDamage:
                    s.CritDamageLevel++;
                    break;
                case UpgradeKind.AmmoGather:
                    s.AmmoLevel++;
                    break;
                case UpgradeKind.ScrapGain:
                    s.ScrapLevel++;
                    break;
                case UpgradeKind.AmmoCap:
                    s.AmmoCapLevel++;
                    break;
                case UpgradeKind.Armor:
                    s.ArmorLevel++;
                    break;
                case UpgradeKind.Regen:
                    s.RegenLevel++;
                    break;
            }
        }

        public static int AutoExecutionRedCoinCost(in BunkerState s)
        {
            if (IsMaxed(in s, UpgradeKind.Tick)) return 0;

            double raw = SimBalance.AutoExecutionRedCoinBaseCost
                * Math.Pow(SimBalance.AutoExecutionRedCoinCostGrowth, s.RedCoinAutoSpeedLevel);
            if (raw >= int.MaxValue) return int.MaxValue;
            return Math.Max(1, (int)Math.Ceiling(raw));
        }

        /// <summary>레드코인을 소비해 영구 자동 실행 속도를 한 레벨 올린다.</summary>
        public static bool TryBuyAutoExecutionWithRedCoins(ref BunkerState s)
        {
            if (IsMaxed(in s, UpgradeKind.Tick)) return false;

            int cost = AutoExecutionRedCoinCost(in s);
            if (cost <= 0 || s.RedCoins < cost) return false;

            s.RedCoins -= cost;
            s.RedCoinAutoSpeedLevel++;
            return true;
        }

        public static BigNumber PermanentGoldCost(in BunkerState s, UpgradeKind kind)
        {
            if (kind == UpgradeKind.Tick) return BigNumber.Zero;
            return (new BigNumber(SimBalance.PermanentUpgradeGoldBaseCost)
                * BigNumber.Pow(SimBalance.PermanentUpgradeGoldCostGrowth,
                    PermanentLevelOf(in s, kind))).Ceiling();
        }

        /// <summary>골드를 소비해 기본 업그레이드의 영구 시작 레벨을 한 단계 올린다.</summary>
        public static bool TryBuyPermanentWithGold(ref BunkerState s, UpgradeKind kind)
        {
            if (kind == UpgradeKind.Tick || IsMaxed(in s, kind)) return false;

            BigNumber cost = PermanentGoldCost(in s, kind);
            if (s.Gold < cost) return false;
            s.Gold -= cost;

            switch (kind)
            {
                case UpgradeKind.Attack: s.PermanentAttackLevel++; break;
                case UpgradeKind.Wall:
                    s.PermanentWallLevel++;
                    s.WallHp = BigNumber.Min(s.MaxWallHp, s.WallHp + SimBalance.WallHpPerLevel);
                    break;
                case UpgradeKind.AttackSpeed: s.PermanentAttackSpeedLevel++; break;
                case UpgradeKind.Crit: s.PermanentCritLevel++; break;
                case UpgradeKind.CritDamage: s.PermanentCritDamageLevel++; break;
                case UpgradeKind.AmmoGather: s.PermanentAmmoLevel++; break;
                case UpgradeKind.ScrapGain: s.PermanentScrapLevel++; break;
                case UpgradeKind.AmmoCap: s.PermanentAmmoCapLevel++; break;
                case UpgradeKind.Armor: s.PermanentArmorLevel++; break;
                case UpgradeKind.Regen: s.PermanentRegenLevel++; break;
                default: return false;
            }
            return true;
        }
    }
}
