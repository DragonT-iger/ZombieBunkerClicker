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
            if (routines == null) throw new ArgumentNullException(nameof(routines));
            if (log == null) throw new ArgumentNullException(nameof(log));
            if (!s.SessionActive || s.Breached) return s;

            s.TotalTicks++;
            s.SessionTicks++;
            s.TickInPhase++;

            s = ExecuteSlotIfDue(s, routines, log);
            s = BunkerAttackIfDue(s, log);
            s = GatherAmmoIfDue(s, log);
            s = RegenWallIfDue(s);
            s = ZombieAttackIfDue(s, log);
            s = AdvanceWaveIfDue(s, log);

            return s;
        }

        /// <summary>오프라인 catch-up. 경과 초를 상한으로 잘라 틱으로 환산해 재생한다.</summary>
        public static BunkerState Run(BunkerState s, RoutineConfig routines, long elapsedSeconds, ISimLogger log)
        {
            long ticks = Math.Min(elapsedSeconds, SimBalance.OfflineCapSeconds) * SimBalance.TicksPerSecond;
            for (long i = 0; i < ticks && s.SessionActive; i++)
            {
                s = Tick(s, routines, SimMode.Offline, log);
            }
            return s;
        }

        /// <summary>로비에서 선택한 테마로 새 전투 세션을 시작한다.</summary>
        public static BunkerState StartSession(BunkerState s, SessionTheme theme, ISimLogger log)
        {
            if (log == null) throw new ArgumentNullException(nameof(log));

            s.Theme = theme;
            s.SessionActive = true;
            s.Breached = false;
            s.Wave = 1;
            s.WaveSize = 0;
            s.TickInPhase = 0;
            s.SessionTicks = 0;
            s.SlotCursor = 0;
            s.WallHp = s.MaxWallHp;
            s.Zombies = 0;
            s.FrontZombieHp = 0;
            log.Log(new SimEvent(SimEventType.SessionStarted, s.Wave, (int)theme));
            return SpawnWave(s, log);
        }

        /// <summary>종료 결과를 닫고 성장 상태를 유지한 채 로비로 돌아간다.</summary>
        public static BunkerState ReturnToLobby(BunkerState s)
        {
            s.SessionActive = false;
            s.Breached = false;
            s.Wave = 0;
            s.WaveSize = 0;
            s.TickInPhase = 0;
            s.SessionTicks = 0;
            s.SlotCursor = 0;
            s.WallHp = s.MaxWallHp;
            s.Zombies = 0;
            s.FrontZombieHp = 0;
            s.AttackCharge = 0;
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

            int damage = s.AttackPower;
            if (s.CritChance > 0 && s.NextRandom(100) < s.CritChance)
            {
                damage = damage * s.CritDamagePercent / 100;
            }

            ApplyDamage(ref s, damage);
            log.Log(new SimEvent(SimEventType.BunkerFired, s.Wave, damage));
            return s;
        }

        /// <summary>
        /// 맨 앞 좀비 한 마리에게만 데미지를 적용한다.
        /// 처치 후 남은 데미지는 버리고, 다 못 죽인 데미지는 해당 좀비의 남은 HP로 누적한다.
        /// </summary>
        static void ApplyDamage(ref BunkerState s, int damage)
        {
            if (damage <= 0 || s.Zombies <= 0) return;

            int front = s.FrontZombieHp > 0 ? s.FrontZombieHp : s.CurrentZombieHp;
            if (damage >= front)
            {
                s.FrontZombieHp = 0;
                s.Zombies--;
                return;
            }

            s.FrontZombieHp = front - damage;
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
            if (s.SessionTicks % s.AutoInterval != 0) return s;

            SimCommandType[] slots = routines.Slots;
            if (slots == null || slots.Length == 0) return s;

            int index = s.SlotCursor % slots.Length;
            s.SlotCursor = (index + 1) % slots.Length;
            SimCommandType cmd = slots[index];

            bool failed = FailsForScrap(in s, cmd);
            s = ExecuteCommand(s, cmd);
            log.Log(new SimEvent(SimEventType.MacroExecuted, s.Wave, index));
            if (failed) log.Log(new SimEvent(SimEventType.MacroFailed, s.Wave, index));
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
                case SimCommandType.BuyTick: kind = UpgradeKind.Tick; return true;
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

            s.WallHp = Math.Min(s.MaxWallHp, s.WallHp + s.WallRegen);
            return s;
        }

        static BunkerState ZombieAttackIfDue(BunkerState s, ISimLogger log)
        {
            if (s.Zombies <= 0) return s;
            if (s.TickInPhase % SimBalance.ZombieAttackInterval != 0) return s;

            // 방어력이 피해를 %로 줄이되 최소 1은 들어온다
            int raw = Math.Max(1, s.Zombies / 2);
            int damage = Math.Max(1, raw * (100 - s.ArmorPercent) / 100);
            s.WallHp -= damage;
            log.Log(new SimEvent(SimEventType.WallDamaged, s.Wave, damage));

            if (s.WallHp > 0) return s;

            s.WallHp = 0;
            s.SessionActive = false;
            s.Breached = true;
            s.Zombies = 0;
            s.FrontZombieHp = 0;

            // 사망 정산: 골드·레드코인 획득(유지) + 일반 강화 초기화 (로그라이트 런 리셋)
            int gold = s.Wave * SimBalance.GoldPerWaveOnDeath;
            int redCoins = s.Wave / SimBalance.WavesPerRedCoinOnDeath;
            s.Gold += gold;
            s.RedCoins += redCoins;
            ResetUpgradesOnDeath(ref s);

            log.Log(new SimEvent(SimEventType.SessionEnded, s.Wave, s.Wave));
            log.Log(new SimEvent(SimEventType.GoldEarned, s.Wave, gold));
            if (redCoins > 0) log.Log(new SimEvent(SimEventType.RedCoinsEarned, s.Wave, redCoins));
            return s;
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
            s.Scrap = SimBalance.StartingScrap;
            s.Ammo = s.MaxAmmo; // 강화 초기화 후 기본 상한(20/20)으로 가득 채워 시작
        }

        /// <summary>웨이브 전환: 고정 주기 — 일찍 다 잡아도 앞당겨지지 않는다 (세션 경제가 페이스에 좌우되지 않게).
        /// 다 잡았으면 남은 시간은 정비 구간, 못 잡았으면 남은 좀비(맨 앞 좀비의 남은 HP 포함) 위로 합류한다.</summary>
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

        /// <summary>새 웨이브 스폰. 남아 있던 좀비 위에 합류하는 방식 (클리어 시에는 0에서 시작).
        /// 보스 웨이브는 한 마리만 — 대체된 일반 웨이브의 총 HP x 배수를 몰아 받는다.</summary>
        static BunkerState SpawnWave(BunkerState s, ISimLogger log)
        {
            int count = SimBalance.WaveBase
                        + s.Wave * SimBalance.WaveGrowthPerWave
                        + s.NextRandom(SimBalance.WaveRandomRange);

            if (IsBossWave(s.Wave))
            {
                s.Zombies += 1;
                s.WaveSize = s.Zombies;
                // 맨 앞 개체의 남은 HP 슬롯에 보스 HP를 싣는다 (총량은 동일 — 뷰만 대형으로 구분)
                s.FrontZombieHp = count * s.CurrentZombieHp * SimBalance.BossHpMultiplier;
                log.Log(new SimEvent(SimEventType.WaveSpawned, s.Wave, 1));
                return s;
            }

            s.Zombies += count;
            s.WaveSize = s.Zombies;
            log.Log(new SimEvent(SimEventType.WaveSpawned, s.Wave, count));
            return s;
        }

        /// <summary>고정 세션 테마의 쉐이더 블렌드(0=낮, 1=밤).</summary>
        public static float ThemeBlend(in BunkerState s) => s.Theme == SessionTheme.Night ? 1f : 0f;
    }
}
