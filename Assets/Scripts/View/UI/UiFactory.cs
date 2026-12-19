using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ZBD.View.UI
{
    public sealed class CollectTap : MonoBehaviour, IPointerClickHandler
    {
        public Action<Vector2> OnCollect;

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)transform, e.position, e.pressEventCamera, out var point))
                OnCollect?.Invoke(point);
        }
    }

    // 전투에서는 카드 전체가 입력을 받지만 가격 버튼만 눌린다.
    public sealed class PricePress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        RectTransform _price;
        Button _button;
        int _pointer = -1;
        Coroutine _release;

        public void Initialize(RectTransform price)
        {
            _price = price;
            _button = GetComponent<Button>();
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || !_button.IsInteractable()) return;
            if (_release != null) StopCoroutine(_release);
            _release = null;
            _pointer = e.pointerId;
            _price.localScale = Vector3.one * 0.94f;
        }

        public void OnPointerUp(PointerEventData e) => Release(e);
        public void OnPointerExit(PointerEventData e) => Release(e);

        void Release(PointerEventData e)
        {
            if (_pointer != e.pointerId || _release != null || _price.localScale == Vector3.one) return;
            _release = StartCoroutine(Restore());
        }

        System.Collections.IEnumerator Restore()
        {
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / 0.09f)
            {
                _price.localScale = Vector3.one * (1f - 0.06f * (1f - t) * (1f - t));
                yield return null;
            }
            _price.localScale = Vector3.one;
            _release = null;
        }

        void OnDisable()
        {
            if (_release != null) StopCoroutine(_release);
            _release = null;
            if (_price != null) _price.localScale = Vector3.one;
        }
    }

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

        // 잉크 테두리, 따뜻한 크림색 글씨, 올리브색 선택 표시
        public static readonly Color PanelDark = new Color32(30, 37, 44, 255);
        public static readonly Color PanelMid = new Color32(65, 80, 88, 255);
        public static readonly Color Accent = new Color32(255, 190, 62, 255);
        public static readonly Color AccentDim = new Color32(83, 113, 72, 255);
        public static readonly Color TextMain = new Color32(255, 245, 219, 255);
        public static readonly Color TextDim = new Color32(195, 208, 206, 255);
        public static readonly Color HpGreen = new Color32(173, 205, 93, 255);
        public static readonly Color Danger = new Color32(255, 124, 99, 255);
        public static readonly Color WarningButton = new Color32(158, 57, 46, 255);

        // 모서리와 아래쪽 음영을 유지하는 공용 9슬라이스.
        static Sprite _frame;
        static Sprite Frame()
        {
            if (_frame != null) return _frame;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // 잘린 금속 모서리와 상단 반사광, 눌린 하단 테두리.
                    float dx = Mathf.Min(x, size - 1 - x);
                    float dy = Mathf.Min(y, size - 1 - y);
                    float edge = Mathf.Min(Mathf.Min(dx, dy), (dx + dy - 10f) * 0.7071f);
                    float shade = y < 10 ? 0.55f : y > 55 ? 1f : 0.93f;
                    if (edge < 3f) shade = 0.18f;
                    else if (edge < 5f) shade = y > 52 ? 1f : y < 11 ? 0.48f : 0.78f;
                    tex.SetPixel(x, y, new Color(shade, shade, shade, Mathf.Clamp01(edge + 0.5f)));
                }
            tex.Apply(false, true);
            _frame = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f,
                100, 0, SpriteMeshType.FullRect, Vector4.one * 24);
            return _frame;
        }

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
                var image = go.AddComponent<Image>();
                image.color = color;
                if (color.a == 1f)
                {
                    image.sprite = Frame();
                    image.type = Image.Type.Sliced;
                }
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
            text.fontStyle = FontStyle.Bold;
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
    }
}
