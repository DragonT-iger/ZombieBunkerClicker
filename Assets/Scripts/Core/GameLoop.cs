using System;
using System.Collections.Generic;
using UnityEngine;
using ZBD.Sim;

namespace ZBD.Core
{
    /// <summary>
    /// 게임 진입점. 씬 설정 없이 Play 시 자동 생성된다.
    /// 온라인: 1초마다 Simulator.Tick / 시작 시: 오프라인 catch-up.
    /// 프로토타입 UI는 OnGUI — 본 UI는 이후 UGUI로 교체 예정.
    /// </summary>
    public sealed class GameLoop : MonoBehaviour
    {
        const float TickSeconds = 1f;

        BunkerState _state;
        RoutineConfig _routines;
        DayNightController _dayNight;
        float _accumulator;
        IReadOnlyList<string> _awayLines;
        GUIStyle _labelStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            var go = new GameObject("ZBD.GameLoop");
            go.AddComponent<GameLoop>();
            DontDestroyOnLoad(go);
        }

        void Awake()
        {
            LoadOrStartNewGame();

            _dayNight = gameObject.AddComponent<DayNightController>();
            var cam = Camera.main;
            if (cam != null) _dayNight.Initialize(cam);
        }

        void LoadOrStartNewGame()
        {
            SaveData save = SaveSystem.Load();
            if (save == null)
            {
                _state = BunkerState.NewGame((uint)Environment.TickCount);
                _routines = RoutineConfig.Default();
                return;
            }

            _state = save.State;
            _routines = SaveSystem.ToRoutine(save);

            long elapsed = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - save.SavedUnixTime;
            if (elapsed <= 0) return;

            var report = new AwayReport();
            _state = Simulator.Run(_state, _routines, elapsed, report);
            _awayLines = report.BuildLines(Math.Min(elapsed, SimBalance.OfflineCapSeconds));
        }

        void Update()
        {
            if (_state.Breached) return; // 게임오버 — HUD에서 재시작 대기

            _accumulator += Time.deltaTime;
            while (_accumulator >= TickSeconds)
            {
                _accumulator -= TickSeconds;
                _state = Simulator.Tick(_state, _routines, SimMode.Online, NullSimLogger.Instance);
            }

            _dayNight.UpdateBlend(Simulator.DayNightBlend(in _state), Time.deltaTime);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) SaveSystem.Save(in _state, _routines);
        }

        void OnApplicationQuit()
        {
            SaveSystem.Save(in _state, _routines);
        }

        // ---- 프로토타입 HUD (OnGUI) ----

        void OnGUI()
        {
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 18 };
            }

            GUILayout.BeginArea(new Rect(12, 12, 360, Screen.height - 24));

            GUILayout.Label($"Day {_state.Day} — {(_state.Phase == Phase.Day ? "낮" : "밤")} " +
                            $"({_state.TickInPhase}/{(_state.Phase == Phase.Day ? SimBalance.DayTicks : SimBalance.NightTicks)})", _labelStyle);
            GUILayout.Label($"고철 {_state.Scrap}  식량 {_state.Food}  탄약 {_state.Ammo}", _labelStyle);
            GUILayout.Label($"벽 {_state.WallHp}/{SimBalance.MaxWallHp}  피로 {_state.Fatigue}  좀비 {_state.Zombies}", _labelStyle);

            GUILayout.Space(8);
            if (GUILayout.Button("수동 수집 (탭!)", GUILayout.Height(44)))
            {
                _state.Scrap += 2;
            }

            GUILayout.Space(8);
            DrawRoutineEditor("낮 루틴", _routines.DaySlots);
            DrawRoutineEditor("밤 루틴", _routines.NightSlots);

            if (_awayLines != null)
            {
                GUILayout.Space(8);
                GUILayout.Label("— 부재중 리포트 —", _labelStyle);
                foreach (string line in _awayLines) GUILayout.Label(line, _labelStyle);
                if (GUILayout.Button("확인")) _awayLines = null;
            }

            if (_state.Breached)
            {
                GUILayout.Space(8);
                GUILayout.Label("!! 벙커가 뚫렸습니다 !!", _labelStyle);
                if (GUILayout.Button("새 벙커로 이주 (재시작)", GUILayout.Height(44)))
                {
                    _state = BunkerState.NewGame(_state.RngState);
                    SaveSystem.Save(in _state, _routines);
                }
            }

            GUILayout.EndArea();
        }

        void DrawRoutineEditor(string title, SimCommandType[] slots)
        {
            GUILayout.Label(title, _labelStyle);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < slots.Length; i++)
            {
                if (GUILayout.Button(CommandName(slots[i]), GUILayout.Height(36)))
                {
                    slots[i] = NextCommand(slots[i]);
                }
            }
            GUILayout.EndHorizontal();
        }

        static SimCommandType NextCommand(SimCommandType current)
        {
            int next = ((int)current + 1) % (Enum.GetValues(typeof(SimCommandType)).Length);
            if (next == 0) next = 1; // None 건너뜀
            return (SimCommandType)next;
        }

        static string CommandName(SimCommandType cmd)
        {
            switch (cmd)
            {
                case SimCommandType.Scavenge: return "수집";
                case SimCommandType.Repair: return "수리";
                case SimCommandType.Craft: return "제작";
                case SimCommandType.Fire: return "사격";
                case SimCommandType.Rest: return "휴식";
                default: return "-";
            }
        }
    }
}
