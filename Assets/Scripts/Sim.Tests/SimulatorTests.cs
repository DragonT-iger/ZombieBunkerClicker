using System.Diagnostics;
using NUnit.Framework;
using ZBD.Sim;

namespace ZBD.Sim.Tests
{
    public class SimulatorTests
    {
        static BunkerState RunTicks(BunkerState s, RoutineConfig r, int ticks, SimMode mode = SimMode.Online)
        {
            for (int i = 0; i < ticks; i++) s = Simulator.Tick(s, r, mode, NullSimLogger.Instance);
            return s;
        }

        [Test]
        public void SameSeed_SameRoutine_IsDeterministic()
        {
            var r = RoutineConfig.Default();
            var a = RunTicks(BunkerState.NewGame(42), r, 5000);
            var b = RunTicks(BunkerState.NewGame(42), r, 5000);

            Assert.AreEqual(a.Scrap, b.Scrap);
            Assert.AreEqual(a.WallHp, b.WallHp);
            Assert.AreEqual(a.Day, b.Day);
            Assert.AreEqual(a.RngState, b.RngState);
        }

        [Test]
        public void DayTransitionsToNight_AndSpawnsWave()
        {
            var s = RunTicks(BunkerState.NewGame(1), RoutineConfig.Default(), SimBalance.DayTicks);

            Assert.AreEqual(Phase.Night, s.Phase);
            Assert.Greater(s.Zombies, 0);
        }

        [Test]
        public void FullCycle_AdvancesDay()
        {
            var s = RunTicks(BunkerState.NewGame(1), RoutineConfig.Default(),
                SimBalance.DayTicks + SimBalance.NightTicks);

            Assert.AreEqual(2, s.Day);
            Assert.AreEqual(Phase.Day, s.Phase);
            Assert.AreEqual(0, s.Zombies, "새벽에 좀비는 퇴각해야 함");
        }

        [Test]
        public void ScavengeRoutine_GainsResources()
        {
            var r = new RoutineConfig
            {
                DaySlots = new[] { SimCommandType.Scavenge },
                NightSlots = new[] { SimCommandType.Rest },
            };
            var start = BunkerState.NewGame(7);
            var s = RunTicks(start, r, SimBalance.DayTicks - 1);

            Assert.Greater(s.Scrap, start.Scrap);
        }

        [Test]
        public void OnlineBreach_SetsBreachedFlag()
        {
            // 방어 없는 루틴 + 벽을 미리 깎아 밤에 반드시 뚫리게 함
            var r = new RoutineConfig
            {
                DaySlots = new[] { SimCommandType.Scavenge },
                NightSlots = new[] { SimCommandType.Rest },
            };
            var s = BunkerState.NewGame(3);
            s.WallHp = 1;

            s = RunTicks(s, r, SimBalance.DayTicks + SimBalance.NightTicks, SimMode.Online);

            Assert.IsTrue(s.Breached);
            Assert.AreEqual(0, s.WallHp);
        }

        [Test]
        public void OfflineBreach_DoesNotEndGame_AppliesPenalty()
        {
            var r = new RoutineConfig
            {
                DaySlots = new[] { SimCommandType.Scavenge },
                NightSlots = new[] { SimCommandType.Rest },
            };
            var s = BunkerState.NewGame(3);
            s.WallHp = 1;

            s = RunTicks(s, r, SimBalance.DayTicks + SimBalance.NightTicks, SimMode.Offline);

            Assert.IsFalse(s.Breached, "오프라인에서는 함락되지 않아야 함 (GDD §5.4)");
            Assert.Greater(s.WallHp, 0, "벽이 일부 복구되어야 함");
        }

        [Test]
        public void OfflineRun_IsCappedAt24Hours()
        {
            var r = RoutineConfig.Default();
            var capped = Simulator.Run(BunkerState.NewGame(9), r, SimBalance.OfflineCapSeconds, NullSimLogger.Instance);
            var over = Simulator.Run(BunkerState.NewGame(9), r, SimBalance.OfflineCapSeconds * 10, NullSimLogger.Instance);

            Assert.AreEqual(capped.TotalTicks, over.TotalTicks);
        }

        [Test]
        public void OfflineRun_24Hours_CompletesFast()
        {
            var sw = Stopwatch.StartNew();
            Simulator.Run(BunkerState.NewGame(5), RoutineConfig.Default(),
                SimBalance.OfflineCapSeconds, NullSimLogger.Instance);
            sw.Stop();

            Assert.Less(sw.ElapsedMilliseconds, 1000,
                $"24시간 catch-up이 1초를 넘음: {sw.ElapsedMilliseconds}ms");
        }

        [Test]
        public void Fatigue_NeverExceedsBounds()
        {
            var r = new RoutineConfig
            {
                DaySlots = new[] { SimCommandType.Scavenge, SimCommandType.Scavenge },
                NightSlots = new[] { SimCommandType.Rest },
            };
            var s = BunkerState.NewGame(11);
            for (int i = 0; i < 10000; i++)
            {
                s = Simulator.Tick(s, r, SimMode.Offline, NullSimLogger.Instance);
                Assert.GreaterOrEqual(s.Fatigue, 0);
                Assert.LessOrEqual(s.Fatigue, SimBalance.MaxFatigue);
            }
        }

        [Test]
        public void DayNightBlend_IsZeroMidDay_OneMidNight()
        {
            var s = BunkerState.NewGame(1);
            s.Phase = Phase.Day;
            s.TickInPhase = SimBalance.DayTicks / 2;
            Assert.AreEqual(0f, Simulator.DayNightBlend(in s));

            s.Phase = Phase.Night;
            s.TickInPhase = SimBalance.NightTicks / 2;
            Assert.AreEqual(1f, Simulator.DayNightBlend(in s));
        }
    }
}
