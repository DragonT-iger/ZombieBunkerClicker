namespace ZBD.Sim
{
    /// <summary>모든 밸런스 상수. 틱 = 1초 기준.</summary>
    public static class SimBalance
    {
        public const int DayTicks = 90;
        public const int NightTicks = 60;

        /// <summary>슬롯 명령이 실행되는 간격 (틱).</summary>
        public const int CommandInterval = 10;

        /// <summary>식량 1 소모 간격 (틱).</summary>
        public const int FoodInterval = 30;

        /// <summary>좀비가 벽을 공격하는 간격 (틱, 밤에만).</summary>
        public const int ZombieAttackInterval = 5;

        public const int MaxWallHp = 100;
        public const int MaxFatigue = 100;
        /// <summary>이 값 이상이면 명령 효율 절반.</summary>
        public const int FatigueThreshold = 80;

        // 명령 효과
        public const int ScavengeScrap = 3;
        public const int ScavengeFood = 2;
        public const int ScavengeFatigue = 4;
        public const int RepairAmount = 8;
        public const int RepairScrapCost = 2;
        public const int FireKills = 2;
        public const int FireAmmoCost = 2;
        public const int RestRecovery = 6;
        public const int CraftAmmo = 3;
        public const int CraftScrapCost = 2;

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
