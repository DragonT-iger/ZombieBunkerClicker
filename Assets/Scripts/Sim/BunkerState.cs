using System;

namespace ZBD.Sim
{
    public enum Phase { Day, Night }

    public enum SimMode { Online, Offline }

    /// <summary>
    /// 게임의 전체 상태. 유니티 비의존 struct — Tick은 새 값을 반환한다(무할당).
    /// 난수는 결정론을 위해 xorshift 시드를 상태에 포함.
    /// </summary>
    [Serializable]
    public struct BunkerState
    {
        public int Day;
        public Phase Phase;
        public int TickInPhase;
        public long TotalTicks;

        public int Scrap;
        public int Food;
        public int Ammo;
        public int WallHp;
        public int Fatigue;
        public int Zombies;

        public bool Breached;

        /// <summary>다음에 실행할 슬롯 인덱스.</summary>
        public int SlotCursor;

        public uint RngState;

        public static BunkerState NewGame(uint seed)
        {
            return new BunkerState
            {
                Day = 1,
                Phase = Phase.Day,
                TickInPhase = 0,
                TotalTicks = 0,
                Scrap = 10,
                Food = 10,
                Ammo = 6,
                WallHp = SimBalance.MaxWallHp,
                Fatigue = 0,
                Zombies = 0,
                Breached = false,
                SlotCursor = 0,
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
