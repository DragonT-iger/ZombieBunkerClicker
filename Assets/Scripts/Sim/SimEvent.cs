namespace ZBD.Sim
{
    public enum SimEventType
    {
        SessionStarted,
        WaveSpawned,
        WaveCleared,
        WallDamaged, // Value = 공격한 좀비 ID, Amount = 실제 받은 피해량
        SessionEnded, // Value = 종료된 웨이브
        BunkerFired, // Value = 피격 좀비 ID, Amount = 가한 데미지 (치명타 반영)
        MacroExecuted, // Value = 실행한 슬롯 인덱스
        MacroFailed, // Value = 실패한 슬롯 인덱스
        AmmoDelivered, // Value = 배달된 탄약량 (상한에 잘린 실제 획득량)
        GoldEarned, // Value = 완료 웨이브 수, Amount = 사망 정산으로 획득한 골드
        ZombieKilled,
        UpgradeBought, // 고철로 구매한 자동 강화. Source = 강화 종류
        RedCoinsEarned, // Value = 사망 정산에서 실제 지급된 레드코인
    }

    public readonly struct SimEvent
    {
        public readonly SimEventType Type;
        public readonly UpgradeKind Source;
        public readonly int Wave;
        /// <summary>슬롯 인덱스·웨이브·탄약처럼 정수 의미를 가진 이벤트 값.</summary>
        public readonly int Value;
        /// <summary>데미지·벽 피해·골드처럼 큰 수가 될 수 있는 이벤트 값.</summary>
        public readonly BigNumber Amount;

        public SimEvent(SimEventType type, int wave, int value)
        {
            Source = UpgradeKind.Attack;
            Type = type;
            Wave = wave;
            Value = value;
            Amount = value;
        }

        public SimEvent(SimEventType type, int wave, BigNumber amount)
        {
            Source = UpgradeKind.Attack;
            Type = type;
            Wave = wave;
            Value = 0;
            Amount = amount;
        }

        public SimEvent(SimEventType type, int wave, int value, BigNumber amount, UpgradeKind source = UpgradeKind.Attack)
        {
            Source = source;
            Type = type;
            Wave = wave;
            Value = value;
            Amount = amount;
        }
    }

    /// <summary>틱 루프에서 발생한 이벤트 수신용. 오프라인 리포트가 주 소비자.</summary>
    public interface ISimLogger
    {
        void Log(in SimEvent e);
    }

    public interface IOfflineObserver : ISimLogger
    {
        void AfterTick(in BunkerState state);
    }

    public sealed class NullSimLogger : ISimLogger
    {
        public static readonly NullSimLogger Instance = new NullSimLogger();
        public void Log(in SimEvent e) { }
    }
}
