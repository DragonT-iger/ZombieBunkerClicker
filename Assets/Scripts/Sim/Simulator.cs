using System;

namespace ZBD.Sim
{
    /// <summary>
    /// 시뮬레이션 코어. 온라인(1초 1틱)과 오프라인(catch-up 루프)이 같은 Tick을 사용한다.
    /// 결정론 규칙: 시각/프레임 의존 금지, 난수는 state.RngState만 사용, 힙 할당 금지.
    /// </summary>
    public static class Simulator
    {
        public static BunkerState Tick(BunkerState s, RoutineConfig routines, SimMode mode, ISimLogger log)
        {
            if (routines == null) throw new ArgumentNullException(nameof(routines));
            if (log == null) throw new ArgumentNullException(nameof(log));

            s.TotalTicks++;
            s.TickInPhase++;

            s = ExecuteSlotIfDue(s, routines);
            s = ConsumeFoodIfDue(s, log);
            s = ZombieAttackIfDue(s, mode, log);
            s = AdvancePhaseIfDue(s, log);

            return s;
        }

        /// <summary>오프라인 catch-up. 경과 초를 상한으로 잘라 틱을 재생한다.</summary>
        public static BunkerState Run(BunkerState s, RoutineConfig routines, long elapsedSeconds, ISimLogger log)
        {
            long ticks = Math.Min(elapsedSeconds, SimBalance.OfflineCapSeconds);
            for (long i = 0; i < ticks; i++)
            {
                s = Tick(s, routines, SimMode.Offline, log);
            }
            return s;
        }

        static BunkerState ExecuteSlotIfDue(BunkerState s, RoutineConfig routines)
        {
            if (s.TickInPhase % SimBalance.CommandInterval != 0) return s;

            SimCommandType[] slots = routines.SlotsFor(s.Phase);
            if (slots == null || slots.Length == 0) return s;

            int index = s.SlotCursor % slots.Length;
            s.SlotCursor = (index + 1) % slots.Length;
            return ExecuteCommand(s, slots[index]);
        }

        static BunkerState ExecuteCommand(BunkerState s, SimCommandType cmd)
        {
            // 피로 임계 초과 시 효율 절반
            int eff = s.Fatigue >= SimBalance.FatigueThreshold ? 2 : 1;

            switch (cmd)
            {
                case SimCommandType.Scavenge:
                    s.Scrap += SimBalance.ScavengeScrap / eff;
                    s.Food += SimBalance.ScavengeFood / eff;
                    s.Fatigue = Math.Min(SimBalance.MaxFatigue, s.Fatigue + SimBalance.ScavengeFatigue);
                    break;

                case SimCommandType.Repair:
                    if (s.Scrap >= SimBalance.RepairScrapCost && s.WallHp < SimBalance.MaxWallHp)
                    {
                        s.Scrap -= SimBalance.RepairScrapCost;
                        s.WallHp = Math.Min(SimBalance.MaxWallHp, s.WallHp + SimBalance.RepairAmount / eff);
                    }
                    break;

                case SimCommandType.Craft:
                    if (s.Scrap >= SimBalance.CraftScrapCost)
                    {
                        s.Scrap -= SimBalance.CraftScrapCost;
                        s.Ammo += SimBalance.CraftAmmo / eff;
                    }
                    break;

                case SimCommandType.Fire:
                    if (s.Zombies > 0 && s.Ammo >= SimBalance.FireAmmoCost)
                    {
                        s.Ammo -= SimBalance.FireAmmoCost;
                        s.Zombies = Math.Max(0, s.Zombies - SimBalance.FireKills / eff);
                    }
                    break;

                case SimCommandType.Rest:
                    s.Fatigue = Math.Max(0, s.Fatigue - SimBalance.RestRecovery);
                    break;
            }
            return s;
        }

        static BunkerState ConsumeFoodIfDue(BunkerState s, ISimLogger log)
        {
            if (s.TotalTicks % SimBalance.FoodInterval != 0) return s;

            if (s.Food > 0)
            {
                s.Food--;
            }
            else
            {
                // 굶주림: 피로 가속
                s.Fatigue = Math.Min(SimBalance.MaxFatigue, s.Fatigue + 2);
                log.Log(new SimEvent(SimEventType.FoodDepleted, s.Day, 0));
            }
            return s;
        }

        static BunkerState ZombieAttackIfDue(BunkerState s, SimMode mode, ISimLogger log)
        {
            if (s.Phase != Phase.Night || s.Zombies <= 0) return s;
            if (s.TickInPhase % SimBalance.ZombieAttackInterval != 0) return s;

            int damage = Math.Max(1, s.Zombies / 2);
            s.WallHp -= damage;

            if (s.WallHp > 0) return s;

            if (mode == SimMode.Offline)
            {
                // 오프라인 정책: 함락 대신 자원 대량 손실 + 벽 일부 복구 (GDD §5.4)
                s.Scrap -= s.Scrap * SimBalance.OfflineBreachLossPercent / 100;
                s.Food -= s.Food * SimBalance.OfflineBreachLossPercent / 100;
                s.WallHp = SimBalance.MaxWallHp * SimBalance.OfflineBreachWallRestorePercent / 100;
                s.Zombies = 0;
                log.Log(new SimEvent(SimEventType.OfflineBreachPenalty, s.Day, 0));
            }
            else
            {
                s.WallHp = 0;
                s.Breached = true;
                log.Log(new SimEvent(SimEventType.WallBreached, s.Day, 0));
            }
            return s;
        }

        static BunkerState AdvancePhaseIfDue(BunkerState s, ISimLogger log)
        {
            if (s.Phase == Phase.Day && s.TickInPhase >= SimBalance.DayTicks)
            {
                s.Phase = Phase.Night;
                s.TickInPhase = 0;
                s.SlotCursor = 0;
                int wave = SimBalance.WaveBase
                           + s.Day * SimBalance.WavePerDay
                           + s.NextRandom(SimBalance.WaveRandomRange);
                s.Zombies = wave;
                log.Log(new SimEvent(SimEventType.NightStarted, s.Day, wave));
                log.Log(new SimEvent(SimEventType.WaveSpawned, s.Day, wave));
            }
            else if (s.Phase == Phase.Night && s.TickInPhase >= SimBalance.NightTicks)
            {
                s.Phase = Phase.Day;
                s.TickInPhase = 0;
                s.SlotCursor = 0;
                s.Zombies = 0; // 새벽: 남은 좀비 퇴각
                s.Scrap += SimBalance.DawnSurvivalScrap;
                s.Day++;
                log.Log(new SimEvent(SimEventType.DawnSurvived, s.Day - 1, 0));
                log.Log(new SimEvent(SimEventType.DayStarted, s.Day, 0));
            }
            return s;
        }

        /// <summary>낮밤 쉐이더 블렌드(0=낮, 1=밤). 경계 부근에서 부드럽게 전환.</summary>
        public static float DayNightBlend(in BunkerState s)
        {
            const float transition = 10f; // 전환에 쓰는 틱 수

            if (s.Phase == Phase.Day)
            {
                float remaining = SimBalance.DayTicks - s.TickInPhase;
                if (remaining >= transition) return 0f;
                return 1f - remaining / transition; // 해질녘: 0 → 1
            }
            else
            {
                float remaining = SimBalance.NightTicks - s.TickInPhase;
                if (remaining >= transition) return 1f;
                return remaining / transition; // 동트기: 1 → 0
            }
        }
    }
}
