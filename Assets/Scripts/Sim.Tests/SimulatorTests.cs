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

        /// <summary>전투에 영향 없는 루틴 (수동수집만 — 기본 블록).</summary>
        static RoutineConfig TapOnlyRoutine() =>
            new RoutineConfig { Slots = new[] { SimCommandType.Tap } };

        static BunkerState NewSession(uint seed, SessionTheme theme = SessionTheme.Day) =>
            Simulator.StartSession(BunkerState.NewGame(seed), theme, NullSimLogger.Instance);

        sealed class RecordingLogger : ISimLogger
        {
            public int MacroFailedCount;
            public int LastMacroFailedSlot = -1;
            public int MacroExecutedCount;
            public int LastMacroExecutedSlot = -1;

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
        public void StartSession_SpawnsFirstWave_WithSelectedTheme()
        {
            var s = NewSession(1, SessionTheme.Night);

            Assert.IsTrue(s.SessionActive);
            Assert.AreEqual(SessionTheme.Night, s.Theme);
            Assert.AreEqual(1, s.Wave);
            Assert.Greater(s.Zombies, 0);
            Assert.AreEqual(s.Zombies, s.WaveSize);
        }

        [Test]
        public void ClearedWave_WaitsForWaveTimer_BeforeNextSpawn()
        {
            var s = NewSession(1, SessionTheme.Day);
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
            Assert.AreEqual(SessionTheme.Day, s.Theme);
            Assert.Greater(s.Zombies, 0);
        }

        [Test]
        public void WaveTimeout_SpawnsNextWave_OnTopOfRemainingZombies()
        {
            var s = NewSession(1, SessionTheme.Day);
            s.Ammo = 0; // 공격으로 좀비가 줄지 않게
            s.WallHp = 100000; // 벽이 뚫리지 않게 (WallHp는 int 필드라 직접 세팅 가능)
            s.WallLevel = 10000;
            int remaining = s.Zombies;
            s.FrontZombieHp = 1; // 맨 앞 좀비가 데미지를 입은 상태
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(2, s.Wave, "제한 시간이 지나면 좀비가 남아 있어도 다음 웨이브가 와야 함");
            Assert.Greater(s.Zombies, remaining, "새 웨이브는 남은 좀비 위에 합류해야 함");
            Assert.AreEqual(1, s.FrontZombieHp, "시간 초과 전환에서 맨 앞 좀비의 남은 HP는 유지돼야 함");
            Assert.AreEqual(0, s.TickInPhase, "웨이브 타이머는 리셋돼야 함");
        }

        [Test]
        public void WaveTimeout_DoesNotTrigger_BeforeDuration()
        {
            var s = NewSession(1, SessionTheme.Day);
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
            var s = NewSession(1, SessionTheme.Day);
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

            // 보스 HP = 대체된 일반 웨이브의 총 HP x 배수 (랜덤 폭 범위 내)
            int unitHp = s.CurrentZombieHp;
            int minCount = SimBalance.WaveBase + s.Wave * SimBalance.WaveGrowthPerWave;
            int maxCount = minCount + SimBalance.WaveRandomRange - 1;
            Assert.GreaterOrEqual(s.FrontZombieHp,
                minCount * unitHp * SimBalance.BossHpMultiplier,
                "보스 HP는 대체된 웨이브 총 HP의 배수 이상이어야 함");
            Assert.LessOrEqual(s.FrontZombieHp,
                maxCount * unitHp * SimBalance.BossHpMultiplier,
                "보스 HP는 랜덤 폭 상한을 넘지 않아야 함");
        }

        [Test]
        public void BossWave_JoinsOnTopOfRemainingZombies_OnTimeout()
        {
            var s = NewSession(1, SessionTheme.Day);
            s.Ammo = 0;
            s.WallHp = 100000;
            s.WallLevel = 10000;
            s.Zombies = 7; // 직전 웨이브를 못 잡은 상태
            s.Wave = SimBalance.BossWaveInterval - 1;
            s.TickInPhase = SimBalance.WaveDurationTicks - 1;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(8, s.Zombies, "보스는 남은 좀비 위에 한 마리로 합류해야 함");
            Assert.Greater(s.FrontZombieHp, s.CurrentZombieHp,
                "합류 시에도 맨 앞 슬롯에는 보스 HP가 실려야 함");
        }

        [Test]
        public void WaveAfterBoss_ReturnsToNormalHorde()
        {
            var s = NewSession(1, SessionTheme.Day);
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

            Assert.Greater(s.Scrap, start.Scrap);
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
        public void Breach_AwardsGoldAndRedCoins_AndResetsUpgradeLevels()
        {
            var s = NewSession(3);
            s.WallHp = 1;
            s.Ammo = 500;
            s.Scrap = 777;
            s.Zombies = 10;
            s.Wave = 25;
            s.AttackLevel = 5;
            s.WallLevel = 3;
            s.ArmorLevel = 2;
            s.AmmoCapLevel = 10;
            s.Gold = 3;
            s.RedCoins = 1;
            s.TickInPhase = SimBalance.ZombieAttackInterval - 1;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.IsTrue(s.Breached);
            Assert.AreEqual(3 + 25 * SimBalance.GoldPerWaveOnDeath, s.Gold,
                "골드는 도달 웨이브에 비례해 누적돼야 함");
            Assert.AreEqual(1 + 25 / SimBalance.WavesPerRedCoinOnDeath, s.RedCoins,
                "레드코인은 도달 웨이브 구간마다 1개씩 누적돼야 함");
            Assert.AreEqual(0, s.AttackLevel, "사망 시 일반 강화는 초기화돼야 함");
            Assert.AreEqual(0, s.WallLevel);
            Assert.AreEqual(0, s.ArmorLevel);
            Assert.AreEqual(0, s.AmmoCapLevel);
            Assert.AreEqual(SimBalance.StartingScrap, s.Scrap, "사망 시 고철은 시작값으로 초기화돼야 함");
            Assert.AreEqual(SimBalance.BaseAmmoCap, s.Ammo, "사망 시 탄약은 기본 상한 가득(20/20)으로 초기화돼야 함");
            Assert.AreEqual(SimBalance.BaseAmmoCap, s.MaxAmmo);
        }

        [Test]
        public void OnlineBreach_SetsBreachedFlag()
        {
            // 방어 없는 루틴 + 벽을 미리 깎아 다음 좀비 공격에 반드시 뚫리게 함
            var r = TapOnlyRoutine();
            var s = NewSession(3);
            s.WallHp = 1;
            s.Ammo = 0; // 자동 공격도 못 하게
            s.Zombies = 10;
            s.TickInPhase = SimBalance.ZombieAttackInterval - 1;

            s = RunTicks(s, r, 1, SimMode.Online);

            Assert.IsTrue(s.Breached);
            Assert.IsFalse(s.SessionActive);
            Assert.AreEqual(0, s.WallHp);
            Assert.AreEqual(0, s.Zombies);
        }

        [Test]
        public void OfflineBreach_EndsSessionToo()
        {
            var r = TapOnlyRoutine();
            var s = NewSession(3);
            s.WallHp = 1;
            s.Ammo = 0;
            s.Zombies = 10;
            s.TickInPhase = SimBalance.ZombieAttackInterval - 1;

            s = RunTicks(s, r, 1, SimMode.Offline);

            Assert.IsTrue(s.Breached);
            Assert.IsFalse(s.SessionActive, "오프라인에서도 벽이 무너지면 세션이 종료되어야 함");
            Assert.AreEqual(0, s.WallHp);
        }

        [Test]
        public void OfflineRun_IsCappedAt24Hours()
        {
            var r = RoutineConfig.Default();
            var startA = NewSession(9);
            startA.WallHp = int.MaxValue / 2;
            var startB = startA;
            var capped = Simulator.Run(startA, r, SimBalance.OfflineCapSeconds, NullSimLogger.Instance);
            var over = Simulator.Run(startB, r, SimBalance.OfflineCapSeconds * 10, NullSimLogger.Instance);

            Assert.AreEqual(capped.TotalTicks, over.TotalTicks);
        }

        [Test]
        public void OfflineRun_24Hours_CompletesFast()
        {
            var sw = Stopwatch.StartNew();
            var s = NewSession(5);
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
            s.Scrap = 100000000;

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
            s.Scrap = 1000;
            int before = s.MaxAmmo;

            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.AmmoCap));
            Assert.AreEqual(before + SimBalance.AmmoCapPerLevel, s.MaxAmmo);
        }

        [Test]
        public void UpgradeScrapGain_IncreasesTapGain_ForTapBlockToo()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000;
            int before = s.TapGain;

            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.ScrapGain));
            Assert.AreEqual(before + SimBalance.TapScrapPerLevel, s.TapGain);

            // 매크로 Tap 블록도 같은 획득량을 써야 함
            s = Simulator.StartSession(s, SessionTheme.Day, NullSimLogger.Instance);
            int scrapBefore = s.Scrap;
            s = RunTicks(s, TapOnlyRoutine(), s.AutoInterval);
            Assert.AreEqual(scrapBefore + s.TapGain, s.Scrap);
        }

        [Test]
        public void Armor_ReducesWallDamageByPercent_ButMinimumOneRemains()
        {
            var s = NewSession(1, SessionTheme.Night);
            s.TickInPhase = SimBalance.ZombieAttackInterval - 1; // 다음 틱에 좀비 공격
            s.Zombies = 10; // 기본 피해 5
            s.Ammo = 0;     // 자동 공격 배제
            s.ArmorLevel = 10; // 20% 감소
            int hpBefore = s.WallHp;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(hpBefore - 5 * (100 - s.ArmorPercent) / 100, s.WallHp);

            // 아무리 올려도 감소율은 상한에 묶인다 — 불사 불가
            s.ArmorLevel = 1000;
            Assert.AreEqual(SimBalance.ArmorPercentCap, s.ArmorPercent);
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.Armor));
            s.TickInPhase = SimBalance.ZombieAttackInterval - 1;
            hpBefore = s.WallHp;
            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(hpBefore - 5 * (100 - SimBalance.ArmorPercentCap) / 100, s.WallHp);

            // %감소로 0이 되어도 최소 1은 들어온다
            s.Zombies = 1; // 기본 피해 1
            s.TickInPhase = SimBalance.ZombieAttackInterval - 1;
            hpBefore = s.WallHp;
            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(hpBefore - 1, s.WallHp);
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
            int before = s.AttackPower;
            int cost = Upgrades.Cost(in s, UpgradeKind.Attack);

            bool bought = Upgrades.TryBuy(ref s, UpgradeKind.Attack);

            Assert.IsTrue(bought);
            Assert.AreEqual(100 - cost, s.Scrap);
            Assert.AreEqual(before + 1, s.AttackPower);
        }

        [Test]
        public void UpgradeWall_RaisesMaxHp_AndHeals()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 100;
            s.WallHp = 50;

            Upgrades.TryBuy(ref s, UpgradeKind.Wall);

            Assert.AreEqual(SimBalance.MaxWallHp + SimBalance.WallHpPerLevel, s.MaxWallHp);
            Assert.AreEqual(50 + SimBalance.WallHpPerLevel, s.WallHp);
        }

        [Test]
        public void UpgradeTick_NeverGoesBelowMinInterval()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000000;

            for (int i = 0; i < 50; i++) Upgrades.TryBuy(ref s, UpgradeKind.Tick);

            Assert.AreEqual(SimBalance.MinAutoInterval, s.AutoInterval,
                "자동 실행 간격은 하한(실시간 이상)을 지켜야 함");
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.Tick));
        }

        [Test]
        public void UpgradeAttackSpeed_NeverExceedsMaxRate()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000000;

            for (int i = 0; i < 110; i++) Upgrades.TryBuy(ref s, UpgradeKind.AttackSpeed);

            Assert.AreEqual(SimBalance.MaxAttackRate, s.AttackRate);
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.AttackSpeed));
        }

        [Test]
        public void UpgradeCrit_IsCappedAtMaxChance()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000000;

            for (int i = 0; i < 50; i++) Upgrades.TryBuy(ref s, UpgradeKind.Crit);

            Assert.AreEqual(SimBalance.CritChanceCap, s.CritChance);
            Assert.IsTrue(Upgrades.IsMaxed(in s, UpgradeKind.Crit));
        }

        [Test]
        public void UpgradeCritDamage_IncreasesMultiplier()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000;
            int before = s.CritDamagePercent;

            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.CritDamage));
            Assert.AreEqual(before + SimBalance.CritDamagePercentPerLevel, s.CritDamagePercent);
        }

        [Test]
        public void ZombieHp_ScalesWithWave()
        {
            var s = BunkerState.NewGame(1);
            Assert.AreEqual(SimBalance.ZombieBaseHp, s.CurrentZombieHp);

            s.Wave = 1 + SimBalance.ZombieHpPerWaves;
            Assert.AreEqual(SimBalance.ZombieBaseHp + 1, s.CurrentZombieHp);
        }

        [Test]
        public void Attack_DiscardsOverkill_AfterKillingOneZombie()
        {
            var s = NewSession(1, SessionTheme.Night);
            s.Wave = 1 + SimBalance.ZombieHpPerWaves; // 좀비 HP 2
            s.AttackCharge = SimBalance.AttackChargeThreshold - s.AttackRate; // 다음 틱에 발사
            s.Zombies = 5;
            s.WaveSize = 5;
            s.Ammo = 1;
            s.AttackLevel = 2; // 데미지 3 (기본 1 + 2)
            s.CritLevel = 0;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            // 데미지 3으로 HP 2인 좀비 한 마리만 처치하고 초과 데미지 1은 버린다.
            Assert.AreEqual(4, s.Zombies);
            Assert.AreEqual(0, s.FrontZombieHp);
        }

        [Test]
        public void Attack_TracksRemainingHp_WhenFrontZombieSurvives()
        {
            var s = NewSession(1, SessionTheme.Night);
            s.Wave = 1 + SimBalance.ZombieHpPerWaves; // 좀비 HP 2
            s.AttackCharge = SimBalance.AttackChargeThreshold - s.AttackRate; // 다음 틱에 발사
            s.Zombies = 5;
            s.WaveSize = 5;
            s.Ammo = 1;
            s.AttackLevel = 0; // 데미지 1
            s.CritLevel = 0;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            Assert.AreEqual(5, s.Zombies);
            Assert.AreEqual(1, s.FrontZombieHp);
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

        [Test]
        public void ThemeBlend_IsFixedForWholeSession()
        {
            var s = BunkerState.NewGame(1);
            s.Theme = SessionTheme.Day;
            Assert.AreEqual(0f, Simulator.ThemeBlend(in s));

            s.Theme = SessionTheme.Night;
            Assert.AreEqual(1f, Simulator.ThemeBlend(in s));
        }

        [Test]
        public void ReturnToLobby_PreservesGrowthAndResources()
        {
            var s = NewSession(11, SessionTheme.Night);
            s.Scrap = 321;
            s.AttackLevel = 4;

            s = Simulator.ReturnToLobby(s);

            Assert.IsFalse(s.SessionActive);
            Assert.IsFalse(s.Breached);
            Assert.AreEqual(0, s.Wave);
            Assert.AreEqual(321, s.Scrap);
            Assert.AreEqual(4, s.AttackLevel);
            Assert.AreEqual(s.MaxWallHp, s.WallHp);
        }
    }
}
