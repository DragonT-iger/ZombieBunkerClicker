using System;

namespace ZBD.Sim
{
    public enum UpgradeKind
    {
        Attack,      // 공격 데미지: 발사 1회 데미지 +1
        Wall,        // 벙커 체력: 벽 최대 HP 증가 (현재 HP도 함께 회복)
        Tick,        // 자동 실행 틱: 매크로 실행 간격 -1틱 (하한 있음)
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
                case UpgradeKind.Tick: return s.TickLevel;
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

        /// <summary>고철 비용. 레벨마다 선형 증가.</summary>
        public static int Cost(in BunkerState s, UpgradeKind kind)
        {
            int level = LevelOf(in s, kind);
            return BaseCost(kind) * (level + 1);
        }

        static int BaseCost(UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Attack: return SimBalance.AttackUpgradeBaseCost;
                case UpgradeKind.Wall: return SimBalance.WallUpgradeBaseCost;
                case UpgradeKind.Tick: return SimBalance.TickUpgradeBaseCost;
                case UpgradeKind.AttackSpeed: return SimBalance.AttackSpeedUpgradeBaseCost;
                case UpgradeKind.Crit: return SimBalance.CritUpgradeBaseCost;
                case UpgradeKind.CritDamage: return SimBalance.CritDamageUpgradeBaseCost;
                case UpgradeKind.AmmoGather: return SimBalance.AmmoUpgradeBaseCost;
                case UpgradeKind.ScrapGain: return SimBalance.ScrapUpgradeBaseCost;
                case UpgradeKind.AmmoCap: return SimBalance.AmmoCapUpgradeBaseCost;
                case UpgradeKind.Armor: return SimBalance.ArmorUpgradeBaseCost;
                case UpgradeKind.Regen: return SimBalance.RegenUpgradeBaseCost;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        /// <summary>더 올릴 수 있는가 (간격류는 하한, 치명타는 확률 상한 도달 시 만렙).</summary>
        public static bool IsMaxed(in BunkerState s, UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Tick: return s.AutoInterval <= SimBalance.MinAutoInterval;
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
            if (IsMaxed(in s, kind)) return false;

            int cost = Cost(in s, kind);
            if (s.Scrap < cost) return false;

            s.Scrap -= cost;
            switch (kind)
            {
                case UpgradeKind.Attack:
                    s.AttackLevel++;
                    break;
                case UpgradeKind.Wall:
                    s.WallLevel++;
                    s.WallHp = Math.Min(s.MaxWallHp, s.WallHp + SimBalance.WallHpPerLevel);
                    break;
                case UpgradeKind.Tick:
                    s.TickLevel++;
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
            return true;
        }
    }
}
