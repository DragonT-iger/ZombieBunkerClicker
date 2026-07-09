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

        sealed class RecordingLogger : ISimLogger
        {
            public int MacroFailedCount;
            public int LastMacroFailedSlot = -1;

            public void Log(in SimEvent e)
            {
                if (e.Type != SimEventType.MacroFailed) return;
                MacroFailedCount++;
                LastMacroFailedSlot = e.Value;
            }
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
        public void TapRoutine_GainsScrap()
        {
            var r = new RoutineConfig { Slots = new[] { SimCommandType.Tap } };
            var start = BunkerState.NewGame(7);
            var s = RunTicks(start, r, SimBalance.DayTicks - 1);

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
            var s = RunTicks(BunkerState.NewGame(3), r, 50);

            r.Resize(8); // 커서가 옛 길이 기준이어도 modulo로 안전해야 함
            s = RunTicks(s, r, 200);

            Assert.Less(s.SlotCursor, r.Slots.Length);

            r.Resize(2); // 축소도 마찬가지
            s = RunTicks(s, r, 200);

            Assert.Less(s.SlotCursor, r.Slots.Length);
        }

        [Test]
        public void OnlineBreach_SetsBreachedFlag()
        {
            // 방어 없는 루틴 + 벽을 미리 깎아 밤에 반드시 뚫리게 함
            var r = TapOnlyRoutine();
            var s = BunkerState.NewGame(3);
            s.WallHp = 1;
            s.Ammo = 0; // 자동 공격도 못 하게

            s = RunTicks(s, r, SimBalance.DayTicks + SimBalance.NightTicks, SimMode.Online);

            Assert.IsTrue(s.Breached);
            Assert.AreEqual(0, s.WallHp);
        }

        [Test]
        public void OfflineBreach_DoesNotEndGame_AppliesPenalty()
        {
            var r = TapOnlyRoutine();
            var s = BunkerState.NewGame(3);
            s.WallHp = 1;
            s.Ammo = 0;

            s = RunTicks(s, r, SimBalance.DayTicks + SimBalance.NightTicks, SimMode.Offline);

            Assert.IsFalse(s.Breached, "오프라인에서는 함락되지 않아야 함 (GDD §5)");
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
        public void BunkerAutoAttacks_AtNight_AndConsumesAmmo()
        {
            var r = TapOnlyRoutine();
            var s = BunkerState.NewGame(1);
            s = RunTicks(s, r, SimBalance.DayTicks); // 밤 시작, 웨이브 스폰
            int waveSize = s.Zombies;

            var after = RunTicks(s, r, s.AttackInterval);

            Assert.Less(after.Zombies, waveSize, "자동 공격으로 좀비가 줄어야 함");
            Assert.Less(after.Ammo - AmmoRegenBetween(s, after), s.Ammo,
                "공격은 탄약을 소모해야 함");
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
            var s = BunkerState.NewGame(1);
            s = RunTicks(s, r, SimBalance.DayTicks);
            s.Ammo = 0;
            int zombies = s.Zombies;

            // 탄약 수집 틱을 피해서 공격 틱만 진행
            int ticks = s.AttackInterval - (int)(s.TickInPhase % s.AttackInterval);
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
            var start = BunkerState.NewGame(2);
            var s = RunTicks(start, r, SimBalance.AmmoGatherInterval * 3); // 낮 — 소모 없음

            Assert.AreEqual(start.Ammo + 3 * start.AmmoPerGather, s.Ammo);
        }

        [Test]
        public void AmmoUpgrade_IncreasesGatherAmount()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000;
            int before = s.AmmoPerGather;

            Assert.IsTrue(Upgrades.TryBuy(ref s, UpgradeKind.AmmoGather));
            Assert.AreEqual(before + 1, s.AmmoPerGather);
        }

        [Test]
        public void AmmoGather_StopsAtCap()
        {
            var s = BunkerState.NewGame(2);
            s.Ammo = s.MaxAmmo;

            var after = RunTicks(s, TapOnlyRoutine(), SimBalance.AmmoGatherInterval * 2); // 낮 — 소모 없음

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
            int scrapBefore = s.Scrap;
            s = RunTicks(s, TapOnlyRoutine(), s.AutoInterval);
            Assert.AreEqual(scrapBefore + s.TapGain, s.Scrap);
        }

        [Test]
        public void Armor_ReducesWallDamage_ButMinimumOneRemains()
        {
            var s = BunkerState.NewGame(1);
            s.Phase = Phase.Night;
            s.TickInPhase = SimBalance.ZombieAttackInterval - 1; // 다음 틱에 좀비 공격
            s.Zombies = 10; // 기본 피해 5
            s.Ammo = 0;     // 자동 공격 배제
            s.ArmorLevel = 2;
            int hpBefore = s.WallHp;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(hpBefore - (5 - s.Armor), s.WallHp);

            // 방어력이 피해보다 커도 최소 1은 들어온다
            s.ArmorLevel = 100;
            s.TickInPhase = SimBalance.ZombieAttackInterval - 1;
            hpBefore = s.WallHp;
            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);
            Assert.AreEqual(hpBefore - 1, s.WallHp);
        }

        [Test]
        public void Regen_HealsWall_UpToMax()
        {
            var s = BunkerState.NewGame(1);
            s.WallHp = 50;
            s.RegenLevel = 2;

            s = RunTicks(s, TapOnlyRoutine(), SimBalance.WallRegenInterval); // 낮 — 피해 없음
            Assert.AreEqual(50 + s.WallRegen, s.WallHp);

            s.WallHp = s.MaxWallHp - 1;
            s = RunTicks(s, TapOnlyRoutine(), SimBalance.WallRegenInterval);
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
        public void UpgradeAttackSpeed_NeverGoesBelowMinInterval()
        {
            var s = BunkerState.NewGame(1);
            s.Scrap = 1000000;

            for (int i = 0; i < 50; i++) Upgrades.TryBuy(ref s, UpgradeKind.AttackSpeed);

            Assert.AreEqual(SimBalance.MinAttackInterval, s.AttackInterval);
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
        public void ZombieHp_ScalesWithDay()
        {
            var s = BunkerState.NewGame(1);
            Assert.AreEqual(SimBalance.ZombieBaseHp, s.CurrentZombieHp);

            s.Day = 1 + SimBalance.ZombieHpPerDays;
            Assert.AreEqual(SimBalance.ZombieBaseHp + 1, s.CurrentZombieHp);
        }

        [Test]
        public void Attack_CarriesOverkillDamage_AndTracksFrontHp()
        {
            var s = BunkerState.NewGame(1);
            s.Day = 1 + SimBalance.ZombieHpPerDays; // 좀비 HP 2
            s.Phase = Phase.Night;
            s.TickInPhase = s.AttackInterval - 1; // 다음 틱에 발사
            s.Zombies = 5;
            s.Ammo = 1;
            s.AttackLevel = 2; // 데미지 3 (기본 1 + 2)
            s.CritLevel = 0;

            s = Simulator.Tick(s, TapOnlyRoutine(), SimMode.Online, NullSimLogger.Instance);

            // 데미지 3 = 한 마리(2) 처치 + 앞 좀비에 1 누적
            Assert.AreEqual(4, s.Zombies);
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
            var s = BunkerState.NewGame(1);
            s.Scrap = 100;

            s = RunTicks(s, r, s.AutoInterval); // 블록 1회 실행

            Assert.AreEqual(1, s.AttackLevel, "고철이 충분하면 매크로가 업그레이드 버튼을 눌러야 함");
        }

        [Test]
        public void BuyBlock_FailsSilently_WhenBroke()
        {
            var r = new RoutineConfig { Slots = new[] { SimCommandType.BuyAttack } };
            var s = BunkerState.NewGame(1);
            s.Scrap = 0;
            var log = new RecordingLogger();

            for (int i = 0; i < s.AutoInterval * 3; i++)
            {
                s = Simulator.Tick(s, r, SimMode.Online, log);
            }

            Assert.AreEqual(0, s.AttackLevel, "고철이 없으면 실행이 안 되고 넘어가야 함");
            Assert.AreEqual(3, log.MacroFailedCount, "고철 부족 실패는 슬롯 실패 이벤트를 남겨야 함");
            Assert.AreEqual(0, log.LastMacroFailedSlot);
            Assert.IsFalse(s.Breached);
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
