using System;
using UnityEngine;
using ZBD.Sim;
using ZBD.View;
using ZBD.View.UI;

namespace ZBD.Core
{
    /// <summary>
    /// 게임 진입점. 씬 설정 없이 Play 시 자동 생성된다.
    /// 온라인: 0.1초마다 Simulator.Tick / 시작 시: 오프라인 catch-up.
    /// </summary>
    public sealed class GameLoop : MonoBehaviour
    {
        const float TickSeconds = 1f / SimBalance.TicksPerSecond;
        static readonly int[] SpeedSteps = { 1, 2, 3, 5 };

        BunkerState _state;
        RoutineConfig _routines;
        DayNightController _dayNight;
        BunkerView _bunkerView;
        ZombieHorde _horde;
        GameHud _hud;
        float _accumulator;
        int _speed = 1;

        /// <summary>온라인 틱에서 발생한 전투 이벤트를 뷰 연출로 전달하기 위한 수집기.</summary>
        sealed class OnlineEvents : ISimLogger
        {
            public int FiredCount;
            public int AttackDamage;
            public int WallDamage;
            public int FailedSlot = -1;
            public void Log(in SimEvent e)
            {
                switch (e.Type)
                {
                    case SimEventType.BunkerFired: FiredCount++; AttackDamage += e.Value; break;
                    case SimEventType.WallDamaged: WallDamage += e.Value; break;
                    case SimEventType.MacroFailed: FailedSlot = e.Value; break;
                }
            }
            public void Reset() { FiredCount = 0; AttackDamage = 0; WallDamage = 0; FailedSlot = -1; }
        }

        readonly OnlineEvents _events = new OnlineEvents();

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
                // 하단 40%는 UI 패널이 가리므로, 벙커(0,0)가 보이는 영역의 중앙에 오도록 카메라를 내림
                cam.transform.position = new Vector3(0f, -2f, -10f);
            }

            _dayNight = gameObject.AddComponent<DayNightController>();
            if (cam != null) _dayNight.Initialize(cam);

            _bunkerView = BunkerView.Create();
            _horde = ZombieHorde.Create();

            _hud = GameHud.Create(new HudCallbacks
            {
                OnTapCollect = () =>
                {
                    if (_state.Breached) return;
                    _state.Scrap += _state.TapGain;
                    _hud.Refresh(in _state);
                },
                OnUpgrade = kind =>
                {
                    if (Upgrades.TryBuy(ref _state, kind)) _hud.Refresh(in _state);
                },
                OnSetSlot = (i, block) =>
                {
                    _routines.Slots[i] = block;
                },
                OnResizeSlots = delta =>
                {
                    int next = _routines.Slots.Length + delta;
                    if (next < 1 || next > _state.SlotCapacity) return;
                    _routines.Resize(next);
                    _hud.RebuildSlots();
                    _hud.Refresh(in _state);
                },
                OnToggleSpeed = () =>
                {
                    int i = System.Array.IndexOf(SpeedSteps, _speed);
                    _speed = SpeedSteps[(i + 1) % SpeedSteps.Length];
                    _hud.SetSpeedLabel(_speed);
                },
                OnRestart = Restart,
            }, _routines);
            _hud.SetSpeedLabel(_speed);
            _hud.RefreshSlots();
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
                _accumulator += Time.deltaTime * _speed;
                bool ticked = false;
                _events.Reset();
                while (_accumulator >= TickSeconds)
                {
                    _accumulator -= TickSeconds;
                    _state = Simulator.Tick(_state, _routines, SimMode.Online, _events);
                    ticked = true;
                }
                if (ticked)
                {
                    _hud.Refresh(in _state);
                    if (_events.FailedSlot >= 0) _hud.ShowSlotFailure(_events.FailedSlot);
                    if (_events.FiredCount > 0) _horde.ShowAttack(_events.AttackDamage);
                    if (_events.WallDamage > 0) _bunkerView.ShowDamage(_events.WallDamage);
                }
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
