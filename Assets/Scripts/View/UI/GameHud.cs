using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ZBD.Sim;
using ZBD.Core;

namespace ZBD.View.UI
{
    /// <summary>HUD가 GameLoop에 요구하는 조작들.</summary>
    public sealed class HudCallbacks
    {
        public Action<Vector2> OnTapCollect;
        public Action<UpgradeKind> OnUpgrade;
        public Action<int, SimCommandType> OnSetSlot; // 매크로 슬롯에 블록 배치/되돌리기
        public Action<int> OnSelectPreset;
        public Action<int> OnResizeSlots;             // 사용 슬롯 수 증감 (+1/-1)
        public Action OnToggleSpeed;
        public Action OnStartSession;
        public Action<int> OnClaimPass;
        public Action OnReturnToLobby;
        public Action<UpgradeKind> OnBuyPermanentUpgrade;
        public Action OnBuyAutoExecutionSpeed;
        public Action<OfflineUpgrade> OnBuyOffline;
        public Action OnBuyStartLevel, OnBuyXp;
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
        static readonly Color SlotPaper = new Color32(220, 213, 177, 255);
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
            (UpgradeKind.Pierce, "관통탄", Icon.Ammo),
            (UpgradeKind.DoubleShot, "더블샷", Icon.Ammo),
            (UpgradeKind.Knockback, "넉백", Icon.Speed),
            (UpgradeKind.Blast, "폭발탄", Icon.Damage),
            (UpgradeKind.Bounce, "도탄", Icon.Speed),
            (UpgradeKind.Execute, "처형", Icon.Crit),
            (UpgradeKind.Burst, "기관총", Icon.Attack),
            (UpgradeKind.Rage, "광폭화", Icon.Heart),
            (UpgradeKind.Wall, "벙커 체력", Icon.Heart),
            (UpgradeKind.Armor, "방어력", Icon.Armor),
            (UpgradeKind.Regen, "체력 재생", Icon.Regen),
            (UpgradeKind.Thorns, "가시철조망", Icon.Damage),
            (UpgradeKind.Repair, "긴급수리", Icon.Regen),
            (UpgradeKind.Barrier, "바리케이드", Icon.Armor),
            (UpgradeKind.Fence, "전기울타리", Icon.Damage),
            (UpgradeKind.Dodge, "충격흡수", Icon.Armor),
            (UpgradeKind.Shock, "충격파", Icon.Damage),
            (UpgradeKind.LastStand, "최후의저항", Icon.Heart),
            (UpgradeKind.ScrapGain, "고철 수집", Icon.Magnet),
            (UpgradeKind.AmmoGather, "탄약 수집", Icon.Gather),
            (UpgradeKind.AmmoCap, "탄약 최대치", Icon.Capacity),
            (UpgradeKind.Income, "고철생산", Icon.Scrap),
            (UpgradeKind.Loot, "좀비약탈", Icon.Magnet),
            (UpgradeKind.SupplyRate, "탄약 생산 속도", Icon.Gather),
            (UpgradeKind.Conserve, "탄약절약", Icon.Ammo),
            (UpgradeKind.Lucky, "행운의수집", Icon.Magnet),
            (UpgradeKind.Recycle, "재활용", Icon.Gather),
            (UpgradeKind.Supply, "웨이브보급", Icon.Capacity),
            (UpgradeKind.Discount, "강화할인", Icon.Scrap),
            (UpgradeKind.Interest, "복리이자", Icon.Scrap),
            (UpgradeKind.Grenade, "수류탄", Icon.Damage),
            (UpgradeKind.Mine, "지뢰", Icon.Damage),
            (UpgradeKind.Turret, "보조포탑", Icon.Attack),
            (UpgradeKind.Flame, "화염방사기", Icon.Speed),
            (UpgradeKind.Sniper, "저격포탑", Icon.Crit),
            (UpgradeKind.Freeze, "냉각탄", Icon.Ammo),
            (UpgradeKind.Gas, "독가스", Icon.Damage),
            (UpgradeKind.Missile, "미사일", Icon.Speed),
            (UpgradeKind.Drone, "전투드론", Icon.Attack),
            (UpgradeKind.Airstrike, "공중폭격", Icon.Damage),
        };

        static readonly string[] Groups = { "공격", "방어", "자원", "특수" };
        static int Group(int index) => index < 12 ? 0 : index < 22 ? 1 : index < 34 ? 2 : 3;
        readonly RectTransform[] _battleLists = new RectTransform[4];
        readonly RectTransform[] _goldLists = new RectTransform[4];
        readonly Button[] _filters = new Button[4];
        Text _battleXp, _xpCost, _baseLevelLabel, _baseCost;
        RectTransform _battleFill;
        Button _xpButton, _baseBuy;
        int _displayLevel;
        RectTransform _blocks;

        sealed class UpgradeRow
        {
            public Text Title, Value, Cost;
            public RectTransform Card;
            public Image Price;
            public Button Purchase;
        }

        readonly Sprite[] _icons = new Sprite[16];
        readonly UpgradeRow[] _upgrades = new UpgradeRow[Stats.Length];
        readonly UpgradeRow[] _permanent = new UpgradeRow[Stats.Length];

        // 탭
        RectTransform _upgradeTab;
        RectTransform _programTab;
        RectTransform _battle, _battleContent, _lobbyContent;
        RectTransform _lobbyNav, _exitBar, _shop, _cashShop;
        Text _passRate, _bestWave;
        RectTransform _wavePass, _passContent, _passProgress, _passAlert;
        const float PassRowHeight = 270f;
        readonly (Button free, Text status, Image milestone)[] _passRows =
            new (Button, Text, Image)[SimBalance.PassCount];
        readonly (RectTransform content, Image button, Text label)[] _cashTabs =
            new (RectTransform, Image, Text)[3];
        Text _lobbyTitle;
        readonly (RectTransform page, Image button, Text label)[] _categories =
            new (RectTransform, Image, Text)[5];
        Text _lobbyGold, _lobbyRed, _lastRun;
        readonly Image[] _nav = new Image[2];
        RectTransform _lobbyHome;
        (Button buy, Text price, Text value) _speedRow, _rewardRow, _timeRow;
        Text _autoInterval;
        Button _simulateHourButton;

        enum BottomTab { Upgrade, Program }
        enum LobbyTab { Home, Base, Defense, Supply, Special, Automation, Program, Cash, WavePass }

        // 프로그래밍 탭 (슬롯 UI는 사용/보유 슬롯 수에 맞춰 동적 조립)
        RectTransform _slotArea;
        Text _slotCountText;
        readonly Button[] _presetButtons = new Button[RoutineConfig.PresetCount];
        readonly Text[] _presetLabels = new Text[RoutineConfig.PresetCount];
        int _shownPreset = -1;
        bool _waitingForPreset;
        public void OnMacroExecuted() => _waitingForPreset = false;
        Text[] _slotLabels;
        Image[] _slotButtons, _slotIcons;
        Text[] _failCountLabels;  // 슬롯별 실패 횟수 배지 (성공은 표시 안 함)
        int[] _failCounts;        // 재시작 전까지 슬롯별 실패 누적
        int _slotCapacity; // 보유(언락된) 슬롯 수 — 상태에서 동기화
        int _failedSlot = -1;
        float _failedSlotUntil;
        BunkerState _lastState;

        RectTransform _awayPanel;
        AwayReport _report;
        Text _reportTitle, _reportTime, _reportStatus, _reportClock, _reportResult, _reportHint;
        readonly Text[] _reportValues = new Text[6];
        readonly Image[] _healthHistory = new Image[48];
        RectTransform _reportFill;
        float _replayTime, _duration;
        int _lastReplayTick;
        public bool ShowingReport => _report != null;
        RectTransform _lobbyPanel;
        RectTransform _settingsPanel;
        RectTransform _cheatPanel;
        Text _soundToggleText;
        Text _resetButtonText;
        enum Confirmation { None, Reset, ReturnToLobby }
        Confirmation _confirmation;
        Button _returnButton;
        Text _returnText;
        RectTransform _blockPickerPanel;
        Text _blockPickerTitle;
        int _blockPickerSlot = -1;

        static readonly SimCommandType[] BlockPickerCommands = BuildCommands();

        static SimCommandType[] BuildCommands()
        {
            var commands = new List<SimCommandType> { SimCommandType.Tap, SimCommandType.BuyXp };
            for (int level = 1; level <= SimBalance.MaxBunkerLevel; level++)
                foreach (SimCommandType cmd in Enum.GetValues(typeof(SimCommandType)))
                    if (Simulator.TryUpgradeOf(cmd, out var kind) && SimBalance.UnlockLevel(kind) == level)
                        commands.Add(cmd);
            return commands.ToArray();
        }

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
            BuildAssembly(root);
        }

        // ---- 최하층: 화면 아무 데나 탭 = 수동 수집 (클리커) ----

        void BuildTapCatcher(Transform root)
        {
            var rt = UiFactory.Panel(root, "TapCatcher", Vector2.zero, Vector2.one, Color.clear);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.clear; // 그리지 않지만 레이캐스트는 받는다
            rt.gameObject.AddComponent<CollectTap>().OnCollect = point => _callbacks.OnTapCollect(point);
        }

        sealed class GainPopup
        {
            public RectTransform root;
            public CanvasGroup group;
            public Text label;
            public Vector2 start;
            public float age;
        }

        readonly GainPopup[] _gains = new GainPopup[10];
        const float GainSeconds = .54f;
        int _nextGain;
        float _walletPulse;

        GainPopup CreateGain()
        {
            var root = UiFactory.Panel(_battle, "ScrapGain", Vector2.one * .5f, Vector2.one * .5f, Color.clear);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            var icon = AddIcon(root, Icon.Scrap, 0, .06f, 0, .94f);
            icon.rectTransform.offsetMax = new Vector2(60, 0);
            var label = Fit(UiFactory.Label(root, "Gain", "", 51, TextAnchor.MiddleLeft,
                UiFactory.TextMain, Vector2.zero, Vector2.one, new Vector2(62, 0), Vector2.zero));
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(30, 22, 18, 255);
            outline.effectDistance = new Vector2(3, -3);
            return new GainPopup { root = root, group = group, label = label };
        }

        public void ShowCollection(Vector2 point, BigNumber gain, bool lucky)
        {
            var popup = _gains[_nextGain] ??= CreateGain();
            _nextGain = (_nextGain + 1) % _gains.Length;
            popup.label.text = "+" + NumberFormat.Compact(gain);
            popup.label.color = lucky ? UiFactory.Accent : UiFactory.TextMain;
            float width = Mathf.Clamp(popup.label.preferredWidth + 74, 130, 310);
            popup.root.sizeDelta = new Vector2(width, 70);
            var rect = _battle.rect;
            float edge = width * .56f + 12;
            popup.start = new Vector2(Mathf.Clamp(point.x, rect.xMin + edge, rect.xMax - edge),
                Mathf.Clamp(point.y + 90, rect.yMin + rect.height * BottomPanelHeight + 48, rect.yMax - rect.height * .09f - 242));
            // 같은 자리에 연타하면 앞선 숫자만 위로 밀어 손가락 위에 한 줄로 띄운다.
            float nextY = popup.start.y + 72;
            for (int i = 2; i <= _gains.Length; i++)
            {
                var older = _gains[(_nextGain + _gains.Length - i) % _gains.Length];
                if (older == null || !older.root.gameObject.activeSelf) continue;
                if (Mathf.Abs(older.start.x - popup.start.x) > width || older.start.y < popup.start.y - 72) continue;
                older.age = Mathf.Max(older.age, (nextY - older.start.y) * GainSeconds / 196);
                nextY += 72;
            }
            popup.age = 0;
            popup.root.gameObject.SetActive(true);
            popup.root.SetAsLastSibling();
            _walletPulse = .22f;
            AnimateGains(0);
        }

        void AnimateGains(float dt)
        {
            if (_walletPulse > 0)
            {
                _walletPulse = Mathf.Max(0, _walletPulse - dt);
                _scrapText.color = Color.Lerp(UiFactory.TextMain, UiFactory.HpGreen, _walletPulse / .22f);
            }
            foreach (var popup in _gains)
            {
                if (popup == null || !popup.root.gameObject.activeSelf) continue;
                popup.age += dt;
                float t = popup.age / GainSeconds;
                if (t >= 1) { popup.root.gameObject.SetActive(false); continue; }
                popup.root.anchoredPosition = popup.start + Vector2.up * (196 * t);
                popup.root.localScale = Vector3.one * (1 + .11f * Mathf.Sin(Mathf.Clamp01(t * 4) * Mathf.PI));
                popup.group.alpha = Mathf.Clamp01((1 - t) * 2.4f);
            }
        }

        Sprite IconSprite(Icon icon)
        {
            int index = (int)icon;
            if (_icons[index] == null)
            {
                var tex = ArtLibrary.Load("hud_icons").texture;
                float cell = tex.width / 4f;
                var rect = new Rect(index % 4 * cell, (3 - index / 4) * cell, cell, cell);
                // 시트 첫 줄은 그림마다 투명 여백이 달라 실제 그림 중심을 기준으로 자른다.
                if (icon == Icon.Scrap)
                    rect = new Rect(rect.x + cell * 0.15f, rect.y + cell * 0.02f, cell * 0.77f, cell * 0.77f);
                else if (icon == Icon.Ammo)
                    rect = new Rect(rect.x + cell * 0.08f, rect.y + cell * 0.01f, cell * 0.82f, cell * 0.82f);
                else if (icon == Icon.Gold || icon == Icon.RedCoin)
                    rect = new Rect(rect.x + cell * 0.08f, rect.y, cell * 0.82f, cell * 0.82f);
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
            AddIcon(rt, icon, 0.05f, 0.14f, 0.34f, 0.86f);
            return Fit(UiFactory.Label(rt, "Amount", "", 32, TextAnchor.MiddleLeft, UiFactory.TextMain,
                new Vector2(0.38f, 0.03f), new Vector2(0.97f, 0.97f)));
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
            _nav[index] = button.image;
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

        static void AddExecutionSpeedIcon(Transform parent)
        {
            // 프로그래밍 탭의 단말기에 실행 간격을 나타내는 시계를 겹친다.
            var terminal = UiFactory.Panel(parent, "ExecutionSpeed", new Vector2(0, 0.04f),
                new Vector2(0.17f, 0.98f), Color.clear);
            AddTabIcon(terminal, ArtLibrary.Load("tab_icons").texture, (int)BottomTab.Program);
            var badge = UiFactory.Panel(terminal, "Clock", new Vector2(0.53f, 0.03f),
                new Vector2(0.98f, 0.55f), Color.clear).gameObject.AddComponent<Image>();
            DrawClock(badge);
        }

        static void DrawClock(Image badge)
        {
            const int size = 64;
            var face = new Texture2D(size, size, TextureFormat.RGBA32, false);
            face.wrapMode = TextureWrapMode.Clamp;
            Color ink = new Color32(19, 23, 31, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - 31.5f, dy = y - 31.5f;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);
                    bool hand = (Mathf.Abs(dx) <= 3 && dy >= -3 && dy <= 18)
                        || (dx >= 0 && dx <= 14 && Mathf.Abs(dy + dx * 0.55f) <= 3);
                    Color color = hand || radius > 26 ? ink : radius > 21 ? UiFactory.Accent : UiFactory.TextMain;
                    color.a = Mathf.Clamp01(32 - radius);
                    face.SetPixel(x, y, color);
                }
            }
            face.Apply(false, true);
            badge.sprite = Sprite.Create(face, new Rect(0, 0, size, size), Vector2.one * 0.5f);
            badge.preserveAspect = true;
            badge.raycastTarget = false;
        }

        void SelectTab(BottomTab tab)
        {
            _upgradeTab.gameObject.SetActive(tab == BottomTab.Upgrade);
            _programTab.gameObject.SetActive(tab == BottomTab.Program);
            for (int i = 0; i < _nav.Length; i++)
            {
                bool selected = i == (int)tab;
                _nav[i].color = selected ? UiFactory.PanelMid : UiFactory.PanelDark;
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

            BuildProgress(_upgradeTab);
            for (int i = 0; i < Groups.Length; i++)
            {
                int group = i;
                _filters[i] = UiFactory.TextButton(_upgradeTab, Groups[i], Groups[i], 32,
                    UiFactory.PanelMid, () => SelectGroup(group), new Vector2(i * 0.25f + 0.006f, 0.01f),
                    new Vector2((i + 1) * 0.25f - 0.006f, 0.17f), out _);
                _battleLists[i] = BuildUpgradeList(_upgradeTab, i, false);
            }
            SelectGroup(0);
        }

        void SelectGroup(int group)
        {
            for (int i = 0; i < Groups.Length; i++)
            {
                _battleLists[i].parent.gameObject.SetActive(group == i);
                _filters[i].image.color = group == i ? UiFactory.AccentDim : UiFactory.PanelDark;
            }
        }

        void BuildProgress(Transform parent)
        {
            var bar = UiFactory.Panel(parent, "BunkerXp", new Vector2(0.012f, 1), new Vector2(0.63f, 1),
                UiFactory.PanelDark, new Vector2(0, -78), new Vector2(0, -4));
            _battleFill = UiFactory.Panel(bar, "Progress", Vector2.zero, Vector2.one, UiFactory.AccentDim);
            _battleXp = Fit(UiFactory.Label(bar, "Level", "", 30, TextAnchor.MiddleCenter,
                UiFactory.TextMain, Vector2.zero, Vector2.one));
            _xpButton = UiFactory.TextButton(parent, "BuyXp", "", 30, UiFactory.Accent,
                () => _callbacks.OnBuyXp(), new Vector2(0.64f, 1), new Vector2(0.988f, 1),
                out _xpCost, new Vector2(0, -78), new Vector2(0, -4));
            _xpButton.gameObject.AddComponent<PricePress>().Initialize(_xpButton.image.rectTransform);
            AddIcon(_xpButton.transform, Icon.Scrap, 0.03f, 0.13f, 0.22f, 0.87f);
            _xpCost.rectTransform.anchorMin = new Vector2(0.22f, 0);
            Fit(_xpCost).color = UiFactory.PanelDark;
        }

        const float UpgradeRowHeight = 120f;
        const int UpgradeColumns = 2;

        RectTransform BuildUpgradeList(Transform parent, int group, bool permanent)
        {
            var content = UiFactory.ScrollView(parent, Groups[group],
                new Vector2(0.012f, permanent ? 0 : 0.18f), new Vector2(0.988f, 1), 0);
            if (!permanent) ((RectTransform)content.parent).offsetMax = new Vector2(0, -82);
            int index = 0;
            for (int i = 0; i < Stats.Length; i++)
                if (Group(i) == group)
                    (permanent ? _permanent : _upgrades)[i] = BuildUpgradeCard(content, index++, i, permanent);
            return content;
        }

        UpgradeRow BuildUpgradeCard(Transform parent, int index, int statIndex, bool permanent)
        {
            var (kind, _, icon) = Stats[statIndex];
            int column = index % UpgradeColumns;
            float top = -(index / UpgradeColumns) * UpgradeRowHeight - (permanent ? 12f : 0f);
            var card = UiFactory.Panel(parent, (permanent ? "GoldUpgrade_" : "Upgrade_") + kind,
                new Vector2((float)column / UpgradeColumns, 1), new Vector2((column + 1f) / UpgradeColumns, 1),
                UiFactory.PanelMid,
                new Vector2(5, top - UpgradeRowHeight + 4), new Vector2(-5, top - 4));
            var badge = UiFactory.Panel(card, "Badge", new Vector2(0.022f, 0.125f),
                new Vector2(0.194f, 0.91f), UiFactory.PanelDark);
            AddIcon(badge, icon, 0.04f, 0.04f, 0.96f, 0.96f);
            var row = new UpgradeRow { Card = card };
            row.Title = Fit(UiFactory.Label(card, "Stat", Stats[statIndex].name, 30, TextAnchor.MiddleLeft, UiFactory.TextMain,
                new Vector2(0.215f, 0.50f), new Vector2(0.625f, 0.94f)));
            row.Value = Fit(UiFactory.Label(card, "Value", "", 30, TextAnchor.MiddleLeft,
                new Color32(167, 228, 248, 255), new Vector2(0.215f, 0.07f), new Vector2(0.625f, 0.50f)));
            var price = UiFactory.Panel(card, "Price", new Vector2(0.64f, 0.10f),
                new Vector2(0.975f, 0.90f), UiFactory.Accent);
            row.Price = price.GetComponent<Image>();
            AddIcon(price, permanent ? Icon.Gold : Icon.Scrap, 0.04f, 0.12f, 0.34f, 0.88f);
            row.Cost = Fit(UiFactory.Label(price, "Cost", "", 33, TextAnchor.MiddleCenter, UiFactory.PanelDark,
                new Vector2(0.35f, 0.05f), new Vector2(0.96f, 0.95f)));
            if (permanent)
            {
                row.Purchase = price.gameObject.AddComponent<Button>();
                row.Purchase.targetGraphic = row.Price;
                row.Purchase.onClick.AddListener(() => _callbacks.OnBuyPermanentUpgrade(kind));
            }
            else
            {
                var button = card.gameObject.AddComponent<Button>();
                button.targetGraphic = card.GetComponent<Image>();
                card.gameObject.AddComponent<HoldRepeatButton>().Initialize(() => _callbacks.OnUpgrade(kind));
            }
            (permanent ? price : card).gameObject.AddComponent<PricePress>().Initialize(price);
            return row;
        }

        void BuildSlotAdjustButton(Transform bar, int delta, float x)
        {
            bool plus = delta > 0;
            var center = new Vector2(x, 0.5f);
            var key = UiFactory.Panel(bar, plus ? "SlotPlus" : "SlotMinus", center, center,
                plus ? UiFactory.AccentDim : UiFactory.PanelMid, new Vector2(-46, -46), new Vector2(46, 46));
            var button = key.gameObject.AddComponent<Button>();
            button.targetGraphic = key.GetComponent<Image>();
            button.onClick.AddListener(() => _callbacks.OnResizeSlots(delta));
            key.gameObject.AddComponent<PricePress>().Initialize(key);

            void Stroke(float w, float h)
            {
                var axis = new Vector2(0.5f, 0.52f);
                var line = UiFactory.Panel(key, "Stroke", axis, axis, Color.clear,
                    new Vector2(-w, -h), new Vector2(w, h)).gameObject.AddComponent<Image>();
                line.color = UiFactory.TextMain;
                line.raycastTarget = false;
            }
            Stroke(20, 4);
            if (plus) Stroke(4, 20);
        }

        void BuildProgramTab(Transform panel)
        {
            _programTab = UiFactory.Panel(panel, "ProgramTab",
                Vector2.zero, Vector2.one, Color.clear);

            const float controlsHeight = 132f;
            var bar = UiFactory.Panel(_programTab, "SlotControlBar",
                new Vector2(0, 1), Vector2.one, UiFactory.PanelDark,
                new Vector2(0, -controlsHeight), Vector2.zero);
            Fit(UiFactory.Label(bar, "Title", "프리셋", 39, TextAnchor.MiddleLeft, UiFactory.TextMain,
                new Vector2(.04f, 0), new Vector2(.2f, 1)));
            for (int i = 0; i < _presetButtons.Length; i++)
            {
                int index = i;
                var anchor = new Vector2(.245f + .115f * i, .5f);
                var button = UiFactory.TextButton(bar, "Preset" + (i + 1), (i + 1).ToString(), 38,
                    UiFactory.PanelMid, () => _callbacks.OnSelectPreset(index), anchor, anchor,
                    out _presetLabels[i], new Vector2(-48, -46), new Vector2(48, 46));
                _presetButtons[i] = button;
                button.gameObject.AddComponent<PricePress>().Initialize((RectTransform)button.transform);
            }
            BuildSlotAdjustButton(bar, -1, 0.67f);
            _slotCountText = Fit(UiFactory.Label(bar, "SlotCount", "", 34, TextAnchor.MiddleCenter,
                UiFactory.TextMain, new Vector2(0.72f, 0), new Vector2(0.86f, 1)));
            BuildSlotAdjustButton(bar, 1, 0.91f);

            _slotArea = UiFactory.ScrollView(_programTab, "SlotArea",
                Vector2.zero, Vector2.one, SlotRowHeight);
            var viewport = (RectTransform)_slotArea.parent;
            viewport.offsetMax = new Vector2(0, -controlsHeight);
            _slotCapacity = _routines.Slots.Length;
            RebuildSlots();
        }

        static void AddSafetyBand(Transform parent, float y)
        {
            var band = UiFactory.Panel(parent, "SafetyBand", new Vector2(0, y), new Vector2(1, y),
                Color.clear, new Vector2(0, -9), new Vector2(0, 9));
            var texture = new Texture2D(48, 18, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Repeat;
            for (int i = 0; i < 48; i++)
                for (int j = 0; j < 18; j++)
                    texture.SetPixel(i, j, (i - j + 48) % 48 < 24 ? UiFactory.Accent : UiFactory.PanelDark);
            texture.Apply(false, true);
            var stripes = band.gameObject.AddComponent<RawImage>();
            stripes.texture = texture;
            stripes.uvRect = new Rect(0, 0, 22, 1);
            stripes.raycastTarget = false;
        }

        static void AddCampBackdrop(RectTransform parent)
        {
            var camp = UiFactory.Panel(parent, "CampBackdrop", new Vector2(0, 0.12f),
                new Vector2(1, 0.12f), Color.clear);
            var image = camp.gameObject.AddComponent<Image>();
            image.sprite = ArtLibrary.Load("camp_hills");
            image.color = new Color32(154, 182, 187, 155);
            image.raycastTarget = false;
            camp.pivot = new Vector2(0.5f, 0);
            var aspect = camp.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
            aspect.aspectRatio = image.sprite.rect.width / image.sprite.rect.height;
            var fade = UiFactory.Panel(camp, "Fade", Vector2.zero, Vector2.one, Color.clear);
            var mask = fade.gameObject.AddComponent<Image>();
            var tex = new Texture2D(2, 64, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < 64; y++)
            {
                var color = UiFactory.PanelDark;
                color.a = Mathf.Max(Mathf.SmoothStep(0, 1, y / 51f), 1f - Mathf.Clamp01(y / 6f));
                tex.SetPixel(0, y, color);
                tex.SetPixel(1, y, color);
            }
            tex.Apply(false, true);
            mask.sprite = Sprite.Create(tex, new Rect(0, 0, 2, 64), Vector2.zero);
            mask.raycastTarget = false;
        }

        sealed class BunkerPortrait
        {
            public readonly RectTransform Stage;
            readonly Image _body, _cap;
            readonly Image _barrel;
            const float GunAngle = -166;
            readonly float _scale;
            int _level = -1;

            public BunkerPortrait(Transform parent, Vector2 anchor, float width)
            {
                Stage = UiFactory.Panel(parent, "Bunker", anchor, anchor, Color.clear);
                Stage.sizeDelta = new Vector2(width, width);
                _scale = width / 512;
                _body = Layer("Shell");
                _cap = Layer("Cap");
                _barrel = Layer("MainBarrel");
                _barrel.rectTransform.localEulerAngles = new Vector3(0, 0, GunAngle);
            }

            Image Layer(string name)
            {
                var rt = UiFactory.Panel(Stage, name, Vector2.one * .5f, Vector2.one * .5f, Color.clear);
                var image = rt.gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                return image;
            }

            void Set(Image layer, int index)
            {
                var part = BunkerArt.Get(index);
                layer.sprite = part.sprite;
                layer.rectTransform.sizeDelta = new Vector2(part.w, part.h) * _scale;
                layer.rectTransform.anchoredPosition = part.Center * _scale;
            }

            public void Show(int level)
            {
                if (_level == level) return;
                _level = level;
                Set(_body, BunkerArt.Body(level));
                Set(_cap, BunkerArt.Cap(level));
                Vector2 direction = Quaternion.Euler(0, 0, GunAngle) * Vector3.right;
                Set(_barrel, BunkerArt.Barrel(level));
                var pose = BunkerArt.GunPose(level, direction, 0);
                _barrel.rectTransform.anchoredPosition = pose.center * _scale;
                _barrel.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, (pose.width + 4) * _scale);
            }
        }

        BunkerPortrait _homeBunker, _previewBunker;
        RectTransform _assembly;
        Text _assemblyTitle, _assemblyPart, _assemblyUnlocks;
        readonly RectTransform[] _sparks = new RectTransform[8];
        float _installTime;
        int _upgradeLevel;

        void BuildAssembly(Transform root)
        {
            _assembly = UiFactory.Panel(root, "Assembly", Vector2.zero, Vector2.one, new Color(0, 0, 0, 0.75f));
            var close = _assembly.gameObject.AddComponent<Button>();
            close.transition = Selectable.Transition.None;
            close.onClick.AddListener(() => _assembly.gameObject.SetActive(false));
            var card = UiFactory.Panel(_assembly, "Upgrade", new Vector2(0.06f, 0.5f),
                new Vector2(0.94f, 0.5f), UiFactory.PanelMid, new Vector2(0, -520), new Vector2(0, 520));
            Text Line(string id, string label, int size, float bottom, float top, Color color) =>
                Fit(UiFactory.Label(card, id, label, size, TextAnchor.MiddleCenter, color,
                    new Vector2(0.025f, bottom), new Vector2(0.975f, top)));
            _assemblyTitle = Line("Level", "", 54, 0.86f, 0.99f, UiFactory.TextMain);
            var field = UiFactory.Panel(card, "Field", new Vector2(0.03f, 0.405f),
                new Vector2(0.97f, 0.86f), new Color32(206, 159, 111, 255));
            _previewBunker = new BunkerPortrait(field, new Vector2(0.5f, 0.55f), 780);
            for (int i = 0; i < _sparks.Length; i++)
            {
                var spark = UiFactory.Panel(_previewBunker.Stage, "Spark", Vector2.one * .5f,
                    Vector2.one * .5f, Color.clear);
                spark.gameObject.AddComponent<Image>().color = UiFactory.TextMain;
                spark.sizeDelta = new Vector2(24, 7);
                spark.localEulerAngles = Vector3.forward * (i * 45);
                _sparks[i] = spark;
            }
            _assemblyPart = Line("Part", "", 43, 0.307f, 0.4f, UiFactory.Accent);
            _assemblyUnlocks = Line("Unlocks", "", 36, 0.11f, 0.302f, UiFactory.TextMain);
            Line("Continue", "탭하여 계속하기", 30, 0.012f, 0.1f, UiFactory.TextDim);
            _assembly.gameObject.SetActive(false);
        }

        public void ShowAssembly(int level)
        {
            _upgradeLevel = level;
            _assemblyTitle.text = $"기지 Lv.{level} 강화 완료";
            _assemblyPart.text = BunkerArt.Get(BunkerArt.Body(level)).name + " 완성";
            var upgrades = new List<string>();
            var blocks = new List<string>();
            foreach (var stat in Stats)
                if (SimBalance.UnlockLevel(stat.kind) == level) upgrades.Add(stat.name);
            foreach (var cmd in BlockPickerCommands)
                if (Simulator.TryUpgradeOf(cmd, out var kind) && SimBalance.UnlockLevel(kind) == level)
                    blocks.Add(CommandName(cmd));
            string names = string.Join("  ·  ", upgrades);
            _assemblyUnlocks.text = upgrades.Count == blocks.Count && upgrades.TrueForAll(blocks.Contains)
                ? $"강화와 프로그래밍 블록 해금\n<size=46>{names}</size>"
                : $"새 강화    {names}\n새 블록    {string.Join("  ·  ", blocks)}";
            _assembly.gameObject.SetActive(true);
            AnimateAssembly(0);
        }

        void AnimateAssembly(float time)
        {
            _installTime = time;
            const float change = .18f;
            float before = Mathf.Clamp01(time / change);
            float after = Mathf.Clamp01((time - change) / .42f);
            _previewBunker.Show(time < change ? _upgradeLevel - 1 : _upgradeLevel);
            float pulse = Mathf.Sin(after * Mathf.PI * 2) * (1 - after);
            float squash = before * before * (1 - after) * (1 - after);
            _previewBunker.Stage.localScale = new Vector3(1 + .05f * squash, 1 - .11f * squash + .17f * pulse, 1);
            for (int i = 0; i < _sparks.Length; i++)
            {
                var spark = _sparks[i];
                float a = (i + .5f) * Mathf.PI / 4;
                spark.anchoredPosition = new Vector2(Mathf.Cos(a) * 290, Mathf.Sin(a) * 165) * (1 + .22f * after);
                spark.localScale = Vector3.one * Mathf.Sin(after * Mathf.PI);
            }
            _assemblyUnlocks.gameObject.SetActive(time >= change);
        }

        void BuildLobby(Transform root)
        {
            _lobbyPanel = UiFactory.Panel(root, "Lobby", Vector2.zero, Vector2.one, Color.clear);
            _lobbyPanel.gameObject.AddComponent<Image>().color = UiFactory.PanelDark;
            float height = Mathf.Max(1, Screen.height);
            float bottom = Screen.safeArea.yMin / height;
            float topEdge = Screen.safeArea.yMax / height;
            float barTop = bottom + 0.09f;
            var top = UiFactory.Panel(_lobbyPanel, "Wallet", new Vector2(0, topEdge - 0.08f),
                new Vector2(1, topEdge), UiFactory.PanelMid);
            var crest = UiFactory.Panel(top, "Emblem", new Vector2(0.018f, 0.15f),
                new Vector2(0.111f, 0.85f), UiFactory.PanelDark);
            AddIcon(crest, Icon.Armor, 0.06f, 0.06f, 0.94f, 0.94f);
            _lobbyTitle = Fit(UiFactory.Label(top, "Title", "벙커 기지", 42, TextAnchor.MiddleLeft,
                UiFactory.TextMain, new Vector2(0.13f, 0), new Vector2(0.46f, 1)));
            _lobbyGold = Resource(top, Icon.Gold, 0.49f, 0.29f);
            _lobbyRed = Resource(top, Icon.RedCoin, 0.68f, 0.29f);
            var settings = UiFactory.TextButton(top, "Settings", "", 32, UiFactory.PanelDark, OpenSettings,
                new Vector2(0.875f, 0.15f), new Vector2(0.975f, 0.85f), out _);
            AddIcon(settings.transform, Icon.Settings, 0.08f, 0.08f, 0.92f, 0.92f);

            var body = UiFactory.Panel(_lobbyPanel, "LobbyBody", new Vector2(0, barTop),
                new Vector2(1, topEdge - 0.08f), Color.clear);
            _lobbyHome = UiFactory.Panel(body, "Home", Vector2.zero, Vector2.one, UiFactory.PanelMid);
            var sky = UiFactory.Panel(_lobbyHome, "Sky", new Vector2(0, 0.36f), Vector2.one, Color.clear);
            var clouds = sky.gameObject.AddComponent<RawImage>();
            var art = UiFactory.Panel(sky, "Camp", Vector2.zero, Vector2.one, Color.clear);
            var camp = art.gameObject.AddComponent<Image>();
            camp.sprite = ArtLibrary.Load("camp_hills");
            clouds.texture = camp.sprite.texture;
            clouds.uvRect = new Rect(0, 0.995f, 1, 0.004f);
            clouds.raycastTarget = false;
            camp.preserveAspect = true;
            art.pivot = new Vector2(0.5f, 0);
            art.anchorMax = Vector2.right;
            var fit = art.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
            fit.aspectRatio = 1.5f;
            _homeBunker = new BunkerPortrait(art, new Vector2(0.5f, 0.285f), 635);
            for (int side = 0; side < 2; side++)
            {
                var walker = UiFactory.Panel(art, "Walker", new Vector2(side == 0 ? 0.06f : 0.77f, 0.085f),
                    new Vector2(side == 0 ? 0.23f : 0.94f, 0.44f), Color.clear).gameObject.AddComponent<Image>();
                walker.sprite = ArtLibrary.Load(side == 0 ? "walker_a" : "walker_b");
                walker.preserveAspect = true;
                walker.raycastTarget = false;
                if (side == 1) walker.rectTransform.localScale = new Vector3(-1, 1, 1);
            }
            var title = Fit(UiFactory.Label(sky, "GameTitle", "좀비 벙커 디펜스", 77,
                TextAnchor.MiddleCenter, UiFactory.TextMain, new Vector2(0.04f, 0.72f), new Vector2(0.96f, 0.94f)));
            var outline = title.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(45, 30, 25, 255);
            outline.effectDistance = new Vector2(5, -6);
            _lastRun = Fit(UiFactory.Label(_lobbyHome, "LastRun", "", 34, TextAnchor.MiddleCenter,
                UiFactory.Accent, new Vector2(0.025f, 0.18f), new Vector2(0.975f, 0.255f)));
            var start = UiFactory.TextButton(_lobbyHome, "StartSession", "전투 시작", 58,
                UiFactory.Accent, () => _callbacks.OnStartSession(),
                new Vector2(0.27f, 0.055f), new Vector2(0.73f, 0.18f), out var startText);
            startText.color = UiFactory.PanelDark;
            AddIcon(start.transform, Icon.FastForward, 0.78f, 0.24f, 0.95f, 0.76f);
            startText.rectTransform.anchorMax = new Vector2(0.88f, 1);
            AddSafetyBand(_lobbyHome, 0.36f);
            var passButton = UiFactory.TextButton(_lobbyHome, "WavePass", "웨이브 패스", 36,
                new Color32(44, 103, 144, 255), () => SelectLobbyTab(LobbyTab.WavePass),
                new Vector2(0.32f, 0.259f), new Vector2(0.68f, 0.337f), out var passLabel);
            Fit(passLabel);
            _passAlert = UiFactory.Panel(passButton.transform, "Available", new Vector2(1, 1),
                Vector2.one, UiFactory.WarningButton, new Vector2(-43, -42), new Vector2(10, 11));
            Fit(UiFactory.Label(_passAlert, "Notice", "!", 37, TextAnchor.MiddleCenter,
                UiFactory.TextMain, Vector2.zero, Vector2.one));
            _lobbyNav = UiFactory.Panel(_lobbyPanel, "LobbyTabs", new Vector2(0, bottom),
                new Vector2(1, barTop), UiFactory.PanelDark);
            BuildLobbyButton(LobbyTab.Program, "프로그래밍", 0.025f, 0.31f);
            BuildLobbyButton(LobbyTab.Base, "업그레이드", 0.325f, 0.675f);
            BuildLobbyButton(LobbyTab.Automation, "자동화", 0.69f, 0.975f);
            var cash = UiFactory.TextButton(_lobbyHome, "Cash", "상점", 31, new Color32(81, 68, 105, 255),
                () => SelectLobbyTab(LobbyTab.Cash), new Vector2(0.044f, 0.055f),
                new Vector2(0.218f, 0.18f), out var cashLabel);
            cashLabel.rectTransform.anchorMax = new Vector2(1, 0.34f);
            Fit(cashLabel).color = UiFactory.TextMain;
            AddSupplyIcon(UiFactory.Panel(cash.transform, "Supply", new Vector2(0.1f, 0.32f),
                new Vector2(0.9f, 0.98f), Color.clear));

            _exitBar = UiFactory.Panel(_lobbyPanel, "ExitBar", new Vector2(0, bottom),
                new Vector2(1, barTop), UiFactory.PanelDark);
            UiFactory.TextButton(_exitBar, "Exit", "나가기", 40, UiFactory.WarningButton,
                () => SelectLobbyTab(LobbyTab.Home), new Vector2(0.32f, 0.11f), new Vector2(0.68f, 0.89f), out _);

            _lobbyContent = UiFactory.Panel(body, "LobbyContent", Vector2.zero, Vector2.one, UiFactory.PanelDark);
            _lobbyContent.GetComponent<Image>().sprite = null;
            AddCampBackdrop(_lobbyContent);
            _shop = UiFactory.Panel(_lobbyContent, "Shop", Vector2.zero, Vector2.one, Color.clear);
            for (int i = 0; i < Groups.Length; i++)
            {
                var page = BuildCategory((LobbyTab)((int)LobbyTab.Base + i), Groups[i]);
                if (i == 0)
                {
                    BuildBaseLevel(page);
                    page = UiFactory.Panel(page, "Upgrades", Vector2.zero, Vector2.one,
                        Color.clear, Vector2.zero, new Vector2(0, -144));
                }
                _goldLists[i] = BuildUpgradeList(page, i, true);
            }
            var automation = BuildCategory(LobbyTab.Automation, "자동화");
            _speedRow = AutomationRow(automation, "AutoExecutionSpeed", "자동 실행 속도", 16,
                null, () => _callbacks.OnBuyAutoExecutionSpeed());
            _rewardRow = AutomationRow(automation, "OfflineReward", "잠수 보상", 270,
                Icon.Gold, () => _callbacks.OnBuyOffline(OfflineUpgrade.Reward));
            _timeRow = AutomationRow(automation, "OfflineTime", "최대 잠수 시간", 444,
                Icon.FastForward, () => _callbacks.OnBuyOffline(OfflineUpgrade.Time));
            BuildCashShop();
            BuildWavePass();
            _autoInterval = Fit(UiFactory.Label(automation, "SlotInterval", "", 34,
                TextAnchor.MiddleCenter, UiFactory.TextMain, new Vector2(0.04f, 1), new Vector2(0.96f, 1),
                new Vector2(0, -260), new Vector2(0, -184)));
        }

        (Button buy, Text price, Text value) AutomationRow(Transform parent, string id, string title,
            float top, Icon? icon, Action purchase)
        {
            var row = UiFactory.Panel(parent, id, new Vector2(0.025f, 1), new Vector2(0.975f, 1),
                UiFactory.PanelMid, new Vector2(0, -top - 158), new Vector2(0, -top));
            if (icon == null) AddExecutionSpeedIcon(row);
            else if (icon == Icon.FastForward)
                DrawClock(UiFactory.Panel(row, "Clock", new Vector2(0.03f, 0.18f),
                    new Vector2(0.14f, 0.82f), Color.clear).gameObject.AddComponent<Image>());
            else AddIcon(row, icon.Value, 0.025f, 0.12f, 0.15f, 0.88f);
            Fit(UiFactory.Label(row, "Title", title, 35, TextAnchor.MiddleLeft,
                UiFactory.TextMain, new Vector2(0.18f, 0.48f), new Vector2(0.66f, 0.94f)));
            var value = Fit(UiFactory.Label(row, "Rate", "", 32, TextAnchor.MiddleLeft,
                new Color32(167, 228, 248, 255), new Vector2(0.18f, 0.08f), new Vector2(0.66f, 0.49f)));
            var buy = UiFactory.TextButton(row, "Price", "", 36, UiFactory.Accent,
                () => purchase(), new Vector2(0.68f, 0.14f), new Vector2(0.975f, 0.86f), out var price);
            buy.gameObject.AddComponent<PricePress>().Initialize(buy.image.rectTransform);
            AddIcon(buy.transform, Icon.RedCoin, 0.08f, 0.16f, 0.4f, 0.84f);
            price.rectTransform.anchorMin = new Vector2(0.4f, 0);
            Fit(price).color = UiFactory.PanelDark;
            return (buy, price, value);
        }

        static void UpdateRow((Button buy, Text price, Text value) row, int coins, int cost, string value)
        {
            row.buy.interactable = cost > 0 && coins >= cost;
            row.price.text = cost == 0 ? "MAX" : cost.ToString();
            row.value.text = value;
        }

        void BuildWavePass()
        {
            _wavePass = UiFactory.Panel(_lobbyContent, "WavePass", Vector2.zero, Vector2.one, Color.clear);
            var header = UiFactory.Panel(_wavePass, "Header", new Vector2(0.03f, 0.88f),
                new Vector2(0.97f, 0.99f), UiFactory.PanelMid);
            Text Heading(string name, string title, float x, Color color) =>
                Fit(UiFactory.Label(header, name, title, 38, TextAnchor.MiddleCenter, color,
                    new Vector2(x - 0.15f, 0.05f), new Vector2(x + 0.15f, 0.95f)));
            Heading("Free", "무료 보상", 0.2f, new Color32(157, 221, 255, 255));
            _bestWave = Heading("Record", "", 0.5f, UiFactory.TextMain);
            Heading("Premium", "프리미엄\n준비 중", 0.8f, UiFactory.Accent);

            _passContent = UiFactory.ScrollView(_wavePass, "Rewards", new Vector2(0.03f, 0.02f),
                new Vector2(0.97f, 0.88f), SimBalance.PassCount * PassRowHeight);
            UiFactory.Panel(_passContent, "FreeLane", Vector2.zero, new Vector2(0.49f, 1),
                new Color32(31, 51, 71, 255));
            UiFactory.Panel(_passContent, "PremiumLane", new Vector2(0.51f, 0), Vector2.one,
                new Color32(89, 65, 36, 255));
            _passProgress = UiFactory.Panel(_passContent, "Progress", new Vector2(0.49f, 0),
                new Vector2(0.51f, 0), Color.clear);
            _passProgress.gameObject.AddComponent<Image>().color = new Color32(81, 202, 244, 255);
            for (int i = 0; i < _passRows.Length; i++)
            {
                int index = i;
                float bottom = i * PassRowHeight;
                var row = UiFactory.Panel(_passContent, "Wave" + ((i + 1) * SimBalance.PassStep),
                    Vector2.zero, Vector2.right, Color.clear, new Vector2(0, bottom),
                    new Vector2(0, bottom + PassRowHeight));
                var free = UiFactory.Panel(row, "Free", new Vector2(0.067f, 0.065f),
                    new Vector2(0.332f, 0.935f), UiFactory.PanelMid);
                var premium = UiFactory.Panel(row, "Premium", new Vector2(0.668f, 0.065f),
                    new Vector2(0.933f, 0.935f), new Color32(140, 98, 43, 255));
                var button = free.gameObject.AddComponent<Button>();
                button.targetGraphic = free.GetComponent<Image>();
                button.onClick.AddListener(() => _callbacks.OnClaimPass(index));
                button.gameObject.AddComponent<PricePress>().Initialize(free);
                var state = Reward(free, false);
                Reward(premium, true).text = "잠김";
                var marker = UiFactory.Panel(row, "Milestone", new Vector2(0.394f, 0.3f),
                    new Vector2(0.606f, 0.7f), UiFactory.PanelDark);
                Fit(UiFactory.Label(marker, "WaveNumber", ((i + 1) * SimBalance.PassStep).ToString(),
                    48, TextAnchor.MiddleCenter, UiFactory.TextMain, Vector2.zero, Vector2.one));
                _passRows[i] = (button, state, marker.GetComponent<Image>());

                Text Reward(Transform card, bool paid)
                {
                    var reward = SimBalance.PassReward(index, paid);
                    AddIcon(card, reward.red ? Icon.RedCoin : Icon.Gold, 0.24f, 0.49f, 0.76f, 0.95f);
                    Fit(UiFactory.Label(card, "Amount", $"×{reward.amount}", 39, TextAnchor.MiddleCenter,
                        UiFactory.TextMain, new Vector2(0, 0.26f), new Vector2(1, 0.55f)));
                    return Fit(UiFactory.Label(card, "Status", "", 32, TextAnchor.MiddleCenter,
                        UiFactory.TextDim, new Vector2(0, 0.035f), new Vector2(1, 0.29f)));
                }
            }
        }

        void RefreshWavePass(in BunkerState s)
        {
            _bestWave.text = $"최고 웨이브\n{s.HighestWave}";
            float progress = s.HighestWave / (float)SimBalance.PassStep;
            _passProgress.anchorMax = new Vector2(0.51f, Mathf.Clamp01((progress - 0.5f) / _passRows.Length));
            bool available = false;
            for (int i = 0; i < _passRows.Length; i++)
            {
                var row = _passRows[i];
                bool reached = progress >= i + 1;
                bool claimed = s.PassClaimed(i);
                bool ready = reached && !claimed;
                available |= ready;
                row.free.interactable = ready;
                row.free.image.color = ready ? new Color32(38, 115, 155, 255) : UiFactory.PanelMid;
                row.status.text = claimed ? "수령 완료" : ready ? "받기" : "잠김";
                row.status.color = claimed ? UiFactory.HpGreen : ready ? UiFactory.Accent : UiFactory.TextDim;
                row.milestone.color = reached ? new Color32(39, 122, 164, 255) : UiFactory.PanelDark;
            }
            _passAlert.gameObject.SetActive(available);
        }

        void OpenWavePass()
        {
            Canvas.ForceUpdateCanvases();
            var scroll = _passContent.parent.GetComponent<ScrollRect>();
            scroll.StopMovement();
            float range = _passContent.rect.height - scroll.viewport.rect.height;
            int first = Array.FindIndex(_passRows, row => row.free.interactable);
            if (first < 0) first = _lastState.HighestWave / SimBalance.PassStep - 1;
            scroll.verticalNormalizedPosition = range > 0 ? Mathf.Clamp01(first * PassRowHeight / range) : 0;
        }

        void BuildCashShop()
        {
            _cashShop = UiFactory.Panel(_lobbyContent, "CashShop", Vector2.zero, Vector2.one, Color.clear);
            var special = CashPage(0, "스페셜 상품", 1430);
            var limited = CashPage(1, "기간 상품", 938);
            var currency = CashPage(2, "레드코인", 1190);
            CashHeader(special, 18, "영구 혜택");
            var pass = CashCard(special, "OfflinePass", 108, 390, new Color32(91, 74, 126, 255));
            var banner = UiFactory.Panel(pass, "Banner", new Vector2(0.016f, 0.32f),
                new Vector2(0.984f, 0.965f), new Color32(40, 51, 60, 255));
            var art = UiFactory.Panel(banner, "Supply", new Vector2(0.012f, 0.06f),
                new Vector2(0.32f, 0.97f), Color.clear);
            AddSupplyIcon(art);
            Fit(UiFactory.Label(banner, "Title", "잠수 보상 영구 2배권", 54, TextAnchor.MiddleLeft,
                UiFactory.Accent, new Vector2(0.34f, 0.52f), new Vector2(0.98f, 0.91f)));
            Fit(UiFactory.Label(banner, "Benefit", "잠수 중 획득하는 골드와 레드코인 2배", 33,
                TextAnchor.MiddleLeft, UiFactory.TextMain, new Vector2(0.34f, 0.16f), new Vector2(0.98f, 0.51f)));
            AddSafetyBand(pass, 0.32f);
            _passRate = Fit(UiFactory.Label(pass, "Rate", "", 34, TextAnchor.MiddleLeft,
                new Color32(167, 228, 248, 255), new Vector2(0.048f, 0.035f), new Vector2(0.68f, 0.275f)));
            CashStatus(pass, 0.704f, 0.052f, 0.97f, 0.258f);
            CashHeader(special, 538, "보급 패키지");
            Bundle(628, "신입 지휘관 팩", "골드 500   ·   레드코인 5", Icon.Armor, new Color32(48, 88, 117, 255));
            Bundle(1020, "벙커 지원 팩", "골드 2,000   ·   레드코인 20", Icon.Capacity, new Color32(66, 91, 71, 255));
            CashHeader(limited, 18, "일일 한정");
            int[] amounts = { 100, 300, 600, 1, 3, 6 };
            for (int i = 0; i < amounts.Length; i++)
            {
                bool gold = i < 3;
                float x = (i % 3) / 3f;
                float y = -108 - i / 3 * 408;
                var card = UiFactory.Panel(limited, "Daily" + i, new Vector2(x, 1), new Vector2(x + 1f / 3, 1),
                    new Color32(48, 75, 97, 255), new Vector2(9, y - 392), new Vector2(-9, y));
                Fit(UiFactory.Label(card, "Title", gold ? "골드 보급" : "레드코인 보급", 35, TextAnchor.MiddleCenter,
                    UiFactory.TextMain, new Vector2(0, 0.8f), new Vector2(1, 0.98f)));
                AddIcon(card, gold ? Icon.Gold : Icon.RedCoin, 0.24f, 0.44f, 0.76f, 0.8f);
                Fit(UiFactory.Label(card, "Amount", amounts[i].ToString(), 43, TextAnchor.MiddleCenter,
                    UiFactory.Accent, new Vector2(0, 0.28f), new Vector2(1, 0.47f)));
                CashStatus(card, 0.08f, 0.055f, 0.92f, 0.26f);
            }
            int[] packs = { 10, 30, 60, 120, 300, 600 };
            for (int i = 0; i < packs.Length; i++)
            {
                var row = CashCard(currency, "Pack" + i, 20 + i * 194, 174, new Color32(59, 64, 89, 255));
                AddIcon(row, Icon.RedCoin, 0.04f, 0.14f, 0.18f, 0.86f);
                Fit(UiFactory.Label(row, "Amount", $"레드코인  {packs[i]}개", 41, TextAnchor.MiddleLeft,
                    UiFactory.TextMain, new Vector2(0.22f, 0.1f), new Vector2(0.68f, 0.9f)));
                CashStatus(row, 0.704f, 0.19f, 0.97f, 0.81f);
            }

            void Bundle(float top, string title, string contents, Icon icon, Color color)
            {
                var card = CashCard(special, title, top, 368, color);
                AddIcon(card, icon, 0.045f, 0.35f, 0.28f, 0.92f);
                Fit(UiFactory.Label(card, "Title", title, 52, TextAnchor.MiddleLeft,
                    UiFactory.TextMain, new Vector2(0.33f, 0.56f), new Vector2(0.97f, 0.94f)));
                Fit(UiFactory.Label(card, "Contents", contents, 37, TextAnchor.MiddleLeft,
                    UiFactory.Accent, new Vector2(0.33f, 0.35f), new Vector2(0.97f, 0.6f)));
                CashStatus(card, 0.704f, 0.05f, 0.97f, 0.3f);
            }
        }

        static RectTransform CashCard(Transform parent, string id, float top, float height, Color color) =>
            UiFactory.Panel(parent, id, new Vector2(0.018f, 1), new Vector2(0.982f, 1), color,
                new Vector2(0, -top - height), new Vector2(0, -top));

        static void CashHeader(Transform parent, float top, string title)
        {
            var bar = CashCard(parent, title, top, 74, UiFactory.PanelMid);
            Fit(UiFactory.Label(bar, "Title", title, 35, TextAnchor.MiddleCenter,
                UiFactory.TextMain, Vector2.zero, Vector2.one));
        }

        static void CashStatus(Transform card, float left, float bottom, float right, float top)
        {
            var status = UiFactory.Panel(card, "Availability", new Vector2(left, bottom),
                new Vector2(right, top), UiFactory.PanelDark);
            Fit(UiFactory.Label(status, "ComingSoon", "준비 중", 35, TextAnchor.MiddleCenter,
                UiFactory.TextDim, Vector2.zero, Vector2.one));
        }

        RectTransform CashPage(int index, string title, int height)
        {
            float width = 1f / _cashTabs.Length;
            var button = UiFactory.TextButton(_cashShop, "Tab" + index, title, 36, UiFactory.PanelMid,
                () => SelectCashPage(index), new Vector2(index * width + 0.012f, 0.012f),
                new Vector2((index + 1) * width - 0.012f, 0.105f), out var label);
            var content = UiFactory.ScrollView(_cashShop, "Page" + index, new Vector2(0.02f, 0.12f),
                new Vector2(0.98f, 0.99f), height);
            _cashTabs[index] = (content, button.image, Fit(label));
            return content;
        }

        void SelectCashPage(int index)
        {
            for (int i = 0; i < _cashTabs.Length; i++)
            {
                var tab = _cashTabs[i];
                bool active = i == index;
                tab.content.parent.gameObject.SetActive(active);
                tab.button.color = active ? UiFactory.Accent : UiFactory.PanelMid;
                tab.label.color = active ? UiFactory.PanelDark : UiFactory.TextMain;
            }
        }

        void AddSupplyIcon(Transform parent)
        {
            AddIcon(parent, Icon.Capacity, 0.01f, 0.12f, 0.91f, 1);
            AddIcon(parent, Icon.RedCoin, 0.51f, 0.16f, 0.98f, 0.71f);
            AddIcon(parent, Icon.Gold, 0.23f, 0.02f, 0.77f, 0.65f);
        }

        void BuildBaseLevel(Transform page)
        {
            var levelBar = UiFactory.Panel(page, "BaseLevel", new Vector2(0.015f, 1),
                new Vector2(0.985f, 1), UiFactory.PanelDark, new Vector2(0, -132), new Vector2(0, -8));
            _baseLevelLabel = Fit(UiFactory.Label(levelBar, "Level", "", 37, TextAnchor.MiddleCenter,
                UiFactory.TextMain, new Vector2(0.02f, 0), new Vector2(0.50f, 1)));
            _baseBuy = UiFactory.TextButton(levelBar, "LevelUp", "", 33, UiFactory.Accent,
                () => _callbacks.OnBuyStartLevel(), new Vector2(0.51f, 0.10f), new Vector2(0.98f, 0.90f), out _baseCost);
            _baseBuy.gameObject.AddComponent<PricePress>().Initialize(_baseBuy.image.rectTransform);
            AddIcon(_baseBuy.transform, Icon.Gold, 0.06f, 0.19f, 0.30f, 0.81f);
            _baseCost.rectTransform.anchorMin = new Vector2(0.31f, 0);
            _baseCost.rectTransform.anchorMax = new Vector2(0.94f, 1);
            Fit(_baseCost).color = UiFactory.PanelDark;
        }

        void BuildLobbyButton(LobbyTab tab, string title, float left, float right)
        {
            bool center = tab == LobbyTab.Base;
            var button = UiFactory.TextButton(_lobbyNav, tab.ToString(), title, 34,
                center ? UiFactory.Accent : UiFactory.PanelMid, () => SelectLobbyTab(tab),
                new Vector2(left, 0.075f), new Vector2(right, center ? 1f : 0.92f), out var label);
            label.rectTransform.anchorMax = new Vector2(1, 0.4f);
            Fit(label).color = center ? UiFactory.PanelDark : UiFactory.TextMain;
            var icon = UiFactory.Panel(button.transform, "IconArea", new Vector2(0, 0.39f), Vector2.one, Color.clear);
            if (tab == LobbyTab.Automation) AddIcon(icon, Icon.RedCoin, 0.25f, 0, 0.75f, 1);
            else AddTabIcon(icon, ArtLibrary.Load("tab_icons").texture,
                (int)(center ? BottomTab.Upgrade : BottomTab.Program));
        }

        RectTransform BuildCategory(LobbyTab tab, string title)
        {
            int index = (int)tab - (int)LobbyTab.Base;
            float width = 1f / _categories.Length;
            var button = UiFactory.TextButton(_shop, tab + "Button", title, 33, UiFactory.PanelMid,
                () => SelectLobbyTab(tab), new Vector2(index * width + 0.012f, 0.012f),
                new Vector2((index + 1) * width - 0.012f, 0.105f), out var label);
            var page = UiFactory.Panel(_shop, tab.ToString(), new Vector2(0.015f, 0.12f),
                new Vector2(0.985f, 0.99f), Color.clear);
            _categories[index] = (page, button.image, label);
            return page;
        }

        void SelectLobbyTab(LobbyTab tab)
        {
            bool home = tab == LobbyTab.Home;
            bool program = tab == LobbyTab.Program;
            bool cash = tab == LobbyTab.Cash;
            bool pass = tab == LobbyTab.WavePass;
            _wavePass.gameObject.SetActive(pass);
            if (pass) OpenWavePass();
            _lobbyTitle.text = home ? "벙커 기지" : program ? "프로그래밍" : cash ? "캐시 상점" : pass ? "웨이브 패스" : "업그레이드";
            _lobbyHome.gameObject.SetActive(home);
            _lobbyNav.gameObject.SetActive(home);
            _exitBar.gameObject.SetActive(!home);
            _lobbyContent.gameObject.SetActive(!home);
            _programTab.gameObject.SetActive(program);
            _cashShop.gameObject.SetActive(cash);
            if (cash) SelectCashPage(0);
            _shop.gameObject.SetActive(!home && !program && !cash && !pass);
            for (int i = 0; i < _categories.Length; i++)
            {
                var category = _categories[i];
                bool selected = i == (int)tab - (int)LobbyTab.Base;
                category.page.gameObject.SetActive(selected);
                category.button.color = selected ? UiFactory.Accent : UiFactory.PanelMid;
                category.label.color = selected ? UiFactory.PanelDark : UiFactory.TextMain;
            }
        }

        void ShowScreen(bool battle)
        {
            AnimateGains(GainSeconds);
            _programTab.SetParent(battle ? _battleContent : _lobbyContent, false);
            _battle.gameObject.SetActive(battle);
            _lobbyPanel.gameObject.SetActive(!battle);
            _simulateHourButton.gameObject.SetActive(battle);
            _returnButton.gameObject.SetActive(battle);
            CloseBlockPicker();
            CloseSettings();
            _cheatPanel.gameObject.SetActive(false);
            if (battle) SelectTab(BottomTab.Upgrade);
            else SelectLobbyTab(LobbyTab.Home);
        }

        /// <summary>
        /// 슬롯 UI를 활성 슬롯 수에 맞춰 조립한다.
        /// 사용 중인 슬롯만 4열(SlotColumns) 스크롤로 표시한다.
        /// </summary>
        public void RebuildSlots()
        {
            for (int i = _slotArea.childCount - 1; i >= 0; i--)
            {
                var child = _slotArea.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }

            if (_shownPreset != _routines.ActivePreset)
            {
                _shownPreset = _routines.ActivePreset;
                _waitingForPreset = _lastState.SessionActive;
                _failedSlot = -1;
                _failCounts = null;
                for (int i = 0; i < _presetButtons.Length; i++)
                {
                    bool selected = i == _shownPreset;
                    _presetButtons[i].image.color = selected ? UiFactory.Accent : UiFactory.PanelMid;
                    _presetLabels[i].color = selected ? UiFactory.PanelDark : UiFactory.TextMain;
                }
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
            _slotArea.sizeDelta = new Vector2(0, rows * SlotRowHeight);
            _slotArea.anchoredPosition = Vector2.zero;
            for (int i = 0; i < active; i++)
            {
                int col = i % SlotColumns;
                int row = i / SlotColumns;
                var ax = CellAnchorX(col, SlotColumns);
                var min = new Vector2(0, -(row + 1) * SlotRowHeight + UpgradeCellPad);
                var max = new Vector2(0, -row * SlotRowHeight - UpgradeCellPad);
                BuildActiveSlot(i, new Vector2(ax.x, 1), new Vector2(ax.y, 1), min, max);
                if (col < SlotColumns - 1 && i + 1 < active)
                {
                    var arrow = UiFactory.Label(_slotArea, "Next", "→", 39, TextAnchor.MiddleCenter,
                        UiFactory.TextMain, new Vector2(ax.y, 1), new Vector2(ax.y + 0.04f, 1), min, max);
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
            UiFactory.Panel(button.transform, "LabelPlate", new Vector2(0.035f, 0.05f),
                new Vector2(0.965f, 0.32f), UiFactory.PanelDark);
            label.transform.SetAsLastSibling();
            label.rectTransform.anchorMin = new Vector2(0.06f, 0.06f);
            label.rectTransform.anchorMax = new Vector2(0.94f, 0.32f);
            label.color = UiFactory.TextMain;
            _slotLabels[index] = Fit(label);
            _slotIcons[index] = AddIcon(button.transform, CommandIcon(cmd), 0.14f, 0.33f, 0.86f, 0.91f);
            Fit(UiFactory.Label(button.transform, "Order", (index + 1).ToString(), 30, TextAnchor.MiddleLeft,
                UiFactory.PanelDark, new Vector2(0.08f, 0.75f), new Vector2(0.34f, 0.98f)));
            _failCountLabels[index] = Fit(UiFactory.Label(button.transform, "FailCount", "", 23,
                TextAnchor.MiddleRight, new Color32(124, 31, 21, 255),
                new Vector2(0.34f, 0.76f), new Vector2(0.94f, 0.98f)));
            RefreshFailCount(index);
        }

        void BuildOverlays(Transform root)
        {
            BuildSettingsPanel(root);
            BuildBlockPicker(root);
            BuildCheatPanel(root);
            BuildAwayReport(root);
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

        void RefreshBase(in BunkerState s)
        {
            int level = s.PermanentBunkerLevel;
            bool max = level >= SimBalance.MaxBunkerLevel;
            var cost = Upgrades.StartLevelCost(in s);
            _homeBunker.Show(level);
            _baseLevelLabel.text = $"기지 Lv.{level}";
            _baseCost.text = max ? "MAX" : $"{NumberFormat.Compact(cost)}  강화";
            _baseBuy.interactable = !max && s.Gold >= cost;
        }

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
                new Vector2(0.1f, 0.26f), new Vector2(0.49f, 0.42f), out _);
            _returnButton = UiFactory.TextButton(_settingsPanel, "ReturnToLobby", "로비로 가기", 34,
                UiFactory.AccentDim, TapReturnToLobby,
                new Vector2(0.51f, 0.26f), new Vector2(0.9f, 0.42f), out _returnText);
            Fit(_returnText);
            UiFactory.TextButton(_settingsPanel, "Close", "닫기", 34, UiFactory.AccentDim, CloseSettings,
                new Vector2(0.3f, 0.05f), new Vector2(0.7f, 0.21f), out _);

            _settingsPanel.gameObject.SetActive(false);
        }

        void OpenSettings()
        {
            _confirmation = Confirmation.None;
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
            if (_confirmation != Confirmation.Reset)
            {
                _confirmation = Confirmation.Reset;
                RefreshSettingsLabels();
                return;
            }

            _confirmation = Confirmation.None;
            _callbacks.OnResetSave();
            CloseSettings();
        }

        void TapReturnToLobby()
        {
            if (_confirmation != Confirmation.ReturnToLobby)
            {
                _confirmation = Confirmation.ReturnToLobby;
                RefreshSettingsLabels();
                return;
            }
            CloseSettings();
            _callbacks.OnReturnToLobby();
        }

        void RefreshSettingsLabels()
        {
            var sound = SoundManager.Instance;
            _soundToggleText.text = sound != null && sound.SoundOn ? "사운드  켜짐" : "사운드  꺼짐";
            _returnText.text = _confirmation == Confirmation.ReturnToLobby
                ? "전투 종료 및 정산\n일반 강화 초기화" : "로비로 가기";
            _resetButtonText.text = _confirmation == Confirmation.Reset ? "정말 초기화할까요? 한 번 더" : "저장 초기화";
            _resetButtonText.color = _confirmation == Confirmation.Reset ? UiFactory.Danger : UiFactory.TextMain;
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

            _blocks = content;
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
            _blocks.anchoredPosition = Vector2.zero;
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

            if (_displayLevel != s.BunkerLevel)
                RefreshUnlocks(in s);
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
                if (_lastState.PermanentBunkerLevel != s.PermanentBunkerLevel || _lastState.Gold != s.Gold ||
                    _lastState.SessionActive || string.IsNullOrEmpty(_baseLevelLabel.text)) RefreshBase(in s);
                RefreshWavePass(in s);
                _lobbyGold.text = _coinText.text;
                _lobbyRed.text = _redCoinText.text;
                int cleared = Math.Max(0, s.LastRunWave - 1);
                var gold = Simulator.GoldRewardForClearedWaves(cleared);
                string red = s.LastRunRedCoins > 0 ? $"   레드코인 +{s.LastRunRedCoins}" : "";
                _lastRun.text = s.LastRunWave == 0 ? "웨이브를 돌파하고 골드로 벙커를 강화하세요"
                    : $"지난 전투   웨이브 {s.LastRunWave} 도달   ·   골드 +{NumberFormat.Compact(gold)}{red}";
            }
            if (!s.SessionActive)
            {
                UpdateRow(_speedRow, s.RedCoins, Upgrades.AutoExecutionRedCoinCost(in s),
                    $"초당 {s.AutoExecutionsPerSecond:0.#}회");
                _autoInterval.text = $"1배속 기준 약 {1d / s.AutoExecutionsPerSecond:0.##}초마다 슬롯 한 칸 실행";
                double rate = s.OfflineRewardTenths / 10d;
                _passRate.text = $"현재 {rate:0.0}배    ·    적용 시 {rate * 2:0.0}배";
                int rewardCost = Upgrades.OfflineCost(in s, OfflineUpgrade.Reward);
                int timeCost = Upgrades.OfflineCost(in s, OfflineUpgrade.Time);
                UpdateRow(_rewardRow, s.RedCoins, rewardCost,
                    $"{s.OfflineRewardTenths / 10d:0.0}배" + (rewardCost > 0 ? "   (+0.1배)" : ""));
                int minutes = s.OfflineSeconds / 60;
                UpdateRow(_timeRow, s.RedCoins, timeCost, $"{minutes / 60}시간" +
                    (minutes % 60 > 0 ? $" {minutes % 60}분" : "") +
                    (timeCost > 0 ? $"   (+{SimBalance.OfflineStepSeconds / 60}분)" : ""));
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
            if (!s.SessionActive) _waitingForPreset = false;
            int current = !_waitingForPreset && s.SessionActive && s.SessionTicks >= s.AutoInterval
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
            UpgradeKind.AmmoGather => $"+{s.AmmoPerGather}/{TicksToSeconds(Simulator.AmmoInterval(in s))}초",
            UpgradeKind.AmmoCap => s.MaxAmmo.ToString(),
            _ => ExtraValue(kind, s.Rank(kind))
        };

        static string ExtraValue(UpgradeKind kind, int rank) => kind switch
        {
            UpgradeKind.Pierce or UpgradeKind.Bounce => $"+{rank}마리",
            UpgradeKind.DoubleShot or UpgradeKind.Conserve or UpgradeKind.Freeze => $"{rank * 5}%",
            UpgradeKind.Dodge or UpgradeKind.Lucky or UpgradeKind.Discount => $"{rank * 4}%",
            UpgradeKind.Blast => $"범위 {rank * 12}%",
            UpgradeKind.Execute => $"체력 {rank * 3}%",
            UpgradeKind.Repair or UpgradeKind.LastStand => $"회복 {rank * 5}%",
            UpgradeKind.Thorns => $"반사 {rank * 50}%",
            UpgradeKind.Barrier => $"보호막 {rank * 10}%",
            UpgradeKind.Income => $"+{rank}/초",
            UpgradeKind.Loot => $"+{rank}/처치",
            UpgradeKind.Interest => $"{rank}%/웨이브",
            UpgradeKind.SupplyRate => $"+{rank * 10}%",
            UpgradeKind.Recycle => $"{rank * 5}%",
            UpgradeKind.Supply => $"고철 {10 * rank} · 탄약 {3 * rank}",
            UpgradeKind.Burst => rank == 0 ? "비활성" : $"{15 - rank}발마다",
            UpgradeKind.Knockback => $"{rank * 0.12f:0.##}m",
            UpgradeKind.Shock => $"{rank * 0.1f:0.#}m",
            UpgradeKind.Rage => $"+{rank * 0.1f:0.#}발/초",
            UpgradeKind.Mine => $"×{rank * 3} / 6초",
            UpgradeKind.Fence => $"×{rank * 0.25f:0.##} / 초",
            _ => WeaponValue(kind, rank)
        };

        static string WeaponValue(UpgradeKind kind, int rank)
        {
            foreach (var w in SimBalance.Support)
                if (w.kind == kind) return $"×{rank * w.multiplier:0.##} / {TicksToSeconds(w.period)}초";
            return "";
        }

        void RefreshUnlocks(in BunkerState s)
        {
            _displayLevel = s.BunkerLevel;
            RefreshSlots();
            int count = 2;
            for (int i = 2; i < BlockPickerCommands.Length; i++)
            {
                bool available = Simulator.TryUpgradeOf(BlockPickerCommands[i], out var kind)
                    && Upgrades.IsUnlocked(in s, kind);
                _blocks.GetChild(i).gameObject.SetActive(available);
                if (available) count++;
            }
            _blocks.sizeDelta = new Vector2(0, ((count + 1) / 2) * BlockPickerRowHeight);
            int availableGroups = 0;
            for (int g = 0; g < Groups.Length; g++)
            {
                int shown = 0;
                for (int i = 0; i < Stats.Length; i++)
                {
                    if (Group(i) != g) continue;
                    bool available = Upgrades.IsUnlocked(in s, Stats[i].kind);
                    _upgrades[i].Card.gameObject.SetActive(available);
                    _permanent[i].Card.gameObject.SetActive(available);
                    if (available) shown++;
                }
                bool visible = shown > 0;
                if (visible) availableGroups++;
                _filters[g].gameObject.SetActive(visible);
                _categories[g].button.gameObject.SetActive(visible);
                if (!visible && _battleLists[g].parent.gameObject.activeSelf) SelectGroup(0);
                float height = ((shown + 1) / 2) * UpgradeRowHeight;
                _battleLists[g].sizeDelta = new Vector2(0, height);
                _goldLists[g].sizeDelta = new Vector2(0, height + 12);
            }
            int slot = 0;
            for (int i = 0; i < Groups.Length; i++)
            {
                if (!_filters[i].gameObject.activeSelf) continue;
                PlaceTab(_filters[i].image.rectTransform, slot, availableGroups, 0.006f);
                PlaceTab(_categories[i].button.rectTransform, slot++, availableGroups + 1, 0.012f);
            }
            PlaceTab(_categories[Groups.Length].button.rectTransform, slot, availableGroups + 1, 0.012f);
        }

        static void PlaceTab(RectTransform tab, int slot, int count, float gap)
        {
            tab.anchorMin = new Vector2((float)slot / count + gap, tab.anchorMin.y);
            tab.anchorMax = new Vector2((slot + 1f) / count - gap, tab.anchorMax.y);
        }

        void RefreshUpgradeList(in BunkerState s)
        {
            int need = SimBalance.RequiredXp(s.BunkerLevel);
            bool capped = s.BunkerLevel >= SimBalance.MaxBunkerLevel;
            string xp = capped ? "MAX" : $"XP  {s.BunkerXp} / {need}";
            _battleXp.text = $"전투 Lv.{s.BunkerLevel}     {xp}";
            _xpCost.text = capped ? "MAX" : $"{SimBalance.XpScrapPrice}   +{SimBalance.XpBundle} XP";
            _xpButton.interactable = !capped && s.Scrap >= SimBalance.XpScrapPrice;
            _battleFill.anchorMax = new Vector2(capped ? 1 : (float)s.BunkerXp / need, 1);
            for (int i = 0; i < Stats.Length; i++)
            {
                var kind = Stats[i].kind;
                if (!Upgrades.IsUnlocked(in s, kind)) continue;
                bool max = Upgrades.IsMaxed(in s, kind);
                string current = StatValue(in s, kind);
                var row = s.SessionActive ? _upgrades[i] : _permanent[i];
                row.Value.text = current;
                if (s.SessionActive) SetCost(row, max, s.Scrap, Upgrades.Cost(in s, kind));
                else SetCost(row, max, s.Gold, Upgrades.PermanentGoldCost(in s, kind));
            }
        }

        static void SetCost(UpgradeRow row, bool max, BigNumber balance, BigNumber cost)
        {
            row.Cost.text = max ? "MAX" : NumberFormat.Compact(cost);
            bool affordable = !max && balance >= cost;
            if (row.Purchase != null) row.Purchase.interactable = affordable;
            row.Cost.color = !max && !affordable ? new Color32(137, 32, 24, 255) : UiFactory.PanelDark;
            row.Price.color = affordable ? UiFactory.Accent : new Color32(170, 181, 182, 255);
        }

        public void RefreshSlots()
        {
            for (int i = 0; i < _slotLabels.Length; i++)
            {
                var command = _routines.Slots[i];
                int required = Simulator.TryUpgradeOf(command, out var kind) ? SimBalance.UnlockLevel(kind) : 1;
                bool available = required <= Math.Max(1, _displayLevel);
                _slotLabels[i].text = available ? CommandName(command) : "—";
                _slotIcons[i].enabled = available;
                if (available) _slotIcons[i].sprite = IconSprite(CommandIcon(command));
            }
        }

        public void SetSpeedLabel(int speed)
        {
            _speedText.text = $"x{speed}";
        }

        void BuildAwayReport(Transform root)
        {
            _awayPanel = UiFactory.Panel(root, "AwayReport", Vector2.zero, Vector2.one, Color.clear);
            var backdrop = _awayPanel.gameObject.AddComponent<Image>();
            backdrop.color = UiFactory.PanelDark;
            var tap = _awayPanel.gameObject.AddComponent<Button>();
            tap.targetGraphic = backdrop;
            tap.transition = Selectable.Transition.None;
            tap.onClick.AddListener(ContinueReport);
            AddCampBackdrop(_awayPanel);

            var body = UiFactory.Panel(_awayPanel, "Record", new Vector2(0.045f, 0.055f),
                new Vector2(0.955f, 0.945f), Color.clear);
            Text Line(string name, string text, int size, Color color, float low, float high) =>
                Fit(UiFactory.Label(body, name, text, size, TextAnchor.MiddleCenter, color,
                    new Vector2(0, low), new Vector2(1, high)));

            _reportTitle = Line("Title", "", 58, UiFactory.TextMain, 0.915f, 0.99f);
            _reportTime = Line("Away", "", 33, UiFactory.TextDim, 0.863f, 0.915f);
            string[] names = { "웨이브", "좀비 처치", "전투 레벨", "자동 실행", "강화 구매", "고철 부족" };
            Icon[] icons = { Icon.Attack, Icon.Crit, Icon.Armor, Icon.Speed, Icon.Capacity, Icon.Scrap };
            for (int i = 0; i < names.Length; i++)
            {
                float left = i % 3 / 3f;
                float top = 0.84f - (i / 3) * 0.124f;
                var cell = UiFactory.Panel(body, names[i], new Vector2(left + 0.005f, top - 0.116f),
                    new Vector2(left + 1f / 3 - 0.005f, top), UiFactory.PanelMid);
                if (i == 3)
                {
                    var terminal = UiFactory.Panel(cell, "Program", new Vector2(0.04f, 0.54f),
                        new Vector2(0.34f, 0.94f), Color.clear);
                    AddTabIcon(terminal, ArtLibrary.Load("tab_icons").texture, (int)BottomTab.Program);
                }
                else AddIcon(cell, icons[i], 0.075f, 0.56f, 0.30f, 0.91f);
                Fit(UiFactory.Label(cell, "Label", names[i], 32, TextAnchor.MiddleLeft, UiFactory.TextDim,
                    new Vector2(0.34f, 0.52f), new Vector2(0.97f, 0.94f)));
                _reportValues[i] = Fit(UiFactory.Label(cell, "Value", "", 50, TextAnchor.MiddleCenter,
                    i < 3 ? UiFactory.TextMain : UiFactory.Accent, new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.55f)));
            }

            _reportStatus = Line("Health", "", 34, UiFactory.TextMain, 0.523f, 0.586f);
            var graph = UiFactory.Panel(body, "HealthHistory", new Vector2(0, 0.403f),
                new Vector2(1, 0.52f), new Color(0, 0, 0, 0.3f));
            for (int i = 0; i < _healthHistory.Length; i++)
            {
                var bar = UiFactory.Panel(graph, "Sample", new Vector2((i + 0.14f) / _healthHistory.Length, 0.05f),
                    new Vector2((i + 0.86f) / _healthHistory.Length, 0.95f), Color.clear);
                _healthHistory[i] = bar.gameObject.AddComponent<Image>();
                _healthHistory[i].raycastTarget = false;
            }
            _reportResult = Line("Event", "", 38, UiFactory.Accent, 0.282f, 0.395f);
            UiFactory.Panel(body, "TimePlate", new Vector2(0.18f, 0.122f),
                new Vector2(0.82f, 0.184f), new Color(0.04f, 0.06f, 0.08f, 0.85f));
            _reportClock = Line("Time", "", 35, UiFactory.TextMain, 0.122f, 0.184f);
            var track = UiFactory.Panel(body, "Track", new Vector2(0.02f, 0.093f),
                new Vector2(0.98f, 0.108f), new Color(0, 0, 0, 0.7f));
            _reportFill = UiFactory.Panel(track, "Elapsed", Vector2.zero, Vector2.one, Color.clear);
            _reportFill.gameObject.AddComponent<Image>().color = UiFactory.Accent;
            _reportHint = Line("Continue", "", 34, UiFactory.TextMain, 0.01f, 0.085f);
            _awayPanel.gameObject.SetActive(false);
        }

        static string Clock(long seconds) => $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";

        public void ShowAwayReport(AwayReport report)
        {
            _report = report;
            _replayTime = 0;
            _lastReplayTick = -1;
            _duration = Mathf.Clamp(report.Ticks / 300f, 1.5f, 5f);
            _reportTitle.text = report.FastForward ? "전투 시뮬레이션" : "부재중 전투 기록";
            string limit = report.Seconds > report.LimitSeconds ? "  ·  진행 상한 " + Clock(report.LimitSeconds) : "";
            _reportTime.text = (report.FastForward ? "요청 시간  " : "자리 비운 시간  ") + Clock(report.Seconds) + limit + $"  ·  보상 {report.RewardRate:0.0}배";
            _awayPanel.gameObject.SetActive(true);
            DrawReport(0);
        }

        void Update()
        {
            if (_battle.gameObject.activeSelf) AnimateGains(Time.unscaledDeltaTime);
            if (_assembly.gameObject.activeSelf && _installTime < 0.65f)
                AnimateAssembly(_installTime + Time.unscaledDeltaTime);
            if (!ShowingReport || _lastReplayTick == _report.Ticks) return;
            _replayTime += Time.unscaledDeltaTime;
            DrawReport(Mathf.Clamp01(_replayTime / _duration));
        }

        void ContinueReport()
        {
            if (_lastReplayTick < _report.Ticks)
            {
                DrawReport(1);
                return;
            }
            _report = null;
            _awayPanel.gameObject.SetActive(false);
        }

        void DrawReport(float progress)
        {
            int tick = Mathf.FloorToInt(_report.Ticks * progress);
            if (tick == _lastReplayTick) return;
            _lastReplayTick = tick;
            bool done = tick == _report.Ticks;
            var frame = _report.At(tick);
            _reportValues[0].text = frame.Wave.ToString();
            _reportValues[1].text = frame.Kills.ToString("N0");
            _reportValues[2].text = frame.Level.ToString();
            _reportValues[3].text = frame.Executions.ToString("N0");
            _reportValues[4].text = frame.Purchases.ToString("N0");
            _reportValues[5].text = frame.Failures.ToString("N0");

            _reportStatus.text = $"방벽 내구도  {Mathf.CeilToInt(frame.Health * 100)}%     ·     재출격  {frame.Restarts:N0}회";
            _reportStatus.color = frame.Health > 0.3f ? UiFactory.HpGreen : UiFactory.Danger;
            for (int i = 0; i < _healthHistory.Length; i++)
            {
                int time = i * _report.Ticks / (_healthHistory.Length - 1);
                var bar = _healthHistory[i];
                bar.enabled = time <= tick;
                if (!bar.enabled) continue;
                float hp = _report.At(time).Health;
                var rt = bar.rectTransform;
                rt.anchorMax = new Vector2(rt.anchorMax.x, 0.05f + Mathf.Max(0.025f, hp * 0.9f));
                bar.color = hp > 0.6f ? UiFactory.HpGreen : hp > 0.3f ? UiFactory.Accent : UiFactory.Danger;
            }

            _reportFill.anchorMax = new Vector2(progress, 1);
            int seconds = (tick + (done ? SimBalance.TicksPerSecond - 1 : 0)) / SimBalance.TicksPerSecond;
            _reportClock.text = $"전투 시간   {Clock(seconds)}";
            _reportHint.text = done ? "아무 곳이나 눌러 계속하기" : "탭하여 결과 보기";
            if (done && frame.Restarts > 0)
            {
                string reward = _report.Gold > 0 ? $"골드 +{NumberFormat.Compact(_report.Gold)}" : "골드 +0";
                if (_report.RedCoins > 0) reward += $"    레드코인 +{_report.RedCoins}";
                _reportResult.text = $"최고 웨이브 {frame.BestWave}   ·   현재 웨이브 {frame.Wave}\n{reward}";
            }
            else if (done)
            {
                string wave = _report.Start.Wave == frame.Wave ? $"웨이브 {frame.Wave}" : $"웨이브 {_report.Start.Wave} → {frame.Wave}";
                _reportResult.text = $"{wave} 방어 중\n전투를 이어갑니다";
            }
            else if (frame.Restarts > 0 && frame.Wave == 1 && frame.PurchaseTick == 0)
                _reportResult.text = $"방벽 복구 완료   ·   {frame.Restarts:N0}번째 재출격";
            else if (frame.LevelTick > 0 && frame.LevelTick >= Math.Max(frame.WaveTick, frame.PurchaseTick))
                _reportResult.text = $"전투 레벨 {frame.Level} 도달";
            else if (frame.PurchaseTick > frame.WaveTick)
            {
                foreach (var stat in Stats)
                    if (stat.kind == frame.LastPurchase) { _reportResult.text = $"자동 강화   ·   {stat.name}"; break; }
            }
            else _reportResult.text = $"웨이브 {frame.Wave} 방어 중";
        }

        static (Icon icon, string label) CommandDisplay(SimCommandType cmd) => cmd switch
        {
            >= SimCommandType.BuyPierce and <= SimCommandType.BuyAirstrike => ExtraCommand(cmd),
            SimCommandType.BuyXp => (Icon.Armor, "경험치 구매"),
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

        static (Icon, string) ExtraCommand(SimCommandType cmd)
        {
            Simulator.TryUpgradeOf(cmd, out var kind);
            foreach (var stat in Stats)
                if (stat.kind == kind) return (stat.icon, stat.name);
            return (Icon.Scrap, "고철 수집");
        }

        static Icon CommandIcon(SimCommandType cmd) => CommandDisplay(cmd).icon;
        public static string CommandName(SimCommandType cmd) => CommandDisplay(cmd).label;
    }
}
