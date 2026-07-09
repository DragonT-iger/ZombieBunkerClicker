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
        public Action<int> OnCycleDaySlot;
        public Action<int> OnCycleNightSlot;
        public Action OnRestart;
    }

    /// <summary>
    /// 게임 HUD (UGUI, 런타임 조립).
    /// 레이아웃: 좌상단 자원(비상호작용) / 우상단 날짜·시간대 / 중단 상태 스트립(벽 HP)
    ///          / 하단 40% 프로그래밍·업그레이드 패널.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        const float BottomPanelHeight = 0.40f;

        HudCallbacks _callbacks;

        Text _scrapText;
        Text _foodText;
        Text _ammoText;
        Text _dayText;
        Text _zombieText;
        RectTransform _wallBarFill;
        Text _wallText;
        RectTransform _phaseBarFill;

        Text[] _daySlotLabels;
        Text[] _nightSlotLabels;

        RectTransform _awayPanel;
        Text _awayText;
        RectTransform _breachPanel;

        public static GameHud Create(HudCallbacks callbacks, RoutineConfig routines)
        {
            var canvas = UiFactory.CreateCanvas("GameHud");
            var hud = canvas.gameObject.AddComponent<GameHud>();
            hud._callbacks = callbacks;
            hud.Build(canvas.transform, routines);
            return hud;
        }

        void Build(Transform root, RoutineConfig routines)
        {
            BuildTopBar(root);
            BuildStatusStrip(root);
            BuildBottomPanel(root, routines);
            BuildOverlays(root);
        }

        // ---- 상단: 좌측 자원 / 우측 날짜 (상호작용 없음) ----

        void BuildTopBar(Transform root)
        {
            var top = UiFactory.Panel(root, "TopBar",
                new Vector2(0f, 0.90f), new Vector2(1f, 1f), Color.clear);

            _scrapText = StatLabel(top, "Scrap", 0);
            _foodText = StatLabel(top, "Food", 1);
            _ammoText = StatLabel(top, "Ammo", 2);

            _dayText = UiFactory.Label(top, "Day", "Day 1 낮", 40,
                TextAnchor.UpperRight, UiFactory.TextMain,
                new Vector2(0.5f, 0f), new Vector2(1f, 1f),
                new Vector2(0f, 0f), new Vector2(-28f, -18f));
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
            var strip = UiFactory.Panel(root, "StatusStrip",
                new Vector2(0f, BottomPanelHeight), new Vector2(1f, BottomPanelHeight + 0.055f),
                UiFactory.PanelDark);

            _wallBarFill = UiFactory.Bar(strip, "WallBar", UiFactory.HpGreen,
                new Vector2(0.03f, 0.18f), new Vector2(0.55f, 0.55f));
            _wallText = UiFactory.Label(strip, "WallText", "벽 100/100", 30,
                TextAnchor.UpperLeft, UiFactory.TextMain,
                new Vector2(0.03f, 0.55f), new Vector2(0.55f, 1f));

            _zombieText = UiFactory.Label(strip, "Zombies", "", 34,
                TextAnchor.MiddleRight, UiFactory.Danger,
                new Vector2(0.58f, 0.1f), new Vector2(0.97f, 0.9f));

            // 시간대 진행 바 (스트립 최하단 얇게)
            _phaseBarFill = UiFactory.Bar(strip, "PhaseBar", UiFactory.Accent,
                new Vector2(0f, 0f), new Vector2(1f, 0.07f));
        }

        // ---- 하단: 프로그래밍 패널 ----

        void BuildBottomPanel(Transform root, RoutineConfig routines)
        {
            var panel = UiFactory.Panel(root, "BottomPanel",
                new Vector2(0f, 0f), new Vector2(1f, BottomPanelHeight), UiFactory.PanelMid);

            // 헤더
            var header = UiFactory.Panel(panel, "Header",
                new Vector2(0f, 0.88f), new Vector2(1f, 1f), UiFactory.AccentDim);
            UiFactory.Label(header, "Title", "루틴 프로그래밍", 40,
                TextAnchor.MiddleLeft, UiFactory.TextMain,
                Vector2.zero, Vector2.one, new Vector2(28f, 0f), null);

            // 낮/밤 루틴 행
            _daySlotLabels = BuildRoutineRow(panel, "낮", routines.DaySlots, 0.62f, 0.86f,
                i => { _callbacks.OnCycleDaySlot(i); });
            _nightSlotLabels = BuildRoutineRow(panel, "밤", routines.NightSlots, 0.36f, 0.60f,
                i => { _callbacks.OnCycleNightSlot(i); });

            // 수동 수집 (클리커 버튼)
            UiFactory.TextButton(panel, "TapCollect", "수동 수집  (+2 고철)", 42,
                UiFactory.Accent, () => _callbacks.OnTapCollect(),
                new Vector2(0.06f, 0.04f), new Vector2(0.94f, 0.30f), out _);
        }

        Text[] BuildRoutineRow(Transform parent, string title, SimCommandType[] slots,
            float yMin, float yMax, Action<int> onCycle)
        {
            UiFactory.Label(parent, $"RowTitle_{title}", title, 34,
                TextAnchor.MiddleCenter, UiFactory.TextDim,
                new Vector2(0f, yMin), new Vector2(0.10f, yMax));

            var labels = new Text[slots.Length];
            float x0 = 0.11f, width = 0.86f;
            float slotW = width / slots.Length;

            for (int i = 0; i < slots.Length; i++)
            {
                int index = i;
                UiFactory.TextButton(parent, $"Slot_{title}_{i}", CommandName(slots[i]), 36,
                    UiFactory.PanelDark,
                    () => { onCycle(index); RefreshRoutine(); },
                    new Vector2(x0 + slotW * i + 0.01f, yMin),
                    new Vector2(x0 + slotW * (i + 1) - 0.01f, yMax),
                    out labels[i]);
            }
            return labels;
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
            _foodText.text = $"식량  {s.Food}";
            _ammoText.text = $"탄약  {s.Ammo}";

            bool isDay = s.Phase == Phase.Day;
            _dayText.text = $"Day {s.Day}  {(isDay ? "낮" : "밤")}";

            _wallText.text = $"벽  {s.WallHp}/{SimBalance.MaxWallHp}";
            float hp01 = (float)s.WallHp / SimBalance.MaxWallHp;
            UiFactory.SetBarFill(_wallBarFill, hp01);
            _wallBarFill.GetComponent<Image>().color =
                hp01 > 0.35f ? UiFactory.HpGreen : UiFactory.Danger;

            _zombieText.text = s.Zombies > 0 ? $"좀비 {s.Zombies}" : "";

            int phaseLength = isDay ? SimBalance.DayTicks : SimBalance.NightTicks;
            UiFactory.SetBarFill(_phaseBarFill, (float)s.TickInPhase / phaseLength);

            _breachPanel.gameObject.SetActive(s.Breached);
        }

        public void RefreshRoutine()
        {
            var routines = _routinesRef;
            if (routines == null) return;
            for (int i = 0; i < _daySlotLabels.Length; i++)
                _daySlotLabels[i].text = CommandName(routines.DaySlots[i]);
            for (int i = 0; i < _nightSlotLabels.Length; i++)
                _nightSlotLabels[i].text = CommandName(routines.NightSlots[i]);
        }

        RoutineConfig _routinesRef;
        public void BindRoutines(RoutineConfig routines) { _routinesRef = routines; }

        public void ShowAwayReport(IReadOnlyList<string> lines)
        {
            _awayText.text = string.Join("\n", lines);
            _awayPanel.gameObject.SetActive(true);
        }

        public static string CommandName(SimCommandType cmd)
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

        public static SimCommandType NextCommand(SimCommandType current)
        {
            int count = Enum.GetValues(typeof(SimCommandType)).Length;
            int next = ((int)current + 1) % count;
            if (next == 0) next = 1; // None 건너뜀
            return (SimCommandType)next;
        }
    }
}
