using System;
using System.IO;
using UnityEngine;
using ZBD.Sim;

namespace ZBD.Core
{
    [Serializable]
    public sealed class SaveData
    {
        public BunkerState State;
        public long SavedUnixTime;
        public int[] DaySlots;
        public int[] NightSlots;
    }

    /// <summary>JSON 저장/로드. 경로: persistentDataPath/save.json</summary>
    public static class SaveSystem
    {
        static string SavePath => Path.Combine(Application.persistentDataPath, "save.json");

        public static void Save(in BunkerState state, RoutineConfig routines)
        {
            try
            {
                var data = new SaveData
                {
                    State = state,
                    SavedUnixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    DaySlots = ToInts(routines.DaySlots),
                    NightSlots = ToInts(routines.NightSlots),
                };
                File.WriteAllText(SavePath, JsonUtility.ToJson(data));
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveSystem] 저장 실패: {e}");
            }
        }

        /// <summary>저장이 없거나 손상됐으면 null.</summary>
        public static SaveData Load()
        {
            try
            {
                if (!File.Exists(SavePath)) return null;
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
                if (data == null || data.DaySlots == null || data.NightSlots == null) return null;
                return data;
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveSystem] 로드 실패, 새 게임으로 시작: {e}");
                return null;
            }
        }

        public static RoutineConfig ToRoutine(SaveData data)
        {
            return new RoutineConfig
            {
                DaySlots = ToCommands(data.DaySlots),
                NightSlots = ToCommands(data.NightSlots),
            };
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
