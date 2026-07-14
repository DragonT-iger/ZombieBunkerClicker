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
        public Action<SessionTheme> OnStartSession;
        public Action<UpgradeKind> OnBuyPermanentUpgrade;
        public Action OnBuyAutoExecutionSpeed;
        public Action OnSimulateHour;
        public Action OnCheatScrap;
        public Action OnCheatRedCoins;
        public Action OnReturnToLobby;
        public Action OnResetSave; // 설정 > 저장 초기화
    }

    /// <summary>
    /// 게임 HUD (UGUI, 런타임 조립).
    /// 레이아웃: 최하층 투명 탭 캐처(수동 수집) / 좌상단 자원 / 우상단 웨이브·배속
    ///          / 중단 상태 스트립(벽 HP) / 하단 탭 패널 — [업그레이드] [프로그래밍] [상점] [환생].
    /// 상점 탭은 골드/레드코인 서브탭, 프로그래밍 탭은 슬롯 리스트와 블록 선택 팝업을 보여준다.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        const float BottomPanelHeight = 0.40f; // 모든 하단 탭이 공유하는 패널 높이
        const float StatusStripHeight = 0.055f;
        const int SlotColumns = 3;              // 매크로 슬롯은 3열 스크롤 (블록이 짧아 한눈에 많이 보이게)

        // 업그레이드 그리드 (스크롤 content 내부, 픽셀 단위 — 기준 해상도 1080x1920)
        const float UpgradeRowHeight = 230f;
        const float SlotRowHeight = 170f;
        const float BlockPickerRowHeight = 170f;
        const float SlotFailureSeconds = 0.45f;
        const float UpgradeCellPad = 10f;

        HudCallbacks _callbacks;
        RoutineConfig _routines;

        Text _scrapText;
        Text _ammoText;
        Text _coinText;
        Text _dayText;
        Text _speedText;
        Text _zombieText;
        RectTransform _wallBarFill;
        Text _wallText;
        RectTransform _phaseBarFill;

        readonly Dictionary<UpgradeKind, Text> _upgradeLabels = new Dictionary<UpgradeKind, Text>();
        readonly Dictionary<UpgradeKind, Text> _goldUpgradeLabels = new Dictionary<UpgradeKind, Text>();

        // 탭
        RectTransform _upgradeTab;
        RectTransform _programTab;
        RectTransform _shopTab;
        RectTransform _goldShopTab;
        RectTransform _redCoinShopTab;
        RectTransform _rebirthTab;
        Image _upgradeTabButton;
        Image _programTabButton;
        Image _shopTabButton;
        Image _rebirthTabButton;
        Image _goldShopButton;
        Image _redCoinShopButton;
        Button _autoSpeedButton;
        Text _autoSpeedButtonText;
        Button _simulateHourButton;
        Text _simulateHourButtonText;

        enum BottomTab { Upgrade, Program, Shop, Rebirth }
        enum ShopTab { Gold, RedCoin }

        // 업그레이드 탭 상세 그리드
        RectTransform _upgradeGrid;

        // 프로그래밍 탭 (슬롯 UI는 사용/보유 슬롯 수에 맞춰 동적 조립)
        RectTransform _slotArea;
        Text _slotCountText;
        Text[] _slotLabels;
        Image[] _slotButtons;
        Text[] _failCountLabels;  // 슬롯별 실패 횟수 배지 (성공은 표시 안 함)
        int[] _failCounts;        // 재시작 전까지 슬롯별 실패 누적
        int _slotCapacity; // 보유(언락된) 슬롯 수 — 상태에서 동기화
        int _failedSlot = -1;
        float _failedSlotUntil;
        BunkerState _lastState;

        RectTransform _awayPanel;
        Text _awayText;
        RectTransform _lobbyPanel;
        RectTransform _breachPanel;
        Text _breachTitle;
        Text _breachBody;
        RectTransform _settingsPanel;
        RectTransform _cheatPanel;
        Text _soundToggleText;
        Text _resetButtonText;
        bool _resetArmed; // 저장 초기화 2단계 확인
        RectTransform _blockPickerPanel;
        Text _blockPickerTitle;
        int _blockPickerSlot = -1;

        static readonly SimCommandType[] BlockPickerCommands =
        {
            SimCommandType.Tap,
            SimCommandType.BuyAttack,
            SimCommandType.BuyAttackSpeed,
            SimCommandType.BuyCrit,
            SimCommandType.BuyCritDamage,
            SimCommandType.BuyWall,
            SimCommandType.BuyArmor,
            SimCommandType.BuyRegen,
            SimCommandType.BuyScrap,
            SimCommandType.BuyAmmo,
            SimCommandType.BuyAmmoCap,
        };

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
            SelectTab(BottomTab.Upgrade);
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

        // ---- 상단: 좌측 자원(비상호작용) / 우측 웨이브·배속 ----

        void BuildTopBar(Transform root)
        {
            var top = UiFactory.Panel(root, "TopBar",
                new Vector2(0f, 0.90f), new Vector2(1f, 1f), Color.clear);

            _scrapText = StatLabel(top, "Scrap", 0);
            _ammoText = StatLabel(top, "Ammo", 1);
            _coinText = StatLabel(top, "Coin", 2);

            _dayText = UiFactory.Label(top, "Session", "로비", 40,
                TextAnchor.UpperRight, UiFactory.TextMain,
                new Vector2(0.5f, 0.55f), new Vector2(1f, 1f),
                new Vector2(0f, 0f), new Vector2(-28f, -18f));

            UiFactory.TextButton(top, "Speed", "x1", 36,
                UiFactory.PanelDark, () => _callbacks.OnToggleSpeed(),
                new Vector2(0.80f, 0.05f), new Vector2(0.97f, 0.50f), out _speedText);

            UiFactory.TextButton(top, "Settings", "설정", 32,
                UiFactory.PanelDark, OpenSettings,
                new Vector2(0.60f, 0.05f), new Vector2(0.78f, 0.50f), out _);
        }

        static Text StatLabel(Transform parent, string name, int row)
        {
            float top = 1f - row * 0.33f;
            return UiFactory.Label(parent, name, "", 36,
                TextAnchor.UpperLeft, UiFactory.TextMain,
                new Vector2(0f, top - 0.33f), new Vector2(0.5f, top),
                new Vector2(28f, 0f), new Vector2(0f, -12f));
        }

        // ---- 중단: 벽 HP / 좀비 / 웨이브 진행 스트립 ----

        void BuildStatusStrip(Transform root)
        {
            var strip = UiFactory.Panel(root, "StatusStrip",
                new Vector2(0f, BottomPanelHeight),
                new Vector2(1f, BottomPanelHeight + StatusStripHeight),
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
            var panel = UiFactory.Panel(root, "BottomPanel",
                new Vector2(0f, 0f), new Vector2(1f, BottomPanelHeight), UiFactory.PanelMid);

            // 모든 메인 탭이 같은 높이의 탭 바와 콘텐츠 영역을 공유한다.
            var tabBar = UiFactory.Panel(panel, "TabBar",
                new Vector2(0f, 0.88f), new Vector2(1f, 1f), UiFactory.PanelDark);
            var upgradeBtn = UiFactory.TextButton(tabBar, "TabUpgrade", "업그레이드", 31,
                UiFactory.AccentDim, () => SelectTab(BottomTab.Upgrade),
                new Vector2(0f, 0f), new Vector2(0.25f, 1f), out _);
            var programBtn = UiFactory.TextButton(tabBar, "TabProgram", "프로그래밍", 31,
                UiFactory.PanelDark, () => SelectTab(BottomTab.Program),
                new Vector2(0.25f, 0f), new Vector2(0.50f, 1f), out _);
            var shopBtn = UiFactory.TextButton(tabBar, "TabShop", "상점", 31,
                UiFactory.PanelDark, () => SelectTab(BottomTab.Shop),
                new Vector2(0.50f, 0f), new Vector2(0.75f, 1f), out _);
            var rebirthBtn = UiFactory.TextButton(tabBar, "TabRebirth", "환생", 31,
                UiFactory.PanelDark, () => SelectTab(BottomTab.Rebirth),
                new Vector2(0.75f, 0f), new Vector2(1f, 1f), out _);
            _upgradeTabButton = upgradeBtn.GetComponent<Image>();
            _programTabButton = programBtn.GetComponent<Image>();
            _shopTabButton = shopBtn.GetComponent<Image>();
            _rebirthTabButton = rebirthBtn.GetComponent<Image>();

            BuildUpgradeTab(panel);
            BuildProgramTab(panel);
            BuildShopTab(panel);
            BuildRebirthTab(panel);
        }

        void SelectTab(BottomTab tab)
        {
            _upgradeTab.gameObject.SetActive(tab == BottomTab.Upgrade);
            _programTab.gameObject.SetActive(tab == BottomTab.Program);
            _shopTab.gameObject.SetActive(tab == BottomTab.Shop);
            _rebirthTab.gameObject.SetActive(tab == BottomTab.Rebirth);
            _upgradeTabButton.color = tab == BottomTab.Upgrade ? UiFactory.AccentDim : UiFactory.PanelDark;
            _programTabButton.color = tab == BottomTab.Program ? UiFactory.AccentDim : UiFactory.PanelDark;
            _shopTabButton.color = tab == BottomTab.Shop ? UiFactory.AccentDim : UiFactory.PanelDark;
            _rebirthTabButton.color = tab == BottomTab.Rebirth ? UiFactory.AccentDim : UiFactory.PanelDark;
        }

        // 스크롤 content 내부 픽셀 셀 (2열, 위에서부터 행 단위)
        static Vector2 CellOffsetMin(int row) =>
            new Vector2(0f, -(row + 1) * UpgradeRowHeight + UpgradeCellPad);
        static Vector2 CellOffsetMax(int row) =>
            new Vector2(0f, -row * UpgradeRowHeight - UpgradeCellPad);
        /// <summary>그리드 셀의 가로 앵커 (min.x, max.x). 좌우 여백 0.04, 셀 간격 0.04.</summary>
        static Vector2 CellAnchorX(int col, int columns = 2)
        {
            float width = (0.92f - (columns - 1) * 0.04f) / columns;
            float x = 0.04f + col * (width + 0.04f);
            return new Vector2(x, x + width);
        }

        void BuildUpgradeTab(Transform panel)
        {
            _upgradeTab = UiFactory.Panel(panel, "UpgradeTab",
                new Vector2(0f, 0f), new Vector2(1f, 0.88f), Color.clear);

            // 업그레이드 그리드 — 세로 스크롤(휠), 상세 정보 표시
            _upgradeGrid = UiFactory.Panel(_upgradeTab, "UpgradeGrid",
                Vector2.zero, Vector2.one, Color.clear);

            const int rows = 5;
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
            UpgradeButton(content, UpgradeKind.ScrapGain, 1, 3);
            UpgradeButton(content, UpgradeKind.AmmoGather, 0, 4);
            UpgradeButton(content, UpgradeKind.AmmoCap, 1, 4);
        }

        void UpgradeButton(Transform parent, UpgradeKind kind, int col, int row)
        {
            var ax = CellAnchorX(col);
            var button = UiFactory.TextButton(parent, $"Upgrade_{kind}", "", 32,
                UiFactory.PanelDark, () => _callbacks.OnUpgrade(kind),
                new Vector2(ax.x, 1f), new Vector2(ax.y, 1f), out Text label,
                CellOffsetMin(row), CellOffsetMax(row));
            button.onClick.RemoveAllListeners();
            button.gameObject.AddComponent<HoldRepeatButton>()
                .Initialize(() => _callbacks.OnUpgrade(kind));
            _upgradeLabels[kind] = label;
        }

        void BuildProgramTab(Transform panel)
        {
            _programTab = UiFactory.Panel(panel, "ProgramTab",
                new Vector2(0f, 0f), new Vector2(1f, 0.88f), Color.clear);

            // 컨트롤 바: 좌측 짧은 힌트 / 우측 [-] n/보유 [+]
            var controlBar = UiFactory.Panel(_programTab, "SlotControlBar",
                new Vector2(0f, 0.84f), new Vector2(1f, 0.96f), UiFactory.PanelDark);
            UiFactory.Label(controlBar, "Hint",
                "슬롯 탭 = 블록 선택", 28,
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

            // 매크로 슬롯 영역 — 활성 슬롯만 표시하는 3열 스크롤 (SlotColumns)
            _slotArea = UiFactory.ScrollView(_programTab, "SlotArea",
                new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.80f), SlotRowHeight);
            _slotCapacity = _routines.Slots.Length;
            RebuildSlots();
        }

        void BuildShopTab(Transform panel)
        {
            _shopTab = UiFactory.Panel(panel, "ShopTab",
                new Vector2(0f, 0f), new Vector2(1f, 0.88f), Color.clear);

            var shopTabBar = UiFactory.Panel(_shopTab, "ShopTabBar",
                new Vector2(0f, 0.86f), new Vector2(1f, 1f), UiFactory.PanelDark);
            var goldButton = UiFactory.TextButton(shopTabBar, "GoldShop", "골드 상점", 32,
                UiFactory.AccentDim, () => SelectShopTab(ShopTab.Gold),
                new Vector2(0f, 0f), new Vector2(0.5f, 1f), out _);
            var redCoinButton = UiFactory.TextButton(shopTabBar, "RedCoinShop", "레드코인 상점", 32,
                UiFactory.PanelDark, () => SelectShopTab(ShopTab.RedCoin),
                new Vector2(0.5f, 0f), new Vector2(1f, 1f), out _);
            _goldShopButton = goldButton.GetComponent<Image>();
            _redCoinShopButton = redCoinButton.GetComponent<Image>();

            BuildGoldShopTab(_shopTab);
            BuildRedCoinShopTab(_shopTab);
            SelectShopTab(ShopTab.Gold);
        }

        void SelectShopTab(ShopTab tab)
        {
            _goldShopTab.gameObject.SetActive(tab == ShopTab.Gold);
            _redCoinShopTab.gameObject.SetActive(tab == ShopTab.RedCoin);
            _goldShopButton.color = tab == ShopTab.Gold ? UiFactory.AccentDim : UiFactory.PanelDark;
            _redCoinShopButton.color = tab == ShopTab.RedCoin ? UiFactory.AccentDim : UiFactory.PanelDark;
        }

        void BuildGoldShopTab(Transform panel)
        {
            _goldShopTab = UiFactory.Panel(panel, "GoldShopTab",
                new Vector2(0f, 0f), new Vector2(1f, 0.86f), Color.clear);

            UiFactory.Label(_goldShopTab, "Title", "골드 상점 · 영구 기본 강화", 40,
                TextAnchor.UpperCenter, UiFactory.Accent,
                new Vector2(0.05f, 0.84f), new Vector2(0.95f, 0.98f));

            const int rows = 5;
            var content = UiFactory.ScrollView(_goldShopTab, "Scroll",
                new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.84f),
                rows * UpgradeRowHeight);

            GoldUpgradeButton(content, UpgradeKind.Attack, 0, 0);
            GoldUpgradeButton(content, UpgradeKind.AttackSpeed, 1, 0);
            GoldUpgradeButton(content, UpgradeKind.Crit, 0, 1);
            GoldUpgradeButton(content, UpgradeKind.CritDamage, 1, 1);
            GoldUpgradeButton(content, UpgradeKind.Wall, 0, 2);
            GoldUpgradeButton(content, UpgradeKind.Armor, 1, 2);
            GoldUpgradeButton(content, UpgradeKind.Regen, 0, 3);
            GoldUpgradeButton(content, UpgradeKind.ScrapGain, 1, 3);
            GoldUpgradeButton(content, UpgradeKind.AmmoGather, 0, 4);
            GoldUpgradeButton(content, UpgradeKind.AmmoCap, 1, 4);
        }

        void GoldUpgradeButton(Transform parent, UpgradeKind kind, int col, int row)
        {
            var ax = CellAnchorX(col);
            UiFactory.TextButton(parent, $"GoldUpgrade_{kind}", "", 30,
                UiFactory.PanelDark, () => _callbacks.OnBuyPermanentUpgrade(kind),
                new Vector2(ax.x, 1f), new Vector2(ax.y, 1f), out Text label,
                CellOffsetMin(row), CellOffsetMax(row));
            _goldUpgradeLabels[kind] = label;
        }

        void BuildRedCoinShopTab(Transform panel)
        {
            _redCoinShopTab = UiFactory.Panel(panel, "RedCoinShopTab",
                new Vector2(0f, 0f), new Vector2(1f, 0.86f), Color.clear);

            UiFactory.Label(_redCoinShopTab, "Title", "자동화 영구 강화", 44,
                TextAnchor.UpperCenter, UiFactory.Accent,
                new Vector2(0.05f, 0.82f), new Vector2(0.95f, 0.96f));
            UiFactory.Label(_redCoinShopTab, "Guide",
                "레드코인 업그레이드는 사망해도 유지됩니다.", 30,
                TextAnchor.UpperCenter, UiFactory.TextDim,
                new Vector2(0.06f, 0.68f), new Vector2(0.94f, 0.82f));
            _autoSpeedButton = UiFactory.TextButton(_redCoinShopTab, "AutoExecutionSpeed",
                "", 34, UiFactory.AccentDim,
                () => _callbacks.OnBuyAutoExecutionSpeed(),
                new Vector2(0.12f, 0.39f), new Vector2(0.88f, 0.66f),
                out _autoSpeedButtonText);
            _simulateHourButton = UiFactory.TextButton(_redCoinShopTab, "SimulateHour",
                "1시간 시뮬레이션", 38, UiFactory.AccentDim,
                () => _callbacks.OnSimulateHour(),
                new Vector2(0.18f, 0.08f), new Vector2(0.82f, 0.32f),
                out _simulateHourButtonText);
        }

        void BuildRebirthTab(Transform panel)
        {
            _rebirthTab = UiFactory.Panel(panel, "RebirthTab",
                new Vector2(0f, 0f), new Vector2(1f, 0.88f), Color.clear);

            UiFactory.Label(_rebirthTab, "Title", "환생", 48,
                TextAnchor.UpperCenter, UiFactory.Accent,
                new Vector2(0.05f, 0.72f), new Vector2(0.95f, 0.92f));
            UiFactory.Label(_rebirthTab, "Guide",
                "환생 시스템 준비 중\n환생 보상과 초기화 범위는 추후 구현됩니다.", 32,
                TextAnchor.UpperCenter, UiFactory.TextDim,
                new Vector2(0.08f, 0.38f), new Vector2(0.92f, 0.70f));
        }

        /// <summary>
        /// 슬롯 UI를 활성 슬롯 수에 맞춰 조립한다.
        /// 사용 중인 슬롯만 3열(SlotColumns) 스크롤로 표시한다.
        /// </summary>
        public void RebuildSlots()
        {
            for (int i = _slotArea.childCount - 1; i >= 0; i--)
            {
                Destroy(_slotArea.GetChild(i).gameObject);
            }

            int active = _routines.Slots.Length;
            int capacity = Mathf.Max(_slotCapacity, active);
            _slotCountText.text = $"{active}/{capacity}";
            _slotLabels = new Text[active];
            _slotButtons = new Image[active];
            _failCountLabels = new Text[active];
            _failCounts = new int[active];
            if (_failedSlot >= active) _failedSlot = -1;

            int rows = Mathf.Max(1, Mathf.CeilToInt(active / (float)SlotColumns));
            _slotArea.sizeDelta = new Vector2(0f, rows * SlotRowHeight);

            for (int i = 0; i < active; i++)
            {
                int col = i % SlotColumns;
                int row = i / SlotColumns;
                var ax = CellAnchorX(col, SlotColumns);
                var min = new Vector2(0f, -(row + 1) * SlotRowHeight + UpgradeCellPad);
                var max = new Vector2(0f, -row * SlotRowHeight - UpgradeCellPad);
                BuildActiveSlot(i, new Vector2(ax.x, 1f), new Vector2(ax.y, 1f), min, max);
            }
        }

        void BuildActiveSlot(int index, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            var button = UiFactory.TextButton(_slotArea, $"Slot_{index}",
                CommandName(_routines.Slots[index]), 34, UiFactory.PanelDark,
                () => OpenBlockPicker(index),
                anchorMin, anchorMax, out _slotLabels[index], offsetMin, offsetMax);
            _slotButtons[index] = button.GetComponent<Image>();

            // 실패 횟수 배지 (하단) — 실패가 있을 때만 보인다
            _failCountLabels[index] = UiFactory.Label(button.transform, "FailCount", "", 22,
                TextAnchor.LowerCenter, UiFactory.Danger,
                new Vector2(0f, 0.02f), new Vector2(1f, 0.3f));
        }

        // ---- 오버레이: 로비 / 부재중 리포트 / 세션 종료 ----

        void BuildOverlays(Transform root)
        {
            _lobbyPanel = UiFactory.Panel(root, "Lobby",
                new Vector2(0.08f, 0.51f), new Vector2(0.92f, 0.83f), UiFactory.PanelDark);
            UiFactory.Label(_lobbyPanel, "Title", "전투 세션 준비", 46,
                TextAnchor.UpperCenter, UiFactory.Accent,
                new Vector2(0.05f, 0.76f), new Vector2(0.95f, 0.96f));
            UiFactory.Label(_lobbyPanel, "Guide", "테마는 세션이 끝날 때까지 고정됩니다", 29,
                TextAnchor.UpperCenter, UiFactory.TextDim,
                new Vector2(0.05f, 0.60f), new Vector2(0.95f, 0.76f));
            UiFactory.TextButton(_lobbyPanel, "StartDay", "낮 테마 시작", 36,
                UiFactory.AccentDim, () => _callbacks.OnStartSession(SessionTheme.Day),
                new Vector2(0.08f, 0.16f), new Vector2(0.47f, 0.52f), out _);
            UiFactory.TextButton(_lobbyPanel, "StartNight", "밤 테마 시작", 36,
                new Color(0.18f, 0.20f, 0.40f, 1f), () => _callbacks.OnStartSession(SessionTheme.Night),
                new Vector2(0.53f, 0.16f), new Vector2(0.92f, 0.52f), out _);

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
            _breachTitle = UiFactory.Label(_breachPanel, "Title", "벽 붕괴 — 세션 종료", 46,
                TextAnchor.UpperCenter, UiFactory.Danger,
                new Vector2(0f, 0.70f), Vector2.one, null, new Vector2(0f, -24f));
            _breachBody = UiFactory.Label(_breachPanel, "Body", "", 32,
                TextAnchor.MiddleCenter, UiFactory.TextMain,
                new Vector2(0.05f, 0.42f), new Vector2(0.95f, 0.68f));
            UiFactory.TextButton(_breachPanel, "Lobby", "로비로 돌아가기", 38,
                UiFactory.Danger, () => _callbacks.OnReturnToLobby(),
                new Vector2(0.15f, 0.08f), new Vector2(0.85f, 0.38f), out _);
            _breachPanel.gameObject.SetActive(false);

            BuildSettingsPanel(root);
            BuildBlockPicker(root);
            BuildCheatPanel(root);
        }

        // ---- 개발 치트 ----

        void BuildCheatPanel(Transform root)
        {
            _cheatPanel = UiFactory.Panel(root, "CheatPanel",
                new Vector2(0.14f, 0.36f), new Vector2(0.86f, 0.68f), UiFactory.PanelDark);

            UiFactory.Label(_cheatPanel, "Title", "개발 치트", 44,
                TextAnchor.UpperCenter, UiFactory.Accent,
                new Vector2(0f, 0.76f), Vector2.one);
            UiFactory.Label(_cheatPanel, "Guide", "Insert 키로 열기 / 닫기", 27,
                TextAnchor.UpperCenter, UiFactory.TextDim,
                new Vector2(0.05f, 0.62f), new Vector2(0.95f, 0.78f));

            UiFactory.TextButton(_cheatPanel, "AddScrap",
                $"고철 +{NumberFormat.Compact(SimBalance.DeveloperCheatScrapAmount)}", 38,
                UiFactory.AccentDim, () => _callbacks.OnCheatScrap(),
                new Vector2(0.10f, 0.45f), new Vector2(0.90f, 0.59f), out _);
            UiFactory.TextButton(_cheatPanel, "AddRedCoins",
                $"레드코인 +{NumberFormat.Compact(SimBalance.DeveloperCheatRedCoinAmount)}", 34,
                UiFactory.AccentDim, () => _callbacks.OnCheatRedCoins(),
                new Vector2(0.10f, 0.27f), new Vector2(0.90f, 0.41f), out _);
            UiFactory.TextButton(_cheatPanel, "Close", "닫기", 32,
                UiFactory.PanelMid, ToggleCheatPanel,
                new Vector2(0.30f, 0.07f), new Vector2(0.70f, 0.21f), out _);

            _cheatPanel.gameObject.SetActive(false);
        }

        public void ToggleCheatPanel()
        {
            _cheatPanel.gameObject.SetActive(!_cheatPanel.gameObject.activeSelf);
        }

        // ---- 설정: 사운드 토글 / 저장 초기화 ----

        void BuildSettingsPanel(Transform root)
        {
            _settingsPanel = UiFactory.Panel(root, "Settings",
                new Vector2(0.10f, 0.30f), new Vector2(0.90f, 0.74f), UiFactory.PanelDark);

            UiFactory.Label(_settingsPanel, "Title", "설정", 44,
                TextAnchor.UpperCenter, UiFactory.Accent,
                new Vector2(0f, 0.84f), Vector2.one);

            UiFactory.TextButton(_settingsPanel, "Sound", "", 34,
                UiFactory.PanelMid, ToggleSound,
                new Vector2(0.1f, 0.60f), new Vector2(0.9f, 0.78f), out _soundToggleText);

            UiFactory.TextButton(_settingsPanel, "Reset", "저장 초기화", 34,
                UiFactory.PanelMid, TapResetSave,
                new Vector2(0.1f, 0.36f), new Vector2(0.9f, 0.54f), out _resetButtonText);

            UiFactory.TextButton(_settingsPanel, "Close", "닫기", 34,
                UiFactory.AccentDim, CloseSettings,
                new Vector2(0.3f, 0.08f), new Vector2(0.7f, 0.26f), out _);

            _settingsPanel.gameObject.SetActive(false);
        }

        void OpenSettings()
        {
            _resetArmed = false;
            RefreshSettingsLabels();
            _settingsPanel.gameObject.SetActive(true);
        }

        void CloseSettings()
        {
            _settingsPanel.gameObject.SetActive(false);
        }

        void ToggleSound()
        {
            var sound = SoundManager.Instance;
            if (sound == null) return;
            sound.SetSoundOn(!sound.SoundOn);
            RefreshSettingsLabels();
        }

        /// <summary>저장 초기화는 실수 방지를 위해 두 번 눌러야 실행된다.</summary>
        void TapResetSave()
        {
            if (!_resetArmed)
            {
                _resetArmed = true;
                RefreshSettingsLabels();
                return;
            }

            _resetArmed = false;
            _callbacks.OnResetSave();
            CloseSettings();
        }

        void RefreshSettingsLabels()
        {
            var sound = SoundManager.Instance;
            _soundToggleText.text = sound != null && sound.SoundOn ? "사운드  켜짐" : "사운드  꺼짐";
            _resetButtonText.text = _resetArmed ? "정말 초기화할까요? 한 번 더" : "저장 초기화";
            _resetButtonText.color = _resetArmed ? UiFactory.Danger : UiFactory.TextMain;
        }

        void BuildBlockPicker(Transform root)
        {
            _blockPickerPanel = UiFactory.Panel(root, "BlockPicker",
                new Vector2(0.06f, 0.18f), new Vector2(0.94f, 0.82f), UiFactory.PanelDark);
            _blockPickerTitle = UiFactory.Label(_blockPickerPanel, "Title", "", 40,
                TextAnchor.MiddleLeft, UiFactory.Accent,
                new Vector2(0.05f, 0.88f), new Vector2(0.72f, 0.98f));
            UiFactory.TextButton(_blockPickerPanel, "Close", "닫기", 34, UiFactory.PanelMid,
                CloseBlockPicker, new Vector2(0.76f, 0.89f), new Vector2(0.95f, 0.98f), out _);

            int rows = Mathf.CeilToInt(BlockPickerCommands.Length / 2f);
            var content = UiFactory.ScrollView(_blockPickerPanel, "Blocks",
                new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.86f),
                rows * BlockPickerRowHeight);

            for (int i = 0; i < BlockPickerCommands.Length; i++)
            {
                SimCommandType cmd = BlockPickerCommands[i];
                int col = i % 2;
                int row = i / 2;
                var ax = CellAnchorX(col);
                var min = new Vector2(0f, -(row + 1) * BlockPickerRowHeight + UpgradeCellPad);
                var max = new Vector2(0f, -row * BlockPickerRowHeight - UpgradeCellPad);
                UiFactory.TextButton(content, $"Block_{cmd}", CommandName(cmd), 40,
                    UiFactory.PanelDark, () => PickBlock(cmd),
                    new Vector2(ax.x, 1f), new Vector2(ax.y, 1f), out _, min, max);
            }

            _blockPickerPanel.gameObject.SetActive(false);
        }

        void OpenBlockPicker(int slot)
        {
            _blockPickerSlot = slot;
            _blockPickerTitle.text = $"슬롯 {slot + 1} 블록 선택";
            _blockPickerPanel.gameObject.SetActive(true);
        }

        void CloseBlockPicker()
        {
            _blockPickerSlot = -1;
            _blockPickerPanel.gameObject.SetActive(false);
        }

        void PickBlock(SimCommandType cmd)
        {
            if (_blockPickerSlot < 0 || _blockPickerSlot >= _routines.Slots.Length) return;

            _callbacks.OnSetSlot(_blockPickerSlot, cmd);
            RefreshSlots();
            CloseBlockPicker();
        }

        // ---- 갱신 ----

        public void Refresh(in BunkerState s)
        {
            _scrapText.text = $"고철  {NumberFormat.Compact(s.Scrap)}";
            _ammoText.text = $"탄약  {s.Ammo}/{s.MaxAmmo}";
            _coinText.text = $"골드  {NumberFormat.Compact(s.Gold)}   레드코인  {NumberFormat.Compact(s.RedCoins)}";

            string theme = s.Theme == SessionTheme.Day ? "낮" : "밤";
            string boss = s.SessionActive && Simulator.IsBossWave(s.Wave) ? " 보스" : "";
            _dayText.text = s.SessionActive || s.Breached
                ? $"웨이브 {s.Wave}{boss}  {theme}"
                : "로비";

            _wallText.text = $"벽  {NumberFormat.Compact(s.WallHp)}/{NumberFormat.Compact(s.MaxWallHp)}";
            float hp01 = (float)BigNumber.Ratio(s.WallHp, s.MaxWallHp);
            UiFactory.SetBarFill(_wallBarFill, hp01);
            _wallBarFill.GetComponent<Image>().color =
                hp01 > 0.35f ? UiFactory.HpGreen : UiFactory.Danger;

            _zombieText.text = s.Zombies > 0 ? $"좀비 {s.Zombies}" : "";

            float waveProgress = s.WaveSize > 0
                ? 1f - (float)s.Zombies / s.WaveSize
                : 0f;
            UiFactory.SetBarFill(_phaseBarFill, waveProgress);

            RefreshUpgrade(in s, UpgradeKind.Attack,
                $"공격 데미지  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.Attack)}\n{NumberFormat.Compact(s.AttackPower)}/발");
            RefreshUpgrade(in s, UpgradeKind.Wall,
                $"벙커 체력  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.Wall)}\n최대 {NumberFormat.Compact(s.MaxWallHp)}");
            RefreshUpgrade(in s, UpgradeKind.Armor,
                $"방어력  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.Armor)}\n받는 피해 -{s.ArmorPercent}%");
            RefreshUpgrade(in s, UpgradeKind.Regen,
                $"체력 재생  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.Regen)}\n{TicksToSeconds(SimBalance.WallRegenInterval)}초마다 +{NumberFormat.Compact(s.WallRegen)}");
            RefreshUpgrade(in s, UpgradeKind.AttackSpeed,
                $"공격 속도  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.AttackSpeed)}\n초당 {s.AttackRate / 10f:0.#}발");
            RefreshUpgrade(in s, UpgradeKind.Crit,
                $"치명타 확률  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.Crit)}\n{s.CritChance}%");
            RefreshUpgrade(in s, UpgradeKind.CritDamage,
                $"치명타 데미지  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.CritDamage)}\nx{s.CritDamagePercent / 100f:0.##}");
            RefreshUpgrade(in s, UpgradeKind.AmmoGather,
                $"탄약 수집  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.AmmoGather)}\n{TicksToSeconds(SimBalance.AmmoGatherInterval)}초마다 +{s.AmmoPerGather}");
            RefreshUpgrade(in s, UpgradeKind.ScrapGain,
                $"고철 수집  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.ScrapGain)}\n탭당 +{NumberFormat.Compact(s.TapGain)}");
            RefreshUpgrade(in s, UpgradeKind.AmmoCap,
                $"탄약 최대치  Lv{Upgrades.TotalLevelOf(in s, UpgradeKind.AmmoCap)}\n최대 {s.MaxAmmo}");

            RefreshGoldUpgrade(in s, UpgradeKind.Attack, "공격 데미지");
            RefreshGoldUpgrade(in s, UpgradeKind.AttackSpeed, "공격 속도");
            RefreshGoldUpgrade(in s, UpgradeKind.Crit, "치명타 확률");
            RefreshGoldUpgrade(in s, UpgradeKind.CritDamage, "치명타 데미지");
            RefreshGoldUpgrade(in s, UpgradeKind.Wall, "벙커 체력");
            RefreshGoldUpgrade(in s, UpgradeKind.Armor, "방어력");
            RefreshGoldUpgrade(in s, UpgradeKind.Regen, "체력 재생");
            RefreshGoldUpgrade(in s, UpgradeKind.ScrapGain, "고철 수집");
            RefreshGoldUpgrade(in s, UpgradeKind.AmmoGather, "탄약 수집");
            RefreshGoldUpgrade(in s, UpgradeKind.AmmoCap, "탄약 최대치");

            // 보유 슬롯 수가 바뀌면(언락 등) 슬롯 그리드 재조립
            if (s.SlotCapacity != _slotCapacity)
            {
                _slotCapacity = s.SlotCapacity;
                RebuildSlots();
            }

            _breachPanel.gameObject.SetActive(s.Breached);
            _lobbyPanel.gameObject.SetActive(!s.SessionActive && !s.Breached);
            bool canSimulate = s.SessionActive && !s.Breached;
            bool autoSpeedMaxed = Upgrades.IsMaxed(in s, UpgradeKind.Tick);
            int autoSpeedCost = Upgrades.AutoExecutionRedCoinCost(in s);
            int autoLevel = Upgrades.TotalLevelOf(in s, UpgradeKind.Tick);
            _autoSpeedButton.interactable = !autoSpeedMaxed && s.RedCoins >= autoSpeedCost;
            if (autoSpeedMaxed)
            {
                _autoSpeedButtonText.text =
                    $"자동 실행 속도  Lv{autoLevel}\n초당 {s.AutoExecutionsPerSecond:0.#}회\nMAX";
            }
            else
            {
                double nextRate = Math.Min(SimBalance.MaxAutoLevel, autoLevel + 1)
                    * SimBalance.AutoRatePerLevel / (double)SimBalance.AutoRateScale;
                _autoSpeedButtonText.text =
                    $"자동 실행 속도  Lv{autoLevel}\n초당 {s.AutoExecutionsPerSecond:0.#} → {nextRate:0.#}회\n비용 {autoSpeedCost} 레드코인";
            }
            _simulateHourButton.interactable = canSimulate;
            _simulateHourButtonText.text = canSimulate
                ? "1시간 시뮬레이션"
                : "전투 진행 중에 사용 가능";
            if (s.Breached)
            {
                _breachTitle.text = $"벽 붕괴 — 웨이브 {s.Wave}에서 세션 종료";
                int clearedWaves = Math.Max(0, s.Wave - 1);
                BigNumber gold = Simulator.GoldRewardForClearedWaves(clearedWaves);
                _breachBody.text = clearedWaves > 0
                    ? $"완료 웨이브 {clearedWaves} · 강화 레벨 초기화\n골드 +{NumberFormat.Compact(gold)}"
                    : "완료한 웨이브 없음 · 강화 레벨 초기화\n골드 보상 없음";
            }
            // 새 세션이 시작되면 슬롯 실패 누적을 새로 센다.
            if (!_lastState.SessionActive && s.SessionActive) ResetFailCounts();
            _lastState = s;
            ApplySlotColors(in _lastState);
        }

        public void ShowSlotFailure(int slot)
        {
            if (slot < 0 || slot >= _slotButtons.Length) return;

            // 실패 표시는 하이라이트가 그 슬롯에 머무는 동안(다음 실행까지) 유지
            float interval = Mathf.Max(SlotFailureSeconds,
                1f / (float)_lastState.AutoExecutionsPerSecond);
            _failedSlot = slot;
            _failedSlotUntil = Time.time + interval;

            _failCounts[slot]++;
            RefreshFailCount(slot);
            ApplySlotColors(in _lastState);
        }

        void RefreshFailCount(int slot)
        {
            _failCountLabels[slot].text = _failCounts[slot] > 0 ? $"실패 {_failCounts[slot]}" : "";
        }

        /// <summary>재시작 시 실패 누적을 새로 센다.</summary>
        void ResetFailCounts()
        {
            if (_failCounts == null) return;
            for (int i = 0; i < _failCounts.Length; i++)
            {
                _failCounts[i] = 0;
                RefreshFailCount(i);
            }
        }

        void ApplySlotColors(in BunkerState s)
        {
            if (_slotButtons == null || _slotButtons.Length == 0) return;
            if (_failedSlot >= 0 && Time.time > _failedSlotUntil) _failedSlot = -1;

            int len = _slotButtons.Length;
            // 하이라이트 = "방금 실행된" 슬롯 (커서는 실행 직후 다음 칸을 가리키므로 한 칸 뒤).
            // 세션 시작 직후 아직 아무것도 실행되지 않았으면 켜지 않는다.
            int current = s.SessionActive && s.SessionTicks >= s.AutoInterval
                ? (s.SlotCursor - 1 + len) % len
                : -1;
            if (_failedSlot >= 0 && _failedSlot != current) _failedSlot = -1;

            for (int i = 0; i < len; i++)
            {
                if (i != current)
                {
                    _slotButtons[i].color = UiFactory.PanelDark;
                    continue;
                }

                _slotButtons[i].color = i == _failedSlot ? UiFactory.Danger : UiFactory.AccentDim;
            }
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

            BigNumber cost = Upgrades.Cost(in s, kind);
            label.text = statLine + $"\n비용 {NumberFormat.Compact(cost)} 고철";
            label.color = s.Scrap >= cost ? UiFactory.TextMain : UiFactory.TextDim;
        }

        void RefreshGoldUpgrade(in BunkerState s, UpgradeKind kind, string name)
        {
            Text label = _goldUpgradeLabels[kind];
            int permanentLevel = Upgrades.PermanentLevelOf(in s, kind);
            int totalLevel = Upgrades.TotalLevelOf(in s, kind);
            string statLine = $"{name}  영구 Lv{permanentLevel}\n현재 총 Lv{totalLevel}";

            if (Upgrades.IsMaxed(in s, kind))
            {
                label.text = statLine + "\nMAX";
                label.color = UiFactory.TextDim;
                return;
            }

            BigNumber cost = Upgrades.PermanentGoldCost(in s, kind);
            label.text = statLine + $"\n비용 {NumberFormat.Compact(cost)} 골드";
            label.color = s.Gold >= cost ? UiFactory.TextMain : UiFactory.TextDim;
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
                case SimCommandType.BuyTick: return "폐기된 실행UP";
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
