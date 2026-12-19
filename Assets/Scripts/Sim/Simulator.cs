using System;

namespace ZBD.Sim
{
    /// <summary>
    /// 시뮬레이션 코어. 온라인(0.1초 1틱)과 오프라인(catch-up 루프)이 같은 Tick을 사용한다.
    /// 결정론 규칙: 시각/프레임 의존 금지, 난수는 state.RngState만 사용, 힙 할당 금지.
    /// </summary>
    public static class Simulator
    {
        public static BunkerState Tick(BunkerState s, RoutineConfig routines, SimMode mode, ISimLogger log)
        {
            s = CloneZombieStorage(s);
            return TickCore(s, routines, mode, log);
        }

        /// <summary>
        /// 소유 중인 상태를 한 틱 진행한다. 온라인과 오프라인 루프가 이 경로를 공유한다.
        /// </summary>
        public static void TickInPlace(ref BunkerState s, RoutineConfig routines, SimMode mode, ISimLogger log)
        {
            s = TickCore(s, routines, mode, log);
        }

        static BunkerState TickCore(BunkerState s, RoutineConfig routines, SimMode mode, ISimLogger log)
        {
            if (routines == null) throw new ArgumentNullException(nameof(routines));
            if (log == null) throw new ArgumentNullException(nameof(log));
            if (!s.SessionActive || s.Breached) return s;

            EnsureZombieStorage(ref s);

            s.TotalTicks++;
            s.SessionTicks++;
            s.TickInPhase++;

            s = ExecuteSlotIfDue(s, routines, log);
            if (s.RepairCooldown > 0) s.RepairCooldown--;
            if (s.MineCooldown > 0) s.MineCooldown--;
            if (s.SessionTicks % SimBalance.TicksPerSecond == 0)
                s.Scrap += s.Rank(UpgradeKind.Income);
            s = BunkerAttackIfDue(s, log);
            FireSupport(ref s, log);
            s = GatherAmmoIfDue(s, log);
            s = RegenWallIfDue(s);
            s = UpdateZombies(s, log, mode);
            s = AdvanceWaveIfDue(s, log);
            if (s.SessionActive && s.MainTargetId == 0) AcquireTarget(ref s);

            return s;
        }

        /// <summary>오프라인 catch-up. 경과 초를 상한으로 잘라 틱으로 환산해 재생한다.</summary>
        public static BunkerState Run(BunkerState s, RoutineConfig routines, long elapsedSeconds, ISimLogger log)
        {
            s = CloneZombieStorage(s);
            var observer = log as IOfflineObserver;
            long ticks = Math.Min(elapsedSeconds, s.OfflineSeconds) * SimBalance.TicksPerSecond;
            for (long i = 0; i < ticks && s.SessionActive; i++)
            {
                s = TickCore(s, routines, SimMode.Offline, log);
                // 정산된 전투를 즉시 교체한다. 재출격 자체는 시간을 소모하지 않는다.
                if (s.Breached) s = StartSession(ReturnToLobby(s), log);
                observer?.AfterTick(in s);
            }
            return s;
        }

        /// <summary>낮부터 새 전투 세션을 시작한다.</summary>
        public static BunkerState StartSession(BunkerState s, ISimLogger log)
        {
            if (log == null) throw new ArgumentNullException(nameof(log));

            if (s.SessionActive) return s;
            s.SessionActive = true;
            s.BunkerLevel = s.PermanentBunkerLevel;
            s.BunkerXp = 0;
            s.Shots = s.RepairCooldown = s.MineCooldown = s.LastStandUses = s.RecycleCounter = 0;
            s.BarrierHp = s.MaxWallHp * (0.1 * s.Rank(UpgradeKind.Barrier));
            s.Ammo = s.MaxAmmo;
            s.Breached = false;
            s.Wave = 1;
            s.WaveSize = 0;
            s.TickInPhase = 0;
            s.SessionTicks = 0;
            s.SlotCursor = 0;
            s.AutoCharge = 0;
            s.WallHp = s.MaxWallHp;
            s.Zombies = 0;
            s.ZombieAgents = Array.Empty<ZombieState>();
            s.MainTargetId = 0;
            s.NextZombieId = 1;
            s.FrontZombieHp = 0;
            log.Log(new SimEvent(SimEventType.SessionStarted, s.Wave, (int)s.Theme));
            s = SpawnWave(s, log);
            AcquireTarget(ref s);
            return s;
        }

        /// <summary>종료 결과를 닫고 성장 상태를 유지한 채 로비로 돌아간다.</summary>
        public static BunkerState ReturnToLobby(BunkerState s)
        {
            // 구버전의 종료 화면 세이브도 이미 정산되었으므로 기록만 복원한다.
            if (s.Breached) s.LastRunWave = s.Wave;
            s.SessionActive = false;
            s.MainTargetId = 0;
            s.Breached = false;
            s.Wave = 0;
            s.WaveSize = 0;
            s.TickInPhase = 0;
            s.SessionTicks = 0;
            s.SlotCursor = 0;
            s.WallHp = s.MaxWallHp;
            s.Zombies = 0;
            s.ZombieAgents = Array.Empty<ZombieState>();
            s.NextZombieId = 1;
            s.FrontZombieHp = 0;
            s.AttackCharge = 0;
            s.AutoCharge = 0;
            return s;
        }

        /// <summary>
        /// 세션 자동 공격 (충전식): 틱마다 AttackRate만큼 충전하고 임계값에 닿으면
        /// 탄약을 소모해 발사한다. 탄약이 없으면 충전을 임계값에 묶어 두고 대기 —
        /// 탄약이 생기는 즉시 발사하되 밀린 발사가 한꺼번에 터지지는 않는다.
        /// </summary>
        static BunkerState BunkerAttackIfDue(BunkerState s, ISimLogger log)
        {
            int locked = AcquireTarget(ref s);
            if (locked < 0) return s;

            int rage = s.WallHp * 2 < s.MaxWallHp ? s.Rank(UpgradeKind.Rage) : 0;
            s.AttackCharge += Math.Min(SimBalance.AttackChargeThreshold, s.AttackRate + rage);
            if (s.AttackCharge < SimBalance.AttackChargeThreshold) return s;

            if (s.Ammo < SimBalance.AttackAmmoCost)
            {
                s.AttackCharge = SimBalance.AttackChargeThreshold;
                return s;
            }

            s.AttackCharge -= SimBalance.AttackChargeThreshold;

            if (!Roll(ref s, s.Rank(UpgradeKind.Conserve) * 5))
            {
                s.Ammo -= SimBalance.AttackAmmoCost;
                s.RecycleCounter += s.Rank(UpgradeKind.Recycle);
                if (s.RecycleCounter >= 20) { s.Ammo++; s.RecycleCounter -= 20; }
            }

            BigNumber damage = s.AttackPower;
            if (s.CritChance > 0 && s.NextRandom(100) < s.CritChance)
            {
                damage = damage * (s.CritDamagePercent / 100d);
            }

            s.Shots++;
            int shots = Roll(ref s, 5 * s.Rank(UpgradeKind.DoubleShot)) ? 2 : 1;
            int burst = s.Rank(UpgradeKind.Burst);
            if (burst > 0 && s.Shots % (15 - burst) == 0) shots += 3;
            for (int n = 0; n < shots && s.Zombies > 0; n++)
            {
                int front = n == 0 ? locked : AcquireTarget(ref s);
                if (front < 0) break;
                s.MainTargetId = 0;
                var origin = s.ZombieAgents[front];
                Hit(ref s, front, damage, log, true);
                int pierce = s.Rank(UpgradeKind.Pierce);
                int bounce = s.Rank(UpgradeKind.Bounce);
                int blast = s.Rank(UpgradeKind.Blast);
                if (pierce + bounce + blast == 0) continue;
                for (int i = s.Zombies - 1; i >= 0; i--)
                {
                    var z = s.ZombieAgents[i];
                    if (z.Id == origin.Id) continue;
                    int angle = AngleGap(z, origin);
                    double factor = 0;
                    var secondary = UpgradeKind.Blast;
                    if (pierce > 0 && angle <= 25000 && z.RadiusMilli >= origin.RadiusMilli)
                    { factor += 0.75; pierce--; secondary = UpgradeKind.Pierce; }
                    if (bounce > 0 && angle > 25000)
                    { factor += 0.35; bounce--; secondary = UpgradeKind.Bounce; }
                    if (blast > 0 && Nearby(z, origin)) factor += blast * 0.12;
                    if (factor > 0) Hit(ref s, i, damage * factor, log, source: secondary);
                }
            }
            RefreshFrontZombieHp(ref s);
            return s;
        }

        static int AngleGap(ZombieState a, ZombieState b)
        {
            int gap = Math.Abs(a.AngleMilliDegrees - b.AngleMilliDegrees) % 360000;
            return Math.Min(gap, 360000 - gap);
        }

        static bool Nearby(ZombieState a, ZombieState b) =>
            AngleGap(a, b) <= 55000 && Math.Abs(a.RadiusMilli - b.RadiusMilli) <= 2200;

        static bool Roll(ref BunkerState s, int percent) => percent > 0 && s.NextRandom(100) < percent;

        public static BigNumber Collect(ref BunkerState s)
        {
            var gain = s.TapGain * (Roll(ref s, s.Rank(UpgradeKind.Lucky) * 4) ? 3 : 1);
            s.Scrap += gain;
            return gain;
        }

        static void Hit(ref BunkerState s, int index, BigNumber damage, ISimLogger log, bool bullet = false, UpgradeKind source = UpgradeKind.Attack)
        {
            ref var target = ref s.ZombieAgents[index];
            if (bullet)
            {
                int execute = s.Rank(UpgradeKind.Execute);
                if (execute > 0 && !target.IsBoss && target.Hp <= target.SpawnHp * (0.03 * execute))
                    damage = target.Hp;
                int push = s.Rank(UpgradeKind.Knockback) * 120;
                if (push > 0) target.RadiusMilli = Math.Min(SimBalance.ZombieSpawnRadiusMaxMilli, target.RadiusMilli + push);
            }
            log.Log(new SimEvent(SimEventType.BunkerFired, s.Wave, target.Id, damage, source));
            target.Hp -= damage;
            if (target.Hp > 0) return;
            log.Log(new SimEvent(SimEventType.ZombieKilled, s.Wave, target.Id));
            Upgrades.EarnXp(ref s, target.IsBoss ? SimBalance.BossXp : SimBalance.KillXp);
            s.Scrap += s.Rank(UpgradeKind.Loot);
            RemoveZombieAt(ref s, index);
        }

        static void FireSupport(ref BunkerState s, ISimLogger log)
        {
            if (s.Zombies == 0 || s.BunkerLevel < SimBalance.UnlockLevel(UpgradeKind.Grenade)) return;
            foreach (var weapon in SimBalance.Support)
            {
                if (s.SessionTicks % weapon.period != 0) continue;
                int rank = s.Rank(weapon.kind);
                if (rank == 0 || s.Zombies == 0) continue;
                int target = ClosestZombieIndex(in s);
                if (weapon.kind == UpgradeKind.Sniper)
                {
                    for (int i = 0; i < s.Zombies; i++)
                        if (s.ZombieAgents[i].Hp > s.ZombieAgents[target].Hp) target = i;
                }
                if (weapon.kind == UpgradeKind.Missile)
                {
                    int best = 0;
                    for (int i = 0; i < s.Zombies; i++)
                    {
                        int count = 0;
                        for (int j = 0; j < s.Zombies; j++)
                            if (Nearby(s.ZombieAgents[i], s.ZombieAgents[j])) count++;
                        if (count > best) { best = count; target = i; }
                    }
                }
                if (weapon.kind == UpgradeKind.Drone) target = s.NextRandom(s.Zombies);
                var origin = s.ZombieAgents[target];
                BigNumber power = s.AttackPower * (rank * weapon.multiplier);
                for (int i = s.Zombies - 1; i >= 0; i--)
                {
                    var z = s.ZombieAgents[i];
                    bool applies = weapon.kind switch
                    {
                        UpgradeKind.Airstrike => true,
                        UpgradeKind.Flame => z.RadiusMilli <= z.StopRadiusMilli + 1800,
                        UpgradeKind.Gas => z.RadiusMilli <= z.StopRadiusMilli + 4200,
                        UpgradeKind.Grenade or UpgradeKind.Missile => Nearby(z, origin),
                        _ => z.Id == origin.Id
                    };
                    if (applies) Hit(ref s, i, power, log, source: weapon.kind);
                }
            }
            RefreshFrontZombieHp(ref s);
        }

        public static int AmmoInterval(in BunkerState s) =>
            SimBalance.AmmoGatherInterval * 10 / (10 + s.Rank(UpgradeKind.SupplyRate));

        /// <summary>탄약 배달: 일정 주기마다 배달이 도착해 보유 상한까지 채운다 (업그레이드로 배달량·상한 증가).</summary>
        static BunkerState GatherAmmoIfDue(BunkerState s, ISimLogger log)
        {
            if (s.TotalTicks % AmmoInterval(in s) != 0) return s;
            if (s.Ammo >= s.MaxAmmo) return s;

            int delivered = Math.Min(s.MaxAmmo - s.Ammo, s.AmmoPerGather);
            s.Ammo += delivered;
            log.Log(new SimEvent(SimEventType.AmmoDelivered, s.Wave, delivered));
            return s;
        }

        static BunkerState ExecuteSlotIfDue(BunkerState s, RoutineConfig routines, ISimLogger log)
        {
            SimCommandType[] slots = routines.Slots;
            if (slots == null || slots.Length == 0) return s;

            s.AutoCharge += s.AutoRate;
            if (s.AutoCharge >= SimBalance.AutoChargeThreshold)
            {
                s.AutoCharge -= SimBalance.AutoChargeThreshold;

                int index = s.SlotCursor % slots.Length;
                s.SlotCursor = (index + 1) % slots.Length;
                SimCommandType cmd = slots[index];

                bool failed = FailsForScrap(in s, cmd);
                s = ExecuteCommand(s, cmd, log);
                log.Log(new SimEvent(SimEventType.MacroExecuted, s.Wave, index));
                if (failed) log.Log(new SimEvent(SimEventType.MacroFailed, s.Wave, index));
            }
            return s;
        }

        static bool FailsForScrap(in BunkerState s, SimCommandType cmd)
        {
            if (cmd == SimCommandType.BuyXp)
                return s.BunkerLevel < SimBalance.MaxBunkerLevel && s.Scrap < SimBalance.XpScrapPrice;
            if (!TryUpgradeOf(cmd, out UpgradeKind kind)) return false;
            if (!Upgrades.IsUnlocked(in s, kind) || Upgrades.IsMaxed(in s, kind)) return false;
            return s.Scrap < Upgrades.Cost(in s, kind);
        }

        /// <summary>블록 = 버튼 누르기 시도. 조건이 안 되면 조용히 실패하고 넘어간다.</summary>
        static BunkerState ExecuteCommand(BunkerState s, SimCommandType cmd, ISimLogger log)
        {
            switch (cmd)
            {
                case SimCommandType.BuyXp:
                    Upgrades.BuyXp(ref s);
                    break;
                case SimCommandType.Tap:
                    Collect(ref s);
                    break;
                default:
                    if (TryUpgradeOf(cmd, out UpgradeKind kind) && Upgrades.TryBuy(ref s, kind))
                        log.Log(new SimEvent(SimEventType.UpgradeBought, s.Wave, 1, BigNumber.Zero, kind));
                    break;
            }
            return s;
        }

        public static bool TryUpgradeOf(SimCommandType cmd, out UpgradeKind kind)
        {
            if (cmd >= SimCommandType.BuyPierce && cmd <= SimCommandType.BuyAirstrike)
            {
                kind = (UpgradeKind)((int)cmd - 1);
                return true;
            }
            switch (cmd)
            {
                case SimCommandType.BuyAttack: kind = UpgradeKind.Attack; return true;
                case SimCommandType.BuyWall: kind = UpgradeKind.Wall; return true;
                case SimCommandType.BuyAttackSpeed: kind = UpgradeKind.AttackSpeed; return true;
                case SimCommandType.BuyCrit: kind = UpgradeKind.Crit; return true;
                case SimCommandType.BuyCritDamage: kind = UpgradeKind.CritDamage; return true;
                case SimCommandType.BuyAmmo: kind = UpgradeKind.AmmoGather; return true;
                case SimCommandType.BuyScrap: kind = UpgradeKind.ScrapGain; return true;
                case SimCommandType.BuyAmmoCap: kind = UpgradeKind.AmmoCap; return true;
                case SimCommandType.BuyArmor: kind = UpgradeKind.Armor; return true;
                case SimCommandType.BuyRegen: kind = UpgradeKind.Regen; return true;
                default: kind = default(UpgradeKind); return false;
            }
        }

        /// <summary>체력 재생: 일정 간격마다 벽 HP 회복 (Lv0 = 없음, 최대치까지).</summary>
        static BunkerState RegenWallIfDue(BunkerState s)
        {
            if (s.WallRegen <= 0 || s.WallHp >= s.MaxWallHp) return s;
            if (s.TotalTicks % SimBalance.WallRegenInterval != 0) return s;

            s.WallHp = BigNumber.Min(s.MaxWallHp, s.WallHp + s.WallRegen);
            return s;
        }

        /// <summary>
        /// 모든 좀비의 직선 접근과 개별 공격 쿨다운을 한 틱 진행한다.
        /// 배열 순서가 같은 틱에 공격하는 개체의 처리 순서이며 온라인·오프라인이 동일하다.
        /// </summary>
        static BunkerState UpdateZombies(BunkerState s, ISimLogger log, SimMode mode)
        {
            if (s.Zombies <= 0) return s;

            BigNumber damagePerHit = s.CurrentZombieAttackDamage
                * ((100 - s.ArmorPercent) / 100d);

            int freeze = s.Rank(UpgradeKind.Freeze);
            int mine = s.Rank(UpgradeKind.Mine);
            int fence = s.Rank(UpgradeKind.Fence);
            if (mine > 0 && s.MineCooldown == 0)
            {
                var near = s.ZombieAgents[ClosestZombieIndex(in s)];
                if (near.RadiusMilli <= near.StopRadiusMilli + 600)
                {
                    s.MineCooldown = 60;
                    for (int j = s.Zombies - 1; j >= 0; j--)
                        if (Nearby(s.ZombieAgents[j], near)) Hit(ref s, j, s.AttackPower * (mine * 3), log, source: UpgradeKind.Mine);
                }
            }
            for (int i = 0; i < s.Zombies; i++)
            {
                ref ZombieState zombie = ref s.ZombieAgents[i];

                if (!zombie.ReachedWall)
                {
                    zombie.RadiusMilli = Math.Max(zombie.StopRadiusMilli,
                        zombie.RadiusMilli - SimBalance.ZombieWalkPerTickMilli * (100 - freeze * 5) / 100);
                    continue;
                }

                if (fence > 0 && s.SessionTicks % SimBalance.TicksPerSecond == 0)
                {
                    int before = s.Zombies;
                    Hit(ref s, i, s.AttackPower * (0.25 * fence), log, source: UpgradeKind.Fence);
                    if (s.Zombies < before) { i--; continue; }
                }
                if (zombie.AttackCooldownTicks > 0)
                {
                    zombie.AttackCooldownTicks--;
                    if (zombie.AttackCooldownTicks > 0) continue;
                }

                zombie.AttackCooldownTicks = zombie.IsBoss
                    ? SimBalance.BossAttackInterval
                    : SimBalance.ZombieAttackInterval;

                if (Roll(ref s, s.Rank(UpgradeKind.Dodge) * 4)) continue;
                var absorbed = BigNumber.Min(damagePerHit, s.BarrierHp);
                s.BarrierHp -= absorbed;
                var taken = damagePerHit - absorbed;
                s.WallHp -= taken;
                log.Log(new SimEvent(SimEventType.WallDamaged, s.Wave, zombie.Id, taken));
                int shock = s.Rank(UpgradeKind.Shock);
                if (shock > 0)
                    for (int j = 0; j < s.Zombies; j++)
                        if (s.ZombieAgents[j].ReachedWall) s.ZombieAgents[j].RadiusMilli += 100 * shock;
                int thorns = s.Rank(UpgradeKind.Thorns);
                if (thorns > 0)
                {
                    int before = s.Zombies;
                    Hit(ref s, i, damagePerHit * (0.5 * thorns), log, source: UpgradeKind.Thorns);
                    if (s.Zombies < before) i--;
                }
                int stand = s.Rank(UpgradeKind.LastStand);
                if (s.WallHp <= 0 && stand > 0 && s.LastStandUses == 0)
                {
                    s.LastStandUses++;
                    s.WallHp = s.MaxWallHp * (stand * 0.05);
                }
                int repair = s.Rank(UpgradeKind.Repair);
                if (s.WallHp > 0 && repair > 0 && s.RepairCooldown == 0 && s.WallHp <= s.MaxWallHp * 0.3)
                {
                    s.WallHp += s.MaxWallHp * (0.05 * repair);
                    s.RepairCooldown = 300;
                }
                if (s.WallHp <= 0) return EndSessionFromBreach(s, log, mode);
            }

            RefreshFrontZombieHp(ref s);
            return s;
        }

        static BunkerState EndSessionFromBreach(BunkerState s, ISimLogger log, SimMode mode)
        {
            s.WallHp = BigNumber.Zero;
            s.SessionActive = false;
            s.Breached = true;
            s.Zombies = 0;
            s.ZombieAgents = Array.Empty<ZombieState>();
            s.FrontZombieHp = 0;

            return SettleSession(s, log, mode);
        }

        public static BunkerState RetireSession(BunkerState s, ISimLogger log)
        {
            if (!s.SessionActive || s.Breached) return s;
            s.SessionActive = false;
            return SettleSession(s, log);
        }

        static BunkerState SettleSession(BunkerState s, ISimLogger log, SimMode mode = SimMode.Online)
        {
            s.MainTargetId = 0;
            int clearedWaves = Math.Max(0, s.Wave - 1);
            BigNumber gold = GoldRewardForClearedWaves(clearedWaves);
            int red = clearedWaves / SimBalance.ClearedWavesPerRedCoin;
            if (mode == SimMode.Offline)
            {
                int rate = s.OfflineRewardTenths;
                long redTenths = (long)red * rate + s.OfflineRedTenths;
                red = (int)(redTenths / 10);
                s.OfflineRedTenths = (int)(redTenths % 10);
                // 정수 단위까지 표현 가능한 범위에서만 0.1골드 잔액을 분리한다.
                if (gold.Tier < 5)
                {
                    long units = (long)Math.Round(gold.Mantissa * Math.Pow(1000, gold.Tier));
                    long tenths = units * rate + s.OfflineGoldTenths;
                    gold = tenths / 10;
                    s.OfflineGoldTenths = (int)(tenths % 10);
                }
                else gold = gold * rate / 10;
            }
            s.Gold += gold;
            s.LastRunWave = s.Wave;
            s.LastRunRedCoins = Math.Min(int.MaxValue - s.RedCoins, red);
            s.RedCoins += s.LastRunRedCoins;
            ResetSessionUpgrades(ref s);

            log.Log(new SimEvent(SimEventType.SessionEnded, s.Wave, s.Wave));
            if (gold > 0)
                log.Log(new SimEvent(SimEventType.GoldEarned, s.Wave, clearedWaves, gold));
            if (s.LastRunRedCoins > 0)
                log.Log(new SimEvent(SimEventType.RedCoinsEarned, s.Wave, s.LastRunRedCoins));
            return s;
        }

        /// <summary>
        /// 완료한 각 웨이브 n의 가치(Base × Growth^(n-1))를 모두 합산한 런 종료 골드.
        /// 기하급수 합 공식을 사용하므로 웨이브 수와 무관하게 한 번에 결정론적으로 계산한다.
        /// </summary>
        public static BigNumber GoldRewardForClearedWaves(int clearedWaves)
        {
            if (clearedWaves <= 0) return BigNumber.Zero;

            double growth = SimBalance.GoldGrowthPerClearedWave;
            if (Math.Abs(growth - 1d) < 0.0000001d)
                return new BigNumber(clearedWaves * (double)SimBalance.GoldBasePerClearedWave).Ceiling();

            BigNumber geometricSum =
                (BigNumber.Pow(growth, clearedWaves) - BigNumber.One) / (growth - 1d);
            return (geometricSum * SimBalance.GoldBasePerClearedWave).Ceiling();
        }

        /// <summary>전투 종료 시 일반 강화 레벨과 고철·탄약을 전부 초기화한다. 코인·매크로 구성은 유지.</summary>
        static void ResetSessionUpgrades(ref BunkerState s)
        {
            s.BunkerLevel = s.PermanentBunkerLevel;
            s.BunkerXp = 0;
            s.Shots = s.RepairCooldown = s.MineCooldown = s.LastStandUses = s.RecycleCounter = 0;
            s.ExtraLevels = null;
            s.BarrierHp = 0;
            s.AttackLevel = 0;
            s.WallLevel = 0;
            s.TickLevel = 0;
            s.AttackSpeedLevel = 0;
            s.CritLevel = 0;
            s.CritDamageLevel = 0;
            s.AmmoLevel = 0;
            s.ScrapLevel = 0;
            s.AmmoCapLevel = 0;
            s.ArmorLevel = 0;
            s.RegenLevel = 0;
            s.AttackCharge = 0;
            s.AutoCharge = 0;
            s.Scrap = SimBalance.StartingScrap;
            s.Ammo = s.MaxAmmo; // 강화 초기화 후 기본 상한(20/20)으로 가득 채워 시작
        }

        /// <summary>웨이브 전환: 고정 주기 — 일찍 다 잡아도 앞당겨지지 않는다 (세션 경제가 페이스에 좌우되지 않게).
        /// 다 잡았으면 남은 시간은 정비 구간, 못 잡았으면 남은 개별 좀비 상태 위로 합류한다.</summary>
        static BunkerState AdvanceWaveIfDue(BunkerState s, ISimLogger log)
        {
            if (!s.SessionActive) return s;
            if (s.TickInPhase < SimBalance.WaveDurationTicks) return s;

            if (s.Zombies <= 0)
            {
                log.Log(new SimEvent(SimEventType.WaveCleared, s.Wave, s.Wave));
                s.FrontZombieHp = 0;
            }

            Upgrades.EarnXp(ref s, SimBalance.WaveXp);
            s.Scrap += s.Scrap * (s.Rank(UpgradeKind.Interest) * 0.01);
            int supply = s.Rank(UpgradeKind.Supply);
            s.Scrap += 10 * supply;
            s.Ammo = Math.Min(s.MaxAmmo, s.Ammo + 3 * supply);
            s.BarrierHp = s.MaxWallHp * (0.1 * s.Rank(UpgradeKind.Barrier));
            s.Wave++;
            s.TickInPhase = 0;
            return SpawnWave(s, log);
        }

        /// <summary>보스 웨이브 여부 — 일정 간격의 웨이브는 일반 무리 대신 보스 한 마리가 나온다.</summary>
        public static bool IsBossWave(int wave) =>
            wave > 0 && wave % SimBalance.BossWaveInterval == 0;

        /// <summary>일반 웨이브 신규 스폰 수. 3마리에서 시작해 웨이브마다 3마리씩, 최대 30마리까지 증가한다.</summary>
        public static int ZombieCountForWave(int wave)
        {
            long safeWave = Math.Max(1, wave);
            long count = SimBalance.StartingZombiesPerWave
                + (safeWave - 1) * SimBalance.ZombiesAddedPerWave;
            return (int)Math.Min(SimBalance.MaxZombiesPerWave, count);
        }

        /// <summary>새 웨이브 스폰. 남아 있던 좀비 위에 합류하는 방식 (클리어 시에는 0에서 시작).
        /// 보스 웨이브는 한 마리만 — 대체된 일반 웨이브의 총 HP x 배수를 몰아 받는다.</summary>
        static BunkerState SpawnWave(BunkerState s, ISimLogger log)
        {
            s.HighestWave = Math.Max(s.HighestWave, s.Wave);
            int count = ZombieCountForWave(s.Wave);

            if (IsBossWave(s.Wave))
            {
                BigNumber bossHp = count * s.CurrentZombieHp * SimBalance.BossHpMultiplier;
                AddZombie(ref s, bossHp, true);
                s.WaveSize = s.Zombies;
                RefreshFrontZombieHp(ref s);
                log.Log(new SimEvent(SimEventType.WaveSpawned, s.Wave, 1));
                return s;
            }

            BigNumber hp = s.CurrentZombieHp;
            for (int i = 0; i < count; i++) AddZombie(ref s, hp, false);
            s.WaveSize = s.Zombies;
            RefreshFrontZombieHp(ref s);
            log.Log(new SimEvent(SimEventType.WaveSpawned, s.Wave, count));
            return s;
        }

        /// <summary>V7 이하 세이브의 숫자 기반 좀비 수를 개별 상태로 복원한다.</summary>
        public static void MigrateLegacyZombies(ref BunkerState s)
        {
            s.MainTargetId = 0;
            int count = Math.Max(0, s.Zombies);
            BigNumber legacyFrontHp = s.FrontZombieHp;
            s.Zombies = 0;
            s.ZombieAgents = count > 0 ? new ZombieState[count] : Array.Empty<ZombieState>();
            s.NextZombieId = 1;

            bool singleBoss = count == 1 && IsBossWave(s.Wave);
            for (int i = 0; i < count; i++)
            {
                BigNumber hp = i == 0 && legacyFrontHp > 0
                    ? legacyFrontHp
                    : s.CurrentZombieHp;
                AddZombie(ref s, hp, singleBoss && i == 0);
            }
            RefreshFrontZombieHp(ref s);
        }

        static BunkerState CloneZombieStorage(BunkerState s)
        {
            s.ZombieAgents = s.ZombieAgents == null
                ? Array.Empty<ZombieState>()
                : (ZombieState[])s.ZombieAgents.Clone();
            return s;
        }

        static void EnsureZombieStorage(ref BunkerState s)
        {
            if (s.NextZombieId <= 0) s.NextZombieId = 1;
            if (s.ZombieAgents == null) s.ZombieAgents = Array.Empty<ZombieState>();
            EnsureZombieCapacity(ref s, s.Zombies);

            // 구세이브나 테스트가 Zombies 카운트만 직접 설정한 경우에도 유효한 개체를 채운다.
            for (int i = 0; i < s.Zombies; i++)
            {
                if (s.ZombieAgents[i].Id > 0) continue;
                BigNumber hp = i == 0 && s.FrontZombieHp > 0
                    ? s.FrontZombieHp
                    : s.CurrentZombieHp;
                s.ZombieAgents[i] = NewZombie(ref s, hp, false);
            }
            RefreshFrontZombieHp(ref s);
        }

        static void AddZombie(ref BunkerState s, BigNumber hp, bool boss)
        {
            EnsureZombieCapacity(ref s, s.Zombies + 1);
            s.ZombieAgents[s.Zombies] = NewZombie(ref s, hp, boss);
            s.Zombies++;
        }

        static ZombieState NewZombie(ref BunkerState s, BigNumber hp, bool boss)
        {
            int radiusRange = SimBalance.ZombieSpawnRadiusMaxMilli
                - SimBalance.ZombieSpawnRadiusMinMilli + 1;
            int stopRange = SimBalance.ZombieStopRadiusMaxMilli
                - SimBalance.ZombieStopRadiusMinMilli + 1;

            return new ZombieState
            {
                Id = s.NextZombieId++,
                Hp = hp, SpawnHp = hp,
                AngleMilliDegrees = s.NextRandom(360000),
                RadiusMilli = SimBalance.ZombieSpawnRadiusMinMilli + s.NextRandom(radiusRange),
                StopRadiusMilli = SimBalance.ZombieStopRadiusMinMilli + s.NextRandom(stopRange),
                AttackCooldownTicks = 1 + s.NextRandom(SimBalance.ZombieInitialAttackDelayMaxTicks),
                IsBoss = boss,
            };
        }

        static void EnsureZombieCapacity(ref BunkerState s, int required)
        {
            if (s.ZombieAgents.Length >= required) return;
            int capacity = Math.Max(required, Math.Max(4, s.ZombieAgents.Length * 2));
            Array.Resize(ref s.ZombieAgents, capacity);
        }

        static void RemoveZombieAt(ref BunkerState s, int index)
        {
            if (s.ZombieAgents[index].Id == s.MainTargetId) s.MainTargetId = 0;
            int move = s.Zombies - index - 1;
            if (move > 0)
                Array.Copy(s.ZombieAgents, index + 1, s.ZombieAgents, index, move);
            s.Zombies--;
            s.ZombieAgents[s.Zombies] = default(ZombieState);
        }

        public static int MainTargetIndex(in BunkerState s)
        {
            if (s.MainTargetId <= 0) return -1;
            for (int i = 0; i < s.Zombies; i++)
                if (s.ZombieAgents[i].Id == s.MainTargetId &&
                    s.ZombieAgents[i].RadiusMilli <= SimBalance.ZombieSpawnRadiusMaxMilli) return i;
            return -1;
        }

        static int AcquireTarget(ref BunkerState s)
        {
            int index = MainTargetIndex(in s);
            if (index >= 0) return index;
            index = ClosestZombieIndex(in s);
            if (index >= 0 && s.ZombieAgents[index].RadiusMilli > SimBalance.ZombieSpawnRadiusMaxMilli)
                index = -1;
            s.MainTargetId = index < 0 ? 0 : s.ZombieAgents[index].Id;
            return index;
        }

        static int ClosestZombieIndex(in BunkerState s)
        {
            int closest = -1;
            int bestRadius = int.MaxValue;
            int bestId = int.MaxValue;
            for (int i = 0; i < s.Zombies; i++)
            {
                ZombieState zombie = s.ZombieAgents[i];
                if (zombie.Id <= 0) continue;
                if (zombie.RadiusMilli < bestRadius ||
                    (zombie.RadiusMilli == bestRadius && zombie.Id < bestId))
                {
                    closest = i;
                    bestRadius = zombie.RadiusMilli;
                    bestId = zombie.Id;
                }
            }
            return closest;
        }

        static void RefreshFrontZombieHp(ref BunkerState s)
        {
            int index = ClosestZombieIndex(in s);
            s.FrontZombieHp = index >= 0 ? s.ZombieAgents[index].Hp : BigNumber.Zero;
        }

        /// <summary>노을과 새벽은 웨이브 전체에 걸쳐 양 끝이 부드러운 곡선으로 보간한다.</summary>
        public static float ThemeBlend(in BunkerState s, float tickFraction = 0f)
        {
            var phase = s.Theme;
            if (phase == SessionTheme.Day) return 0f;
            if (phase == SessionTheme.Night) return 1f;
            float t = (s.TickInPhase + (s.SessionActive ? tickFraction : 0f)) / SimBalance.WaveDurationTicks;
            t = Math.Max(0f, Math.Min(1f, t));
            float smooth = t * t * (3f - 2f * t);
            return phase == SessionTheme.Dusk ? smooth : 1f - smooth;
        }
    }
}
