using System;

namespace ZBD.Sim
{
    /// <summary>웨이브에 따른 시간대. 기존 저장 값 Day=0, Night=1을 유지한다.</summary>
    public enum SessionTheme { Day, Night, Dusk, Dawn }

    public enum SimMode { Online, Offline }

    /// <summary>
    /// 게임의 전체 상태. 유니티 비의존 struct.
    /// 난수와 개별 좀비 상태를 포함해 온라인·오프라인이 같은 틱 결과를 재현한다.
    /// </summary>
    [Serializable]
    public struct BunkerState
    {
        public int BunkerLevel, BunkerXp, PermanentBunkerLevel;
        public int[] ExtraLevels, PermanentExtras;
        public int Shots, RepairCooldown, MineCooldown, LastStandUses, RecycleCounter;
        public BigNumber BarrierHp;
        public int Rank(UpgradeKind kind) => Upgrades.TotalLevelOf(in this, kind);

        /// <summary>V4 이하 세이브 마이그레이션용 레거시 날짜 값.</summary>
        public int Day;

        /// <summary>이전 세이브의 고정 테마. 현재 시간대 계산에는 사용하지 않는다.</summary>
        public SessionTheme Phase;

        public SessionTheme Theme => Wave <= 0 ? SessionTheme.Day : ((Wave - 1) % 4) switch
        {
            0 => SessionTheme.Day,
            1 => SessionTheme.Dusk,
            2 => SessionTheme.Night,
            _ => SessionTheme.Dawn,
        };

        /// <summary>현재 웨이브가 시작된 뒤 흐른 틱. 기존 필드명을 유지해 구세이브와 호환한다.</summary>
        public int TickInPhase;
        public long TotalTicks;
        public long SessionTicks;

        public bool SessionActive;
        public int Wave;
        public int WaveSize;
        public int LastRunWave;
        public int HighestWave;
        public int ClaimedPassMask;

        public bool PassClaimed(int index) => (ClaimedPassMask & (1 << index)) != 0;

        public bool TryClaimPass(int index)
        {
            if (SessionActive || index < 0 || index >= SimBalance.PassCount ||
                HighestWave < (index + 1) * SimBalance.PassStep || PassClaimed(index)) return false;
            var (red, amount) = SimBalance.PassReward(index);
            if (red)
            {
                if (RedCoins > int.MaxValue - amount) return false;
                RedCoins += amount;
            }
            else Gold += amount;
            ClaimedPassMask |= 1 << index;
            return true;
        }
        public int LastRunRedCoins;

        public BigNumber Scrap;
        public int Ammo;
        public BigNumber WallHp;
        public int Zombies;

        /// <summary>활성 좀비 개별 상태. 앞의 Zombies개만 유효하며 배열 뒤쪽은 재사용 용량이다.</summary>
        public ZombieState[] ZombieAgents;

        /// <summary>좀비 오브젝트와 시뮬레이션 이벤트를 연결하는 다음 고유 ID.</summary>
        public int NextZombieId;

        /// <summary>메타 화폐. 벽 붕괴 시 완료 웨이브의 지수 보상으로 획득하며 사망해도 유지된다.</summary>
        public BigNumber Gold;

        /// <summary>전투 정산으로 얻는 영구 자동화 강화용 화폐.</summary>
        public int RedCoins;

        /// <summary>레드코인으로 구매한 영구 자동 실행 속도 레벨. 사망해도 유지된다.</summary>
        public int RedCoinAutoSpeedLevel;
        public int OfflineRewardLevel, OfflineTimeLevel;
        public int OfflineGoldTenths, OfflineRedTenths;
        public int OfflineRewardTenths => SimBalance.OfflineBaseTenths + OfflineRewardLevel;
        public int OfflineSeconds => SimBalance.OfflineBaseSeconds + OfflineTimeLevel * SimBalance.OfflineStepSeconds;

        /// <summary>직전 세션이 벽 붕괴로 종료되어 결과 화면을 표시해야 하는지 여부.</summary>
        public bool Breached;

        /// <summary>V7 세이브 호환 및 HUD용 가장 가까운 좀비 HP 미러. 실제 HP는 ZombieAgents가 소유한다.</summary>
        public BigNumber FrontZombieHp;

        /// <summary>자동 공격 충전량. 틱마다 AttackRate씩 차고 임계값에 닿으면 발사.</summary>
        public int AttackCharge;
        // 배열 순서는 사망으로 바뀔 수 있으므로 주포 표적은 개체 ID로 유지한다.
        public int MainTargetId;

        /// <summary>매크로 실행 충전량. 틱마다 AutoRate만큼 차며 임계값에서 슬롯 하나를 실행한다.</summary>
        public int AutoCharge;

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

        // 골드로 올리는 영구 시작 레벨. 런 가격에는 영향을 주지 않고 실제 스탯에만 합산한다.
        public int PermanentAttackLevel;
        public int PermanentWallLevel;
        public int PermanentTickLevel;
        public int PermanentAttackSpeedLevel;
        public int PermanentCritLevel;
        public int PermanentCritDamageLevel;
        public int PermanentAmmoLevel;
        public int PermanentScrapLevel;
        public int PermanentAmmoCapLevel;
        public int PermanentArmorLevel;
        public int PermanentRegenLevel;

        /// <summary>다음에 실행할 슬롯 인덱스.</summary>
        public int SlotCursor;

        /// <summary>보유(언락된) 매크로 슬롯 수. 실제 사용 수는 RoutineConfig가 이 안에서 조절.</summary>
        public int SlotCapacity;

        public uint RngState;

        /// <summary>발사 1회 데미지.</summary>
        public BigNumber AttackPower => SimBalance.BaseAttackPower + AttackLevel + PermanentAttackLevel;

        /// <summary>업그레이드 반영된 벽 최대 HP.</summary>
        public BigNumber MaxWallHp => SimBalance.MaxWallHp
            + (WallLevel + PermanentWallLevel) * SimBalance.WallHpPerLevel;

        /// <summary>방어력 — 좀비의 개별 타격 피해 감소율 (%). 상한이 있어 타격 피해가 0이 되지 않는다.</summary>
        public int ArmorPercent =>
            Math.Min(SimBalance.ArmorPercentCap,
                (ArmorLevel + PermanentArmorLevel) * SimBalance.ArmorPercentPerLevel);

        /// <summary>체력 재생 1회당 회복량 (Lv0 = 재생 없음).</summary>
        public BigNumber WallRegen =>
            (RegenLevel + PermanentRegenLevel) * SimBalance.WallRegenPerLevel;

        /// <summary>자동 실행 충전 속도. 1 = 초당 0.1회.</summary>
        public int AutoRate => Math.Min(SimBalance.MaxAutoLevel,
            SimBalance.BaseAutoLevel + RedCoinAutoSpeedLevel)
            * SimBalance.AutoRatePerLevel;

        /// <summary>유저에게 표시하는 초당 자동 실행 횟수.</summary>
        public double AutoExecutionsPerSecond => AutoRate / (double)SimBalance.AutoRateScale;

        /// <summary>현재 속도에서 첫 실행까지 필요한 대략적인 틱 수. UI·테스트 호환용 파생값.</summary>
        public int AutoInterval =>
            Math.Max(1, (SimBalance.AutoChargeThreshold + AutoRate - 1) / AutoRate);

        /// <summary>자동 공격 충전 속도 (초당 0.1발 단위). 레벨당 선형 증가, 상한 있음.</summary>
        public int AttackRate =>
            Math.Min(SimBalance.MaxAttackRate,
                SimBalance.BaseAttackRate
                + (AttackSpeedLevel + PermanentAttackSpeedLevel) * SimBalance.AttackRatePerLevel);

        /// <summary>치명타 확률 (%). 상한 있음.</summary>
        public int CritChance =>
            Math.Min(SimBalance.CritChanceCap,
                (CritLevel + PermanentCritLevel) * SimBalance.CritChancePerLevel);

        /// <summary>치명타 데미지 배수 (%, 200 = x2). 업그레이드로 증가.</summary>
        public int CritDamagePercent =>
            SimBalance.BaseCritDamagePercent
            + (CritDamageLevel + PermanentCritDamageLevel) * SimBalance.CritDamagePercentPerLevel;

        /// <summary>수동 수집(탭) 1회 획득 고철 — 직접 탭과 Tap 블록이 공유.</summary>
        public BigNumber TapGain => SimBalance.TapScrapGain
            + (ScrapLevel + PermanentScrapLevel) * SimBalance.TapScrapPerLevel;

        /// <summary>탄약 배달 1회당 획득량. 상한 있음 — 최대 소모 속도와 맞춘 천장.</summary>
        public int AmmoPerGather =>
            Math.Min(SimBalance.MaxAmmoPerGather,
                SimBalance.AmmoGatherBase
                + (AmmoLevel + PermanentAmmoLevel) * SimBalance.AmmoGatherPerLevel);

        /// <summary>탄약 보유 상한. 배달이 이 이상으로는 채우지 않는다. 상한 있음.</summary>
        public int MaxAmmo =>
            Math.Min(SimBalance.MaxAmmoCap,
                SimBalance.BaseAmmoCap
                + (AmmoCapLevel + PermanentAmmoCapLevel) * SimBalance.AmmoCapPerLevel);

        /// <summary>현재 웨이브 기준 좀비 개체 HP. 웨이브마다 고정 배율로 지수 성장한다.</summary>
        public BigNumber CurrentZombieHp =>
            BigNumber.Pow(SimBalance.ZombieHpGrowthPerWave, Math.Max(0, Wave - 1))
            * SimBalance.ZombieBaseHp;

        /// <summary>현재 웨이브 기준 좀비 한 마리의 벽 공격 피해. 웨이브마다 고정 배율로 지수 성장한다.</summary>
        public BigNumber CurrentZombieAttackDamage =>
            BigNumber.Pow(SimBalance.ZombieAttackDamageGrowthPerWave, Math.Max(0, Wave - 1))
            * SimBalance.ZombieAttackDamage;

        public static BunkerState NewGame(uint seed)
        {
            return new BunkerState
            {
                BunkerLevel = 1, PermanentBunkerLevel = 1,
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
                ZombieAgents = Array.Empty<ZombieState>(),
                NextZombieId = 1,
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
