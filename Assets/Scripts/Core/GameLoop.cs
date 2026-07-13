using System;
using UnityEngine;
using ZBD.Sim;
using ZBD.View;
using ZBD.View.UI;

namespace ZBD.Core
{
    /// <summary>
    /// 게임 진입점. 씬 설정 없이 Play 시 자동 생성된다.
    /// 세션 중 0.1초마다 Simulator.Tick / 시작 시 진행 중 세션만 오프라인 catch-up.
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
        SoundManager _sound;
        GameHud _hud;
        float _accumulator;
        int _speed = 1;

        /// <summary>온라인 틱에서 발생한 전투 이벤트를 뷰 연출로 전달하기 위한 수집기.</summary>
        sealed class OnlineEvents : ISimLogger
        {
            /// <summary>이번 프레임의 발사별 데미지 — 팝업을 발사마다 따로 띄우기 위해 합치지 않는다.</summary>
            public readonly System.Collections.Generic.List<int> AttackDamages
                = new System.Collections.Generic.List<int>();
            public int WallDamage;
            public int AmmoDelivered;
            public int FailedSlot = -1;
            public void Log(in SimEvent e)
            {
                switch (e.Type)
                {
                    case SimEventType.BunkerFired: AttackDamages.Add(e.Value); break;
                    case SimEventType.WallDamaged: WallDamage += e.Value; break;
                    case SimEventType.AmmoDelivered: AmmoDelivered += e.Value; break;
                    case SimEventType.MacroFailed: FailedSlot = e.Value; break;
                }
            }
            public void Reset() { AttackDamages.Clear(); WallDamage = 0; AmmoDelivered = 0; FailedSlot = -1; }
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
            _sound = SoundManager.Create();

            _hud = GameHud.Create(new HudCallbacks
            {
                OnTapCollect = TapCollect,
                OnUpgrade = kind =>
                {
                    if (!Upgrades.TryBuy(ref _state, kind)) return;
                    _sound.PlayBuy();
                    _hud.Refresh(in _state);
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
                OnStartSession = theme =>
                {
                    _events.Reset();
                    _state = Simulator.StartSession(_state, theme, _events);
                    _accumulator = 0f;
                    SaveSystem.Save(in _state, _routines);
                    _hud.Refresh(in _state);
                },
                OnReturnToLobby = ReturnToLobby,
                OnResetSave = ResetSave,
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
            if (elapsed <= 0 || !_state.SessionActive) return null;

            var report = new AwayReport();
            _state = Simulator.Run(_state, _routines, elapsed, report);
            if (_state.Breached)
            {
                SaveSystem.Save(in _state, _routines);
                return null;
            }
            return report.BuildLines(Math.Min(elapsed, SimBalance.OfflineCapSeconds));
        }

        void TapCollect()
        {
            if (!_state.SessionActive) return;
            _state.Scrap += _state.TapGain;
            _hud.Refresh(in _state);
        }

        void ReturnToLobby()
        {
            _state = Simulator.ReturnToLobby(_state);
            _accumulator = 0f;
            SaveSystem.Save(in _state, _routines);
            _hud.Refresh(in _state);
        }

        /// <summary>설정의 "저장 초기화" — 세이브를 지우고 완전히 새 게임으로 되돌린다.</summary>
        void ResetSave()
        {
            SaveSystem.Delete();
            _state = BunkerState.NewGame((uint)Environment.TickCount);
            _routines.Slots = RoutineConfig.Default().Slots;
            _accumulator = 0f;
            _events.Reset();
            SaveSystem.Save(in _state, _routines);
            _hud.RebuildSlots();
            _hud.Refresh(in _state);
        }

        void Update()
        {
#if UNITY_EDITOR
            // 에디터 전용: 탭 대신 Space 키로도 수동 수집
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame) TapCollect();
#endif
            if (_state.SessionActive)
            {
                _accumulator += Time.deltaTime * _speed;
                bool ticked = false;
                _events.Reset();
                while (_accumulator >= TickSeconds && _state.SessionActive)
                {
                    _accumulator -= TickSeconds;
                    _state = Simulator.Tick(_state, _routines, SimMode.Online, _events);
                    ticked = true;
                }
                if (ticked)
                {
                    _hud.Refresh(in _state);
                    if (_events.FailedSlot >= 0) _hud.ShowSlotFailure(_events.FailedSlot);
                    if (_events.AttackDamages.Count > 0)
                    {
                        _horde.ShowAttack(_events.AttackDamages);
                        _sound.PlayFire();
                    }
                    if (_events.WallDamage > 0)
                    {
                        _bunkerView.ShowDamage(_events.WallDamage);
                        _sound.PlayWallHit();
                    }
                    if (_events.AmmoDelivered > 0)
                    {
                        _bunkerView.ShowAmmoDelivery(_events.AmmoDelivered);
                        _sound.PlayDelivery();
                    }
                }
                if (!_state.SessionActive)
                {
                    _accumulator = 0f;
                    if (_state.Breached) _sound.PlayBreach();
                    SaveSystem.Save(in _state, _routines);
                }
            }

            _dayNight.UpdateBlend(Simulator.ThemeBlend(in _state), Time.deltaTime);

            Color ambient = _dayNight.Ambient;
            _bunkerView.UpdateVisuals(in _state, ambient, _dayNight.CurrentBlend);
            _horde.Sync(_state.Zombies,
                _state.SessionActive && Simulator.IsBossWave(_state.Wave));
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
