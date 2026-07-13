using System;

namespace ZBD.Sim
{
    /// <summary>세션 전체에 고정되는 배경·규칙 테마.</summary>
    public enum SessionTheme { Day, Night }

    public enum SimMode { Online, Offline }

    /// <summary>
    /// 게임의 전체 상태. 유니티 비의존 struct — Tick은 새 값을 반환한다(무할당).
    /// 난수는 결정론을 위해 xorshift 시드를 상태에 포함.
    /// </summary>
    [Serializable]
    public struct BunkerState
    {
        /// <summary>V4 이하 세이브 마이그레이션용 레거시 날짜 값.</summary>
        public int Day;

        /// <summary>선택한 세션 테마. 기존 필드명을 유지해 구세이브와 호환한다.</summary>
        public SessionTheme Phase;

        /// <summary>세션 코드가 사용하는 테마 이름. 저장은 레거시 `Phase` 필드에 기록한다.</summary>
        public SessionTheme Theme
        {
            get => Phase;
            set => Phase = value;
        }

        /// <summary>현재 웨이브가 시작된 뒤 흐른 틱. 기존 필드명을 유지해 구세이브와 호환한다.</summary>
        public int TickInPhase;
        public long TotalTicks;
        public long SessionTicks;

        public bool SessionActive;
        public int Wave;
        public int WaveSize;

        public int Scrap;
        public int Ammo;
        public int WallHp;
        public int Zombies;

        /// <summary>메타 화폐 (기본). 벽 붕괴 시 도달 웨이브에 비례해 획득하며 사망해도 유지된다.</summary>
        public int Gold;

        /// <summary>메타 화폐 (희귀). 벽 붕괴 시 도달 웨이브 10마다 1개 — 사망해도 유지된다.</summary>
        public int RedCoins;

        /// <summary>직전 세션이 벽 붕괴로 종료되어 결과 화면을 표시해야 하는지 여부.</summary>
        public bool Breached;

        /// <summary>맨 앞 좀비의 남은 HP. 0이면 아직 데미지를 받지 않은 것 (온전한 HP).</summary>
        public int FrontZombieHp;

        /// <summary>자동 공격 충전량. 틱마다 AttackRate씩 차고 임계값에 닿으면 발사.</summary>
        public int AttackCharge;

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

        /// <summary>방어력 — 좀비 공격 피해 감소율 (%). 상한 있음, 최소 피해 1은 남는다.</summary>
        public int ArmorPercent =>
            Math.Min(SimBalance.ArmorPercentCap, ArmorLevel * SimBalance.ArmorPercentPerLevel);

        /// <summary>체력 재생 1회당 회복량 (Lv0 = 재생 없음).</summary>
        public int WallRegen => RegenLevel * SimBalance.WallRegenPerLevel;

        /// <summary>매크로 자동 실행 간격 (틱). 하한 있음 — 실제 시간보다 빨라지지 않는다.</summary>
        public int AutoInterval =>
            Math.Max(SimBalance.MinAutoInterval,
                SimBalance.CommandInterval - TickLevel * SimBalance.AutoTicksPerLevel);

        /// <summary>자동 공격 충전 속도 (초당 0.1발 단위). 레벨당 선형 증가, 상한 있음.</summary>
        public int AttackRate =>
            Math.Min(SimBalance.MaxAttackRate,
                SimBalance.BaseAttackRate + AttackSpeedLevel * SimBalance.AttackRatePerLevel);

        /// <summary>치명타 확률 (%). 상한 있음.</summary>
        public int CritChance =>
            Math.Min(SimBalance.CritChanceCap, CritLevel * SimBalance.CritChancePerLevel);

        /// <summary>치명타 데미지 배수 (%, 200 = x2). 업그레이드로 증가.</summary>
        public int CritDamagePercent =>
            SimBalance.BaseCritDamagePercent + CritDamageLevel * SimBalance.CritDamagePercentPerLevel;

        /// <summary>수동 수집(탭) 1회 획득 고철 — 직접 탭과 Tap 블록이 공유.</summary>
        public int TapGain => SimBalance.TapScrapGain + ScrapLevel * SimBalance.TapScrapPerLevel;

        /// <summary>탄약 배달 1회당 획득량. 상한 있음 — 최대 소모 속도와 맞춘 천장.</summary>
        public int AmmoPerGather =>
            Math.Min(SimBalance.MaxAmmoPerGather,
                SimBalance.AmmoGatherBase + AmmoLevel * SimBalance.AmmoGatherPerLevel);

        /// <summary>탄약 보유 상한. 배달이 이 이상으로는 채우지 않는다. 상한 있음.</summary>
        public int MaxAmmo =>
            Math.Min(SimBalance.MaxAmmoCap,
                SimBalance.BaseAmmoCap + AmmoCapLevel * SimBalance.AmmoCapPerLevel);

        /// <summary>현재 웨이브 기준 좀비 개체 HP. 웨이브가 갈수록 단계적으로 강해진다.</summary>
        public int CurrentZombieHp =>
            SimBalance.ZombieBaseHp
            + Math.Max(0, Wave - 1) / SimBalance.ZombieHpPerWaves;

        public static BunkerState NewGame(uint seed)
        {
            return new BunkerState
            {
                Day = 1,
                Phase = SessionTheme.Day,
                TickInPhase = 0,
                TotalTicks = 0,
                SessionTicks = 0,
                SessionActive = false,
                Wave = 0,
                WaveSize = 0,
                Scrap = SimBalance.StartingScrap,
                Ammo = SimBalance.BaseAmmoCap,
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
