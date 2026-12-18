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
        /// 소유 중인 상태를 무할당으로 한 틱 진행한다. 온라인과 오프라인 루프가 이 경로를 공유한다.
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
            s = BunkerAttackIfDue(s, log);
            s = GatherAmmoIfDue(s, log);
            s = RegenWallIfDue(s);
            s = UpdateZombies(s, log);
            s = AdvanceWaveIfDue(s, log);

            return s;
        }

        /// <summary>오프라인 catch-up. 경과 초를 상한으로 잘라 틱으로 환산해 재생한다.</summary>
        public static BunkerState Run(BunkerState s, RoutineConfig routines, long elapsedSeconds, ISimLogger log)
        {
            s = CloneZombieStorage(s);
            long ticks = Math.Min(elapsedSeconds, SimBalance.OfflineCapSeconds) * SimBalance.TicksPerSecond;
            for (long i = 0; i < ticks && s.SessionActive; i++)
            {
                s = TickCore(s, routines, SimMode.Offline, log);
            }
            return s;
        }

        /// <summary>낮부터 새 전투 세션을 시작한다.</summary>
        public static BunkerState StartSession(BunkerState s, ISimLogger log)
        {
            if (log == null) throw new ArgumentNullException(nameof(log));

            if (s.SessionActive) return s;
            s.SessionActive = true;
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
            s.NextZombieId = 1;
            s.FrontZombieHp = 0;
            log.Log(new SimEvent(SimEventType.SessionStarted, s.Wave, (int)s.Theme));
            return SpawnWave(s, log);
        }

        /// <summary>종료 결과를 닫고 성장 상태를 유지한 채 로비로 돌아간다.</summary>
        public static BunkerState ReturnToLobby(BunkerState s)
        {
            // 구버전의 종료 화면 세이브도 이미 정산되었으므로 기록만 복원한다.
            if (s.Breached) s.LastRunWave = s.Wave;
            s.SessionActive = false;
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
            if (s.Zombies <= 0) return s;

            s.AttackCharge += s.AttackRate;
            if (s.AttackCharge < SimBalance.AttackChargeThreshold) return s;

            if (s.Ammo < SimBalance.AttackAmmoCost)
            {
                s.AttackCharge = SimBalance.AttackChargeThreshold;
                return s;
            }

            s.AttackCharge -= SimBalance.AttackChargeThreshold;

            s.Ammo -= SimBalance.AttackAmmoCost;

            BigNumber damage = s.AttackPower;
            if (s.CritChance > 0 && s.NextRandom(100) < s.CritChance)
            {
                damage = damage * (s.CritDamagePercent / 100d);
            }

            int targetId = ApplyDamage(ref s, damage);
            if (targetId > 0)
                log.Log(new SimEvent(SimEventType.BunkerFired, s.Wave, targetId, damage));
            return s;
        }

        /// <summary>
        /// 벙커에 가장 가까운 좀비 한 마리에게만 데미지를 적용한다.
        /// 처치 후 남은 데미지는 버리고, 다 못 죽인 데미지는 해당 좀비의 남은 HP로 누적한다.
        /// </summary>
        static int ApplyDamage(ref BunkerState s, BigNumber damage)
        {
            if (damage <= 0 || s.Zombies <= 0) return 0;

            int index = ClosestZombieIndex(in s);
            if (index < 0) return 0;

            int targetId = s.ZombieAgents[index].Id;
            BigNumber hp = s.ZombieAgents[index].Hp;

            if (damage >= hp)
            {
                RemoveZombieAt(ref s, index);
                RefreshFrontZombieHp(ref s);
                return targetId;
            }

            s.ZombieAgents[index].Hp = hp - damage;
            s.FrontZombieHp = s.ZombieAgents[index].Hp;
            return targetId;
        }

        /// <summary>탄약 배달: 일정 주기마다 배달이 도착해 보유 상한까지 채운다 (업그레이드로 배달량·상한 증가).</summary>
        static BunkerState GatherAmmoIfDue(BunkerState s, ISimLogger log)
        {
            if (s.TotalTicks % SimBalance.AmmoGatherInterval != 0) return s;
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
                s = ExecuteCommand(s, cmd);
                log.Log(new SimEvent(SimEventType.MacroExecuted, s.Wave, index));
                if (failed) log.Log(new SimEvent(SimEventType.MacroFailed, s.Wave, index));
            }
            return s;
        }

        static bool FailsForScrap(in BunkerState s, SimCommandType cmd)
        {
            if (!TryUpgradeOf(cmd, out UpgradeKind kind)) return false;
            if (Upgrades.IsMaxed(in s, kind)) return false;
            return s.Scrap < Upgrades.Cost(in s, kind);
        }

        /// <summary>블록 = 버튼 누르기 시도. 조건이 안 되면 조용히 실패하고 넘어간다.</summary>
        static BunkerState ExecuteCommand(BunkerState s, SimCommandType cmd)
        {
            switch (cmd)
            {
                case SimCommandType.Tap:
                    s.Scrap += s.TapGain;
                    break;
                default:
                    if (TryUpgradeOf(cmd, out UpgradeKind kind)) Upgrades.TryBuy(ref s, kind);
                    break;
            }
            return s;
        }

        static bool TryUpgradeOf(SimCommandType cmd, out UpgradeKind kind)
        {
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
        static BunkerState UpdateZombies(BunkerState s, ISimLogger log)
        {
            if (s.Zombies <= 0) return s;

            BigNumber damagePerHit = s.CurrentZombieAttackDamage
                * ((100 - s.ArmorPercent) / 100d);

            for (int i = 0; i < s.Zombies; i++)
            {
                ref ZombieState zombie = ref s.ZombieAgents[i];

                if (!zombie.ReachedWall)
                {
                    zombie.RadiusMilli = Math.Max(zombie.StopRadiusMilli,
                        zombie.RadiusMilli - SimBalance.ZombieWalkPerTickMilli);
                    continue;
                }

                if (zombie.AttackCooldownTicks > 0)
                {
                    zombie.AttackCooldownTicks--;
                    if (zombie.AttackCooldownTicks > 0) continue;
                }

                zombie.AttackCooldownTicks = zombie.IsBoss
                    ? SimBalance.BossAttackInterval
                    : SimBalance.ZombieAttackInterval;

                s.WallHp -= damagePerHit;
                log.Log(new SimEvent(SimEventType.WallDamaged, s.Wave, zombie.Id, damagePerHit));
                if (s.WallHp <= 0) return EndSessionFromBreach(s, log);
            }

            RefreshFrontZombieHp(ref s);
            return s;
        }

        static BunkerState EndSessionFromBreach(BunkerState s, ISimLogger log)
        {
            s.WallHp = BigNumber.Zero;
            s.SessionActive = false;
            s.Breached = true;
            s.Zombies = 0;
            s.ZombieAgents = Array.Empty<ZombieState>();
            s.FrontZombieHp = 0;

            // 사망 정산: 완료 웨이브의 지수 골드 보상 + 일반 강화 초기화.
            int clearedWaves = Math.Max(0, s.Wave - 1);
            BigNumber gold = GoldRewardForClearedWaves(clearedWaves);
            s.Gold += gold;
            s.LastRunWave = s.Wave;
            s.LastRunRedCoins = Math.Min(int.MaxValue - s.RedCoins,
                clearedWaves / SimBalance.ClearedWavesPerRedCoin);
            s.RedCoins += s.LastRunRedCoins;
            ResetUpgradesOnDeath(ref s);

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

        /// <summary>사망 시 일반 강화 레벨과 고철·탄약을 전부 초기화한다. 코인·매크로 구성은 유지.</summary>
        static void ResetUpgradesOnDeath(ref BunkerState s)
        {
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
                Hp = hp,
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
            int move = s.Zombies - index - 1;
            if (move > 0)
                Array.Copy(s.ZombieAgents, index + 1, s.ZombieAgents, index, move);
            s.Zombies--;
            s.ZombieAgents[s.Zombies] = default(ZombieState);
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
