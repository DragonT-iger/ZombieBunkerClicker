namespace ZBD.Sim
{
    public enum SimEventType
    {
        DayStarted,
        NightStarted,
        WaveSpawned,
        WallDamaged, // Value = 받은 피해량
        WallBreached,
        OfflineBreachPenalty,
        DawnSurvived,
        BunkerFired, // Value = 가한 데미지 (치명타 반영)
        MacroFailed, // Value = 실패한 슬롯 인덱스
    }

    public readonly struct SimEvent
    {
        public readonly SimEventType Type;
        public readonly int Day;
        public readonly int Value;

        public SimEvent(SimEventType type, int day, int value)
        {
            Type = type;
            Day = day;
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
