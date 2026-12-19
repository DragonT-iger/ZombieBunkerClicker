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
        float _prevTickFrac; // 지난 프레임의 다음 틱 진행률 — 뷰 렌더 보간용
        int _speed = 1;

        /// <summary>온라인 틱에서 발생한 전투 이벤트를 뷰 연출로 전달하기 위한 수집기.</summary>
        sealed class OnlineEvents : ISimLogger
        {
            public readonly System.Collections.Generic.List<SimEvent> BunkerHits
                = new System.Collections.Generic.List<SimEvent>();
            public readonly System.Collections.Generic.List<SimEvent> WallHits
                = new System.Collections.Generic.List<SimEvent>();
            public int AmmoDelivered;
            public bool MacroExecuted;
            public int FailedSlot = -1;
            public void Log(in SimEvent e)
            {
                switch (e.Type)
                {
                    case SimEventType.BunkerFired: BunkerHits.Add(e); break;
                    case SimEventType.WallDamaged: WallHits.Add(e); break;
                    case SimEventType.AmmoDelivered: AmmoDelivered += e.Value; break;
                    case SimEventType.MacroExecuted: MacroExecuted = true; break;
                    case SimEventType.MacroFailed: FailedSlot = e.Value; break;
                }
            }
            public void Reset()
            {
                BunkerHits.Clear();
                WallHits.Clear();
                AmmoDelivered = 0;
                MacroExecuted = false;
                FailedSlot = -1;
            }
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
            var report = LoadOrStartNewGame();

            var cam = Camera.main;
            if (cam != null)
            {
                // 세로 화면에서 보스까지 보이도록 상단 자원과 하단 탭 사이에 벙커를 배치한다.
                cam.orthographicSize = 6.4f;
                cam.transform.position = new Vector3(0f, -cam.orthographicSize * 0.31f, -10f);
            }

            _dayNight = gameObject.AddComponent<DayNightController>();
            if (cam != null) _dayNight.Initialize(cam);

            _bunkerView = BunkerView.Create();
            _horde = ZombieHorde.Create();
            _bunkerView.MainShot += _horde.ShowBullet;
            _sound = SoundManager.Create();

            _hud = GameHud.Create(new HudCallbacks
            {
                OnTapCollect = TapCollect,
                OnUpgrade = kind =>
                {
                    if (!_state.SessionActive || !Upgrades.TryBuy(ref _state, kind)) return;
                    _sound.PlayBuy();
                    _hud.Refresh(in _state);
                },
                OnSetSlot = (i, block) =>
                {
                    if (block == SimCommandType.Tap || block == SimCommandType.BuyXp || (Simulator.TryUpgradeOf(block, out var kind)
                        && Upgrades.IsUnlocked(in _state, kind))) _routines.Slots[i] = block;
                },
                OnSelectPreset = index =>
                {
                    if (!_routines.SelectPreset(index)) return;
                    _state.SlotCursor = 0;
                    _hud.RebuildSlots();
                    _hud.RefreshSlots();
                    _hud.Refresh(in _state);
                    SaveSystem.Save(in _state, _routines);
                },
                OnResizeSlots = delta =>
                {
                    int next = _routines.Slots.Length + delta;
                    if (next < 1 || next > _state.SlotCapacity) return;
                    _routines.Resize(next);
                    _hud.RebuildSlots();
                    _hud.RefreshSlots();
                    _hud.Refresh(in _state);
                },
                OnToggleSpeed = () =>
                {
                    int i = System.Array.IndexOf(SpeedSteps, _speed);
                    _speed = SpeedSteps[(i + 1) % SpeedSteps.Length];
                    _hud.SetSpeedLabel(_speed);
                },
                OnStartSession = () =>
                {
                    if (_state.SessionActive) return;
                    _events.Reset();
                    _state = Simulator.StartSession(_state, _events);
                    _accumulator = 0f;
                    SaveSystem.Save(in _state, _routines);
                    _hud.Refresh(in _state);
                },
                OnBuyXp = () =>
                {
                    if (!Upgrades.BuyXp(ref _state)) return;
                    _sound.PlayBuy();
                    _hud.Refresh(in _state);
                },
                OnBuyStartLevel = () =>
                {
                    if (!Upgrades.BuyStartLevel(ref _state)) return;
                    _sound.PlayBuy();
                    SaveSystem.Save(in _state, _routines);
                    _hud.Refresh(in _state);
                    _hud.ShowAssembly(_state.PermanentBunkerLevel);
                },
                OnClaimPass = index =>
                {
                    if (!_state.TryClaimPass(index)) return;
                    SaveSystem.Save(in _state, _routines);
                    _sound.PlayBuy();
                    _hud.Refresh(in _state);
                },
                OnBuyPermanentUpgrade = BuyPermanentUpgrade,
                OnBuyAutoExecutionSpeed = BuyAutoExecutionSpeed,
                OnBuyOffline = BuyOffline,
                OnReturnToLobby = () =>
                {
                    if (!_state.SessionActive) return;
                    _state = Simulator.RetireSession(_state, _events);
                    ReturnToLobby();
                },
                OnSimulateHour = SimulateAutomationHour,
                OnCheatScrap = AddCheatScrap,
                OnCheatRedCoins = AddCheatRedCoins,
                OnResetSave = ResetSave,
            }, _routines);
            _hud.SetSpeedLabel(_speed);
            _hud.RefreshSlots();
            _hud.Refresh(in _state);

            if (report != null) _hud.ShowAwayReport(report);
        }

        AwayReport LoadOrStartNewGame()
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
            if (_state.Breached)
            {
                ReturnToLobby();
                return null;
            }

            long elapsed = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - save.SavedUnixTime;
            return SimulateAway(elapsed, false);
        }

        AwayReport SimulateAway(long seconds, bool fastForward)
        {
            if (seconds <= 0 || !_state.SessionActive || _state.Breached) return null;
            var report = new AwayReport(in _state, seconds, fastForward);
            _state = Simulator.Run(_state, _routines, seconds, report);
            report.Finish(in _state);
            _accumulator = _prevTickFrac = 0f;
            _events.Reset();
            SaveSystem.Save(in _state, _routines);
            _hud?.Refresh(in _state);
            return report;
        }

        void TapCollect(Vector2 point)
        {
            if (!_state.SessionActive) return;
            var gain = Simulator.Collect(ref _state);
            _hud.Refresh(in _state);
            _hud.ShowCollection(point, gain, gain > _state.TapGain);
        }

        void ReturnToLobby()
        {
            _state = Simulator.ReturnToLobby(_state);
            _events.Reset();
            _accumulator = 0f;
            SaveSystem.Save(in _state, _routines);
            _hud?.Refresh(in _state);
        }

        void SimulateAutomationHour()
        {
            var report = SimulateAway(SimBalance.AutomationShopSimulationSeconds, true);
            if (report != null) _hud.ShowAwayReport(report);
        }

        void BuyOffline(OfflineUpgrade kind)
        {
            if (!Upgrades.TryBuyOffline(ref _state, kind)) return;
            _sound.PlayBuy();
            SaveSystem.Save(in _state, _routines);
            _hud.Refresh(in _state);
        }

        void BuyAutoExecutionSpeed()
        {
            if (_state.SessionActive || !Upgrades.TryBuyAutoExecutionWithRedCoins(ref _state)) return;
            _sound.PlayBuy();
            SaveSystem.Save(in _state, _routines);
            _hud.Refresh(in _state);
        }

        void BuyPermanentUpgrade(UpgradeKind kind)
        {
            if (_state.SessionActive || !Upgrades.TryBuyPermanentWithGold(ref _state, kind)) return;
            _sound.PlayBuy();
            SaveSystem.Save(in _state, _routines);
            _hud.Refresh(in _state);
        }

        void AddCheatScrap()
        {
            _state.Scrap += SimBalance.DeveloperCheatScrapAmount;
            SaveSystem.Save(in _state, _routines);
            _hud.Refresh(in _state);
        }

        void AddCheatRedCoins()
        {
            _state.RedCoins = (int)Math.Min(int.MaxValue,
                (long)_state.RedCoins + SimBalance.DeveloperCheatRedCoinAmount);
            SaveSystem.Save(in _state, _routines);
            _hud.Refresh(in _state);
        }

        /// <summary>설정의 "저장 초기화" — 세이브를 지우고 완전히 새 게임으로 되돌린다.</summary>
        void ResetSave()
        {
            SaveSystem.Delete();
            _state = BunkerState.NewGame((uint)Environment.TickCount);
            _routines.ResetPresets();
            _accumulator = 0f;
            _events.Reset();
            SaveSystem.Save(in _state, _routines);
            _hud.RebuildSlots();
            _hud.Refresh(in _state);
        }

        void Update()
        {
            if (_pauseTime.HasValue || _hud.ShowingReport) return;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null &&
                keyboard[UnityEngine.InputSystem.Key.Insert].wasPressedThisFrame)
                _hud.ToggleCheatPanel();

#if UNITY_EDITOR
            // 에디터 전용: 탭 대신 Space 키로도 수동 수집
            if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame) TapCollect(Vector2.zero);
#endif
            // 실시간(deltaTime)은 틱 누적기에만 들어가고, 뷰를 포함한 모든 진행은
            // 처리한 틱 수 × 틱 길이로만 흐른다 — 시뮬과 뷰가 다른 시계를 쓰지 않는다.
            // 세션이 아니어도(로비·종료 패널) 뷰 틱은 소비해 잔여 연출(사망 페이드·팝업)을 정리한다.
            bool wasActive = _state.SessionActive;
            _accumulator += Time.deltaTime * (wasActive ? _speed : 1);
            int viewTicks = 0;
            bool ticked = false;
            if (wasActive) _events.Reset();
            while (_accumulator >= TickSeconds)
            {
                _accumulator -= TickSeconds;
                viewTicks++;
                if (!_state.SessionActive) continue; // 시뮬 정지 — 남은 시간은 뷰 틱으로만
                Simulator.TickInPlace(ref _state, _routines, SimMode.Online, _events);
                ticked = true;
            }
            if (ticked && _state.Breached)
            {
                _sound.PlayBreach();
                ReturnToLobby();
            }
            else if (ticked)
            {
                if (_events.MacroExecuted) _hud.OnMacroExecuted();
                _hud.Refresh(in _state);
                if (_events.FailedSlot >= 0) _hud.ShowSlotFailure(_events.FailedSlot);
                if (_events.BunkerHits.Count > 0)
                {
                    for (int i = 0; i < _events.BunkerHits.Count; i++)
                    {
                        SimEvent hit = _events.BunkerHits[i];
                        _horde.ShowBunkerHit(hit.Value, hit.Amount, hit.Source, _bunkerView);
                    }
                    _sound.PlayFire();
                }
                if (_events.WallHits.Count > 0)
                {
                    for (int i = 0; i < _events.WallHits.Count; i++)
                    {
                        SimEvent hit = _events.WallHits[i];
                        _horde.ShowWallHit(hit.Value, hit.Amount);
                    }
                    _sound.PlayWallHit();
                }
                if (_events.AmmoDelivered > 0)
                {
                    _bunkerView.ShowAmmoDelivery(_events.AmmoDelivered);
                    _sound.PlayDelivery();
                }
            }

            // 렌더 보간: 뷰 시간 = (처리한 틱 + 다음 틱 진행률) × 틱 길이.
            // 진행률은 틱 누적기에서 읽으므로 여전히 시계는 틱 스케줄러 하나다 —
            // 틱 사이 구간이 부드럽게 채워질 뿐, 뷰가 시뮬보다 1틱 이상 앞설 수 없다.
            // (누적기를 외부에서 0으로 리셋하는 경로는 음수 dt가 되므로 0으로 클램프)
            float tickFrac = _accumulator / TickSeconds;
            float viewDt = Mathf.Max(0f, (viewTicks + tickFrac - _prevTickFrac) * TickSeconds);
            _prevTickFrac = tickFrac;
            _dayNight.UpdateBlend(Simulator.ThemeBlend(in _state, tickFrac));

            Color ambient = _dayNight.Ambient;
            _bunkerView.UpdateVisuals(in _state, ambient, _dayNight.CurrentBlend, viewDt, Time.unscaledDeltaTime);
            _horde.Sync(in _state);
            _horde.Animate(viewDt, ambient);
        }

        DateTimeOffset? _pauseTime;

        void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                if (_pauseTime.HasValue) return;
                _pauseTime = DateTimeOffset.UtcNow;
                SaveSystem.Save(in _state, _routines);
                return;
            }
            if (!_pauseTime.HasValue) return;
            long seconds = (long)(DateTimeOffset.UtcNow - _pauseTime.Value).TotalSeconds;
            _pauseTime = null;
            var report = SimulateAway(seconds, false);
            if (report != null) _hud.ShowAwayReport(report);
        }

        void OnApplicationQuit()
        {
            if (_pauseTime.HasValue) return;
            SaveSystem.Save(in _state, _routines);
        }
    }
}
