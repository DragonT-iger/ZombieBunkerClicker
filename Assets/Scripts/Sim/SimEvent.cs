namespace ZBD.Sim
{
    public enum SimEventType
    {
        SessionStarted,
        WaveSpawned,
        WaveCleared,
        WallDamaged, // Value = 받은 피해량
        SessionEnded, // Value = 종료된 웨이브
        BunkerFired, // Value = 가한 데미지 (치명타 반영)
        MacroExecuted, // Value = 실행한 슬롯 인덱스
        MacroFailed, // Value = 실패한 슬롯 인덱스
        AmmoDelivered, // Value = 배달된 탄약량 (상한에 잘린 실제 획득량)
        GoldEarned, // Value = 사망 보상으로 획득한 골드
        RedCoinsEarned, // Value = 사망 보상으로 획득한 레드코인 (0이면 발행 안 함)
    }

    public readonly struct SimEvent
    {
        public readonly SimEventType Type;
        public readonly int Wave;
        public readonly int Value;

        public SimEvent(SimEventType type, int wave, int value)
        {
            Type = type;
            Wave = wave;
            Value = value;
        }
    }

    /// <summary>틱 루프에서 발생한 이벤트 수신용. 오프라인 리포트가 주 소비자.</summary>
    public interface ISimLogger
    {
        void Log(in SimEvent e);
    }

    public sealed class NullSimLogger : ISimLogger
    {
        public static readonly NullSimLogger Instance = new NullSimLogger();
        public void Log(in SimEvent e) { }
    }
}
