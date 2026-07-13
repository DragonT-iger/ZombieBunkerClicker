namespace ZBD.Sim
{
    /// <summary>모든 밸런스 상수. 틱 = 0.1초 기준 (TicksPerSecond 참조). 간격류 상수는 전부 틱 단위.</summary>
    public static class SimBalance
    {
        /// <summary>1초당 틱 수. 오프라인 경과 초 → 틱 변환과 UI 초 표시에 사용.</summary>
        public const int TicksPerSecond = 10;

        /// <summary>매크로 슬롯 자동 실행 기본 간격 (틱, 2초). 틱 업그레이드로 단축.</summary>
        public const int CommandInterval = 20;

        /// <summary>틱 업그레이드 Lv당 자동 실행 간격 단축량 (틱).</summary>
        public const int AutoTicksPerLevel = 2;

        /// <summary>자동 실행 간격 하한 (1틱, 0.1초) — 시뮬 틱 해상도의 한계.</summary>
        public const int MinAutoInterval = 1;

        /// <summary>좀비가 벽을 공격하는 간격 (틱, 밤에만. 5초).</summary>
        public const int ZombieAttackInterval = 50;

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
        public const int StartingScrap = 10;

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

        // 좀비 개체 HP (웨이브가 갈수록 단계적으로 강해짐)
        public const int ZombieBaseHp = 1;
        public const int ZombieHpPerWaves = 4; // 이 웨이브 수마다 HP +1

        // 치명타 (발사 데미지에 배수)
        public const int CritChancePerLevel = 5;         // %p / Lv
        public const int CritChanceCap = 50;             // %
        public const int BaseCritDamagePercent = 200;    // 기본 배수 (200 = x2)
        public const int CritDamagePercentPerLevel = 50; // Lv당 +50%p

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
        public const int TickUpgradeBaseCost = 40;
        public const int AttackSpeedUpgradeBaseCost = 30;
        public const int CritUpgradeBaseCost = 35;
        public const int CritDamageUpgradeBaseCost = 45;
        public const int AmmoUpgradeBaseCost = 25;
        public const int ScrapUpgradeBaseCost = 10;
        public const int AmmoCapUpgradeBaseCost = 20;
        public const int ArmorUpgradeBaseCost = 30;
        public const int RegenUpgradeBaseCost = 35;

        // 연속 웨이브
        public const int WaveBase = 4;
        public const int WaveGrowthPerWave = 2;
        public const int WaveRandomRange = 3;
        /// <summary>웨이브 시간 제한 (틱, 30초). 다 못 잡아도 다음 웨이브가 남은 좀비 위로 합류한다.</summary>
        public const int WaveDurationTicks = 300;

        // 보스 (일정 웨이브마다 일반 무리 대신 대형 개체 한 마리)
        public const int BossWaveInterval = 10;
        /// <summary>보스 HP = 대체된 일반 웨이브의 총 HP x 이 배수.</summary>
        public const int BossHpMultiplier = 2;

        // 메타 화폐 (사망 보상 — 일반 강화와 달리 사망해도 유지)
        /// <summary>벽 붕괴 시 도달 웨이브당 획득 골드.</summary>
        public const int GoldPerWaveOnDeath = 1;
        /// <summary>레드코인 1개를 얻는 데 필요한 도달 웨이브 수 (희귀 화폐 — 웨이브 ÷ 이 값).</summary>
        public const int WavesPerRedCoinOnDeath = 10;

        // 오프라인 진행 상한
        public const int OfflineCapSeconds = 24 * 60 * 60;
    }
}
