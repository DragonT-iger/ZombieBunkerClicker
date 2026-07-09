using System;

namespace ZBD.Sim
{
    public enum Phase { Day, Night }

    public enum SimMode { Online, Offline }

    /// <summary>
    /// 게임의 전체 상태. 유니티 비의존 struct — Tick은 새 값을 반환한다(무할당).
    /// 난수는 결정론을 위해 xorshift 시드를 상태에 포함.
    /// </summary>
    [Serializable]
    public struct BunkerState
    {
        public int Day;
        public Phase Phase;
        public int TickInPhase;
        public long TotalTicks;

        public int Scrap;
        public int Ammo;
        public int WallHp;
        public int Zombies;

        public bool Breached;

        /// <summary>맨 앞 좀비의 남은 HP. 0이면 아직 데미지를 받지 않은 것 (온전한 HP).</summary>
        public int FrontZombieHp;

        // 업그레이드 레벨
        public int AttackLevel;
        public int WallLevel;
        public int TickLevel;
        public int AttackSpeedLevel;
        public int CritLevel;
        public int CritDamageLevel;
        public int AmmoLevel;
        public int ScrapLevel;
        public int AmmoCapLevel;
        public int ArmorLevel;
        public int RegenLevel;

        /// <summary>다음에 실행할 슬롯 인덱스.</summary>
        public int SlotCursor;

        /// <summary>보유(언락된) 매크로 슬롯 수. 실제 사용 수는 RoutineConfig가 이 안에서 조절.</summary>
        public int SlotCapacity;

        public uint RngState;

        /// <summary>발사 1회 데미지.</summary>
        public int AttackPower => SimBalance.BaseAttackPower + AttackLevel;

        /// <summary>업그레이드 반영된 벽 최대 HP.</summary>
        public int MaxWallHp => SimBalance.MaxWallHp + WallLevel * SimBalance.WallHpPerLevel;

        /// <summary>방어력 — 좀비 공격 1회당 받는 피해 감소량 (최소 피해 1은 남는다).</summary>
        public int Armor => ArmorLevel * SimBalance.ArmorPerLevel;

        /// <summary>체력 재생 1회당 회복량 (Lv0 = 재생 없음).</summary>
        public int WallRegen => RegenLevel * SimBalance.WallRegenPerLevel;

        /// <summary>매크로 자동 실행 간격 (틱). 하한 있음 — 실제 시간보다 빨라지지 않는다.</summary>
        public int AutoInterval =>
            Math.Max(SimBalance.MinAutoInterval,
                SimBalance.CommandInterval - TickLevel * SimBalance.AutoTicksPerLevel);

        /// <summary>자동 공격 간격 (틱). 공격 속도 업그레이드로 단축, 하한 있음.</summary>
        public int AttackInterval =>
            Math.Max(SimBalance.MinAttackInterval,
                SimBalance.BaseAttackInterval - AttackSpeedLevel * SimBalance.AttackSpeedTicksPerLevel);

        /// <summary>치명타 확률 (%). 상한 있음.</summary>
        public int CritChance =>
            Math.Min(SimBalance.CritChanceCap, CritLevel * SimBalance.CritChancePerLevel);

        /// <summary>치명타 데미지 배수 (%, 200 = x2). 업그레이드로 증가.</summary>
        public int CritDamagePercent =>
            SimBalance.BaseCritDamagePercent + CritDamageLevel * SimBalance.CritDamagePercentPerLevel;

        /// <summary>수동 수집(탭) 1회 획득 고철 — 직접 탭과 Tap 블록이 공유.</summary>
        public int TapGain => SimBalance.TapScrapGain + ScrapLevel * SimBalance.TapScrapPerLevel;

        /// <summary>탄약 수집 1회당 획득량.</summary>
        public int AmmoPerGather => SimBalance.AmmoGatherBase + AmmoLevel;

        /// <summary>탄약 보유 상한. 수집이 이 이상으로는 채우지 않는다.</summary>
        public int MaxAmmo => SimBalance.BaseAmmoCap + AmmoCapLevel * SimBalance.AmmoCapPerLevel;

        /// <summary>현재 날짜 기준 좀비 개체 HP. 날짜가 갈수록 단계적으로 강해진다.</summary>
        public int CurrentZombieHp =>
            SimBalance.ZombieBaseHp + (Day - 1) / SimBalance.ZombieHpPerDays;

        public static BunkerState NewGame(uint seed)
        {
            return new BunkerState
            {
                Day = 1,
                Phase = Phase.Day,
                TickInPhase = 0,
                TotalTicks = 0,
                Scrap = 10,
                Ammo = 6,
                WallHp = SimBalance.MaxWallHp,
                Zombies = 0,
                Breached = false,
                SlotCursor = 0,
                SlotCapacity = SimBalance.BaseSlotCapacity,
                RngState = seed == 0 ? 1u : seed,
            };
        }

        /// <summary>xorshift32. 상태를 갱신하며 [0, max) 반환.</summary>
        public int NextRandom(int max)
        {
            uint x = RngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            RngState = x;
            return (int)(x % (uint)max);
        }
    }
}
