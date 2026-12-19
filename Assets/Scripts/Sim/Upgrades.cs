using System;

namespace ZBD.Sim
{
    public enum OfflineUpgrade { Reward, Time }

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
        Pierce = 11,
        DoubleShot = 12,
        Knockback = 13,
        Blast = 14,
        Bounce = 15,
        Execute = 16,
        Burst = 17,
        Rage = 18,
        Thorns = 19,
        Repair = 20,
        Barrier = 21,
        Fence = 22,
        Dodge = 23,
        Shock = 24,
        LastStand = 25,
        Income = 26,
        Loot = 27,
        SupplyRate = 28,
        Conserve = 29,
        Lucky = 30,
        Recycle = 31,
        Supply = 32,
        Discount = 33,
        Interest = 34,
        Grenade = 35,
        Mine = 36,
        Turret = 37,
        Flame = 38,
        Sniper = 39,
        Freeze = 40,
        Gas = 41,
        Missile = 42,
        Drone = 43,
        Airstrike = 44,
    }

    /// <summary>업그레이드 비용 계산과 구매. 순수 로직 — 유니티 비의존.</summary>
    public static class Upgrades
    {
        public const int ExtraCount = (int)UpgradeKind.Airstrike - (int)UpgradeKind.Pierce + 1;
        public static bool IsUnlocked(in BunkerState s, UpgradeKind kind) =>
            SimBalance.UnlockLevel(kind) <= Math.Max(1, s.BunkerLevel);

        public static BigNumber StartLevelCost(in BunkerState s) =>
            (SimBalance.StartLevelGoldBase * BigNumber.Pow(SimBalance.StartLevelGoldGrowth,
                Math.Max(0, s.PermanentBunkerLevel - 1))).Ceiling();

        public static bool BuyStartLevel(ref BunkerState s)
        {
            if (s.SessionActive || s.Breached || s.PermanentBunkerLevel >= SimBalance.MaxBunkerLevel) return false;
            var price = StartLevelCost(in s);
            if (s.Gold < price) return false;
            s.Gold -= price;
            s.BunkerLevel = ++s.PermanentBunkerLevel;
            s.BunkerXp = 0;
            return true;
        }

        public static bool BuyXp(ref BunkerState s)
        {
            if (!s.SessionActive || s.BunkerLevel >= SimBalance.MaxBunkerLevel || s.Scrap < SimBalance.XpScrapPrice)
                return false;
            s.Scrap -= SimBalance.XpScrapPrice;
            EarnXp(ref s, SimBalance.XpBundle);
            return true;
        }

        public static void EarnXp(ref BunkerState s, int xp)
        {
            if (s.BunkerLevel >= SimBalance.MaxBunkerLevel) return;
            s.BunkerXp += xp;
            while (s.BunkerXp >= SimBalance.RequiredXp(s.BunkerLevel))
            {
                s.BunkerXp -= SimBalance.RequiredXp(s.BunkerLevel++);
                if (s.BunkerLevel >= SimBalance.MaxBunkerLevel) { s.BunkerXp = 0; break; }
            }
        }

        static int Extra(int[] levels, UpgradeKind kind)
        {
            int i = (int)kind - (int)UpgradeKind.Pierce;
            return levels != null && i >= 0 && i < levels.Length ? levels[i] : 0;
        }

        // 상태 복사본을 사용하는 오프라인 시뮬레이션이 원본을 바꾸지 않도록 구매 시에만 복사한다.
        static void Increase(ref int[] levels, UpgradeKind kind)
        {
            var copy = new int[ExtraCount];
            if (levels != null) Array.Copy(levels, copy, Math.Min(levels.Length, copy.Length));
            copy[(int)kind - (int)UpgradeKind.Pierce]++;
            levels = copy;
        }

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
                default: return Extra(s.ExtraLevels, kind);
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
                default: return Extra(s.ExtraLevels, kind) + Extra(s.PermanentExtras, kind);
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
                default: return Extra(s.PermanentExtras, kind);
            }
        }

        /// <summary>고철 비용. 현재 런 구매 횟수를 기준으로 계산한다.</summary>
        public static BigNumber Cost(in BunkerState s, UpgradeKind kind)
        {
            // 자동 실행 속도는 레드코인 상점 전용 업그레이드다.
            if (kind == UpgradeKind.Tick) return BigNumber.Zero;
            double discount = 1 - 0.04 * s.Rank(UpgradeKind.Discount);
            if (kind == UpgradeKind.ScrapGain)
            {
                double purchases = s.ScrapLevel;
                double baseGain = SimBalance.TapScrapGain + purchases * SimBalance.TapScrapPerLevel;
                double taps = SimBalance.ScrapFirstPurchaseTaps + purchases * SimBalance.ScrapExtraTapsPerPurchase;
                return new BigNumber(baseGain * taps * discount).Ceiling();
            }

            int level = LevelOf(in s, kind);
            return (new BigNumber(BaseCost(kind)) * BigNumber.Pow(CostGrowth(kind), level) * discount).Ceiling();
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
                default: return 20 + SimBalance.UnlockLevel(kind) * 5;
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
                default: return SimBalance.ExtraCostGrowth;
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
                default: return kind >= UpgradeKind.Pierce && s.Rank(kind) >= SimBalance.ExtraMaxRank;
            }
        }

        /// <summary>구매 시도. 성공하면 갱신된 상태와 true.</summary>
        public static bool TryBuy(ref BunkerState s, UpgradeKind kind)
        {
            // 일반 고철 상점에서는 자동 실행 속도를 구매할 수 없다.
            if (!IsUnlocked(in s, kind)) return false;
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
            if (IsUnlocked(in s, kind) && !IsMaxed(in s, kind)) ApplyLevel(ref s, kind);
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
                default:
                    Increase(ref s.ExtraLevels, kind);
                    if (kind == UpgradeKind.Barrier) s.BarrierHp += s.MaxWallHp * 0.1;
                    break;
            }
        }

        public static int OfflineCost(in BunkerState s, OfflineUpgrade kind)
        {
            int level = kind switch
            {
                OfflineUpgrade.Reward when s.OfflineRewardLevel < SimBalance.OfflineMaxRewardLevel => s.OfflineRewardLevel,
                OfflineUpgrade.Time when s.OfflineTimeLevel < SimBalance.OfflineMaxTimeLevel => s.OfflineTimeLevel,
                _ => -1
            };
            return level < 0 ? 0 : SimBalance.OfflineFirstCost + level * SimBalance.OfflineCostStep;
        }

        public static bool TryBuyOffline(ref BunkerState s, OfflineUpgrade kind)
        {
            int cost = OfflineCost(in s, kind);
            if (s.SessionActive || cost <= 0 || s.RedCoins < cost) return false;
            s.RedCoins -= cost;
            if (kind == OfflineUpgrade.Reward) s.OfflineRewardLevel++;
            else s.OfflineTimeLevel++;
            return true;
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
            if (s.SessionActive || !IsUnlocked(in s, kind) || IsMaxed(in s, kind)) return false;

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
                default: Increase(ref s.PermanentExtras, kind); break;
            }
            return true;
        }
    }
}
