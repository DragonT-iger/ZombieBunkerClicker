using System;
using UnityEngine;
using ZBD.Sim;
using ZBD.View;
using ZBD.View.UI;

namespace ZBD.Core
{
    /// <summary>
    /// 게임 진입점. 씬 설정 없이 Play 시 자동 생성된다.
    /// 온라인: 1초마다 Simulator.Tick / 시작 시: 오프라인 catch-up.
    /// </summary>
    public sealed class GameLoop : MonoBehaviour
    {
        const float TickSeconds = 1f;
        const int TapScrapGain = 2;

        BunkerState _state;
        RoutineConfig _routines;
        DayNightController _dayNight;
        BunkerView _bunkerView;
        ZombieHorde _horde;
        GameHud _hud;
        float _accumulator;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            var go = new GameObject("ZBD.GameLoop");
            go.AddComponent<GameLoop>();
            DontDestroyOnLoad(go);
        }

        void Awake()
        {
            var awayLines = LoadOrStartNewGame();

            var cam = Camera.main;
            if (cam != null)
            {
                // 하단 40%는 UI 패널이 가리므로, 게임 장면이 상단에 오도록 카메라를 내림
                cam.transform.position = new Vector3(0f, -1.2f, -10f);
            }

            _dayNight = gameObject.AddComponent<DayNightController>();
            if (cam != null) _dayNight.Initialize(cam);

            _bunkerView = BunkerView.Create();
            _horde = ZombieHorde.Create();

            _hud = GameHud.Create(new HudCallbacks
            {
                OnTapCollect = () => { _state.Scrap += TapScrapGain; _hud.Refresh(in _state); },
                OnCycleDaySlot = i =>
                {
                    _routines.DaySlots[i] = GameHud.NextCommand(_routines.DaySlots[i]);
                },
                OnCycleNightSlot = i =>
                {
                    _routines.NightSlots[i] = GameHud.NextCommand(_routines.NightSlots[i]);
                },
                OnRestart = Restart,
            }, _routines);
            _hud.BindRoutines(_routines);
            _hud.RefreshRoutine();
            _hud.Refresh(in _state);

            if (awayLines != null) _hud.ShowAwayReport(awayLines);
        }

        System.Collections.Generic.IReadOnlyList<string> LoadOrStartNewGame()
        {
            SaveData save = SaveSystem.Load();
            if (save == null)
            {
                _state = BunkerState.NewGame((uint)Environment.TickCount);
                _routines = RoutineConfig.Default();
                return null;
            }

            _state = save.State;
            _routines = SaveSystem.ToRoutine(save);

            long elapsed = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - save.SavedUnixTime;
            if (elapsed <= 0) return null;

            var report = new AwayReport();
            _state = Simulator.Run(_state, _routines, elapsed, report);
            return report.BuildLines(Math.Min(elapsed, SimBalance.OfflineCapSeconds));
        }

        void Restart()
        {
            _state = BunkerState.NewGame(_state.RngState);
            SaveSystem.Save(in _state, _routines);
            _hud.Refresh(in _state);
        }

        void Update()
        {
            if (!_state.Breached)
            {
                _accumulator += Time.deltaTime;
                bool ticked = false;
                while (_accumulator >= TickSeconds)
                {
                    _accumulator -= TickSeconds;
                    _state = Simulator.Tick(_state, _routines, SimMode.Online, NullSimLogger.Instance);
                    ticked = true;
                }
                if (ticked) _hud.Refresh(in _state);
            }

            _dayNight.UpdateBlend(Simulator.DayNightBlend(in _state), Time.deltaTime);

            Color ambient = _dayNight.Ambient;
            _bunkerView.UpdateVisuals(in _state, ambient, _dayNight.CurrentBlend);
            _horde.Sync(_state.Zombies);
            _horde.Animate(Time.deltaTime, ambient);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) SaveSystem.Save(in _state, _routines);
        }

        void OnApplicationQuit()
        {
            SaveSystem.Save(in _state, _routines);
        }
    }
}
