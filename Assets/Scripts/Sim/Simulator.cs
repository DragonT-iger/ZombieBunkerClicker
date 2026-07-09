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

            s.TotalTicks++;
            s.TickInPhase++;

            s = ExecuteSlotIfDue(s, routines);
            s = BunkerAttackIfDue(s, log);
            s = GatherAmmoIfDue(s);
            s = RegenWallIfDue(s);
            s = ZombieAttackIfDue(s, mode, log);
            s = AdvancePhaseIfDue(s, log);

            return s;
        }

        /// <summary>오프라인 catch-up. 경과 초를 상한으로 잘라 틱으로 환산해 재생한다.</summary>
        public static BunkerState Run(BunkerState s, RoutineConfig routines, long elapsedSeconds, ISimLogger log)
        {
            long ticks = Math.Min(elapsedSeconds, SimBalance.OfflineCapSeconds) * SimBalance.TicksPerSecond;
            for (long i = 0; i < ticks; i++)
            {
                s = Tick(s, routines, SimMode.Offline, log);
            }
            return s;
        }

        /// <summary>
        /// 밤 자동 공격: 공격 간격마다 탄약을 소모하고 데미지를 가한다.
        /// 탄약이 없으면 발사하지 못한다. 치명타 시 데미지 배수.
        /// </summary>
        static BunkerState BunkerAttackIfDue(BunkerState s, ISimLogger log)
        {
            if (s.Phase != Phase.Night || s.Zombies <= 0) return s;
            if (s.TickInPhase % s.AttackInterval != 0) return s;
            if (s.Ammo < SimBalance.AttackAmmoCost) return s;

            s.Ammo -= SimBalance.AttackAmmoCost;

            int damage = s.AttackPower;
            if (s.CritChance > 0 && s.NextRandom(100) < s.CritChance)
            {
                damage = damage * s.CritDamagePercent / 100;
            }

            int kills = ApplyDamage(ref s, damage);
            log.Log(new SimEvent(SimEventType.BunkerFired, s.Day, kills));
            return s;
        }

        /// <summary>
        /// 좀비에게 데미지 적용. 초과 데미지는 다음 좀비로 이월되고,
        /// 다 못 죽인 데미지는 맨 앞 좀비의 남은 HP로 누적된다. 처치 수 반환.
        /// </summary>
        static int ApplyDamage(ref BunkerState s, int damage)
        {
            int kills = 0;
            while (damage > 0 && s.Zombies > 0)
            {
                int front = s.FrontZombieHp > 0 ? s.FrontZombieHp : s.CurrentZombieHp;
                if (damage >= front)
                {
                    damage -= front;
                    s.FrontZombieHp = 0;
                    s.Zombies--;
                    kills++;
                }
                else
                {
                    s.FrontZombieHp = front - damage;
                    damage = 0;
                }
            }
            return kills;
        }

        /// <summary>탄약 수집: 일정 간격마다 보유 상한까지 자동 획득 (업그레이드로 획득량·상한 증가).</summary>
        static BunkerState GatherAmmoIfDue(BunkerState s)
        {
            if (s.TotalTicks % SimBalance.AmmoGatherInterval != 0) return s;
            if (s.Ammo >= s.MaxAmmo) return s;

            s.Ammo = Math.Min(s.MaxAmmo, s.Ammo + s.AmmoPerGather);
            return s;
        }

        static BunkerState ExecuteSlotIfDue(BunkerState s, RoutineConfig routines)
        {
            if (s.TickInPhase % s.AutoInterval != 0) return s;

            SimCommandType[] slots = routines.Slots;
            if (slots == null || slots.Length == 0) return s;

            int index = s.SlotCursor % slots.Length;
            s.SlotCursor = (index + 1) % slots.Length;
            return ExecuteCommand(s, slots[index]);
        }

        /// <summary>블록 = 버튼 누르기 시도. 조건이 안 되면 조용히 실패하고 넘어간다.</summary>
        static BunkerState ExecuteCommand(BunkerState s, SimCommandType cmd)
        {
            switch (cmd)
            {
                case SimCommandType.Tap:
                    s.Scrap += s.TapGain;
                    break;
                case SimCommandType.BuyAttack:
                    Upgrades.TryBuy(ref s, UpgradeKind.Attack);
                    break;
                case SimCommandType.BuyWall:
                    Upgrades.TryBuy(ref s, UpgradeKind.Wall);
                    break;
                case SimCommandType.BuyTick:
                    Upgrades.TryBuy(ref s, UpgradeKind.Tick);
                    break;
                case SimCommandType.BuyAttackSpeed:
                    Upgrades.TryBuy(ref s, UpgradeKind.AttackSpeed);
                    break;
                case SimCommandType.BuyCrit:
                    Upgrades.TryBuy(ref s, UpgradeKind.Crit);
                    break;
                case SimCommandType.BuyCritDamage:
                    Upgrades.TryBuy(ref s, UpgradeKind.CritDamage);
                    break;
                case SimCommandType.BuyAmmo:
                    Upgrades.TryBuy(ref s, UpgradeKind.AmmoGather);
                    break;
                case SimCommandType.BuyScrap:
                    Upgrades.TryBuy(ref s, UpgradeKind.ScrapGain);
                    break;
                case SimCommandType.BuyAmmoCap:
                    Upgrades.TryBuy(ref s, UpgradeKind.AmmoCap);
                    break;
                case SimCommandType.BuyArmor:
                    Upgrades.TryBuy(ref s, UpgradeKind.Armor);
                    break;
                case SimCommandType.BuyRegen:
                    Upgrades.TryBuy(ref s, UpgradeKind.Regen);
                    break;
            }
            return s;
        }

        /// <summary>체력 재생: 일정 간격마다 벽 HP 회복 (Lv0 = 없음, 최대치까지).</summary>
        static BunkerState RegenWallIfDue(BunkerState s)
        {
            if (s.WallRegen <= 0 || s.WallHp >= s.MaxWallHp) return s;
            if (s.TotalTicks % SimBalance.WallRegenInterval != 0) return s;

            s.WallHp = Math.Min(s.MaxWallHp, s.WallHp + s.WallRegen);
            return s;
        }

        static BunkerState ZombieAttackIfDue(BunkerState s, SimMode mode, ISimLogger log)
        {
            if (s.Phase != Phase.Night || s.Zombies <= 0) return s;
            if (s.TickInPhase % SimBalance.ZombieAttackInterval != 0) return s;

            // 방어력이 피해를 줄이되 최소 1은 들어온다
            int damage = Math.Max(1, Math.Max(1, s.Zombies / 2) - s.Armor);
            s.WallHp -= damage;
            log.Log(new SimEvent(SimEventType.WallDamaged, s.Day, damage));

            if (s.WallHp > 0) return s;

            if (mode == SimMode.Offline)
            {
                // 오프라인 정책: 함락 대신 자원 대량 손실 + 벽 일부 복구 (GDD §5)
                s.Scrap -= s.Scrap * SimBalance.OfflineBreachLossPercent / 100;
                s.Ammo -= s.Ammo * SimBalance.OfflineBreachLossPercent / 100;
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
                s.FrontZombieHp = 0;
                log.Log(new SimEvent(SimEventType.NightStarted, s.Day, wave));
                log.Log(new SimEvent(SimEventType.WaveSpawned, s.Day, wave));
            }
            else if (s.Phase == Phase.Night && s.TickInPhase >= SimBalance.NightTicks)
            {
                s.Phase = Phase.Day;
                s.TickInPhase = 0;
                s.SlotCursor = 0;
                s.Zombies = 0; // 새벽: 남은 좀비 퇴각
                s.FrontZombieHp = 0;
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
            const float transition = 100f; // 전환에 쓰는 틱 수 (10초)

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
