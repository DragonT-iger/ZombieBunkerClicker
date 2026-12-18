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
        public Action OnStartSession;
        public Action<UpgradeKind> OnBuyPermanentUpgrade;
        public Action OnBuyAutoExecutionSpeed;
        public Action OnSimulateHour;
        public Action OnCheatScrap;
        public Action OnCheatRedCoins;
        public Action OnResetSave; // 설정 > 저장 초기화
    }

    /// <summary>
    /// 게임 HUD (UGUI, 런타임 조립).
    /// 로비와 전투 화면은 매크로 편집기를 공유한다.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        const float BottomPanelHeight = 0.40f; // 모든 하단 탭이 공유하는 패널 높이
        const int SlotColumns = 4;
        const float SlotRowHeight = 220f;
        static readonly Color SlotPaper = new Color32(255, 242, 211, 255);
        const float BlockPickerRowHeight = 160f;
        const float SlotFailureSeconds = 0.45f;
        const float UpgradeCellPad = 10f;

        HudCallbacks _callbacks;
        RoutineConfig _routines;

        Text _scrapText;
        Text _ammoText;
        Text _coinText, _redCoinText;
        Text _dayText;
        Text _speedText;
        enum Icon
        {
            Scrap, Ammo, Gold, RedCoin,
            Attack, Speed, Crit, Damage,
            Heart, Armor, Regen, Magnet,
            Gather, Capacity, Settings, FastForward
        }

        static readonly (UpgradeKind kind, string name, Icon icon)[] Stats =
        {
            (UpgradeKind.Attack, "공격력", Icon.Attack),
            (UpgradeKind.AttackSpeed, "공격 속도", Icon.Speed),
            (UpgradeKind.Crit, "치명타 확률", Icon.Crit),
            (UpgradeKind.CritDamage, "치명타 피해", Icon.Damage),
            (UpgradeKind.Wall, "벙커 체력", Icon.Heart),
            (UpgradeKind.Armor, "방어력", Icon.Armor),
            (UpgradeKind.Regen, "체력 재생", Icon.Regen),
            (UpgradeKind.ScrapGain, "고철 수집", Icon.Magnet),
            (UpgradeKind.AmmoGather, "탄약 수집", Icon.Gather),
            (UpgradeKind.AmmoCap, "탄약 최대치", Icon.Capacity),
        };

        sealed class UpgradeRow
        {
            public Text Title, Value, Cost;
            public Image Price;
        }

        readonly Sprite[] _icons = new Sprite[16];
        readonly UpgradeRow[] _upgrades = new UpgradeRow[Stats.Length];
        readonly UpgradeRow[] _permanent = new UpgradeRow[Stats.Length];

        // 탭
        RectTransform _upgradeTab;
        RectTransform _programTab;
        RectTransform _battle, _battleContent, _lobbyContent;
        RectTransform _goldShopTab;
        RectTransform _redCoinShopTab;
        Text _lobbyGold, _lobbyRed, _lastRun;
        readonly (Image background, RectTransform marker)[] _nav =
            new (Image, RectTransform)[2];
        readonly Image[] _lobbyButtons = new Image[3];
        Button _autoSpeedButton;
        Text _autoSpeedButtonText;
        Button _simulateHourButton;

        enum BottomTab { Upgrade, Program }
        enum LobbyTab { Gold, RedCoin, Program }

        // 프로그래밍 탭 (슬롯 UI는 사용/보유 슬롯 수에 맞춰 동적 조립)
        RectTransform _slotArea;
        Text _slotCountText;
        Text[] _slotLabels;
        Image[] _slotButtons, _slotIcons;
        Text[] _failCountLabels;  // 슬롯별 실패 횟수 배지 (성공은 표시 안 함)
        int[] _failCounts;        // 재시작 전까지 슬롯별 실패 누적
        int _slotCapacity; // 보유(언락된) 슬롯 수 — 상태에서 동기화
        int _failedSlot = -1;
        float _failedSlotUntil;
        BunkerState _lastState;

        RectTransform _awayPanel;
        Text _awayText;
        RectTransform _lobbyPanel;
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
            _battle = UiFactory.Panel(root, "Battle", Vector2.zero, Vector2.one, Color.clear);
            BuildTapCatcher(_battle);
            BuildTopBar(_battle);
            BuildBottomPanel(_battle);
            BuildLobby(root);
            BuildOverlays(root);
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

        Sprite IconSprite(Icon icon)
        {
            int index = (int)icon;
            if (_icons[index] == null)
            {
                var tex = ArtLibrary.Load("hud_icons").texture;
                float cell = tex.width / 4f;
                var rect = new Rect(index % 4 * cell, (3 - index / 4) * cell, cell, cell);
                _icons[index] = Sprite.Create(tex, rect, Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect);
            }
            return _icons[index];
        }

        Image AddIcon(Transform parent, Icon icon, float left, float bottom, float right, float top)
        {
            var rt = UiFactory.Panel(parent, icon.ToString(), new Vector2(left, bottom),
                new Vector2(right, top), Color.clear);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = IconSprite(icon);
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        static Text Fit(Text label)
        {
            label.fontStyle = FontStyle.Bold;
            label.resizeTextForBestFit = true;
            label.resizeTextMaxSize = label.fontSize;
            label.resizeTextMinSize = 16;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return label;
        }

        void BuildTopBar(Transform root)
        {
            var top = UiFactory.Panel(root, "TopBar", new Vector2(0, 0.91f), Vector2.one, Color.clear);
            _scrapText = Resource(top, Icon.Scrap, 0.012f, 0.51f);
            _ammoText = Resource(top, Icon.Ammo, 0.19f, 0.51f);
            _coinText = Resource(top, Icon.Gold, 0.012f, 0.05f);
            _redCoinText = Resource(top, Icon.RedCoin, 0.19f, 0.05f);

            _dayText = Fit(UiFactory.Label(top, "Session", "로비", 42, TextAnchor.MiddleCenter,
                UiFactory.TextMain, new Vector2(0.365f, 0.10f), new Vector2(0.655f, 0.98f)));
            var outline = _dayText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(36, 23, 24, 245);
            outline.effectDistance = new Vector2(3, -3);

            var speed = UiFactory.TextButton(top, "Speed", "x1", 38,
                UiFactory.PanelDark, () => _callbacks.OnToggleSpeed(),
                new Vector2(0.71f, 0.30f), new Vector2(0.875f, 0.90f), out _speedText);
            _speedText.rectTransform.anchorMin = new Vector2(0.38f, 0);
            AddIcon(speed.transform, Icon.FastForward, 0.05f, 0.12f, 0.47f, 0.9f);
            var settings = UiFactory.TextButton(top, "Settings", "", 32, UiFactory.PanelDark, OpenSettings,
                new Vector2(0.89f, 0.30f), new Vector2(0.987f, 0.90f), out _);
            AddIcon(settings.transform, Icon.Settings, 0.07f, 0.07f, 0.93f, 0.93f);
        }

        Text Resource(Transform parent, Icon icon, float x, float y)
        {
            var rt = UiFactory.Panel(parent, icon + "Amount", new Vector2(x, y),
                new Vector2(x + 0.17f, y + 0.41f), UiFactory.PanelDark);
            rt.GetComponent<Image>().raycastTarget = false;
            AddIcon(rt, icon, 0.025f, 0.04f, 0.36f, 0.98f);
            return Fit(UiFactory.Label(rt, "Amount", "", 32, TextAnchor.MiddleLeft, UiFactory.TextMain,
                new Vector2(0.38f, 0.04f), new Vector2(0.97f, 0.98f)));
        }

        // ---- 하단: 탭 패널 ----

        void BuildBottomPanel(Transform root)
        {
            var panel = UiFactory.Panel(root, "BottomPanel",
                new Vector2(0f, 0f), new Vector2(1f, BottomPanelHeight), UiFactory.PanelMid);

            // 휴대폰 제스처 영역 위에 탭 바를 두고 그 위의 공간만 콘텐츠에 사용한다.
            const float barHeight = 0.22f;
            float inset = Screen.safeArea.yMin / Mathf.Max(1, Screen.height) / BottomPanelHeight;
            var bar = UiFactory.Panel(panel, "TabBar", new Vector2(0, inset),
                new Vector2(1, inset + barHeight), UiFactory.PanelDark);
            var icons = ArtLibrary.Load("tab_icons").texture;
            BuildTabButton(bar, icons, BottomTab.Upgrade);
            BuildTabButton(bar, icons, BottomTab.Program);
            _battleContent = UiFactory.Panel(panel, "TabContent", new Vector2(0, inset + barHeight),
                Vector2.one, Color.clear);
            BuildUpgradeTab(_battleContent);
            BuildProgramTab(_battleContent);
        }

        void BuildTabButton(Transform bar, Texture2D icons, BottomTab tab)
        {
            int index = (int)tab;
            float width = 1f / _nav.Length;
            var cellPanel = UiFactory.Panel(bar, "Tab" + tab, new Vector2(index * width, 0),
                new Vector2((index + 1) * width, 1), UiFactory.PanelDark);
            var button = cellPanel.gameObject.AddComponent<Button>();
            button.targetGraphic = cellPanel.GetComponent<Image>();
            button.onClick.AddListener(() => SelectTab(tab));

            AddTabIcon(cellPanel, icons, index);
            var marker = UiFactory.Panel(button.transform, "Selected", new Vector2(0.04f, 0.95f),
                new Vector2(0.96f, 1), Color.clear);
            var line = marker.gameObject.AddComponent<Image>();
            line.color = UiFactory.Accent;
            line.raycastTarget = false;
            _nav[index] = (button.image, marker);
        }

        static void AddTabIcon(Transform cellPanel, Texture2D icons, int index)
        {
            var icon = UiFactory.Panel(cellPanel, "Icon", new Vector2(0.15f, 0.06f),
                new Vector2(0.85f, 0.94f), Color.clear).gameObject.AddComponent<Image>();
            float cell = icons.width / 2f;
            var rect = new Rect(index % 2 * cell, (1 - index / 2) * cell, cell, cell);
            icon.sprite = Sprite.Create(icons, rect, Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
        }

        void SelectTab(BottomTab tab)
        {
            _upgradeTab.gameObject.SetActive(tab == BottomTab.Upgrade);
            _programTab.gameObject.SetActive(tab == BottomTab.Program);
            for (int i = 0; i < _nav.Length; i++)
            {
                bool selected = i == (int)tab;
                var item = _nav[i];
                item.background.color = selected ? UiFactory.PanelMid : UiFactory.PanelDark;
                item.marker.gameObject.SetActive(selected);
            }
        }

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
                Vector2.zero, Vector2.one, Color.clear);

            BuildUpgradeList(_upgradeTab, false);
        }

        void BuildUpgradeList(Transform parent, bool permanent)
        {
            // 기준 해상도에서 강화 4행, 상점 3행을 표시한다.
            float rowHeight = permanent ? 142f : 146f;
            var content = UiFactory.ScrollView(parent, "Scroll",
                new Vector2(0.012f, 0.012f), new Vector2(0.988f, permanent ? 0.84f : 0.988f),
                Stats.Length * rowHeight);
            for (int i = 0; i < Stats.Length; i++)
            {
                var stat = Stats[i];
                var rt = UiFactory.Panel(content, (permanent ? "GoldUpgrade_" : "Upgrade_") + stat.kind,
                    new Vector2(0, 1), Vector2.one, new Color32(255, 242, 211, 255),
                    new Vector2(0, -(i + 1) * rowHeight + 3), new Vector2(0, -i * rowHeight - 3));
                var button = rt.gameObject.AddComponent<Button>();
                button.targetGraphic = rt.GetComponent<Image>();
                if (permanent) button.onClick.AddListener(() => _callbacks.OnBuyPermanentUpgrade(stat.kind));
                else rt.gameObject.AddComponent<HoldRepeatButton>().Initialize(() => _callbacks.OnUpgrade(stat.kind));

                AddIcon(rt, stat.icon, 0.018f, 0.09f, 0.144f, 0.93f);
                var row = new UpgradeRow();
                row.Title = Fit(UiFactory.Label(rt, "Stat", "", 38, TextAnchor.MiddleLeft, UiFactory.PanelDark,
                    new Vector2(0.16f, 0.49f), new Vector2(0.695f, 0.94f)));
                row.Value = Fit(UiFactory.Label(rt, "Value", "", 32, TextAnchor.MiddleLeft, new Color32(54, 78, 69, 255),
                    new Vector2(0.16f, 0.08f), new Vector2(0.695f, 0.5f)));
                var price = UiFactory.Panel(rt, "Price", new Vector2(0.705f, 0.15f),
                    new Vector2(0.977f, 0.85f), UiFactory.Accent);
                row.Price = price.GetComponent<Image>();
                AddIcon(price, permanent ? Icon.Gold : Icon.Scrap, 0.045f, 0.12f, 0.33f, 0.90f);
                row.Cost = Fit(UiFactory.Label(price, "Cost", "", 39, TextAnchor.MiddleCenter, UiFactory.PanelDark,
                    new Vector2(0.32f, 0.05f), new Vector2(0.95f, 0.97f)));
                (permanent ? _permanent : _upgrades)[i] = row;
            }
        }

        void BuildProgramTab(Transform panel)
        {
            _programTab = UiFactory.Panel(panel, "ProgramTab",
                Vector2.zero, Vector2.one, Color.clear);

            var bar = UiFactory.Panel(_programTab, "SlotControlBar",
                new Vector2(0, 0.78f), Vector2.one, UiFactory.PanelDark);
            Fit(UiFactory.Label(bar, "Title", "자동 실행", 44, TextAnchor.MiddleLeft, UiFactory.TextMain,
                new Vector2(0.04f, 0), new Vector2(0.57f, 1)));
            UiFactory.TextButton(bar, "SlotMinus", "−", 44, UiFactory.PanelMid,
                () => _callbacks.OnResizeSlots(-1),
                new Vector2(0.62f, 0.13f), new Vector2(0.72f, 0.87f), out _);
            _slotCountText = Fit(UiFactory.Label(bar, "SlotCount", "", 34, TextAnchor.MiddleCenter,
                UiFactory.TextMain, new Vector2(0.72f, 0), new Vector2(0.86f, 1)));
            UiFactory.TextButton(bar, "SlotPlus", "+", 44, UiFactory.AccentDim,
                () => _callbacks.OnResizeSlots(+1),
                new Vector2(0.86f, 0.13f), new Vector2(0.96f, 0.87f), out _);

            _slotArea = UiFactory.ScrollView(_programTab, "SlotArea",
                new Vector2(0, 0.015f), new Vector2(1, 0.775f), SlotRowHeight);
            _slotCapacity = _routines.Slots.Length;
            RebuildSlots();
        }

        void BuildLobby(Transform root)
        {
            _lobbyPanel = UiFactory.Panel(root, "Lobby", Vector2.zero, Vector2.one, Color.clear);
            _lobbyPanel.gameObject.AddComponent<Image>().color = UiFactory.PanelDark;
            var art = UiFactory.Panel(_lobbyPanel, "Camp", new Vector2(0, 0.62f), Vector2.one, Color.clear);
            art.gameObject.AddComponent<Image>().sprite = ArtLibrary.Load("lobby");

            var top = UiFactory.Panel(_lobbyPanel, "Wallet", new Vector2(0, 0.91f), Vector2.one, Color.clear);
            _lobbyGold = Resource(top, Icon.Gold, 0.025f, 0.27f);
            _lobbyRed = Resource(top, Icon.RedCoin, 0.21f, 0.27f);
            var settings = UiFactory.TextButton(top, "Settings", "", 32, UiFactory.PanelDark, OpenSettings,
                new Vector2(0.878f, 0.18f), new Vector2(0.978f, 0.78f), out _);
            AddIcon(settings.transform, Icon.Settings, 0.08f, 0.08f, 0.92f, 0.92f);
            var title = Fit(UiFactory.Label(art, "GameTitle", "좀비 벙커 디펜스", 77,
                TextAnchor.MiddleCenter, UiFactory.TextMain, new Vector2(0.04f, 0.56f), new Vector2(0.96f, 0.81f)));
            var outline = title.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(45, 30, 25, 255);
            outline.effectDistance = new Vector2(5, -6);
            _lastRun = Fit(UiFactory.Label(_lobbyPanel, "LastRun", "", 32, TextAnchor.MiddleCenter,
                UiFactory.Accent, new Vector2(0.025f, 0.568f), new Vector2(0.975f, 0.62f)));

            float inset = Screen.safeArea.yMin / Mathf.Max(1, Screen.height);
            var start = UiFactory.TextButton(_lobbyPanel, "StartSession", "게임 시작", 52,
                UiFactory.Accent, () => _callbacks.OnStartSession(),
                new Vector2(0.05f, inset + 0.014f), new Vector2(0.95f, inset + 0.094f), out var startText);
            startText.color = UiFactory.PanelDark;
            AddIcon(start.transform, Icon.FastForward, 0.77f, 0.2f, 0.92f, 0.8f);

            var bar = UiFactory.Panel(_lobbyPanel, "LobbyTabs", new Vector2(0, 0.5f), new Vector2(1, 0.568f),
                UiFactory.PanelDark);
            var icons = ArtLibrary.Load("tab_icons").texture;
            for (int i = 0; i < _lobbyButtons.Length; i++)
            {
                var tab = (LobbyTab)i;
                float width = 1f / _lobbyButtons.Length;
                var slot = UiFactory.Panel(bar, tab.ToString(), new Vector2(i * width, 0),
                    new Vector2((i + 1) * width, 1), UiFactory.PanelDark);
                var button = slot.gameObject.AddComponent<Button>();
                _lobbyButtons[i] = slot.GetComponent<Image>();
                button.targetGraphic = _lobbyButtons[i];
                button.onClick.AddListener(() => SelectLobbyTab(tab));
                if (tab == LobbyTab.Program) AddTabIcon(slot, icons, (int)BottomTab.Program);
                else AddIcon(slot, tab == LobbyTab.Gold ? Icon.Gold : Icon.RedCoin, 0.15f, 0.08f, 0.85f, 0.92f);
            }
            _lobbyContent = UiFactory.Panel(_lobbyPanel, "LobbyContent",
                new Vector2(0, inset + 0.108f), new Vector2(1, 0.5f), UiFactory.PanelMid);
            _goldShopTab = UiFactory.Panel(_lobbyContent, "Permanent", Vector2.zero, Vector2.one, Color.clear);
            Fit(UiFactory.Label(_goldShopTab, "Title", "영구 강화", 40, TextAnchor.MiddleCenter, UiFactory.TextMain,
                new Vector2(0, 0.84f), Vector2.one));
            BuildUpgradeList(_goldShopTab, true);

            _redCoinShopTab = UiFactory.Panel(_lobbyContent, "Automation", Vector2.zero, Vector2.one, Color.clear);
            Fit(UiFactory.Label(_redCoinShopTab, "Title", "자동화 영구 강화", 42, TextAnchor.MiddleCenter,
                UiFactory.TextMain, new Vector2(0, 0.75f), Vector2.one));
            _autoSpeedButton = UiFactory.TextButton(_redCoinShopTab, "AutoExecutionSpeed", "", 35,
                UiFactory.AccentDim, () => _callbacks.OnBuyAutoExecutionSpeed(),
                new Vector2(0.08f, 0.35f), new Vector2(0.92f, 0.73f), out _autoSpeedButtonText);
            Fit(UiFactory.Label(_redCoinShopTab, "Guide",
                $"한 판에서 {SimBalance.ClearedWavesPerRedCoin}웨이브를 돌파할 때마다 레드코인 1개를 받아요.",
                30, TextAnchor.MiddleCenter, UiFactory.TextMain, new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.32f)));
        }

        void SelectLobbyTab(LobbyTab tab)
        {
            _goldShopTab.gameObject.SetActive(tab == LobbyTab.Gold);
            _redCoinShopTab.gameObject.SetActive(tab == LobbyTab.RedCoin);
            _programTab.gameObject.SetActive(tab == LobbyTab.Program);
            for (int i = 0; i < _lobbyButtons.Length; i++)
                _lobbyButtons[i].color = i == (int)tab ? UiFactory.AccentDim : UiFactory.PanelDark;
        }

        void ShowScreen(bool battle)
        {
            _programTab.SetParent(battle ? _battleContent : _lobbyContent, false);
            _battle.gameObject.SetActive(battle);
            _lobbyPanel.gameObject.SetActive(!battle);
            _simulateHourButton.gameObject.SetActive(battle);
            CloseBlockPicker();
            CloseSettings();
            _cheatPanel.gameObject.SetActive(false);
            _awayPanel.gameObject.SetActive(false);
            if (battle) SelectTab(BottomTab.Upgrade);
            else SelectLobbyTab(LobbyTab.Gold);
        }

        /// <summary>
        /// 슬롯 UI를 활성 슬롯 수에 맞춰 조립한다.
        /// 사용 중인 슬롯만 4열(SlotColumns) 스크롤로 표시한다.
        /// </summary>
        public void RebuildSlots()
        {
            for (int i = _slotArea.childCount - 1; i >= 0; i--)
            {
                Destroy(_slotArea.GetChild(i).gameObject);
            }

            int active = _routines.Slots.Length;
            int capacity = Mathf.Max(_slotCapacity, active);
            _slotCountText.text = $"{active} / {capacity}";
            _slotLabels = new Text[active];
            _slotButtons = new Image[active];
            _slotIcons = new Image[active];
            _failCountLabels = new Text[active];
            Array.Resize(ref _failCounts, active);
            if (_failedSlot >= active) _failedSlot = -1;

            int rows = Mathf.Max(1, Mathf.CeilToInt(active / (float)SlotColumns));
            // 한 줄은 가운데에 놓고, 두 줄 이상이면 위에서 아래로 스크롤한다.
            _slotArea.anchorMin = new Vector2(0, rows == 1 ? 0 : 1);
            _slotArea.sizeDelta = new Vector2(0, rows == 1 ? 0 : rows * SlotRowHeight);
            _slotArea.anchoredPosition = Vector2.zero;
            for (int i = 0; i < active; i++)
            {
                int col = i % SlotColumns;
                int row = i / SlotColumns;
                var ax = CellAnchorX(col, SlotColumns);
                float top = rows == 1 ? 0.86f : 1f;
                float bottom = rows == 1 ? 0.14f : 1f;
                var min = rows == 1 ? Vector2.zero : new Vector2(0, -(row + 1) * SlotRowHeight + UpgradeCellPad);
                var max = rows == 1 ? Vector2.zero : new Vector2(0, -row * SlotRowHeight - UpgradeCellPad);
                BuildActiveSlot(i, new Vector2(ax.x, bottom), new Vector2(ax.y, top), min, max);
                if (col < SlotColumns - 1 && i + 1 < active)
                {
                    var arrow = UiFactory.Label(_slotArea, "Next", "→", 39, TextAnchor.MiddleCenter,
                        UiFactory.TextMain, new Vector2(ax.y, bottom), new Vector2(ax.y + 0.04f, top), min, max);
                    arrow.raycastTarget = false;
                }
            }
        }

        void BuildActiveSlot(int index, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin, Vector2 offsetMax)
        {
            var cmd = _routines.Slots[index];
            var button = UiFactory.TextButton(_slotArea, $"Slot_{index}",
                CommandName(cmd), 34, SlotPaper, () => OpenBlockPicker(index),
                anchorMin, anchorMax, out var label, offsetMin, offsetMax);
            _slotButtons[index] = button.image;
            label.rectTransform.anchorMin = new Vector2(0.03f, 0.04f);
            label.rectTransform.anchorMax = new Vector2(0.97f, 0.3f);
            label.color = UiFactory.PanelDark;
            _slotLabels[index] = Fit(label);
            _slotIcons[index] = AddIcon(button.transform, CommandIcon(cmd), 0.14f, 0.29f, 0.86f, 0.84f);
            Fit(UiFactory.Label(button.transform, "Order", (index + 1).ToString(), 30, TextAnchor.MiddleLeft,
                UiFactory.PanelDark, new Vector2(0.08f, 0.75f), new Vector2(0.34f, 0.98f)));
            _failCountLabels[index] = Fit(UiFactory.Label(button.transform, "FailCount", "", 23,
                TextAnchor.MiddleRight, new Color32(124, 31, 21, 255),
                new Vector2(0.34f, 0.76f), new Vector2(0.94f, 0.98f)));
            RefreshFailCount(index);
        }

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
                new Vector2(0.1f, 0.66f), new Vector2(0.9f, 0.82f), out _soundToggleText);
            UiFactory.TextButton(_settingsPanel, "Reset", "저장 초기화", 34,
                UiFactory.PanelMid, TapResetSave,
                new Vector2(0.1f, 0.46f), new Vector2(0.9f, 0.62f), out _resetButtonText);
            _simulateHourButton = UiFactory.TextButton(_settingsPanel, "SimulateHour",
                "1시간 시뮬레이션", 34, UiFactory.PanelMid, () => { CloseSettings(); _callbacks.OnSimulateHour(); },
                new Vector2(0.1f, 0.26f), new Vector2(0.9f, 0.42f), out _);
            UiFactory.TextButton(_settingsPanel, "Close", "닫기", 34, UiFactory.AccentDim, CloseSettings,
                new Vector2(0.3f, 0.05f), new Vector2(0.7f, 0.21f), out _);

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
                var btn = UiFactory.TextButton(content, $"Block_{cmd}", CommandName(cmd), 35,
                    SlotPaper, () => PickBlock(cmd),
                    new Vector2(ax.x, 1f), new Vector2(ax.y, 1f), out var label, min, max);
                label.color = UiFactory.PanelDark;
                label.rectTransform.anchorMin = new Vector2(0.31f, 0);
                label.rectTransform.anchorMax = new Vector2(0.98f, 1);
                Fit(label);
                AddIcon(btn.transform, CommandIcon(cmd), 0.03f, 0.11f, 0.32f, 0.89f);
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
            _scrapText.text = NumberFormat.Compact(s.Scrap);
            _ammoText.text = $"{s.Ammo}/{s.MaxAmmo}";
            _coinText.text = NumberFormat.Compact(s.Gold);
            _redCoinText.text = NumberFormat.Compact(s.RedCoins);

            string theme = s.Theme switch
            {
                SessionTheme.Dusk => "노을",
                SessionTheme.Night => "밤",
                SessionTheme.Dawn => "새벽",
                _ => "낮",
            };
            string boss = Simulator.IsBossWave(s.Wave) ? "보스 · " : "";
            _dayText.text = s.SessionActive || s.Breached
                ? $"웨이브 {s.Wave}\n<size=32>{boss}{theme}</size>"
                : "로비";

            RefreshUpgradeList(in s);

            // 보유 한도만 바뀌면 기존 슬롯과 선택 상태를 유지한다.
            if (s.SlotCapacity != _slotCapacity)
            {
                _slotCapacity = s.SlotCapacity;
                _slotCountText.text = $"{_routines.Slots.Length} / {_slotCapacity}";
            }

            if (_battle.gameObject.activeSelf != s.SessionActive || _lobbyPanel.gameObject.activeSelf == s.SessionActive)
                ShowScreen(s.SessionActive);
            if (!s.SessionActive)
            {
                _lobbyGold.text = _coinText.text;
                _lobbyRed.text = _redCoinText.text;
                int cleared = Math.Max(0, s.LastRunWave - 1);
                var gold = Simulator.GoldRewardForClearedWaves(cleared);
                string red = s.LastRunRedCoins > 0 ? $"   레드코인 +{s.LastRunRedCoins}" : "";
                _lastRun.text = s.LastRunWave == 0 ? "웨이브를 돌파하고 골드로 벙커를 강화하세요"
                    : $"지난 전투   웨이브 {s.LastRunWave} 도달   ·   골드 +{NumberFormat.Compact(gold)}{red}";
            }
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
                    _slotButtons[i].color = SlotPaper;
                    continue;
                }

                _slotButtons[i].color = i == _failedSlot ? UiFactory.Danger : UiFactory.Accent;
            }
        }

        /// <summary>틱 수를 초 표시 문자열로 (예: 20틱 → "2", 2틱 → "0.2").</summary>
        static string TicksToSeconds(int ticks) =>
            (ticks / (float)SimBalance.TicksPerSecond).ToString("0.#");

        static string StatValue(in BunkerState s, UpgradeKind kind) => kind switch
        {
            UpgradeKind.Attack => NumberFormat.Compact(s.AttackPower),
            UpgradeKind.AttackSpeed => $"{s.AttackRate / 10f:0.#}발/초",
            UpgradeKind.Crit => $"{s.CritChance}%",
            UpgradeKind.CritDamage => $"×{s.CritDamagePercent / 100f:0.##}",
            UpgradeKind.Wall => NumberFormat.Compact(s.MaxWallHp),
            UpgradeKind.Armor => $"{s.ArmorPercent}%",
            UpgradeKind.Regen => $"+{NumberFormat.Compact(s.WallRegen)}/{TicksToSeconds(SimBalance.WallRegenInterval)}초",
            UpgradeKind.ScrapGain => $"+{NumberFormat.Compact(s.TapGain)}/탭",
            UpgradeKind.AmmoGather => $"+{s.AmmoPerGather}/{TicksToSeconds(SimBalance.AmmoGatherInterval)}초",
            UpgradeKind.AmmoCap => s.MaxAmmo.ToString(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        void RefreshUpgradeList(in BunkerState s)
        {
            for (int i = 0; i < Stats.Length; i++)
            {
                var (kind, name, _) = Stats[i];
                int level = Upgrades.TotalLevelOf(in s, kind);
                bool max = Upgrades.IsMaxed(in s, kind);
                string current = StatValue(in s, kind);
                string value = max ? current : $"{current}  →  {StatValue(Upgrades.PreviewLevel(s, kind), kind)}";
                _upgrades[i].Title.text = $"{name}   Lv.{level}";
                _permanent[i].Title.text = $"{name}   영구 Lv.{Upgrades.PermanentLevelOf(in s, kind)}";
                _upgrades[i].Value.text = value;
                _permanent[i].Value.text = $"총 Lv.{level}   {value}";
                SetCost(_upgrades[i], max, s.Scrap, Upgrades.Cost(in s, kind));
                SetCost(_permanent[i], max, s.Gold, Upgrades.PermanentGoldCost(in s, kind));
            }
        }

        static void SetCost(UpgradeRow row, bool max, BigNumber balance, BigNumber cost)
        {
            row.Cost.text = max ? "MAX" : NumberFormat.Compact(cost);
            row.Price.color = !max && balance >= cost ? UiFactory.Accent : new Color32(202, 188, 164, 255);
        }

        public void RefreshSlots()
        {
            for (int i = 0; i < _slotLabels.Length; i++)
            {
                _slotLabels[i].text = CommandName(_routines.Slots[i]);
                _slotIcons[i].sprite = IconSprite(CommandIcon(_routines.Slots[i]));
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

        static (Icon icon, string label) CommandDisplay(SimCommandType cmd) => cmd switch
        {
            SimCommandType.BuyAttack => (Icon.Attack, "공격 강화"),
            SimCommandType.BuyWall => (Icon.Heart, "체력 강화"),
            SimCommandType.BuyAttackSpeed => (Icon.Speed, "공속 강화"),
            SimCommandType.BuyCrit => (Icon.Crit, "치명타 확률"),
            SimCommandType.BuyCritDamage => (Icon.Damage, "치명타 피해"),
            SimCommandType.BuyAmmo => (Icon.Gather, "탄약 수집 강화"),
            SimCommandType.BuyScrap => (Icon.Magnet, "고철 수집 강화"),
            SimCommandType.BuyAmmoCap => (Icon.Capacity, "탄약 한도"),
            SimCommandType.BuyArmor => (Icon.Armor, "방어 강화"),
            SimCommandType.BuyRegen => (Icon.Regen, "재생 강화"),
            _ => (Icon.Scrap, "고철 수집"),
        };

        static Icon CommandIcon(SimCommandType cmd) => CommandDisplay(cmd).icon;
        public static string CommandName(SimCommandType cmd) => CommandDisplay(cmd).label;
    }
}
