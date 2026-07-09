namespace ZBD.Sim
{
    /// <summary>모든 밸런스 상수. 틱 = 0.1초 기준 (TicksPerSecond 참조). 간격류 상수는 전부 틱 단위.</summary>
    public static class SimBalance
    {
        /// <summary>1초당 틱 수. 오프라인 경과 초 → 틱 변환과 UI 초 표시에 사용.</summary>
        public const int TicksPerSecond = 10;

        public const int DayTicks = 900;   // 90초
        public const int NightTicks = 600; // 60초

        /// <summary>매크로 슬롯 자동 실행 기본 간격 (틱, 2초). 틱 업그레이드로 단축.</summary>
        public const int CommandInterval = 20;

        /// <summary>틱 업그레이드 Lv당 자동 실행 간격 단축량 (틱).</summary>
        public const int AutoTicksPerLevel = 2;

        /// <summary>자동 실행 간격 하한 (틱, 0.2초) — 실제 시간(1틱)보다 빨라지지 않게 여유를 둔 최소값.</summary>
        public const int MinAutoInterval = 2;

        /// <summary>좀비가 벽을 공격하는 간격 (틱, 밤에만. 5초).</summary>
        public const int ZombieAttackInterval = 50;

        /// <summary>시작 시 보유(언락된) 매크로 슬롯 수. 이후 언락으로 증가, 상한 없음.</summary>
        public const int BaseSlotCapacity = 4;

        public const int MaxWallHp = 100;

        // 방어력 (좀비 공격 1회당 받는 피해 감소, 최소 피해 1은 남는다)
        public const int ArmorPerLevel = 1;

        // 체력 재생 (주기적으로 벽 HP 회복, Lv0 = 없음)
        public const int WallRegenInterval = 100; // 틱 (10초)
        public const int WallRegenPerLevel = 1;

        /// <summary>수동 수집(화면 탭) 1회 획득 고철 — 직접 탭과 Tap 블록이 공유.</summary>
        public const int TapScrapGain = 2;
        public const int TapScrapPerLevel = 1; // 고철 수집 업그레이드 Lv당 +

        // 자동 공격 (밤, 탄약 소모, 데미지 기반)
        public const int BaseAttackPower = 1;        // 발사 1회 데미지
        public const int BaseAttackInterval = 100;   // 틱 (10초)
        public const int AttackSpeedTicksPerLevel = 10; // 공격 속도 Lv당 단축량 (틱, 1초)
        public const int MinAttackInterval = 20;     // 틱 (2초)
        public const int AttackAmmoCost = 1;

        // 좀비 개체 HP (날짜가 갈수록 단계적으로 강해짐)
        public const int ZombieBaseHp = 1;
        public const int ZombieHpPerDays = 4; // 이 일수마다 HP +1

        // 치명타 (발사 데미지에 배수)
        public const int CritChancePerLevel = 5;         // %p / Lv
        public const int CritChanceCap = 50;             // %
        public const int BaseCritDamagePercent = 200;    // 기본 배수 (200 = x2)
        public const int CritDamagePercentPerLevel = 50; // Lv당 +50%p

        // 탄약 수집 (주기적 자동 획득, 보유 상한까지만)
        public const int AmmoGatherInterval = 150; // 틱 (15초)
        public const int AmmoGatherBase = 1;       // Lv0 획득량
        public const int BaseAmmoCap = 20;         // 기본 보유 상한
        public const int AmmoCapPerLevel = 10;     // 탄약 최대치 업그레이드 Lv당 +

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

        // 밤 웨이브
        public const int WaveBase = 4;
        public const int WavePerDay = 2;
        public const int WaveRandomRange = 3;
        public const int DawnSurvivalScrap = 5;

        // 오프라인 정책
        public const int OfflineCapSeconds = 24 * 60 * 60;
        /// <summary>오프라인 중 벽 붕괴 시: 자원 손실 비율(%)과 벽 복구량(%).</summary>
        public const int OfflineBreachLossPercent = 50;
        public const int OfflineBreachWallRestorePercent = 20;
    }
}
