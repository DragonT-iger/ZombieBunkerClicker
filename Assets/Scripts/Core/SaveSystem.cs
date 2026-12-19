using System;
using System.IO;
using UnityEngine;
using ZBD.Sim;

namespace ZBD.Core
{
    [Serializable]
    public sealed class SavedPreset
    {
        public int[] Commands;
    }

    [Serializable]
    public sealed class SaveData
    {
        public int Version;
        public BunkerState State;
        public long SavedUnixTime;
        public int[] Slots;
        public int ActivePreset;
        public SavedPreset[] Presets;
        public int[] DaySlots;   // legacy, Version 0
        public int[] NightSlots; // legacy, Version 0
    }

    [Serializable]
    sealed class SaveHeader
    {
        public int Version;
    }

    /// <summary>V5 이하의 정수 기반 큰 수 필드를 읽기 위한 전용 레거시 포맷.</summary>
    [Serializable]
    sealed class LegacySaveDataV5
    {
        public int Version;
        public LegacyBunkerStateV5 State;
        public long SavedUnixTime;
        public int[] Slots;
        public int[] DaySlots;
        public int[] NightSlots;
    }

    [Serializable]
    struct LegacyBunkerStateV5
    {
        public int Day;
        public SessionTheme Phase;
        public int TickInPhase;
        public long TotalTicks;
        public long SessionTicks;
        public bool SessionActive;
        public int Wave;
        public int WaveSize;
        public int Scrap;
        public int Ammo;
        public int WallHp;
        public int Zombies;
        public int Gold;
        public int RedCoins;
        public bool Breached;
        public int FrontZombieHp;
        public int AttackCharge;
        public int AttackLevel;
        public int WallLevel;
        public int TickLevel;
        public int AttackSpeedLevel;
        public int CritLevel;
        public int CritDamageLevel;
        public int AmmoLevel;
        public int ScrapLevel;
        public int AmmoCapLevel;
        public int ArmorLevel;
        public int RegenLevel;
        public int SlotCursor;
        public int SlotCapacity;
        public uint RngState;
    }

    /// <summary>JSON 저장/로드. 경로: persistentDataPath/save.json</summary>
    public static class SaveSystem
    {
        /// <summary>포맷이 호환 불가능하게 바뀔 때 올린다. 구버전 세이브는 Migrate가 끌어올린다.</summary>
        const int SaveVersion = 11;

        static string SavePath => Path.Combine(Application.persistentDataPath, "save.json");

        public static void Save(in BunkerState state, RoutineConfig routines)
        {
            try
            {
                BunkerState snapshot = state;
                snapshot.ZombieAgents = new ZombieState[Math.Max(0, state.Zombies)];
                if (state.ZombieAgents != null)
                {
                    int copy = Math.Min(snapshot.ZombieAgents.Length, state.ZombieAgents.Length);
                    if (copy > 0) Array.Copy(state.ZombieAgents, snapshot.ZombieAgents, copy);
                }

                var data = new SaveData
                {
                    Version = SaveVersion,
                    State = snapshot,
                    SavedUnixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    Slots = ToInts(routines.Slots),
                    ActivePreset = routines.ActivePreset,
                    Presets = EncodePresets(routines),
                };
                File.WriteAllText(SavePath, JsonUtility.ToJson(data));
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveSystem] 저장 실패: {e}");
            }
        }

        /// <summary>세이브 파일 삭제 (설정의 "저장 초기화").</summary>
        public static void Delete()
        {
            try
            {
                if (File.Exists(SavePath)) File.Delete(SavePath);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveSystem] 삭제 실패: {e}");
            }
        }

        /// <summary>저장이 없거나 손상됐으면 null. 구버전은 마이그레이션해서 진행을 보존한다.</summary>
        public static SaveData Load()
        {
            try
            {
                if (!File.Exists(SavePath)) return null;
                string json = File.ReadAllText(SavePath);
                var header = JsonUtility.FromJson<SaveHeader>(json);
                if (header == null || header.Version > SaveVersion) return null;

                SaveData data = header.Version < 6
                    ? ConvertLegacy(JsonUtility.FromJson<LegacySaveDataV5>(json))
                    : JsonUtility.FromJson<SaveData>(json);
                if (data == null || data.Version > SaveVersion) return null;
                EnsureSlots(data);
                if (data.Slots == null || data.Slots.Length == 0) return null;
                Migrate(data);
                Normalize(data);
                return data;
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveSystem] 로드 실패, 새 게임으로 시작: {e}");
                return null;
            }
        }

        /// <summary>Version 0 세이브는 낮/밤 슬롯을 따로 저장했다. 현재 단일 매크로로 합쳐서 마이그레이션한다.</summary>
        static void EnsureSlots(SaveData data)
        {
            if (data.Slots != null && data.Slots.Length > 0) return;

            int dayLength = data.DaySlots != null ? data.DaySlots.Length : 0;
            int nightLength = data.NightSlots != null ? data.NightSlots.Length : 0;
            if (dayLength + nightLength == 0) return;

            data.Slots = new int[dayLength + nightLength];
            if (dayLength > 0) Array.Copy(data.DaySlots, 0, data.Slots, 0, dayLength);
            if (nightLength > 0) Array.Copy(data.NightSlots, 0, data.Slots, dayLength, nightLength);
        }

        /// <summary>구버전 세이브를 현재 포맷으로 순차적으로 끌어올린다. 플레이어 진행은 보존.</summary>
        static void Migrate(SaveData data)
        {
            if (data.Version < 2) MigrateV1ToV2(data);
            if (data.Version < 3) MigrateV2ToV3(data);
            if (data.Version < 4) MigrateV3ToV4(data);
            if (data.Version < 5) MigrateV4ToV5(data);
            if (data.Version < 6) MigrateV5ToV6(data);
            if (data.Version < 7) MigrateV6ToV7(data);
            if (data.Version < 8) MigrateV7ToV8(data);
            if (data.Version < 9) MigrateV8ToV9(data);
            if (data.Version < 10)
            {
                // 이전 버전의 기본 강화와 저장된 매크로를 계속 사용할 수 있게 한다.
                data.State.BunkerLevel = data.State.PermanentBunkerLevel = 4;
                data.Version = 10;
            }
            if (data.Version < 11)
            {
                // V10의 누적 레벨은 이전 버전에서 이미 영구 획득한 성장이다.
                data.State.PermanentBunkerLevel = Math.Max(1, data.State.BunkerLevel);
                data.Version = 11;
            }
        }

        static SaveData ConvertLegacy(LegacySaveDataV5 legacy)
        {
            if (legacy == null) return null;
            LegacyBunkerStateV5 s = legacy.State;
            return new SaveData
            {
                Version = legacy.Version,
                SavedUnixTime = legacy.SavedUnixTime,
                Slots = legacy.Slots,
                DaySlots = legacy.DaySlots,
                NightSlots = legacy.NightSlots,
                State = new BunkerState
                {
                    Day = s.Day,
                    Phase = s.Phase,
                    TickInPhase = s.TickInPhase,
                    TotalTicks = s.TotalTicks,
                    SessionTicks = s.SessionTicks,
                    SessionActive = s.SessionActive,
                    Wave = s.Wave,
                    WaveSize = s.WaveSize,
                    Scrap = s.Scrap,
                    Ammo = s.Ammo,
                    WallHp = s.WallHp,
                    Zombies = s.Zombies,
                    Gold = s.Gold,
                    RedCoins = s.RedCoins,
                    Breached = s.Breached,
                    FrontZombieHp = s.FrontZombieHp,
                    AttackCharge = s.AttackCharge,
                    AttackLevel = s.AttackLevel,
                    WallLevel = s.WallLevel,
                    TickLevel = s.TickLevel,
                    AttackSpeedLevel = s.AttackSpeedLevel,
                    CritLevel = s.CritLevel,
                    CritDamageLevel = s.CritDamageLevel,
                    AmmoLevel = s.AmmoLevel,
                    ScrapLevel = s.ScrapLevel,
                    AmmoCapLevel = s.AmmoCapLevel,
                    ArmorLevel = s.ArmorLevel,
                    RegenLevel = s.RegenLevel,
                    SlotCursor = s.SlotCursor,
                    SlotCapacity = s.SlotCapacity,
                    RngState = s.RngState,
                }
            };
        }

        /// <summary>현재 밸런스 기준 기본값을 보정한다. 기존 V4 세이브도 새 기본 슬롯 수를 받는다.</summary>
        static void Normalize(SaveData data)
        {
            ref var state = ref data.State;
            state.HighestWave = Math.Max(state.HighestWave, Math.Max(state.LastRunWave, state.Wave));
            state.OfflineRewardLevel = Math.Clamp(state.OfflineRewardLevel, 0, SimBalance.OfflineMaxRewardLevel);
            state.OfflineTimeLevel = Math.Clamp(state.OfflineTimeLevel, 0, SimBalance.OfflineMaxTimeLevel);
            state.OfflineGoldTenths = Math.Clamp(state.OfflineGoldTenths, 0, 9);
            state.OfflineRedTenths = Math.Clamp(state.OfflineRedTenths, 0, 9);
            state.PermanentBunkerLevel = Math.Clamp(state.PermanentBunkerLevel, 1, SimBalance.MaxBunkerLevel);
            state.BunkerLevel = state.SessionActive
                ? Math.Clamp(state.BunkerLevel, state.PermanentBunkerLevel, SimBalance.MaxBunkerLevel)
                : state.PermanentBunkerLevel;
            if (!state.SessionActive) state.BunkerXp = 0;
            data.State.RedCoinAutoSpeedLevel = Math.Max(0,
                Math.Min(SimBalance.MaxAutoLevel - SimBalance.BaseAutoLevel,
                    data.State.RedCoinAutoSpeedLevel));
            data.State.SlotCapacity =
                Math.Max(Math.Max(SimBalance.BaseSlotCapacity, data.State.SlotCapacity), data.Slots.Length);

            if (!data.State.SessionActive || data.State.Breached || data.State.Zombies <= 0)
            {
                data.State.Zombies = 0;
                data.State.ZombieAgents = Array.Empty<ZombieState>();
                if (data.State.NextZombieId <= 0) data.State.NextZombieId = 1;
                return;
            }

            if (data.State.ZombieAgents == null ||
                data.State.ZombieAgents.Length < data.State.Zombies)
                Simulator.MigrateLegacyZombies(ref data.State);
        }

        /// <summary>
        /// V1 → V2: 레거시 명령(구 1~5: 수집/수리/제작/사격/휴식) 삭제.
        /// 구 번호 6~9(수동수집/공격/체력/틱)는 당시의 1~4로, 나머지는 당시의 빈칸(0)으로.
        /// 상태의 새 필드(신규 업그레이드 레벨 등)는 JSON 역직렬화가 0으로 채운다.
        /// </summary>
        static void MigrateV1ToV2(SaveData data)
        {
            for (int i = 0; i < data.Slots.Length; i++)
            {
                int v = data.Slots[i];
                data.Slots[i] = v >= 6 && v <= 9 ? v - 5 : 0;
            }
            data.Version = 2;
        }

        /// <summary>
        /// V2 → V3: 빈칸 개념 삭제, 수동수집(Tap)이 0번 기본 블록이 됨.
        /// 구 빈칸(0)은 기본 블록으로 흡수되고 나머지는 번호가 하나씩 당겨진다.
        /// </summary>
        static void MigrateV2ToV3(SaveData data)
        {
            for (int i = 0; i < data.Slots.Length; i++)
            {
                data.Slots[i] = Math.Max(0, data.Slots[i] - 1);
            }
            data.Version = 3;
        }

        /// <summary>V3 → V4: 슬롯 보유량(SlotCapacity) 도입. 구세이브는 0으로 읽히므로 채워준다.</summary>
        static void MigrateV3ToV4(SaveData data)
        {
            data.State.SlotCapacity =
                Math.Max(SimBalance.BaseSlotCapacity, data.Slots.Length);
            data.Version = 4;
        }

        /// <summary>
        /// V4 → V5: 자동 순환 낮/밤을 로비 + 고정 테마 세션 구조로 교체한다.
        /// 기존 성장과 매크로는 보존하고 진행 중이던 시간대는 다음 세션의 기본 테마로 남긴다.
        /// </summary>
        static void MigrateV4ToV5(SaveData data)
        {
            data.State.SessionActive = false;
            data.State.Breached = false;
            data.State.Wave = 0;
            data.State.WaveSize = 0;
            data.State.TickInPhase = 0;
            data.State.SessionTicks = 0;
            data.State.Zombies = 0;
            data.State.FrontZombieHp = 0;
            data.State.WallHp = data.State.MaxWallHp;
            data.Version = 5;
        }

        /// <summary>V5 → V6: 고철·골드·HP·데미지·가격이 알파벳 단위 BigNumber를 사용한다.</summary>
        static void MigrateV5ToV6(SaveData data)
        {
            data.Version = 6;
        }

        /// <summary>V6 → V7: 자동 실행 간격을 선형 실행속도와 누적 충전 방식으로 교체한다.</summary>
        static void MigrateV6ToV7(SaveData data)
        {
            data.State.AutoCharge = 0;
            data.Version = 7;
        }

        /// <summary>V7 → V8: 숫자 하나였던 좀비 무리를 저장 가능한 개별 AI 상태로 확장한다.</summary>
        static void MigrateV7ToV8(SaveData data)
        {
            Simulator.MigrateLegacyZombies(ref data.State);
            data.Version = 8;
        }

        /// <summary>
        /// V8 → V9: 고철 기반 자동 실행 레벨을 레드코인 상점의 영구 레벨로 옮긴다.
        /// 기존 속도는 보존하고 폐기된 BuyTick 매크로 블록은 안전한 수동수집으로 교체한다.
        /// </summary>
        static void MigrateV8ToV9(SaveData data)
        {
            int legacyLevels = Math.Max(0, data.State.TickLevel)
                + Math.Max(0, data.State.PermanentTickLevel);
            data.State.RedCoinAutoSpeedLevel = Math.Min(
                SimBalance.MaxAutoLevel - SimBalance.BaseAutoLevel, legacyLevels);
            data.State.TickLevel = 0;
            data.State.PermanentTickLevel = 0;

            for (int i = 0; i < data.Slots.Length; i++)
            {
                if (data.Slots[i] == (int)SimCommandType.BuyTick)
                    data.Slots[i] = (int)SimCommandType.Tap;
            }
            data.Version = 9;
        }

        static SavedPreset[] EncodePresets(RoutineConfig routines)
        {
            var result = new SavedPreset[RoutineConfig.PresetCount];
            for (int i = 0; i < result.Length; i++)
                result[i] = new SavedPreset { Commands = ToInts(routines.PresetAt(i)) };
            return result;
        }

        public static RoutineConfig ToRoutine(SaveData data)
        {
            var routines = RoutineConfig.Default();
            if (data.Presets != null)
            {
                int count = Math.Min(data.Presets.Length, RoutineConfig.PresetCount);
                for (int i = 0; i < count; i++)
                {
                    int[] commands = data.Presets[i]?.Commands;
                    if (commands == null || commands.Length == 0 || commands.Length > data.State.SlotCapacity) continue;
                    routines.SelectPreset(i);
                    routines.Slots = ToCommands(commands);
                }
            }
            // 이전 저장 파일에는 활성 구성 하나만 있다.
            routines.SelectPreset(data.ActivePreset >= 0 && data.ActivePreset < RoutineConfig.PresetCount ? data.ActivePreset : 0);
            routines.Slots = ToCommands(data.Slots);
            return routines;
        }

        static int[] ToInts(SimCommandType[] slots)
        {
            var result = new int[slots.Length];
            for (int i = 0; i < slots.Length; i++) result[i] = (int)slots[i];
            return result;
        }

        static SimCommandType[] ToCommands(int[] ints)
        {
            var result = new SimCommandType[ints.Length];
            for (int i = 0; i < ints.Length; i++) result[i] = (SimCommandType)ints[i];
            return result;
        }
    }
}
