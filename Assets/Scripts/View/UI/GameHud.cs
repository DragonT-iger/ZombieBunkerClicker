using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ZBD.Sim;

namespace ZBD.View.UI
{
    /// <summary>HUD가 GameLoop에 요구하는 조작들.</summary>
    public sealed class HudCallbacks
    {
        public Action OnTapCollect;
        public Action<UpgradeKind> OnUpgrade;
        public Action<int, SimCommandType> OnSetSlot; // 매크로 슬롯에 블록 배치/되돌리기
        public Action<int> OnResizeSlots;             // 사용 슬롯 수 증감 (+1/-1)
        public Action OnToggleSpeed;
        public Action OnRestart;
    }

    /// <summary>
    /// 게임 HUD (UGUI, 런타임 조립).
    /// 레이아웃: 최하층 투명 탭 캐처(수동 수집) / 좌상단 자원 / 우상단 날짜·배속
    ///          / 중단 상태 스트립(벽 HP) / 하단 탭 패널 — [업그레이드] [프로그래밍].
    /// 업그레이드 그리드는 세로 스크롤(휠 지원)이며 두 탭이 하나를 공유한다.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        const float UpgradePanelHeight = 0.40f; // 업그레이드 탭일 때 하단 패널 높이
        const float ProgramPanelHeight = 0.62f; // 프로그래밍 탭: 업그레이드 UI + 프로그래밍 영역
        const float StatusStripHeight = 0.055f;
        const float TabBarHeight = 0.048f;      // 화면 기준 고정 — 패널이 커져도 탭 바는 그대로
        const int SlotsPerRow = 4;              // 슬롯이 늘어나면 이 개수 단위로 줄바꿈

        // 업그레이드 그리드 (스크롤 content 내부, 픽셀 단위 — 기준 해상도 1080x1920)
        const float UpgradeRowHeight = 230f;
        const float UpgradeCellPad = 10f;

        HudCallbacks _callbacks;
        RoutineConfig _routines;

        Text _scrapText;
        Text _ammoText;
        Text _dayText;
        Text _speedText;
        Text _zombieText;
        RectTransform _wallBarFill;
        Text _wallText;
        RectTransform _phaseBarFill;

        readonly Dictionary<UpgradeKind, Text> _upgradeLabels = new Dictionary<UpgradeKind, Text>();

        // 탭
        RectTransform _bottomPanel;
        RectTransform _statusStrip;
        RectTransform _tabBar;
        RectTransform _upgradeTab;
        RectTransform _programTab;
        Image _upgradeTabButton;
        Image _programTabButton;

        // 업그레이드 그리드(스크롤 뷰) — 하나를 두 탭이 공유, 탭 전환 시 부모만 바뀐다
        RectTransform _upgradeGrid;
        RectTransform _programUpgradeHost;

        // 프로그래밍 탭 (슬롯 UI는 사용/보유 슬롯 수에 맞춰 동적 조립)
        RectTransform _slotArea;
        Text _slotCountText;
        Text[] _slotLabels;
        Image[] _slotButtons;
        int _slotCapacity; // 보유(언락된) 슬롯 수 — 상태에서 동기화

        RectTransform _awayPanel;
        Text _awayText;
        RectTransform _breachPanel;

        public static GameHud Create(HudCallbacks callbacks, RoutineConfig routines)
        {
            var canvas = UiFactory.CreateCanvas("GameHud");
            var hud = canvas.gameObject.AddComponent<GameHud>();
            hud._callbacks = callbacks;
            hud._routines = routines;
            hud.Build(canvas.transform);
            return hud;
        }

        void Build(Transform root)
        {
            BuildTapCatcher(root); // 최하층 — 나머지 UI가 전부 위에 얹힌다
            BuildTopBar(root);
            BuildStatusStrip(root);
            BuildBottomPanel(root);
            BuildOverlays(root);
            SelectTab(program: false);
        }

        // ---- 최하층: 화면 아무 데나 탭 = 수동 수집 (클리커) ----

        void BuildTapCatcher(Transform root)
        {
            var rt = UiFactory.Panel(root, "TapCatcher", Vector2.zero, Vector2.one, Color.clear);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.clear; // 그리지 않지만 레이캐스트는 받는다
            var button = rt.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => _callbacks.OnTapCollect());
        }

        // ---- 상단: 좌측 자원(비상호작용) / 우측 날짜·배속 ----

        void BuildTopBar(Transform root)
        {
            var top = UiFactory.Panel(root, "TopBar",
                new Vector2(0f, 0.90f), new Vector2(1f, 1f), Color.clear);

            _scrapText = StatLabel(top, "Scrap", 0);
            _ammoText = StatLabel(top, "Ammo", 1);

            _dayText = UiFactory.Label(top, "Day", "Day 1 낮", 40,
                TextAnchor.UpperRight, UiFactory.TextMain,
                new Vector2(0.5f, 0.55f), new Vector2(1f, 1f),
                new Vector2(0f, 0f), new Vector2(-28f, -18f));

            UiFactory.TextButton(top, "Speed", "x1", 36,
                UiFactory.PanelDark, () => _callbacks.OnToggleSpeed(),
                new Vector2(0.80f, 0.05f), new Vector2(0.97f, 0.50f), out _speedText);
        }

        static Text StatLabel(Transform parent, string name, int row)
        {
            float top = 1f - row * 0.33f;
            return UiFactory.Label(parent, name, "", 36,
                TextAnchor.UpperLeft, UiFactory.TextMain,
                new Vector2(0f, top - 0.33f), new Vector2(0.5f, top),
                new Vector2(28f, 0f), new Vector2(0f, -12f));
        }

        // ---- 중단: 벽 HP / 좀비 / 시간대 진행 스트립 ----

        void BuildStatusStrip(Transform root)
        {
            var strip = _statusStrip = UiFactory.Panel(root, "StatusStrip",
                new Vector2(0f, UpgradePanelHeight),
                new Vector2(1f, UpgradePanelHeight + StatusStripHeight),
                UiFactory.PanelDark);

            _wallBarFill = UiFactory.Bar(strip, "WallBar", UiFactory.HpGreen,
                new Vector2(0.03f, 0.18f), new Vector2(0.55f, 0.55f));
            _wallText = UiFactory.Label(strip, "WallText", "벽 100/100", 30,
                TextAnchor.UpperLeft, UiFactory.TextMain,
                new Vector2(0.03f, 0.55f), new Vector2(0.55f, 1f));

            _zombieText = UiFactory.Label(strip, "Zombies", "", 34,
                TextAnchor.MiddleRight, UiFactory.Danger,
                new Vector2(0.58f, 0.1f), new Vector2(0.97f, 0.9f));

            _phaseBarFill = UiFactory.Bar(strip, "PhaseBar", UiFactory.Accent,
                new Vector2(0f, 0f), new Vector2(1f, 0.07f));
        }

        // ---- 하단: 탭 패널 ----

        void BuildBottomPanel(Transform root)
        {
            var panel = _bottomPanel = UiFactory.Panel(root, "BottomPanel",
                new Vector2(0f, 0f), new Vector2(1f, UpgradePanelHeight), UiFactory.PanelMid);

            // 탭 바 (앵커는 SelectTab이 패널 높이에 맞춰 갱신)
            _tabBar = UiFactory.Panel(panel, "TabBar",
                new Vector2(0f, 0.88f), new Vector2(1f, 1f), UiFactory.PanelDark);
            var upgradeBtn = UiFactory.TextButton(_tabBar, "TabUpgrade", "업그레이드", 36,
                UiFactory.AccentDim, () => SelectTab(program: false),
                new Vector2(0f, 0f), new Vector2(0.5f, 1f), out _);
            var programBtn = UiFactory.TextButton(_tabBar, "TabProgram", "프로그래밍", 36,
                UiFactory.PanelDark, () => SelectTab(program: true),
                new Vector2(0.5f, 0f), new Vector2(1f, 1f), out _);
            _upgradeTabButton = upgradeBtn.GetComponent<Image>();
            _programTabButton = programBtn.GetComponent<Image>();

            BuildUpgradeTab(panel);
            BuildProgramTab(panel);
        }

        void SelectTab(bool program)
        {
            // 프로그래밍 탭은 패널을 키워 업그레이드 UI + 프로그래밍 영역을 함께 담는다
            float panelH = program ? ProgramPanelHeight : UpgradePanelHeight;
            _bottomPanel.anchorMax = new Vector2(1f, panelH);
            _statusStrip.anchorMin = new Vector2(0f, panelH);
            _statusStrip.anchorMax = new Vector2(1f, panelH + StatusStripHeight);

            // 탭 바는 화면 기준 높이 고정 — 패널이 커진 만큼 콘텐츠 영역이 넓어진다
            float contentTop = 1f - TabBarHeight / panelH;
            _tabBar.anchorMin = new Vector2(0f, contentTop);
            _upgradeTab.anchorMax = new Vector2(1f, contentTop);
            _programTab.anchorMax = new Vector2(1f, contentTop);

            // 업그레이드 그리드는 하나를 두 탭이 공유 — 선택된 탭 쪽으로 옮겨 단다
            _upgradeGrid.SetParent(program ? (Transform)_programUpgradeHost : _upgradeTab, false);

            _upgradeTab.gameObject.SetActive(!program);
            _programTab.gameObject.SetActive(program);
            _upgradeTabButton.color = program ? UiFactory.PanelDark : UiFactory.AccentDim;
            _programTabButton.color = program ? UiFactory.AccentDim : UiFactory.PanelDark;
        }

        // 스크롤 content 내부 픽셀 셀 (2열, 위에서부터 행 단위)
        static Vector2 CellOffsetMin(int row) =>
            new Vector2(0f, -(row + 1) * UpgradeRowHeight + UpgradeCellPad);
        static Vector2 CellOffsetMax(int row) =>
            new Vector2(0f, -row * UpgradeRowHeight - UpgradeCellPad);
        static Vector2 CellAnchorX(int col) =>
            new Vector2(0.04f + col * 0.48f, 0.48f + col * 0.48f);

        void BuildUpgradeTab(Transform panel)
        {
            _upgradeTab = UiFactory.Panel(panel, "UpgradeTab",
                new Vector2(0f, 0f), new Vector2(1f, 0.88f), Color.clear);

            // 업그레이드 그리드 — 세로 스크롤(휠), 프로그래밍 탭에서도 그대로 재사용된다
            _upgradeGrid = UiFactory.Panel(_upgradeTab, "UpgradeGrid",
                Vector2.zero, Vector2.one, Color.clear);

            const int rows = 6;
            var content = UiFactory.ScrollView(_upgradeGrid, "Scroll",
                new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.98f),
                rows * UpgradeRowHeight);

            UpgradeButton(content, UpgradeKind.Attack, 0, 0);
            UpgradeButton(content, UpgradeKind.AttackSpeed, 1, 0);
            UpgradeButton(content, UpgradeKind.Crit, 0, 1);
            UpgradeButton(content, UpgradeKind.CritDamage, 1, 1);
            UpgradeButton(content, UpgradeKind.Wall, 0, 2);
            UpgradeButton(content, UpgradeKind.Armor, 1, 2);
            UpgradeButton(content, UpgradeKind.Regen, 0, 3);
            UpgradeButton(content, UpgradeKind.Tick, 1, 3);
            UpgradeButton(content, UpgradeKind.ScrapGain, 0, 4);
            UpgradeButton(content, UpgradeKind.AmmoGather, 1, 4);
            UpgradeButton(content, UpgradeKind.AmmoCap, 0, 5);
        }

        void UpgradeButton(Transform parent, UpgradeKind kind, int col, int row)
        {
            var ax = CellAnchorX(col);
            var button = UiFactory.TextButton(parent, $"Upgrade_{kind}", "", 32,
                UiFactory.PanelDark, () => _callbacks.OnUpgrade(kind),
                new Vector2(ax.x, 1f), new Vector2(ax.y, 1f), out Text label,
                CellOffsetMin(row), CellOffsetMax(row));
            _upgradeLabels[kind] = label;
            MakeDraggable(button.gameObject, BlockOf(kind));
        }

        /// <summary>버튼을 매크로 슬롯으로 끌어올 수 있게 한다 — 버튼 자체가 블록이다.</summary>
        void MakeDraggable(GameObject go, SimCommandType block)
        {
            var drag = go.AddComponent<BlockDragSource>();
            drag.Block = block;
            drag.GhostLabel = CommandName(block);
        }

        static SimCommandType BlockOf(UpgradeKind kind)
        {
            switch (kind)
            {
                case UpgradeKind.Attack: return SimCommandType.BuyAttack;
                case UpgradeKind.Wall: return SimCommandType.BuyWall;
                case UpgradeKind.Tick: return SimCommandType.BuyTick;
                case UpgradeKind.AttackSpeed: return SimCommandType.BuyAttackSpeed;
                case UpgradeKind.Crit: return SimCommandType.BuyCrit;
                case UpgradeKind.CritDamage: return SimCommandType.BuyCritDamage;
                case UpgradeKind.AmmoGather: return SimCommandType.BuyAmmo;
                case UpgradeKind.ScrapGain: return SimCommandType.BuyScrap;
                case UpgradeKind.AmmoCap: return SimCommandType.BuyAmmoCap;
                case UpgradeKind.Armor: return SimCommandType.BuyArmor;
                case UpgradeKind.Regen: return SimCommandType.BuyRegen;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        void BuildProgramTab(Transform panel)
        {
            _programTab = UiFactory.Panel(panel, "ProgramTab",
                new Vector2(0f, 0f), new Vector2(1f, 0.88f), Color.clear);

            // 상단: 업그레이드 그리드가 들어올 자리 (SelectTab이 옮겨 단다)
            // 별도 팔레트 없음 — 그리드의 버튼들이 곧 드래그 소스다
            _programUpgradeHost = UiFactory.Panel(_programTab, "UpgradeHost",
                new Vector2(0f, 0.42f), new Vector2(1f, 1f), Color.clear);

            // 컨트롤 바: 좌측 짧은 힌트 / 우측 [-] n/보유 [+] (보유량 밖은 잠금 — 추후 언락)
            var controlBar = UiFactory.Panel(_programTab, "SlotControlBar",
                new Vector2(0f, 0.335f), new Vector2(1f, 0.415f), UiFactory.PanelDark);
            UiFactory.Label(controlBar, "Hint",
                "버튼을 끌어 배치 (슬롯 탭 = 수동수집)", 24,
                TextAnchor.MiddleLeft, UiFactory.TextDim,
                new Vector2(0.04f, 0f), new Vector2(0.62f, 1f));
            UiFactory.TextButton(controlBar, "SlotMinus", "-", 36, UiFactory.PanelMid,
                () => _callbacks.OnResizeSlots(-1),
                new Vector2(0.66f, 0.1f), new Vector2(0.75f, 0.9f), out _);
            _slotCountText = UiFactory.Label(controlBar, "SlotCount", "", 26,
                TextAnchor.MiddleCenter, UiFactory.TextMain,
                new Vector2(0.75f, 0f), new Vector2(0.87f, 1f));
            UiFactory.TextButton(controlBar, "SlotPlus", "+", 36, UiFactory.PanelMid,
                () => _callbacks.OnResizeSlots(+1),
                new Vector2(0.87f, 0.1f), new Vector2(0.96f, 0.9f), out _);

            // 매크로 슬롯 영역 — 사용/보유 수에 맞춰 동적으로 조립한다
            _slotArea = UiFactory.Panel(_programTab, "SlotArea",
                new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.33f), Color.clear);
            _slotCapacity = _routines.Slots.Length;
            RebuildSlots();
        }

        /// <summary>
        /// 슬롯 UI를 사용/보유 수에 맞춰 조립한다 (SlotsPerRow 단위 줄바꿈).
        /// 셀 3단계: 사용 중(블록) / 미사용(+로 확장 가능) / 잠금(보유량 밖 — 추후 언락, 한 줄 미리보기).
        /// 사용 수·보유량이 바뀌면 다시 호출하면 된다.
        /// </summary>
        public void RebuildSlots()
        {
            for (int i = _slotArea.childCount - 1; i >= 0; i--)
            {
                Destroy(_slotArea.GetChild(i).gameObject);
            }

            int active = _routines.Slots.Length;
            int capacity = Mathf.Max(_slotCapacity, active);
            int display = (capacity / SlotsPerRow + 1) * SlotsPerRow; // 잠금 미리보기 한 줄 포함
            _slotCountText.text = $"{active}/{capacity}";
            _slotLabels = new Text[active];
            _slotButtons = new Image[active];

            int rows = display / SlotsPerRow;
            float rowH = 1f / rows;
            float slotW = 1f / SlotsPerRow;
            for (int i = 0; i < display; i++)
            {
                int col = i % SlotsPerRow;
                float top = 1f - i / SlotsPerRow * rowH;
                var min = new Vector2(col * slotW + 0.008f, top - rowH + 0.03f);
                var max = new Vector2((col + 1) * slotW - 0.008f, top - 0.03f);

                if (i < active)
                {
                    BuildActiveSlot(i, min, max);
                    if (i < active - 1 && col < SlotsPerRow - 1)
                    {
                        UiFactory.Label(_slotArea, $"Arrow_{i}", ">", 28,
                            TextAnchor.MiddleCenter, UiFactory.TextDim,
                            new Vector2(max.x - 0.01f, top - rowH),
                            new Vector2(max.x + 0.026f, top));
                    }
                }
                else
                {
                    bool locked = i >= capacity;
                    var cell = UiFactory.Panel(_slotArea, locked ? $"Locked_{i}" : $"Idle_{i}",
                        min, max, new Color(0f, 0f, 0f, locked ? 0.55f : 0.25f));
                    UiFactory.Label(cell, "Label", locked ? "잠금" : "미사용", 26,
                        TextAnchor.MiddleCenter, UiFactory.TextDim, Vector2.zero, Vector2.one);
                }
            }
        }

        void BuildActiveSlot(int index, Vector2 min, Vector2 max)
        {
            var button = UiFactory.TextButton(_slotArea, $"Slot_{index}",
                CommandName(_routines.Slots[index]), 30, UiFactory.PanelDark,
                () => { _callbacks.OnSetSlot(index, SimCommandType.Tap); RefreshSlots(); },
                min, max, out _slotLabels[index]);
            _slotButtons[index] = button.GetComponent<Image>();

            var drop = button.gameObject.AddComponent<BlockDropSlot>();
            drop.Index = index;
            drop.OnDropBlock = (slot, block) =>
            {
                _callbacks.OnSetSlot(slot, block);
                RefreshSlots();
            };
        }

        // ---- 오버레이: 부재중 리포트 / 함락 ----

        void BuildOverlays(Transform root)
        {
            _awayPanel = UiFactory.Panel(root, "AwayReport",
                new Vector2(0.08f, 0.50f), new Vector2(0.92f, 0.82f), UiFactory.PanelDark);
            UiFactory.Label(_awayPanel, "Title", "— 부재중 리포트 —", 40,
                TextAnchor.UpperCenter, UiFactory.Accent,
                new Vector2(0f, 0.8f), Vector2.one);
            _awayText = UiFactory.Label(_awayPanel, "Body", "", 34,
                TextAnchor.UpperCenter, UiFactory.TextMain,
                new Vector2(0.05f, 0.25f), new Vector2(0.95f, 0.78f));
            UiFactory.TextButton(_awayPanel, "Ok", "확인", 36, UiFactory.AccentDim,
                () => _awayPanel.gameObject.SetActive(false),
                new Vector2(0.3f, 0.04f), new Vector2(0.7f, 0.2f), out _);
            _awayPanel.gameObject.SetActive(false);

            _breachPanel = UiFactory.Panel(root, "Breach",
                new Vector2(0.08f, 0.50f), new Vector2(0.92f, 0.80f), UiFactory.PanelDark);
            UiFactory.Label(_breachPanel, "Title", "!! 벙커가 뚫렸습니다 !!", 46,
                TextAnchor.UpperCenter, UiFactory.Danger,
                new Vector2(0f, 0.66f), Vector2.one, null, new Vector2(0f, -24f));
            UiFactory.TextButton(_breachPanel, "Restart", "새 벙커로 이주 (재시작)", 38,
                UiFactory.Danger, () => _callbacks.OnRestart(),
                new Vector2(0.15f, 0.1f), new Vector2(0.85f, 0.42f), out _);
            _breachPanel.gameObject.SetActive(false);
        }

        // ---- 갱신 ----

        public void Refresh(in BunkerState s)
        {
            _scrapText.text = $"고철  {s.Scrap}";
            _ammoText.text = $"탄약  {s.Ammo}/{s.MaxAmmo}";

            bool isDay = s.Phase == Phase.Day;
            _dayText.text = $"Day {s.Day}  {(isDay ? "낮" : "밤")}";

            _wallText.text = $"벽  {s.WallHp}/{s.MaxWallHp}";
            float hp01 = (float)s.WallHp / s.MaxWallHp;
            UiFactory.SetBarFill(_wallBarFill, hp01);
            _wallBarFill.GetComponent<Image>().color =
                hp01 > 0.35f ? UiFactory.HpGreen : UiFactory.Danger;

            _zombieText.text = s.Zombies > 0 ? $"좀비 {s.Zombies}" : "";

            int phaseLength = isDay ? SimBalance.DayTicks : SimBalance.NightTicks;
            UiFactory.SetBarFill(_phaseBarFill, (float)s.TickInPhase / phaseLength);

            RefreshUpgrade(in s, UpgradeKind.Attack,
                $"공격 데미지  Lv{s.AttackLevel}\n{s.AttackPower}/발");
            RefreshUpgrade(in s, UpgradeKind.Wall,
                $"벙커 체력  Lv{s.WallLevel}\n최대 {s.MaxWallHp}");
            RefreshUpgrade(in s, UpgradeKind.Armor,
                $"방어력  Lv{s.ArmorLevel}\n받는 피해 -{s.Armor}");
            RefreshUpgrade(in s, UpgradeKind.Regen,
                $"체력 재생  Lv{s.RegenLevel}\n{TicksToSeconds(SimBalance.WallRegenInterval)}초마다 +{s.WallRegen}");
            RefreshUpgrade(in s, UpgradeKind.Tick,
                $"자동 실행 틱  Lv{s.TickLevel}\n{TicksToSeconds(s.AutoInterval)}초마다 실행");
            RefreshUpgrade(in s, UpgradeKind.AttackSpeed,
                $"공격 속도  Lv{s.AttackSpeedLevel}\n{TicksToSeconds(s.AttackInterval)}초마다 발사");
            RefreshUpgrade(in s, UpgradeKind.Crit,
                $"치명타 확률  Lv{s.CritLevel}\n{s.CritChance}%");
            RefreshUpgrade(in s, UpgradeKind.CritDamage,
                $"치명타 데미지  Lv{s.CritDamageLevel}\nx{s.CritDamagePercent / 100f:0.##}");
            RefreshUpgrade(in s, UpgradeKind.AmmoGather,
                $"탄약 수집  Lv{s.AmmoLevel}\n{TicksToSeconds(SimBalance.AmmoGatherInterval)}초마다 +{s.AmmoPerGather}");
            RefreshUpgrade(in s, UpgradeKind.ScrapGain,
                $"고철 수집  Lv{s.ScrapLevel}\n탭당 +{s.TapGain}");
            RefreshUpgrade(in s, UpgradeKind.AmmoCap,
                $"탄약 최대치  Lv{s.AmmoCapLevel}\n최대 {s.MaxAmmo}");

            // 보유 슬롯 수가 바뀌면(언락 등) 슬롯 그리드 재조립
            if (s.SlotCapacity != _slotCapacity)
            {
                _slotCapacity = s.SlotCapacity;
                RebuildSlots();
            }

            // 다음에 실행될 블록 하이라이트
            for (int i = 0; i < _slotButtons.Length; i++)
            {
                bool isNext = i == s.SlotCursor % _slotButtons.Length;
                _slotButtons[i].color = isNext ? UiFactory.AccentDim : UiFactory.PanelDark;
            }

            _breachPanel.gameObject.SetActive(s.Breached);
        }

        /// <summary>틱 수를 초 표시 문자열로 (예: 20틱 → "2", 2틱 → "0.2").</summary>
        static string TicksToSeconds(int ticks) =>
            (ticks / (float)SimBalance.TicksPerSecond).ToString("0.#");

        void RefreshUpgrade(in BunkerState s, UpgradeKind kind, string statLine)
        {
            var label = _upgradeLabels[kind];
            if (Upgrades.IsMaxed(in s, kind))
            {
                label.text = statLine + "\nMAX";
                label.color = UiFactory.TextDim;
                return;
            }

            int cost = Upgrades.Cost(in s, kind);
            label.text = statLine + $"\n비용 {cost} 고철";
            label.color = s.Scrap >= cost ? UiFactory.TextMain : UiFactory.TextDim;
        }

        public void RefreshSlots()
        {
            for (int i = 0; i < _slotLabels.Length; i++)
            {
                _slotLabels[i].text = CommandName(_routines.Slots[i]);
            }
        }

        public void SetSpeedLabel(int speed)
        {
            _speedText.text = $"x{speed}";
        }

        public void ShowAwayReport(IReadOnlyList<string> lines)
        {
            _awayText.text = string.Join("\n", lines);
            _awayPanel.gameObject.SetActive(true);
        }

        public static string CommandName(SimCommandType cmd)
        {
            switch (cmd)
            {
                case SimCommandType.BuyAttack: return "공격UP";
                case SimCommandType.BuyWall: return "체력UP";
                case SimCommandType.BuyTick: return "틱UP";
                case SimCommandType.BuyAttackSpeed: return "공속UP";
                case SimCommandType.BuyCrit: return "치확UP";
                case SimCommandType.BuyCritDamage: return "치뎀UP";
                case SimCommandType.BuyAmmo: return "탄약UP";
                case SimCommandType.BuyScrap: return "고철UP";
                case SimCommandType.BuyAmmoCap: return "탄창UP";
                case SimCommandType.BuyArmor: return "방어UP";
                case SimCommandType.BuyRegen: return "재생UP";
                default: return "수동수집"; // Tap — 기본 블록
            }
        }
    }
}
