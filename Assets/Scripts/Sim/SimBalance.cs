namespace ZBD.Sim
{
    /// <summary>모든 밸런스 상수. 틱 = 0.1초 기준 (TicksPerSecond 참조). 간격류 상수는 전부 틱 단위.</summary>
    public static class SimBalance
    {
        public static readonly (UpgradeKind kind, int period, double multiplier)[] Support =
        {
            (UpgradeKind.Grenade, 80, 1.5),
            (UpgradeKind.Turret, 30, 0.8),
            (UpgradeKind.Flame, 10, 0.4),
            (UpgradeKind.Sniper, 60, 3.0),
            (UpgradeKind.Gas, 20, 0.35),
            (UpgradeKind.Missile, 100, 2.5),
            (UpgradeKind.Drone, 15, 0.5),
            (UpgradeKind.Airstrike, 200, 3.0)
        };
        public const int XpBundle = 10, XpScrapPrice = 20;
        public const int StartLevelGoldBase = 5;
        public const double StartLevelGoldGrowth = 1.6;
        public const int MaxBunkerLevel = 35;
        public const int KillXp = 2, BossXp = 15, WaveXp = 12;
        public static int RequiredXp(int level) => 12 + (level - 1) * 12 + (level - 1) * (level - 1);
        public const int ExtraMaxRank = 10;
        public const double ExtraCostGrowth = 1.55;
        public static int UnlockLevel(UpgradeKind kind) => kind switch
        {
            UpgradeKind.Attack => 1,
            UpgradeKind.AttackSpeed => 1,
            UpgradeKind.Crit => 3,
            UpgradeKind.CritDamage => 4,
            UpgradeKind.Pierce => 6,
            UpgradeKind.DoubleShot => 8,
            UpgradeKind.Knockback => 10,
            UpgradeKind.Blast => 13,
            UpgradeKind.Bounce => 16,
            UpgradeKind.Execute => 21,
            UpgradeKind.Burst => 27,
            UpgradeKind.Rage => 33,
            UpgradeKind.Wall => 1,
            UpgradeKind.Armor => 2,
            UpgradeKind.Regen => 4,
            UpgradeKind.Thorns => 9,
            UpgradeKind.Repair => 12,
            UpgradeKind.Barrier => 14,
            UpgradeKind.Fence => 17,
            UpgradeKind.Dodge => 22,
            UpgradeKind.Shock => 25,
            UpgradeKind.LastStand => 31,
            UpgradeKind.ScrapGain => 1,
            UpgradeKind.AmmoGather => 1,
            UpgradeKind.AmmoCap => 2,
            UpgradeKind.Income => 3,
            UpgradeKind.Loot => 5,
            UpgradeKind.SupplyRate => 7,
            UpgradeKind.Conserve => 15,
            UpgradeKind.Lucky => 18,
            UpgradeKind.Recycle => 24,
            UpgradeKind.Supply => 28,
            UpgradeKind.Discount => 30,
            UpgradeKind.Interest => 32,
            UpgradeKind.Grenade => 5,
            UpgradeKind.Mine => 8,
            UpgradeKind.Turret => 11,
            UpgradeKind.Flame => 19,
            UpgradeKind.Sniper => 20,
            UpgradeKind.Freeze => 23,
            UpgradeKind.Gas => 26,
            UpgradeKind.Missile => 29,
            UpgradeKind.Drone => 34,
            UpgradeKind.Airstrike => 35,
            _ => int.MaxValue
        };

        /// <summary>1초당 틱 수. 오프라인 경과 초 → 틱 변환과 UI 초 표시에 사용.</summary>
        public const int TicksPerSecond = 10;

        // 자동 실행 속도. 표시 Lv5의 초당 0.5회부터 Lv100의 초당 10회까지 Lv당 0.1회씩 증가한다.
        public const int AutoRateScale = 10;
        public const int BaseAutoLevel = 5;
        public const int AutoRatePerLevel = 1;      // 표시 Lv당 +초당 0.1회
        public const int MaxAutoLevel = 100;
        public const int AutoChargeThreshold = TicksPerSecond * AutoRateScale;

        // 개별 좀비 AI. 월드 위치는 부동소수점 누적 오차 없이 1/1000 단위 정수 반지름으로 진행한다.
        public const int ZombieSpawnRadiusMinMilli = 7000;
        public const int ZombieSpawnRadiusMaxMilli = 10000;
        public const int ZombieStopRadiusMinMilli = 1750;
        public const int ZombieStopRadiusMaxMilli = 2250;
        public const int ZombieWalkPerTickMilli = 200; // 초속 2.0, 틱당 0.2
        public const int ZombieInitialAttackDelayMaxTicks = 50; // 도착 후 첫 공격까지 0.1~5초
        public const int ZombieAttackInterval = 100; // 일반 좀비: 10초마다 1회
        public const int BossAttackInterval = 50;    // 보스: 5초마다 1회
        public const int ZombieAttackDamage = 1;     // 웨이브 1의 개별 공격 피해
        public const double ZombieAttackDamageGrowthPerWave = 1.20; // 웨이브마다 x1.20

        /// <summary>시작 시 보유(언락된) 매크로 슬롯 수.</summary>
        public const int BaseSlotCapacity = 12;

        public const int MaxWallHp = 100;

        // 방어력 (좀비 공격 피해를 %로 감소 — 고정 감산은 스택 시 불사가 되므로 비율로.
        // 상한 있음, 최소 피해 1은 남는다)
        public const int ArmorPercentPerLevel = 2; // %p / Lv
        public const int ArmorPercentCap = 60;     // %

        // 체력 재생 (주기적으로 벽 HP 회복, Lv0 = 없음)
        public const int WallRegenInterval = 100; // 틱 (10초)
        public const int WallRegenPerLevel = 1;

        /// <summary>새 게임·사망 리셋 시 시작 고철.</summary>
        public const int StartingScrap = 0;

        /// <summary>수동 수집(화면 탭) 1회 획득 고철 — 직접 탭과 Tap 블록이 공유.</summary>
        public const int TapScrapGain = 2;
        public const int TapScrapPerLevel = 1; // 고철 수집 업그레이드 Lv당 +

        // 자동 공격 (탄약 소모, 충전식) — 틱마다 AttackRate만큼 충전, 임계값에 닿으면 발사.
        // AttackRate 1 = 초당 0.1발. 초당 공격 횟수가 레벨당 선형으로 증가한다.
        public const int BaseAttackPower = 1;         // 발사 1회 데미지
        public const int AttackChargeThreshold = 100; // 발사 충전 임계값 (10초 x 초당 틱 수)
        public const int BaseAttackRate = 1;          // Lv0: 초당 0.1발 (10초당 1발)
        public const int AttackRatePerLevel = 1;      // Lv당 +초당 0.1발
        public const int MaxAttackRate = 100;         // 상한: 초당 10발 (틱당 1발 = 틱 해상도 한계)
        public const int AttackAmmoCost = 1;

        // 좀비 개체 HP. 마릿수 대신 HP가 웨이브마다 지수적으로 증가한다.
        public const int ZombieBaseHp = 1;
        public const double ZombieHpGrowthPerWave = 1.20; // 웨이브마다 x1.20

        // 치명타 (발사 데미지에 배수)
        public const int CritChancePerLevel = 5;         // %p / Lv
        public const int CritChanceCap = 100;           // %
        public const int BaseCritDamagePercent = 100;   // 기본 배수 (100 = x1)
        public const int CritDamagePercentPerLevel = 5; // Lv당 +5%p

        // 탄약 배달 (주기적으로 배달이 도착해 보유 상한까지 채운다)
        // 배달량·보유 상한 모두 300이 천장 — 최대 소모 속도(초당 10발 x 30초)와 일치시켜
        // 의미 없는 숫자로 커지지 않게 한다.
        public const int AmmoGatherInterval = 300; // 틱 (30초) — 배달 주기
        public const int AmmoGatherBase = 3;       // Lv0 배달량
        public const int AmmoGatherPerLevel = 3;   // 탄약 수집 Lv당 배달량 +
        public const int MaxAmmoPerGather = 300;   // 배달량 상한
        public const int BaseAmmoCap = 20;         // 기본 보유 상한
        public const int AmmoCapPerLevel = 10;     // 탄약 최대치 업그레이드 Lv당 +
        public const int MaxAmmoCap = 300;         // 보유 상한의 상한 (= 배달 1회 최대치)

        // 업그레이드 (비용은 고철, 레벨마다 배수 증가)
        public const int WallHpPerLevel = 25;
        public const int AttackUpgradeBaseCost = 15;
        public const int WallUpgradeBaseCost = 20;
        public const int AttackSpeedUpgradeBaseCost = 30;
        public const int CritUpgradeBaseCost = 35;
        public const int CritDamageUpgradeBaseCost = 45;
        public const int AmmoUpgradeBaseCost = 25;
        // 영구 보너스가 없을 때 첫 구매 4탭, 이후 구매마다 2탭씩 증가.
        public const int ScrapFirstPurchaseTaps = 4;
        public const int ScrapExtraTapsPerPurchase = 2;
        public const int AmmoCapUpgradeBaseCost = 20;
        public const int ArmorUpgradeBaseCost = 30;
        public const int RegenUpgradeBaseCost = 35;

        // 런 업그레이드 가격 증가율. 가격 = 기본 가격 × 증가율^현재 런 레벨.
        // 영구 시작 레벨은 이 가격 지수에 포함하지 않는다.
        public const double AttackUpgradeCostGrowth = 1.20;
        public const double WallUpgradeCostGrowth = 1.20;
        public const double AttackSpeedUpgradeCostGrowth = 1.28;
        public const double CritUpgradeCostGrowth = 1.25;
        public const double CritDamageUpgradeCostGrowth = 1.22;
        public const double AmmoUpgradeCostGrowth = 1.25;
        public const double AmmoCapUpgradeCostGrowth = 1.22;
        public const double ArmorUpgradeCostGrowth = 1.25;
        public const double RegenUpgradeCostGrowth = 1.22;

        // 연속 웨이브. 초반에는 적게 시작해 웨이브마다 늘리고 최대 30마리에서 제한한다.
        public const int StartingZombiesPerWave = 3;
        public const int ZombiesAddedPerWave = 3;
        public const int MaxZombiesPerWave = 30;
        /// <summary>웨이브 시간 제한 (틱, 30초). 다 못 잡아도 다음 웨이브가 남은 좀비 위로 합류한다.</summary>
        public const int WaveDurationTicks = 300;

        // 보스 (일정 웨이브마다 일반 무리 대신 대형 개체 한 마리)
        public const int BossWaveInterval = 10;
        /// <summary>보스 HP = 대체된 일반 웨이브의 총 HP x 이 배수.</summary>
        public const int BossHpMultiplier = 2;

        // 메타 화폐. 완료한 각 웨이브의 골드 가치는 지수 성장하며 벽 붕괴 때 합산 정산한다.
        public const int ClearedWavesPerRedCoin = 20;
        public const int GoldBasePerClearedWave = 1;
        public const double GoldGrowthPerClearedWave = 1.20;
        public const int PermanentUpgradeGoldBaseCost = 1;
        public const double PermanentUpgradeGoldCostGrowth = 1.50;

        public const int PassStep = 5;
        public const int PassCount = 20;
        public static (bool red, int amount) PassReward(int index, bool premium = false)
        {
            int tier = index + 1;
            bool red = tier % 4 == 0;
            int amount = red ? tier / 4 : tier * 5;
            return (red, premium ? amount * 3 : amount);
        }

        // 잠수 보상은 0.1배 단위로 계산해 잔액을 이월한다.
        public const int OfflineBaseTenths = 2;
        public const int OfflineMaxRewardLevel = 10 - OfflineBaseTenths;
        public const int OfflineBaseSeconds = 4 * 60 * 60;
        public const int OfflineStepSeconds = 30 * 60;
        public const int OfflineFirstCost = 1;
        public const int OfflineCostStep = 1;
        public const int OfflineMaxTimeLevel = (OfflineCapSeconds - OfflineBaseSeconds) / OfflineStepSeconds;
        public const int OfflineCapSeconds = 24 * 60 * 60;

        /// <summary>레드코인 상점의 빠른 테스트 1회당 시뮬레이션 시간.</summary>
        public const int AutomationShopSimulationSeconds = 60 * 60;

        // 레드코인 상점: 레드코인으로 구매하는 영구 자동 실행 속도.
        public const int AutoExecutionRedCoinBaseCost = 1;
        public const double AutoExecutionRedCoinCostGrowth = 1.20;

        /// <summary>개발 치트 버튼 1회당 지급하는 고철. 고웨이브·고레벨 밸런스 테스트용 초대량이다.</summary>
        public static readonly BigNumber DeveloperCheatScrapAmount = new BigNumber(999d, 100);
        public const int DeveloperCheatRedCoinAmount = 1_000_000_000;
    }
}
