using System;

namespace ZBD.Sim
{
    public enum SimCommandType
    {
        None = 0,
        Scavenge = 1, // 낮: 고철/식량 수집
        Repair = 2,   // 낮/밤: 벽 수리
        Craft = 3,    // 낮: 탄약 제작
        Fire = 4,     // 밤: 사격
        Rest = 5,     // 밤: 휴식
    }

    /// <summary>플레이어가 짠 낮/밤 루틴. 시뮬은 읽기만 한다.</summary>
    [Serializable]
    public sealed class RoutineConfig
    {
        public SimCommandType[] DaySlots;
        public SimCommandType[] NightSlots;

        public static RoutineConfig Default()
        {
            return new RoutineConfig
            {
                DaySlots = new[] { SimCommandType.Scavenge, SimCommandType.Repair },
                NightSlots = new[] { SimCommandType.Fire, SimCommandType.Rest },
            };
        }

        public SimCommandType[] SlotsFor(Phase phase)
        {
            return phase == Phase.Day ? DaySlots : NightSlots;
        }
    }
}
