using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ZBD.View.UI
{
    /// <summary>
    /// 짧게 누르면 1회, 길게 누르면 일정 간격으로 반복 실행하는 포인터 입력.
    /// 마우스와 터치는 모두 EventSystem의 PointerEventData를 통해 같은 경로를 사용한다.
    /// </summary>
    public sealed class HoldRepeatButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler,
        IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        const float InitialDelay = 0.45f;
        const float InitialRepeatInterval = 0.08f;
        const float MinimumRepeatInterval = 0.02f;
        const float AccelerationSeconds = 4f;

        Action _action;
        Button _button;
        ScrollRect _scrollRect;
        int _pointerId = int.MinValue;
        float _heldSeconds;
        float _nextRepeat;
        bool _repeated;

        public void Initialize(Action action)
        {
            _action = action;
            _button = GetComponent<Button>();
            _scrollRect = GetComponentInParent<ScrollRect>();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointerId != int.MinValue || _button == null || !_button.IsInteractable()) return;
            _pointerId = eventData.pointerId;
            _heldSeconds = 0f;
            _nextRepeat = InitialDelay;
            _repeated = false;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointerId) return;
            if (!_repeated && _button != null && _button.IsInteractable()) _action?.Invoke();
            StopHolding();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointerId) StopHolding();
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            _scrollRect?.OnInitializePotentialDrag(eventData);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            StopHolding();
            _scrollRect?.OnBeginDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            _scrollRect?.OnDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            _scrollRect?.OnEndDrag(eventData);
        }

        void Update()
        {
            if (_pointerId == int.MinValue || _button == null || !_button.IsInteractable()) return;

            _heldSeconds += Time.unscaledDeltaTime;
            if (_heldSeconds < _nextRepeat) return;

            _repeated = true;
            float acceleration = Mathf.Clamp01(
                (_heldSeconds - InitialDelay) / AccelerationSeconds);
            float interval = Mathf.Lerp(
                InitialRepeatInterval, MinimumRepeatInterval, acceleration);
            _nextRepeat = _heldSeconds + interval;
            _action?.Invoke();
        }

        void OnDisable() => StopHolding();

        void StopHolding()
        {
            _pointerId = int.MinValue;
            _heldSeconds = 0f;
            _repeated = false;
        }
    }

    /// <summary>코드로 UGUI를 조립하기 위한 헬퍼. 씬/프리팹 없이 전부 런타임 생성.</summary>
    public static class UiFactory
    {
        static Font _font;
        public static Font DefaultFont
        {
            get
            {
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _font;
            }
        }

        // 팔레트 (레퍼런스: 어두운 배경 + 네온 시안 포인트)
        public static readonly Color PanelDark = new Color(0.05f, 0.07f, 0.12f, 0.92f);
        public static readonly Color PanelMid = new Color(0.10f, 0.13f, 0.22f, 1f);
        public static readonly Color Accent = new Color(0.20f, 0.75f, 0.95f, 1f);
        public static readonly Color AccentDim = new Color(0.13f, 0.35f, 0.50f, 1f);
        public static readonly Color TextMain = new Color(0.92f, 0.95f, 1f, 1f);
        public static readonly Color TextDim = new Color(0.65f, 0.70f, 0.80f, 1f);
        public static readonly Color HpGreen = new Color(0.15f, 0.85f, 0.55f, 1f);
        public static readonly Color Danger = new Color(0.90f, 0.30f, 0.25f, 1f);

        public static Canvas CreateCanvas(string name)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;

            EnsureEventSystem();
            return canvas;
        }

        static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            UnityEngine.Object.DontDestroyOnLoad(go);
        }

        /// <summary>앵커 기반 패널. color.a == 0이면 이미지 없이 레이아웃 전용.</summary>
        public static RectTransform Panel(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, Color color,
            Vector2? offsetMin = null, Vector2? offsetMax = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin ?? Vector2.zero;
            rt.offsetMax = offsetMax ?? Vector2.zero;

            if (color.a > 0f)
            {
                go.AddComponent<Image>().color = color;
            }
            return rt;
        }

        public static Text Label(Transform parent, string name, string content, int fontSize,
            TextAnchor align, Color color,
            Vector2 anchorMin, Vector2 anchorMax,
            Vector2? offsetMin = null, Vector2? offsetMax = null)
        {
            var rt = Panel(parent, name, anchorMin, anchorMax, Color.clear, offsetMin, offsetMax);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = DefaultFont;
            text.fontSize = fontSize;
            text.alignment = align;
            text.color = color;
            text.text = content;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public static Button TextButton(Transform parent, string name, string label, int fontSize,
            Color bg, Action onClick,
            Vector2 anchorMin, Vector2 anchorMax, out Text text,
            Vector2? offsetMin = null, Vector2? offsetMax = null)
        {
            var rt = Panel(parent, name, anchorMin, anchorMax, bg, offsetMin, offsetMax);
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = rt.GetComponent<Image>();
            button.onClick.AddListener(() => onClick());

            text = Label(rt, "Label", label, fontSize, TextAnchor.MiddleCenter, TextMain,
                Vector2.zero, Vector2.one);
            return button;
        }

        /// <summary>
        /// 세로 스크롤 영역 (마우스 휠·드래그). 반환값은 content —
        /// 자식들은 content 상단 기준(anchor y=1)으로 픽셀 오프셋 배치한다.
        /// </summary>
        public static RectTransform ScrollView(Transform parent, string name,
            Vector2 anchorMin, Vector2 anchorMax, float contentHeight)
        {
            var viewport = Panel(parent, name, anchorMin, anchorMax,
                new Color(0f, 0f, 0f, 0.20f));
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = Panel(viewport, "Content",
                new Vector2(0f, 1f), new Vector2(1f, 1f), Color.clear);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = new Vector2(0f, contentHeight);

            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            return content;
        }

        /// <summary>배경 + 채움 바. 반환된 RectTransform의 anchorMax.x를 갱신해 채움량 조절.</summary>
        public static RectTransform Bar(Transform parent, string name, Color fillColor,
            Vector2 anchorMin, Vector2 anchorMax,
            Vector2? offsetMin = null, Vector2? offsetMax = null)
        {
            var back = Panel(parent, name, anchorMin, anchorMax,
                new Color(0f, 0f, 0f, 0.55f), offsetMin, offsetMax);
            var fill = Panel(back, "Fill", Vector2.zero, Vector2.one, fillColor);
            return fill;
        }

        public static void SetBarFill(RectTransform fill, float fraction)
        {
            fill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
        }
    }
}
