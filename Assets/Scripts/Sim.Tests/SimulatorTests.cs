using System.Diagnostics;
using System;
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

        /// <summary>전투에 영향 없는 루틴 (수동수집만 — 기본 블록).</summary>
        static RoutineConfig TapOnlyRoutine() =>
            new RoutineConfig { Slots = new[] { SimCommandType.Tap } };

        static BunkerState NewSession(uint seed) =>
            Simulator.StartSession(BunkerState.NewGame(seed), NullSimLogger.Instance);

        static void RebuildZombies(ref BunkerState s, int count, BigNumber frontHp = default(BigNumber))
        {
            s.Zombies = count;
            s.FrontZombieHp = frontHp;
            s.ZombieAgents = null;
            Simulator.MigrateLegacyZombies(ref s);
        }

        static void ReadyAllZombiesToAttack(ref BunkerState s)
        {
            for (int i = 0; i < s.Zombies; i++)
            {
                s.ZombieAgents[i].RadiusMilli = s.ZombieAgents[i].StopRadiusMilli;
                s.ZombieAgents[i].AttackCooldownTicks = 1;
            }
        }

        sealed class RecordingLogger : ISimLogger
        {
            public int MacroFailedCount;
            public int LastMacroFailedSlot = -1;
            public int MacroExecutedCount;
            public int LastMacroExecutedSlot = -1;
            public int WallHitCount;
            public int LastWallHitZombieId = -1;
            public BigNumber LastWallHitDamage;
            public int GoldEarnedCount;
            public int RedCoinsEarnedCount;

            public void Log(in SimEvent e)
            {
                if (e.Type == SimEventType.MacroExecuted)
                {
                    MacroExecutedCount++;
                    LastMacroExecutedSlot = e.Value;
                }
                else if (e.Type == SimEventType.MacroFailed)
                {
                    MacroFailedCount++;
                    LastMacroFailedSlot = e.Value;
                }
                else if (e.Type == SimEventType.WallDamaged)
                {
                    WallHitCount++;
                    LastWallHitZombieId = e.Value;
                    LastWallHitDamage = e.Amount;
                }
                else if (e.Type == SimEventType.GoldEarned) GoldEarnedCount++;
                else if (e.Type == SimEventType.RedCoinsEarned) RedCoinsEarnedCount++;
            }
        }

        [Test]
        public void SameSeed_SameRoutine_IsDeterministic()
        {
            var r = RoutineConfig.Default();
            var a = RunTicks(NewSession(42), r, 5000);
            var b = RunTicks(NewSession(42), r, 5000);

            Assert.AreEqual(a.Scrap, b.Scrap);
            Assert.AreEqual(a.WallHp, b.WallHp);
            Assert.AreEqual(a.Wave, b.Wave);
            Assert.AreEqual(a.RngState, b.RngState);
        }

        [Test]
        public void NewGame_StaysInLobby_UntilSessionStarts()
        {
            var s = BunkerState.NewGame(1);
            var after = Simulator.Tick(s, RoutineConfig.Default(), SimMode.Online, NullSimLogger.Instance);

            Assert.IsFalse(s.SessionActive);
            Assert.AreEqual(0, s.Wave);
            Assert.AreEqual(0, s.Zombies);
            Assert.AreEqual(s.TotalTicks, after.TotalTicks, "로비에서는 시뮬레이션 시간이 흐르지 않아야 함");
        }

        [Test]
        public void StartSession_SpawnsFirstWave_InDaylight()
        {
            var s = NewSession(1);

            Assert.IsTrue(s.SessionActive);
            Assert.AreEqual(SessionTheme.Day, s.Theme);
            Assert.AreEqual(1, s.Wave);
            Assert.AreEqual(3, s.Zombies);
            Assert.AreEqual(Simulator.ZombieCountForWave(s.Wave), s.Zombies);
            Assert.AreEqual(s.Zombies, s.WaveSize);
            Assert.GreaterOrEqual(s.ZombieAgents.Length, s.Zombies);
            for (int i = 0; i < s.Zombies; i++)
            {
                Assert.Greater(s.ZombieAgents[i].Id, 0);
                Assert.Greater(s.ZombieAgents[i].RadiusMilli, s.ZombieAgents[i].StopRadiusMilli);
                Assert.Greater(s.ZombieAgents[i].AttackCooldownTicks, 0);
            }
        }

        [Test]
        public void NormalWave_SpawnCountRampsByThree_AndCapsAtThirty()
        {
            var s = NewSession(1);
            Assert.AreEqual(3, Simulator.ZombieCountForWave(1));
            Assert.AreEqual(6, Simulator.ZombieCountForWave(2));
            Assert.AreEqual(27, Simulator.ZombieCountForWave(9));
            Assert.AreEqual(30, Simulator.ZombieCountForWave(10));
            Assert.AreEqual(30, Simulator.ZombieCountForWave(100));
            Assert.AreEqual(Simulator.ZombieCountForWave(1), s.Zombies);

            s.Zombies = 0;
            s.ZombieAgents = Array.Empty<ZombieState>();
            s.Wave = 100;
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(101, s.Wave);
            Assert.AreEqual(SimBalance.MaxZombiesPerWave, s.Zombies);
        }

        [Test]
        public void ZombieMovement_IsDeterministic_PerTick()
        {
            var s = NewSession(42);
            int[] before = new int[s.Zombies];
            for (int i = 0; i < s.Zombies; i++) before[i] = s.ZombieAgents[i].RadiusMilli;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            for (int i = 0; i < s.Zombies; i++)
                Assert.AreEqual(before[i] - SimBalance.ZombieWalkPerTickMilli,
                    s.ZombieAgents[i].RadiusMilli);
        }

        [Test]
        public void Zombies_HitWallIndividually_OnTheirOwnCooldowns()
        {
            var s = NewSession(7);
            RebuildZombies(ref s, 2);
            s.Ammo = 0;
            s.WallHp = 100;
            for (int i = 0; i < s.Zombies; i++)
                s.ZombieAgents[i].RadiusMilli = s.ZombieAgents[i].StopRadiusMilli;
            s.ZombieAgents[0].AttackCooldownTicks = 1;
            s.ZombieAgents[1].AttackCooldownTicks = 3;
            int firstId = s.ZombieAgents[0].Id;
            int secondId = s.ZombieAgents[1].Id;
            var log = new RecordingLogger();

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, log);
            Assert.AreEqual(1, log.WallHitCount);
            Assert.AreEqual(firstId, log.LastWallHitZombieId);
            Assert.AreEqual(new BigNumber(99), s.WallHp);

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, log);
            Assert.AreEqual(1, log.WallHitCount);

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, log);
            Assert.AreEqual(2, log.WallHitCount);
            Assert.AreEqual(secondId, log.LastWallHitZombieId);
            Assert.AreEqual(new BigNumber(98), s.WallHp);
        }

        [Test]
        public void OnlineAndOfflineTicks_ProduceIdenticalZombieState()
        {
            var online = NewSession(99);
            var offline = online;
            var routine = TapOnlyRoutine();

            online = RunTicks(online, routine, 250, SimMode.Online);
            offline = RunTicks(offline, routine, 250, SimMode.Offline);

            Assert.AreEqual(online.TotalTicks, offline.TotalTicks);
            Assert.AreEqual(online.WallHp, offline.WallHp);
            Assert.AreEqual(online.Zombies, offline.Zombies);
            Assert.AreEqual(online.RngState, offline.RngState);
            for (int i = 0; i < online.Zombies; i++)
            {
                Assert.AreEqual(online.ZombieAgents[i].Id, offline.ZombieAgents[i].Id);
                Assert.AreEqual(online.ZombieAgents[i].Hp, offline.ZombieAgents[i].Hp);
                Assert.AreEqual(online.ZombieAgents[i].RadiusMilli, offline.ZombieAgents[i].RadiusMilli);
                Assert.AreEqual(online.ZombieAgents[i].AttackCooldownTicks,
                    offline.ZombieAgents[i].AttackCooldownTicks);
            }
        }

        [Test]
        public void ClearedWave_WaitsForWaveTimer_BeforeNextSpawn()
        {
            var s = NewSession(1);
            s.Zombies = 1;
            s.WaveSize = 1;
            s.Ammo = 1;
            s.AttackLevel = 10;
            s.AttackCharge = SimBalance.AttackChargeThreshold - s.AttackRate; // 다음 틱에 발사

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.IsTrue(s.SessionActive);
            Assert.AreEqual(1, s.Wave, "다 잡아도 타이머 전에는 다음 웨이브가 오지 않아야 함");
            Assert.AreEqual(0, s.Zombies, "타이머까지는 정비 구간 — 좀비 없음");

            s.TickInPhase = SimBalance.WaveDurationTicks - 1;
            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(2, s.Wave, "타이머가 차면 다음 웨이브가 와야 함");
            Assert.AreEqual(SessionTheme.Dusk, s.Theme);
            Assert.Greater(s.Zombies, 0);
        }

        [Test]
        public void WaveTimeout_SpawnsNextWave_OnTopOfRemainingZombies()
        {
            var s = NewSession(1);
            s.Ammo = 0; // 공격으로 좀비가 줄지 않게
            s.WallHp = 100000; // 벽이 뚫리지 않게 (WallHp는 int 필드라 직접 세팅 가능)
            s.WallLevel = 10000;
            int remaining = s.Zombies;
            for (int i = 0; i < s.Zombies; i++) s.ZombieAgents[i].Hp = 1;
            s.FrontZombieHp = 1; // 가장 가까운 좀비가 데미지를 입은 상태
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(2, s.Wave, "제한 시간이 지나면 좀비가 남아 있어도 다음 웨이브가 와야 함");
            Assert.Greater(s.Zombies, remaining, "새 웨이브는 남은 좀비 위에 합류해야 함");
            Assert.AreEqual(new BigNumber(1), s.FrontZombieHp, "시간 초과 전환에서 맨 앞 좀비의 남은 HP는 유지돼야 함");
            Assert.AreEqual(0, s.TickInPhase, "웨이브 타이머는 리셋돼야 함");
        }

        [Test]
        public void WaveTimeout_DoesNotTrigger_BeforeDuration()
        {
            var s = NewSession(1);
            s.Ammo = 0;
            s.WallHp = 100000;
            s.WallLevel = 10000;
            s.TickInPhase = SimBalance.WaveDurationTicks - 2;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(1, s.Wave, "제한 시간 전에는 웨이브가 넘어가면 안 됨");
        }

        [Test]
        public void IsBossWave_TriggersOnEveryInterval()
        {
            Assert.IsFalse(Simulator.IsBossWave(0), "로비(웨이브 0)는 보스 웨이브가 아님");
            Assert.IsFalse(Simulator.IsBossWave(1));
            Assert.IsFalse(Simulator.IsBossWave(SimBalance.BossWaveInterval - 1));
            Assert.IsTrue(Simulator.IsBossWave(SimBalance.BossWaveInterval));
            Assert.IsFalse(Simulator.IsBossWave(SimBalance.BossWaveInterval + 1));
            Assert.IsTrue(Simulator.IsBossWave(SimBalance.BossWaveInterval * 2));
        }

        [Test]
        public void BossWave_SpawnsSingleZombie_WithMultipliedWaveHp()
        {
            var s = NewSession(1);
            s.Ammo = 0;        // 자동 공격 배제
            s.WallHp = 100000; // 붕괴 방지
            s.WallLevel = 10000;
            s.Zombies = 0;     // 직전 웨이브를 다 잡은 상태
            s.FrontZombieHp = 0;
            s.Wave = SimBalance.BossWaveInterval - 1;
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(SimBalance.BossWaveInterval, s.Wave);
            Assert.AreEqual(1, s.Zombies, "보스 웨이브는 일반 무리 대신 한 마리만 나와야 함");
            Assert.AreEqual(1, s.WaveSize);

            // 보스 HP = 해당 웨이브 일반 좀비 마릿수의 총 HP x 배수
            BigNumber unitHp = s.CurrentZombieHp;
            Assert.AreEqual(
                Simulator.ZombieCountForWave(s.Wave) * unitHp * SimBalance.BossHpMultiplier,
                s.FrontZombieHp);
        }

        [Test]
        public void BossWave_JoinsOnTopOfRemainingZombies_OnTimeout()
        {
            var s = NewSession(1);
            s.Ammo = 0;
            s.WallHp = 100000;
            s.WallLevel = 10000;
            s.Zombies = 7; // 직전 웨이브를 못 잡은 상태
            s.Wave = SimBalance.BossWaveInterval - 1;
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(8, s.Zombies, "보스는 남은 좀비 위에 한 마리로 합류해야 함");
            bool foundBoss = false;
            for (int i = 0; i < s.Zombies; i++)
            {
                if (!s.ZombieAgents[i].IsBoss) continue;
                foundBoss = true;
                Assert.IsTrue(s.ZombieAgents[i].Hp > s.CurrentZombieHp);
            }
            Assert.IsTrue(foundBoss, "남은 일반 좀비와 별도로 보스 개체가 합류해야 함");
        }

        [Test]
        public void WaveAfterBoss_ReturnsToNormalHorde()
        {
            var s = NewSession(1);
            s.Ammo = 0;
            s.WallHp = 100000;
            s.WallLevel = 10000;
            s.Zombies = 0; // 보스를 잡은 상태
            s.FrontZombieHp = 0;
            s.Wave = SimBalance.BossWaveInterval;
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(SimBalance.BossWaveInterval + 1, s.Wave);
            Assert.Greater(s.Zombies, 1, "보스 다음 웨이브는 일반 무리로 돌아와야 함");
        }

        [Test]
        public void TapRoutine_GainsScrap()
        {
            var r = new RoutineConfig { Slots = new[] { SimCommandType.Tap } };
            var start = NewSession(7);
            var s = RunTicks(start, r, start.AutoInterval);

            Assert.IsTrue(s.Scrap > start.Scrap);
        }

        [Test]
        public void NewGame_AllowsTwelveMacroSlots()
        {
            Assert.AreEqual(12, BunkerState.NewGame(1).SlotCapacity);
            Assert.AreEqual(SimBalance.BaseSlotCapacity, BunkerState.NewGame(1).SlotCapacity);
        }

        [Test]
        public void RoutineResize_Grow_PreservesSlots_AndFillsWithDefaultTap()
        {
            var r = RoutineConfig.Default();
            var before = (SimCommandType[])r.Slots.Clone();

            r.Resize(before.Length + 2);

            Assert.AreEqual(before.Length + 2, r.Slots.Length);
            for (int i = 0; i < before.Length; i++)
            {
                Assert.AreEqual(before[i], r.Slots[i]);
            }
            Assert.AreEqual(SimCommandType.Tap, r.Slots[before.Length]);
            Assert.AreEqual(SimCommandType.Tap, r.Slots[before.Length + 1]);
        }

        [Test]
        public void RoutineResize_MidRun_KeepsSimulationValid()
        {
            var r = RoutineConfig.Default();
            var s = NewSession(3);
            s.ArmorLevel = 1000;
            s.WallLevel = 10000; // %방어는 피해를 0으로 만들지 못하므로 벽을 키워 생존 보장
            s.WallHp = s.MaxWallHp;
            s = RunTicks(s, r, 50);

            r.Resize(8); // 커서가 옛 길이 기준이어도 modulo로 안전해야 함
            s = RunTicks(s, r, 200);

            Assert.Less(s.SlotCursor, r.Slots.Length);

            r.Resize(2); // 축소도 마찬가지
            s = RunTicks(s, r, 200);

            Assert.Less(s.SlotCursor, r.Slots.Length);
        }

        [Test]
        public void Breach_AwardsGoldAndRedCoins_AndResetsRunLevels()
        {
            var s = NewSession(3);
            s.WallHp = 1;
            s.Ammo = 500;
            s.Scrap = 777;
            s.Wave = 25;
            s.AttackLevel = 5;
            s.PermanentAttackLevel = 2;
            s.WallLevel = 3;
            s.ArmorLevel = 2;
            s.AmmoCapLevel = 10;
            s.Gold = 3;
            s.RedCoins = 1;
            s.RedCoinAutoSpeedLevel = 4;
            ReadyAllZombiesToAttack(ref s);
            var log = new RecordingLogger();

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, log);

            Assert.IsTrue(s.Breached);
            Assert.AreEqual(new BigNumber(3) + Simulator.GoldRewardForClearedWaves(24), s.Gold,
                "진행 중인 25웨이브를 제외한 완료 웨이브 24개의 지수 보상을 받아야 함");
            Assert.AreEqual(2, s.RedCoins);
            Assert.AreEqual(4, s.RedCoinAutoSpeedLevel,
                "레드코인 자동 실행 속도는 사망해도 유지돼야 함");
            Assert.AreEqual(0.9d, s.AutoExecutionsPerSecond, 0.000001d);
            Assert.AreEqual(1, log.GoldEarnedCount);
            Assert.AreEqual(1, log.RedCoinsEarnedCount);
            Assert.AreEqual(0, s.AttackLevel, "사망 시 일반 강화는 초기화돼야 함");
            Assert.AreEqual(2, s.PermanentAttackLevel, "사망해도 영구 시작 레벨은 유지돼야 함");
            Assert.AreEqual(new BigNumber(SimBalance.BaseAttackPower + 2), s.AttackPower);
            Assert.AreEqual(0, s.WallLevel);
            Assert.AreEqual(0, s.ArmorLevel);
            Assert.AreEqual(0, s.AmmoCapLevel);
            Assert.AreEqual(new BigNumber(SimBalance.StartingScrap), s.Scrap, "사망 시 고철은 시작값으로 초기화돼야 함");
            Assert.AreEqual(SimBalance.BaseAmmoCap, s.Ammo, "사망 시 탄약은 기본 상한 가득(20/20)으로 초기화돼야 함");
            Assert.AreEqual(SimBalance.BaseAmmoCap, s.MaxAmmo);
        }

        [Test]
        public void GoldReward_IsGeometricSum_AndRequiresAtLeastOneClearedWave()
        {
            Assert.AreEqual(BigNumber.Zero, Simulator.GoldRewardForClearedWaves(0));
            Assert.AreEqual(new BigNumber(1), Simulator.GoldRewardForClearedWaves(1));
            Assert.AreEqual(new BigNumber(3), Simulator.GoldRewardForClearedWaves(2));
            Assert.IsTrue(Simulator.GoldRewardForClearedWaves(20) >
                Simulator.GoldRewardForClearedWaves(10) * 2d);
        }

        [Test]
        public void OnlineBreach_SetsBreachedFlag()
        {
            // 방어 없는 루틴 + 벽을 미리 깎아 다음 좀비 공격에 반드시 뚫리게 함
            var r = TapOnlyRoutine();
            var s = NewSession(3);
            s.WallHp = 1;
            s.Ammo = 0; // 자동 공격도 못 하게
            ReadyAllZombiesToAttack(ref s);

            s = RunTicks(s, r, 1, SimMode.Online);

            Assert.IsTrue(s.Breached);
            Assert.IsFalse(s.SessionActive);
            Assert.AreEqual(BigNumber.Zero, s.WallHp);
            Assert.AreEqual(0, s.Zombies);
        }

        [Test]
        public void OfflineBreach_EndsSessionToo()
        {
            var r = TapOnlyRoutine();
            var s = NewSession(3);
            s.WallHp = 1;
            s.Ammo = 0;
            ReadyAllZombiesToAttack(ref s);

            s = RunTicks(s, r, 1, SimMode.Offline);

            Assert.IsTrue(s.Breached);
            Assert.IsFalse(s.SessionActive, "오프라인에서도 벽이 무너지면 세션이 종료되어야 함");
            Assert.AreEqual(BigNumber.Zero, s.WallHp);
        }

        [Test]
        public void AutomationShopHourSimulation_RestartsAndRunsFullHour()
        {
            var s = NewSession(3);
            s.WallHp = 1;
            s.Ammo = 0;
            ReadyAllZombiesToAttack(ref s);
            long beforeTicks = s.TotalTicks;

            s = Simulator.Run(s, TapOnlyRoutine(),
                SimBalance.AutomationShopSimulationSeconds, NullSimLogger.Instance);

            Assert.IsTrue(s.SessionActive);
            Assert.IsFalse(s.Breached);
            Assert.AreEqual(SimBalance.AutomationShopSimulationSeconds * SimBalance.TicksPerSecond,
                s.TotalTicks - beforeTicks);
            Assert.Less(s.SessionTicks, s.TotalTicks - beforeTicks - 1);
            Assert.IsTrue(s.Gold > BigNumber.Zero);
        }

        [Test]
        public void OfflineReward_CarriesFractionsAcrossRuns()
        {
            var s = NewSession(5);
            var routine = TapOnlyRoutine();
            for (int i = 1; i <= 5; i++)
            {
                s.Wave = 21;
                s.WallHp = 1;
                s.Ammo = 0;
                ReadyAllZombiesToAttack(ref s);
                s = Simulator.Run(s, routine, 1, NullSimLogger.Instance);
                Assert.AreEqual(i / 5, s.RedCoins);
                Assert.AreEqual(i * 2 % 10, s.OfflineRedTenths);
            }
            Assert.AreEqual(Simulator.GoldRewardForClearedWaves(20), s.Gold);
            Assert.AreEqual(0, s.OfflineGoldTenths);
        }

        [Test]
        public void WavePass_ClaimsOnceAndSurvivesRestart()
        {
            var s = BunkerState.NewGame(3);
            s.HighestWave = 20;
            Assert.IsFalse(s.TryClaimPass(-1));
            Assert.IsFalse(s.TryClaimPass(32));
            Assert.IsFalse(s.TryClaimPass(4));
            Assert.IsTrue(s.TryClaimPass(3));
            Assert.IsTrue(s.TryClaimPass(0));
            Assert.AreEqual(1, s.RedCoins);
            Assert.AreEqual(new BigNumber(5), s.Gold);
            s = Simulator.StartSession(s, NullSimLogger.Instance);
            Assert.IsFalse(s.TryClaimPass(1));
            s = Simulator.ReturnToLobby(Simulator.RetireSession(s, NullSimLogger.Instance));
            Assert.AreEqual(20, s.HighestWave);
            Assert.IsFalse(s.TryClaimPass(3));
            Assert.IsFalse(s.TryClaimPass(0));
            Assert.IsTrue(s.TryClaimPass(1));
        }

        [Test]
        public void WavePass_RecordsOfflineArrival()
        {
            var s = NewSession(3);
            s.Wave = 4;
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;
            s = Simulator.Run(s, TapOnlyRoutine(), 1, NullSimLogger.Instance);
            Assert.AreEqual(5, s.HighestWave);
        }

        [Test]
        public void OfflineShop_PermanentStepsAndCaps()
        {
            var s = BunkerState.NewGame(3);
            Assert.AreEqual(4 * 3600, s.OfflineSeconds);
            Assert.AreEqual(2, s.OfflineRewardTenths);
            Assert.IsFalse(Upgrades.TryBuyOffline(ref s, OfflineUpgrade.Time));
            s.RedCoins = 5000;
            Assert.IsTrue(Upgrades.TryBuyOffline(ref s, OfflineUpgrade.Reward));
            Assert.IsTrue(Upgrades.TryBuyOffline(ref s, OfflineUpgrade.Time));
            Assert.AreEqual(4998, s.RedCoins);
            Assert.AreEqual(3, s.OfflineRewardTenths);
            Assert.AreEqual(4 * 3600 + 1800, s.OfflineSeconds);
            var active = Simulator.StartSession(s, NullSimLogger.Instance);
            Assert.IsFalse(Upgrades.TryBuyOffline(ref active, OfflineUpgrade.Time));
            var end = Simulator.Run(active, TapOnlyRoutine(), 8 * 3600, NullSimLogger.Instance);
            Assert.AreEqual(s.OfflineSeconds * SimBalance.TicksPerSecond, end.TotalTicks);
            Assert.AreEqual(3, end.OfflineRewardTenths);
            foreach (OfflineUpgrade kind in Enum.GetValues(typeof(OfflineUpgrade)))
            {
                while (Upgrades.TryBuyOffline(ref s, kind)) { }
                Assert.AreEqual(0, Upgrades.OfflineCost(s, kind));
            }
            Assert.AreEqual(10, s.OfflineRewardTenths);
            Assert.AreEqual(SimBalance.OfflineCapSeconds, s.OfflineSeconds);
        }

        [Test]
        public void OfflineRun_IsCappedAt24Hours()
        {
            var r = RoutineConfig.Default();
            var startA = NewSession(9);
            startA.WallHp = int.MaxValue / 2;
            startA.OfflineTimeLevel = SimBalance.OfflineMaxTimeLevel;
            var startB = startA;
            var capped = Simulator.Run(startA, r, SimBalance.OfflineCapSeconds, NullSimLogger.Instance);
            var over = Simulator.Run(startB, r, SimBalance.OfflineCapSeconds * 10, NullSimLogger.Instance);

            Assert.AreEqual(SimBalance.OfflineCapSeconds * SimBalance.TicksPerSecond, capped.TotalTicks);
            Assert.AreEqual(capped.TotalTicks, over.TotalTicks);
        }

        [Test]
        public void OfflineRun_24Hours_CompletesFast()
        {
            var sw = Stopwatch.StartNew();
            var s = NewSession(5);
            s.OfflineTimeLevel = SimBalance.OfflineMaxTimeLevel;
            s.WallHp = int.MaxValue / 2;
            Simulator.Run(s, RoutineConfig.Default(),
                SimBalance.OfflineCapSeconds, NullSimLogger.Instance);
            sw.Stop();

            Assert.Less(sw.ElapsedMilliseconds, 1000,
                $"24시간 catch-up이 1초를 넘음: {sw.ElapsedMilliseconds}ms");
        }

        [Test]
        public void BunkerAutoAttacks_DuringSession_AndConsumesAmmo()
        {
            var r = TapOnlyRoutine();
            var s = NewSession(1);
            int waveSize = s.Zombies;

            var after = RunTicks(s, r, TicksUntilNextShot(in s));

            Assert.Less(after.Zombies, waveSize, "자동 공격으로 좀비가 줄어야 함");
            Assert.Less(after.Ammo - AmmoRegenBetween(s, after), s.Ammo,
                "공격은 탄약을 소모해야 함");
        }

        static int TicksUntilNextShot(in BunkerState s)
        {
            // 충전이 임계값에 닿을 때까지 필요한 틱 수 (올림)
            int remaining = SimBalance.AttackChargeThreshold - s.AttackCharge;
            return (remaining + s.AttackRate - 1) / s.AttackRate;
        }

        static int AmmoRegenBetween(in BunkerState before, in BunkerState after)
        {
            // 구간 내 탄약 수집 발생 횟수 x 획득량 (레벨 변화 없음 가정)
            long gathers = after.TotalTicks / SimBalance.AmmoGatherInterval
                           - before.TotalTicks / SimBalance.AmmoGatherInterval;
            return (int)gathers * before.AmmoPerGather;
        }

        [Test]
        public void BunkerCannotAttack_WithoutAmmo()
        {
            var r = TapOnlyRoutine();
            var s = NewSession(1);
            s.Ammo = 0;
            int zombies = s.Zombies;

            // 탄약 수집 틱을 피해서 공격 틱만 진행
            int ticks = TicksUntilNextShot(in s);
            long nextGather = SimBalance.AmmoGatherInterval - s.TotalTicks % SimBalance.AmmoGatherInterval;
            if (ticks < nextGather)
            {
                s = RunTicks(s, r, ticks);
                Assert.AreEqual(zombies, s.Zombies, "탄약이 없으면 발사하지 못해야 함");
            }
        }

        [Test]
        public void AmmoGather_AccruesOverTime()
        {
            var r = TapOnlyRoutine();
            var start = NewSession(2);
            start.Ammo = 0;
            start.TotalTicks = SimBalance.AmmoGatherInterval - 1;
            start.TickInPhase = 0;
            var s = RunTicks(start, r, 1);

            Assert.AreEqual(start.Ammo + start.AmmoPerGather, s.Ammo);
        }

        [Test]
        public void AmmoUpgrade_IncreasesGatherAmount()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000;
            int before = s.AmmoPerGather;

            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.AmmoGather));
            Assert.AreEqual(before + SimBalance.AmmoGatherPerLevel, s.AmmoPerGather);
        }

        [Test]
        public void AmmoGatherAndCap_AreCappedAtDeliveryCeiling()
        {
            var s = BunkerState.NewGame(1);
            s.BunkerLevel = SimBalance.UnlockLevel(UpgradeKind.AmmoCap);
            s.Scrap = new BigNumber(999d, 100);

            for (int i = 0; i < 300; i++) Upgrades.TryBuy(ref s, UpgradeKind.AmmoGather);
            for (int i = 0; i < 300; i++) Upgrades.TryBuy(ref s, UpgradeKind.AmmoCap);

            Assert.AreEqual(SimBalance.MaxAmmoPerGather, s.AmmoPerGather, "배달량은 천장을 넘지 않아야 함");
            Assert.AreEqual(SimBalance.MaxAmmoCap, s.MaxAmmo, "보유 상한은 천장을 넘지 않아야 함");
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.AmmoGather));
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.AmmoCap));
        }

        [Test]
        public void AmmoGather_StopsAtCap()
        {
            var s = NewSession(2);
            s.Ammo = s.MaxAmmo;
            s.TotalTicks = SimBalance.AmmoGatherInterval - 1;
            s.TickInPhase = 0;

            var after = RunTicks(s, TapOnlyRoutine(), 1);

            Assert.AreEqual(s.MaxAmmo, after.Ammo, "탄약 수집은 보유 상한을 넘길 수 없어야 함");
        }

        [Test]
        public void UpgradeAmmoCap_RaisesMaxAmmo()
        {
            var s = BunkerState.NewGame(1);
            s.BunkerLevel = SimBalance.UnlockLevel(UpgradeKind.AmmoCap);
            s.Scrap = 1000;
            int before = s.MaxAmmo;

            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.AmmoCap));
            Assert.AreEqual(before + SimBalance.AmmoCapPerLevel, s.MaxAmmo);
        }

        [Test]
        public void Collection_ReturnsTheAwardIncludingLuckyBonus()
        {
            var s = NewSession(1);
            s.ScrapLevel = 3;
            s.BunkerLevel = SimBalance.MaxBunkerLevel;
            s.Scrap = 100000;
            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.Lucky));
            bool lucky = false, normal = false;
            for (int i = 0; i < 300; i++)
            {
                var before = s.Scrap;
                var gain = Simulator.Collect(ref s);
                Assert.AreEqual(before + gain, s.Scrap);
                lucky |= gain == s.TapGain * 3;
                normal |= gain == s.TapGain;
            }
            Assert.IsTrue(lucky && normal);
        }

        [Test]
        public void RoutinePresets_KeepIndependentLengthsAndBlocksUntilReset()
        {
            var r = RoutineConfig.Default();
            r.Slots[0] = SimCommandType.BuyAttack;
            Assert.IsTrue(r.SelectPreset(1));
            r.Resize(6);
            r.Slots[5] = SimCommandType.BuyWall;
            Assert.IsTrue(r.SelectPreset(2));
            Assert.AreEqual(SimCommandType.BuyXp, r.Slots[2]);
            Assert.IsFalse(r.SelectPreset(2));
            Assert.IsFalse(r.SelectPreset(-1));
            Assert.IsFalse(r.SelectPreset(RoutineConfig.PresetCount));
            Assert.AreEqual(2, r.ActivePreset);
            r.SelectPreset(0);
            Assert.AreEqual(4, r.Slots.Length);
            Assert.AreEqual(SimCommandType.BuyAttack, r.Slots[0]);
            r.SelectPreset(1);
            Assert.AreEqual(SimCommandType.BuyWall, r.Slots[5]);
            r.ResetPresets();
            Assert.AreEqual(0, r.ActivePreset);
            Assert.AreEqual(SimCommandType.Tap, r.Slots[0]);
            Assert.AreEqual(4, r.PresetAt(1).Length);
        }

        [Test]
        public void UpgradeScrapGain_IncreasesTapGain_ForTapBlockToo()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000;
            BigNumber before = s.TapGain;

            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.ScrapGain));
            Assert.AreEqual(before + SimBalance.TapScrapPerLevel, s.TapGain);

            // 매크로 Tap 블록도 같은 획득량을 써야 함
            s = Simulator.StartSession(s, NullSimLogger.Instance);
            BigNumber scrapBefore = s.Scrap;
            s = RunTicks(s, TapOnlyRoutine(), s.AutoInterval);
            Assert.AreEqual(scrapBefore + s.TapGain, s.Scrap);
        }

        [Test]
        public void Armor_ReducesEachZombieHitByPercent()
        {
            var s = NewSession(1);
            s.Ammo = 0;
            s.ArmorLevel = 10; // 20% 감소
            ReadyAllZombiesToAttack(ref s);
            for (int i = 1; i < s.Zombies; i++) s.ZombieAgents[i].AttackCooldownTicks = 2;
            BigNumber hpBefore = s.WallHp;
            var log = new RecordingLogger();

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, log);
            Assert.AreEqual(hpBefore - 0.8d, s.WallHp);
            Assert.AreEqual(1, log.WallHitCount);
            Assert.AreEqual(new BigNumber(0.8d), log.LastWallHitDamage);

            // 방어력 상한에서도 개별 타격은 0이 되지 않는다.
            s.ArmorLevel = 1000;
            Assert.AreEqual(SimBalance.ArmorPercentCap, s.ArmorPercent);
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.Armor));
            s.ZombieAgents[0].AttackCooldownTicks = 1;
            for (int i = 1; i < s.Zombies; i++) s.ZombieAgents[i].AttackCooldownTicks = 2;
            hpBefore = s.WallHp;
            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(hpBefore - 0.4d, s.WallHp);
        }

        [Test]
        public void Regen_HealsWall_UpToMax()
        {
            var s = NewSession(1);
            s.WallHp = 50;
            s.RegenLevel = 2;
            s.TotalTicks = SimBalance.WallRegenInterval - 1;
            s.TickInPhase = 0;

            s = RunTicks(s, TapOnlyRoutine(), 1);
            Assert.AreEqual(50 + s.WallRegen, s.WallHp);

            s.WallHp = s.MaxWallHp - 1;
            s.TotalTicks = SimBalance.WallRegenInterval * 2 - 1;
            s.TickInPhase = 0;
            s = RunTicks(s, TapOnlyRoutine(), 1);
            Assert.AreEqual(s.MaxWallHp, s.WallHp, "재생은 최대치를 넘길 수 없어야 함");
        }

        [Test]
        public void UpgradeAttack_SpendsScrap_AndIncreasesPower()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 100;
            BigNumber before = s.AttackPower;
            BigNumber cost = Upgrades.Cost(in s, UpgradeKind.Attack);

            bool bought = Upgrades.TryBuy(ref s, UpgradeKind.Attack);

            Assert.IsTrue(bought);
            Assert.AreEqual(100 - cost, s.Scrap);
            Assert.AreEqual(before + 1, s.AttackPower);
        }

        [Test]
        public void UpgradeCost_GrowsGeometrically_FromRunLevel()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000;
            BigNumber first = Upgrades.Cost(in s, UpgradeKind.Attack);

            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.Attack));
            BigNumber second = Upgrades.Cost(in s, UpgradeKind.Attack);

            Assert.AreEqual(new BigNumber(SimBalance.AttackUpgradeBaseCost), first);
            Assert.AreEqual(
                (new BigNumber(SimBalance.AttackUpgradeBaseCost)
                    * SimBalance.AttackUpgradeCostGrowth).Ceiling(),
                second);
            Assert.IsTrue(second > first);
        }

        [Test]
        public void ScrapGainCost_StartsCheapAndRequiresMoreTapsPerPurchase()
        {
            var s = BunkerState.NewGame(1);
            foreach (int taps in new[] { 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24 })
            {
                BigNumber gain = s.TapGain;
                BigNumber cost = Upgrades.Cost(in s, UpgradeKind.ScrapGain);
                Assert.AreEqual(gain * taps, cost);
                s.Scrap = gain * (taps - 1);
                Assert.IsFalse(Upgrades.TryBuy(ref s, UpgradeKind.ScrapGain));
                s.Scrap += gain;
                Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.ScrapGain));
                Assert.AreEqual(BigNumber.Zero, s.Scrap);
                Assert.AreEqual(gain + 1, s.TapGain);
            }
        }

        [Test]
        public void ScrapGainCost_PermanentBonusDoesNotRaiseRunPrices()
        {
            var s = BunkerState.NewGame(1);
            s.PermanentScrapLevel = 5;
            Assert.AreEqual(new BigNumber(8), Upgrades.Cost(in s, UpgradeKind.ScrapGain));
            s.ScrapLevel = 10;
            Assert.AreEqual(new BigNumber(288), Upgrades.Cost(in s, UpgradeKind.ScrapGain));
        }

        [Test]
        public void PermanentStartLevel_RaisesStat_WithoutRaisingFirstRunCost()
        {
            var baseState = BunkerState.NewGame(1);
            BigNumber baseCost = Upgrades.Cost(in baseState, UpgradeKind.Attack);

            var boosted = baseState;
            boosted.PermanentAttackLevel = 5;

            Assert.AreEqual(5, Upgrades.TotalLevelOf(in boosted, UpgradeKind.Attack));
            Assert.AreEqual(new BigNumber(SimBalance.BaseAttackPower + 5), boosted.AttackPower);
            Assert.AreEqual(baseCost, Upgrades.Cost(in boosted, UpgradeKind.Attack),
                "영구 시작 레벨은 새 런의 첫 구매 가격을 올리면 안 됨");
        }

        [Test]
        public void GoldShop_BuysPermanentBaseUpgrade_WithoutRaisingRunCost()
        {
            var s = BunkerState.NewGame(1);
            s.Gold = 10;
            BigNumber runCost = Upgrades.Cost(in s, UpgradeKind.Attack);
            BigNumber firstGoldCost = Upgrades.PermanentGoldCost(in s, UpgradeKind.Attack);

            Assert.AreEqual(new BigNumber(1), firstGoldCost);
            Assert.IsTrue(Upgrades.TryBuyPermanentWithGold(ref s, UpgradeKind.Attack));
            Assert.AreEqual(new BigNumber(9), s.Gold);
            Assert.AreEqual(1, s.PermanentAttackLevel);
            Assert.AreEqual(new BigNumber(SimBalance.BaseAttackPower + 1), s.AttackPower);
            Assert.AreEqual(runCost, Upgrades.Cost(in s, UpgradeKind.Attack));
            Assert.AreEqual(new BigNumber(2),
                Upgrades.PermanentGoldCost(in s, UpgradeKind.Attack));
            Assert.IsFalse(Upgrades.TryBuyPermanentWithGold(ref s, UpgradeKind.Tick),
                "자동 실행 속도는 골드가 아니라 레드코인 상점에서만 구매해야 함");
        }

        [Test]
        public void UpgradeWall_RaisesMaxHp_AndHeals()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 100;
            s.WallHp = 50;

            Upgrades.TryBuy(ref s, UpgradeKind.Wall);

            Assert.AreEqual(new BigNumber(SimBalance.MaxWallHp + SimBalance.WallHpPerLevel), s.MaxWallHp);
            Assert.AreEqual(new BigNumber(50 + SimBalance.WallHpPerLevel), s.WallHp);
        }

        [Test]
        public void RedCoinAutoExecutionRate_IsPermanentLinear_AndCapsAtLevelOneHundred()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = new BigNumber(999d, 100);
            s.RedCoins = int.MaxValue;

            Assert.AreEqual(0.5d, s.AutoExecutionsPerSecond, 0.000001d);
            Assert.AreEqual(5, Upgrades.TotalLevelOf(in s, UpgradeKind.Tick));
            BigNumber scrapBefore = s.Scrap;
            Assert.IsFalse(Upgrades.TryBuy(ref s, UpgradeKind.Tick),
                "자동 실행 속도는 고철 상점에서 살 수 없어야 함");
            Assert.AreEqual(scrapBefore, s.Scrap);

            int firstCost = Upgrades.AutoExecutionRedCoinCost(in s);
            int redCoinsBefore = s.RedCoins;
            Assert.IsTrue(Upgrades.TryBuyAutoExecutionWithRedCoins(ref s));
            Assert.AreEqual(redCoinsBefore - firstCost, s.RedCoins);
            Assert.AreEqual(0.6d, s.AutoExecutionsPerSecond, 0.000001d);
            Assert.AreEqual(6, Upgrades.TotalLevelOf(in s, UpgradeKind.Tick));
            Assert.AreEqual(1, s.RedCoinAutoSpeedLevel);
            Assert.Greater(Upgrades.AutoExecutionRedCoinCost(in s), firstCost);

            int remainingPurchases = SimBalance.MaxAutoLevel - SimBalance.BaseAutoLevel - 1;
            for (int i = 0; i < remainingPurchases; i++)
                Assert.IsTrue(Upgrades.TryBuyAutoExecutionWithRedCoins(ref s));

            Assert.AreEqual(0, s.TickLevel);
            Assert.AreEqual(95, s.RedCoinAutoSpeedLevel);
            Assert.AreEqual(100, Upgrades.TotalLevelOf(in s, UpgradeKind.Tick));
            Assert.AreEqual(10d, s.AutoExecutionsPerSecond, 0.000001d);
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.Tick));
            Assert.IsFalse(Upgrades.TryBuyAutoExecutionWithRedCoins(ref s));
        }

        [Test]
        public void MaxAutoExecutionRate_RunsExactlyOncePerTick()
        {
            var s = NewSession(1);
            s.RedCoinAutoSpeedLevel = SimBalance.MaxAutoLevel - SimBalance.BaseAutoLevel;
            var log = new RecordingLogger();

            for (int i = 0; i < 20; i++)
                s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, log);

            Assert.AreEqual(20, log.MacroExecutedCount,
                "초당 10회는 0.1초 틱마다 정확히 한 번만 실행돼야 함");
        }

        [Test]
        public void UpgradeAttackSpeed_NeverExceedsMaxRate()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = new BigNumber(999d, 100);

            for (int i = 0; i < 110; i++) Upgrades.TryBuy(ref s, UpgradeKind.AttackSpeed);

            Assert.AreEqual(SimBalance.MaxAttackRate, s.AttackRate);
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.AttackSpeed));
        }

        [Test]
        public void UpgradeCrit_IsCappedAtMaxChance()
        {
            var s = BunkerState.NewGame(1);
            s.BunkerLevel = SimBalance.UnlockLevel(UpgradeKind.Crit);
            s.Scrap = new BigNumber(999d, 100);

            for (int i = 0; i < 50; i++) Upgrades.TryBuy(ref s, UpgradeKind.Crit);

            Assert.AreEqual(SimBalance.CritChanceCap, s.CritChance);
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.Crit));
        }

        [Test]
        public void CritChance_CanReachOneHundredPercent()
        {
            var s = BunkerState.NewGame(1);
            s.CritLevel = 20;

            Assert.AreEqual(100, s.CritChance);
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.Crit));
        }

        [Test]
        public void UpgradeCritDamage_IncreasesMultiplier()
        {
            var s = BunkerState.NewGame(1);
            s.BunkerLevel = SimBalance.UnlockLevel(UpgradeKind.CritDamage);
            s.Scrap = 1000;
            int before = s.CritDamagePercent;

            Assert.AreEqual(100, before, "치명타 데미지는 일반 공격과 같은 100%에서 시작해야 함");
            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.CritDamage));
            Assert.AreEqual(105, s.CritDamagePercent, "첫 강화 후 치명타 데미지는 105%여야 함");
        }

        [Test]
        public void ZombieHp_ScalesWithWave()
        {
            var s = BunkerState.NewGame(1);
            Assert.AreEqual(new BigNumber(SimBalance.ZombieBaseHp), s.CurrentZombieHp);

            s.Wave = 2;
            Assert.AreEqual(
                BigNumber.Pow(SimBalance.ZombieHpGrowthPerWave, 1) * SimBalance.ZombieBaseHp,
                s.CurrentZombieHp);
        }

        [Test]
        public void ZombieAttackDamage_ScalesExponentiallyWithWave()
        {
            var s = NewSession(11);
            s.Wave = 3;
            RebuildZombies(ref s, 1);
            ReadyAllZombiesToAttack(ref s);
            s.Ammo = 0;
            s.WallHp = 1000;
            var log = new RecordingLogger();

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, log);

            BigNumber expected = BigNumber.Pow(
                SimBalance.ZombieAttackDamageGrowthPerWave, s.Wave - 1)
                * SimBalance.ZombieAttackDamage;
            Assert.AreEqual(expected, log.LastWallHitDamage);
            Assert.AreEqual(new BigNumber(1000) - expected, s.WallHp);
        }

        [Test]
        public void MainTarget_StaysUntilShotEvenIfAnotherIsCloser()
        {
            var s = NewSession(1);
            RebuildZombies(ref s, 2);
            s.ZombieAgents[0].RadiusMilli = 4000;
            s.ZombieAgents[1].RadiusMilli = 5000;
            s.ZombieAgents[0].Hp = 10;
            var r = TapOnlyRoutine();
            s = RunTicks(s, r, 1);
            int first = s.ZombieAgents[0].Id;
            Assert.AreEqual(first, s.MainTargetId);
            s.ZombieAgents[1].RadiusMilli = 3000;
            s.Ammo = 0;
            s.AttackCharge = SimBalance.AttackChargeThreshold;
            s = RunTicks(s, r, 2);
            Assert.AreEqual(first, s.MainTargetId);
            s.Ammo = 1;
            s = RunTicks(s, r, 1);
            Assert.AreEqual(new BigNumber(9), s.ZombieAgents[0].Hp);
            Assert.AreEqual(s.ZombieAgents[1].Id, s.MainTargetId);
        }

        [Test]
        public void MainTarget_ReacquiresWhenMissingOrOutOfRange()
        {
            var s = NewSession(1);
            RebuildZombies(ref s, 2);
            s.MainTargetId = s.ZombieAgents[0].Id;
            s.ZombieAgents[0].RadiusMilli = SimBalance.ZombieSpawnRadiusMaxMilli + 1000;
            s.ZombieAgents[1].RadiusMilli = 4000;
            s = RunTicks(s, TapOnlyRoutine(), 1);
            Assert.AreEqual(s.ZombieAgents[1].Id, s.MainTargetId);
            s.MainTargetId = int.MaxValue;
            s = RunTicks(s, TapOnlyRoutine(), 1, SimMode.Offline);
            Assert.AreEqual(s.ZombieAgents[1].Id, s.MainTargetId);
            Assert.AreEqual(0, Simulator.ReturnToLobby(s).MainTargetId);
        }

        [Test]
        public void Attack_DiscardsOverkill_AfterKillingOneZombie()
        {
            var s = NewSession(1);
            s.Wave = 2;
            BigNumber fullHp = s.CurrentZombieHp;
            RebuildZombies(ref s, 5);
            s.AttackCharge = SimBalance.AttackChargeThreshold - s.AttackRate; // 다음 틱에 발사
            s.WaveSize = 5;
            s.Ammo = 1;
            s.AttackLevel = 2; // 데미지 3 (기본 1 + 2)
            s.CritLevel = 0;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            // 데미지 3으로 HP 2인 좀비 한 마리만 처치하고 초과 데미지 1은 버린다.
            Assert.AreEqual(4, s.Zombies);
            Assert.AreEqual(fullHp, s.FrontZombieHp);
        }

        [Test]
        public void Attack_TracksRemainingHp_WhenFrontZombieSurvives()
        {
            var s = NewSession(1);
            s.Wave = 2;
            BigNumber remainingHp = s.CurrentZombieHp - SimBalance.BaseAttackPower;
            RebuildZombies(ref s, 5);
            s.AttackCharge = SimBalance.AttackChargeThreshold - s.AttackRate; // 다음 틱에 발사
            s.WaveSize = 5;
            s.Ammo = 1;
            s.AttackLevel = 0; // 데미지 1
            s.CritLevel = 0;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(5, s.Zombies);
            Assert.AreEqual(remainingHp, s.FrontZombieHp);
        }

        [Test]
        public void Upgrade_FailsWithoutScrap()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 0;

            Assert.IsFalse(Upgrades.TryBuy(ref s, UpgradeKind.Attack));
            Assert.AreEqual(0, s.AttackLevel);
        }

        [Test]
        public void BuyBlock_PressesUpgradeButton_WhenAffordable()
        {
            var r = new RoutineConfig { Slots = new[] { SimCommandType.BuyAttack } };
            var s = NewSession(1);
            s.Scrap = 100;
            var log = new RecordingLogger();

            for (int i = 0; i < s.AutoInterval; i++)
            {
                s = Simulator.Tick(s, r, SimMode.Online, log);
            }

            Assert.AreEqual(1, s.AttackLevel, "고철이 충분하면 매크로가 업그레이드 버튼을 눌러야 함");
            Assert.AreEqual(1, log.MacroExecutedCount);
            Assert.AreEqual(0, log.LastMacroExecutedSlot);
            Assert.AreEqual(0, log.MacroFailedCount);
        }

        [Test]
        public void BuyBlock_FailsSilently_WhenBroke()
        {
            var r = new RoutineConfig { Slots = new[] { SimCommandType.BuyAttack } };
            var s = NewSession(1);
            s.Scrap = 0;
            var log = new RecordingLogger();

            for (int i = 0; i < s.AutoInterval * 3; i++)
            {
                s = Simulator.Tick(s, r, SimMode.Online, log);
            }

            Assert.AreEqual(0, s.AttackLevel, "고철이 없으면 실행이 안 되고 넘어가야 함");
            Assert.AreEqual(3, log.MacroExecutedCount, "성공 여부와 무관하게 자동 실행 이벤트를 남겨야 함");
            Assert.AreEqual(0, log.LastMacroExecutedSlot);
            Assert.AreEqual(3, log.MacroFailedCount, "고철 부족 실패는 슬롯 실패 이벤트를 남겨야 함");
            Assert.AreEqual(0, log.LastMacroFailedSlot);
            Assert.IsFalse(s.Breached);
        }

        [TestCase(1, SessionTheme.Day, 0f, 0f)]
        [TestCase(2, SessionTheme.Dusk, 0f, 1f)]
        [TestCase(3, SessionTheme.Night, 1f, 1f)]
        [TestCase(4, SessionTheme.Dawn, 1f, 0f)]
        [TestCase(5, SessionTheme.Day, 0f, 0f)]
        public void ThemeBlend_FollowsWaveWithoutBoundaryJump(int wave, SessionTheme phase, float start, float end)
        {
            var s = NewSession(1);
            s.Phase = SessionTheme.Night;
            s.Wave = wave;
            Assert.AreEqual(phase, s.Theme);
            Assert.AreEqual(start, Simulator.ThemeBlend(in s));
            s.TickInPhase = SimBalance.WaveDurationTicks / 2;
            Assert.AreEqual((start + end) / 2f, Simulator.ThemeBlend(in s), 0.001f);
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;
            Assert.AreEqual(end, Simulator.ThemeBlend(in s, 1f));
            var offline = Simulator.Run(s, TapOnlyRoutine(), 1, NullSimLogger.Instance);
            for (int i = 0; i < SimBalance.TicksPerSecond; i++)
                Simulator.TickInPlace(ref s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(wave + 1, s.Wave);
            Assert.AreEqual(Simulator.ThemeBlend(in s), Simulator.ThemeBlend(in offline));
            s = Simulator.ReturnToLobby(s);
            Assert.AreEqual(0f, Simulator.ThemeBlend(in s));
        }

        [TestCase(20, 0)]
        [TestCase(21, 1)]
        [TestCase(41, 2)]
        public void DeathToLobby_PaysOnce_AndPermanentPurchasesCarryOver(int wave, int reward)
        {
            var s = NewSession(3);
            s.PermanentBunkerLevel = s.BunkerLevel = SimBalance.UnlockLevel(UpgradeKind.AmmoCap);
            s.Wave = wave;
            s.WallHp = 1;
            ReadyAllZombiesToAttack(ref s);
            s = RunTicks(s, TapOnlyRoutine(), 1);
            Assert.IsTrue(s.Breached);
            s = Simulator.ReturnToLobby(s);
            s = Simulator.ReturnToLobby(s);
            Assert.AreEqual(wave, s.LastRunWave);
            Assert.AreEqual(reward, s.RedCoins);
            Assert.AreEqual(Simulator.GoldRewardForClearedWaves(wave - 1), s.Gold);
            Assert.IsTrue(Upgrades.TryBuyPermanentWithGold(ref s, UpgradeKind.Attack));
            Assert.IsTrue(Upgrades.TryBuyPermanentWithGold(ref s, UpgradeKind.AmmoCap));
            s = Simulator.StartSession(s, NullSimLogger.Instance);
            Assert.AreEqual(1, s.Wave);
            Assert.AreEqual(1, s.PermanentAttackLevel);
            Assert.AreEqual(s.MaxAmmo, s.Ammo);
            Assert.AreEqual(s.MaxWallHp, s.WallHp);
        }

        [TestCase(1)]
        [TestCase(21)]
        public void RetireSession_SettlesClearedWavesOnce(int wave)
        {
            var s = NewSession(3);
            s.Wave = wave;
            s.AttackLevel = 4;
            s.PermanentAttackLevel = 2;
            s = Simulator.RetireSession(s, NullSimLogger.Instance);
            s = Simulator.RetireSession(s, NullSimLogger.Instance);
            s = Simulator.ReturnToLobby(s);
            Assert.IsFalse(s.SessionActive);
            Assert.IsFalse(s.Breached);
            Assert.AreEqual(wave, s.LastRunWave);
            Assert.AreEqual(Simulator.GoldRewardForClearedWaves(wave - 1), s.Gold);
            Assert.AreEqual((wave - 1) / SimBalance.ClearedWavesPerRedCoin, s.RedCoins);
            Assert.AreEqual(0, s.AttackLevel);
            Assert.AreEqual(2, s.PermanentAttackLevel);
        }

        [Test]
        public void ReturnToLobby_PreservesGrowthAndResources()
        {
            var s = NewSession(11);
            s.Scrap = 321;
            s.AttackLevel = 4;

            s = Simulator.ReturnToLobby(s);

            Assert.IsFalse(s.SessionActive);
            Assert.IsFalse(s.Breached);
            Assert.AreEqual(0, s.Wave);
            Assert.AreEqual(new BigNumber(321), s.Scrap);
            Assert.AreEqual(4, s.AttackLevel);
            Assert.AreEqual(s.MaxWallHp, s.WallHp);
        }

        [Test]
        public void AllUpgrades_RespectLevelInShopAndMacro()
        {
            var found = new System.Collections.Generic.HashSet<UpgradeKind>();
            foreach (SimCommandType command in Enum.GetValues(typeof(SimCommandType)))
            {
                if (!Simulator.TryUpgradeOf(command, out var kind)) continue;
                Assert.IsTrue(found.Add(kind));
                int level = SimBalance.UnlockLevel(kind);
                Assert.That(level, Is.InRange(1, SimBalance.MaxBunkerLevel));
                var s = NewSession(15);
                s.Gold = s.Scrap = 10000;
                var routine = new RoutineConfig { Slots = new[] { command } };
                if (level > 1)
                {
                    s.BunkerLevel = level - 1;
                    Assert.IsFalse(Upgrades.TryBuy(ref s, kind));
                    Assert.IsFalse(Upgrades.TryBuyPermanentWithGold(ref s, kind));
                    s.AutoCharge = SimBalance.AutoChargeThreshold - s.AutoRate;
                    s = Simulator.Tick(s, routine, SimMode.Online, NullSimLogger.Instance);
                    Assert.AreEqual(0, s.Rank(kind));
                }
                s = Simulator.ReturnToLobby(s);
                s.PermanentBunkerLevel = s.BunkerLevel = level;
                Assert.IsTrue(Upgrades.TryBuyPermanentWithGold(ref s, kind), kind.ToString());
                s = Simulator.StartSession(s, NullSimLogger.Instance);
                s.AutoCharge = SimBalance.AutoChargeThreshold - s.AutoRate;
                s = Simulator.Tick(s, routine, SimMode.Online, NullSimLogger.Instance);
                Assert.AreEqual(2, s.Rank(kind), kind.ToString());
                s = Simulator.ReturnToLobby(Simulator.RetireSession(s, NullSimLogger.Instance));
                Assert.AreEqual(1, s.Rank(kind));
                Assert.AreEqual(level, s.BunkerLevel);
            }
            Assert.AreEqual(44, found.Count);
        }

        [Test]
        public void BunkerXp_KillsWavesCapAndRetirement()
        {
            var s = NewSession(7);
            s.AttackLevel = 100;
            s.AttackCharge = SimBalance.AttackChargeThreshold;
            s = RunTicks(s, TapOnlyRoutine(), 1);
            Assert.AreEqual(SimBalance.KillXp, s.BunkerXp);
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;
            s = RunTicks(s, TapOnlyRoutine(), 1);
            Assert.AreEqual(2, s.BunkerLevel);
            Assert.Greater(s.BunkerXp, 0);
            s = Simulator.ReturnToLobby(Simulator.RetireSession(s, NullSimLogger.Instance));
            Assert.AreEqual(0, s.BunkerXp);
            Assert.AreEqual(1, s.BunkerLevel);
            Upgrades.EarnXp(ref s, 1000000);
            Assert.AreEqual(SimBalance.MaxBunkerLevel, s.BunkerLevel);
            Assert.AreEqual(0, s.BunkerXp);
        }

        [Test]
        public void FullArsenal_OnlineAndOfflineMatch()
        {
            var s = BunkerState.NewGame(7);
            s.PermanentBunkerLevel = s.BunkerLevel = SimBalance.MaxBunkerLevel;
            s.Gold = 10000;
            foreach (UpgradeKind kind in Enum.GetValues(typeof(UpgradeKind)))
                if (kind != UpgradeKind.Tick) Assert.IsTrue(Upgrades.TryBuyPermanentWithGold(ref s, kind));
            var before = s;
            s = Simulator.StartSession(s, NullSimLogger.Instance);
            var routine = new RoutineConfig { Slots = new[] { SimCommandType.BuyIncome, SimCommandType.Tap } };
            s.Scrap = 5000;
            var offline = Simulator.Run(s, routine, 180, NullSimLogger.Instance);
            var online = RunTicks(s, routine, 180 * SimBalance.TicksPerSecond);
            Assert.AreEqual(online.Scrap, offline.Scrap);
            Assert.AreEqual(online.WallHp, offline.WallHp);
            Assert.AreEqual(online.Zombies, offline.Zombies);
            Assert.AreEqual(online.RngState, offline.RngState);
            Assert.AreEqual(1, before.Rank(UpgradeKind.Income));
            Assert.AreEqual(1, s.Rank(UpgradeKind.Income));
        }

        [Test]
        public void BaseGoldAndTemporaryXp_UnlockThenRelock()
        {
            var s = BunkerState.NewGame(9);
            s.Gold = Upgrades.StartLevelCost(s);
            s.RedCoins = 7;
            Assert.IsFalse(Upgrades.BuyXp(ref s));
            Assert.IsTrue(Upgrades.BuyStartLevel(ref s));
            Assert.AreEqual(BigNumber.Zero, s.Gold);
            Assert.AreEqual(7, s.RedCoins);
            Assert.AreEqual(2, s.PermanentBunkerLevel);
            Assert.IsFalse(Upgrades.BuyStartLevel(ref s));
            s = Simulator.StartSession(s, NullSimLogger.Instance);
            Assert.IsFalse(Upgrades.BuyXp(ref s));
            s.Scrap = 1000;
            Assert.IsFalse(Upgrades.TryBuy(ref s, UpgradeKind.Crit));
            var routine = new RoutineConfig {Slots = new[] {SimCommandType.BuyXp}};
            s.AutoCharge = SimBalance.AutoChargeThreshold - s.AutoRate;
            s = Simulator.Tick(s, routine, SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(SimBalance.XpBundle, s.BunkerXp);
            Assert.AreEqual(new BigNumber(1000 - SimBalance.XpScrapPrice), s.Scrap);
            while (s.BunkerLevel < 3) Assert.IsTrue(Upgrades.BuyXp(ref s));
            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.Crit));
            s = Simulator.ReturnToLobby(Simulator.RetireSession(s, NullSimLogger.Instance));
            Assert.AreEqual(2, s.BunkerLevel);
            Assert.AreEqual(0, s.BunkerXp);
            Assert.AreEqual(0, s.CritLevel);
            Assert.IsFalse(Upgrades.IsUnlocked(s, UpgradeKind.Crit));
            Assert.IsTrue(Upgrades.IsUnlocked(s, UpgradeKind.Armor));
        }

        [Test]
        public void EveryBunkerLevelUnlocksSomething()
        {
            for (int level = 1; level <= SimBalance.MaxBunkerLevel; level++)
            {
                bool available = false;
                foreach (UpgradeKind kind in Enum.GetValues(typeof(UpgradeKind)))
                    available |= SimBalance.UnlockLevel(kind) == level;
                Assert.IsTrue(available, level.ToString());
            }
        }

        [Test]
        public void SavedSlot_SkipsLockedAndRunsAfterXpPurchase()
        {
            var s = NewSession(1);
            s.Scrap = 1000;
            var r = new RoutineConfig { Slots = new[] { SimCommandType.BuyArmor } };
            s.AutoCharge = SimBalance.AutoChargeThreshold - s.AutoRate;
            s = Simulator.Tick(s, r, SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(0, s.ArmorLevel);
            Assert.IsTrue(Upgrades.BuyXp(ref s));
            Assert.IsTrue(Upgrades.BuyXp(ref s));
            s.AutoCharge = SimBalance.AutoChargeThreshold - s.AutoRate;
            s = Simulator.Tick(s, r, SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(1, s.ArmorLevel);
            s = Simulator.StartSession(Simulator.ReturnToLobby(
                Simulator.RetireSession(s, NullSimLogger.Instance)), NullSimLogger.Instance);
            s.Scrap = 1000;
            s.AutoCharge = SimBalance.AutoChargeThreshold - s.AutoRate;
            s = Simulator.Tick(s, r, SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(0, s.ArmorLevel);
            Assert.AreEqual(SimCommandType.BuyArmor, r.Slots[0]);
        }

        [Test]
        public void SupportKills_AwardXpAndDoNotSpendAmmo()
        {
            var s = NewSession(3);
            s.BunkerLevel = SimBalance.UnlockLevel(UpgradeKind.Grenade);
            s.Scrap = 1000;
            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.Grenade));
            s.AttackLevel = 1000;
            s.Ammo = 0;
            s.SessionTicks = SimBalance.Support[0].period - 1;
            for (int i = 1; i < s.Zombies; i++)
            {
                s.ZombieAgents[i].RadiusMilli = s.ZombieAgents[0].RadiusMilli;
                s.ZombieAgents[i].AngleMilliDegrees = s.ZombieAgents[0].AngleMilliDegrees;
            }
            int count = s.Zombies;
            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(count * SimBalance.KillXp, s.BunkerXp);
            Assert.AreEqual(0, s.Zombies);
            Assert.AreEqual(0, s.Ammo);
        }

        [Test]
        public void MaxBunker_RejectsBothCurrencies()
        {
            var s = BunkerState.NewGame(1);
            s.PermanentBunkerLevel = s.BunkerLevel = SimBalance.MaxBunkerLevel;
            s.Gold = new BigNumber(1, 20);
            Assert.IsFalse(Upgrades.BuyStartLevel(ref s));
            s = Simulator.StartSession(s, NullSimLogger.Instance);
            s.Scrap = 1000;
            Assert.IsFalse(Upgrades.BuyXp(ref s));
            Assert.AreEqual(new BigNumber(1000), s.Scrap);
        }
    }
}
