using System.Collections.Generic;
using UnityEngine;
using ZBD.Sim;

namespace ZBD.View
{
    /// <summary>
    /// 탑다운 벙커 비주얼. 벙커는 화면 중앙(0,0), 방벽은 벙커를 둘러싼 링.
    /// 벽 HP 바(월드)와 받는 피해 숫자 팝업도 담당한다. 시뮬 상태를 읽어 표현만 한다 (로직 없음).
    /// </summary>
    public sealed class BunkerView : MonoBehaviour
    {
        /// <summary>벙커 중심 (월드).</summary>
        public static readonly Vector2 Center = Vector2.zero;
        /// <summary>방벽 링 반지름 — 좀비가 멈추는 거리.</summary>
        public const float WallRadius = 1.4f;

        const float HpBarWidth = 2.4f;
        const float HpBarY = 2.0f;
        const float PopupSeconds = 0.9f;
        const float PopupRiseSpeed = 0.9f;

        SpriteRenderer _wall;
        SpriteRenderer _window;
        Color _wallBaseColor;
        SpriteRenderer[] _tinted;
        Color[] _baseColors;

        SpriteRenderer _hpFill;

        sealed class DamagePopup
        {
            public Transform Transform;
            public TextMesh Text;
            public float Timer;
        }

        readonly List<DamagePopup> _popups = new List<DamagePopup>();
        readonly Stack<DamagePopup> _popupPool = new Stack<DamagePopup>();
        Font _popupFont;

        public static BunkerView Create()
        {
            var go = new GameObject("BunkerView");
            var view = go.AddComponent<BunkerView>();
            view.Build();
            return view;
        }

        void Build()
        {
            // 벙커 본체 (탑다운 지붕)
            var body = NewSprite("BunkerBody", SpriteFactory.Rect(14, 14, new Color(0.45f, 0.46f, 0.48f), 0.08f, 3),
                new Vector3(Center.x, Center.y, 0f), 10);

            // 지붕 디테일 (안쪽 사각형)
            var roof = NewSprite("BunkerRoof", SpriteFactory.Rect(8, 8, new Color(0.34f, 0.35f, 0.38f), 0.08f, 4),
                new Vector3(Center.x, Center.y, -0.05f), 11);

            // 해치(출입구) 표시
            var hatch = NewSprite("BunkerHatch", SpriteFactory.Rect(3, 4, new Color(0.28f, 0.20f, 0.12f), 0.05f, 5),
                new Vector3(Center.x, Center.y - 0.45f, -0.1f), 12);

            // 밤에 켜지는 불빛 (자체발광 — 앰비언트 미적용)
            _window = NewSprite("BunkerLight", SpriteFactory.Rect(3, 3, new Color(1f, 0.85f, 0.4f), 0f, 6),
                new Vector3(Center.x + 0.25f, Center.y + 0.25f, -0.1f), 12);

            // 방벽 링 (수리 대상) — 시뮬 벽 HP를 반영
            _wall = NewSprite("WallRing", SpriteFactory.Ring(46, 3, new Color(0.55f, 0.42f, 0.25f)),
                new Vector3(Center.x, Center.y, -0.2f), 13);
            float scale = WallRadius * 2f / 4.6f; // 링 지름(4.6 world)을 WallRadius에 맞춤
            _wall.transform.localScale = new Vector3(scale, scale, 1f);
            _wallBaseColor = _wall.color;

            // 벽 HP 바 (월드, 벙커 위 — 자체발광이라 앰비언트 미적용)
            NewSprite("HpBarBack", SpriteFactory.Rect(2, 2, new Color(0f, 0f, 0f, 0.6f), 0f, 7),
                new Vector3(Center.x, Center.y + HpBarY, -0.3f), 14)
                .transform.localScale = new Vector3(HpBarWidth / 0.2f + 0.4f, 1.4f, 1f);
            _hpFill = NewSprite("HpBarFill", SpriteFactory.Rect(2, 2, Color.white, 0f, 8),
                new Vector3(Center.x, Center.y + HpBarY, -0.35f), 15);

            _tinted = new[] { body, roof, hatch, _wall };
            _baseColors = new Color[_tinted.Length];
            for (int i = 0; i < _tinted.Length; i++) _baseColors[i] = _tinted[i].color;
        }

        SpriteRenderer NewSprite(string name, Sprite sprite, Vector3 pos, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        /// <summary>매 프레임: 벽 HP 표현 + 낮밤 앰비언트 틴트.</summary>
        public void UpdateVisuals(in BunkerState state, Color ambient, float nightBlend)
        {
            for (int i = 0; i < _tinted.Length; i++)
            {
                _tinted[i].color = _baseColors[i] * ambient;
            }

            // 방벽: HP가 낮을수록 붉고 투명하게
            float hp01 = Mathf.Clamp01((float)state.WallHp / state.MaxWallHp);
            var damaged = Color.Lerp(new Color(0.75f, 0.20f, 0.12f), _wallBaseColor, hp01);
            damaged.a = Mathf.Lerp(0.25f, 1f, hp01);
            _wall.color = damaged * ambient;

            // 벽 HP 바: 좌측 기준으로 채움
            float fillW = HpBarWidth * hp01;
            _hpFill.transform.localScale = new Vector3(Mathf.Max(0.01f, fillW / 0.2f), 1f, 1f);
            _hpFill.transform.position = new Vector3(
                Center.x - HpBarWidth * 0.5f + fillW * 0.5f, Center.y + HpBarY, -0.35f);
            _hpFill.color = hp01 > 0.35f
                ? new Color(0.15f, 0.85f, 0.55f)
                : new Color(0.90f, 0.30f, 0.25f);

            // 불빛: 밤에만
            var w = _window.color;
            w.a = nightBlend;
            _window.color = w;

            AnimatePopups(Time.deltaTime);
        }

        // ---- 받는 피해 숫자 팝업 ----

        /// <summary>벽이 받은 피해를 방벽 근처에 띄운다 (위로 떠오르며 페이드).</summary>
        public void ShowDamage(int amount)
        {
            DamagePopup p = _popupPool.Count > 0 ? _popupPool.Pop() : NewPopup();

            float angle = Random.value * Mathf.PI * 2f;
            Vector2 pos = Center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (WallRadius + 0.2f);
            p.Transform.position = new Vector3(pos.x, pos.y, -0.7f);
            p.Text.text = $"-{amount}";
            p.Timer = PopupSeconds;
            p.Transform.gameObject.SetActive(true);
            _popups.Add(p);
        }

        void AnimatePopups(float dt)
        {
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                var p = _popups[i];
                p.Timer -= dt;
                p.Transform.position += Vector3.up * (PopupRiseSpeed * dt);

                var c = p.Text.color;
                c.a = Mathf.Clamp01(p.Timer / PopupSeconds);
                p.Text.color = c;

                if (p.Timer <= 0f)
                {
                    p.Transform.gameObject.SetActive(false);
                    _popups.RemoveAt(i);
                    _popupPool.Push(p);
                }
            }
        }

        DamagePopup NewPopup()
        {
            if (_popupFont == null)
            {
                _popupFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            var go = new GameObject("DamagePopup");
            go.transform.SetParent(transform, false);
            var text = go.AddComponent<TextMesh>();
            text.font = _popupFont;
            text.fontSize = 48;
            text.characterSize = 0.08f;
            text.anchor = TextAnchor.MiddleCenter;
            text.color = new Color(1f, 0.35f, 0.3f);

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.material = _popupFont.material;
            renderer.sortingOrder = 30;

            return new DamagePopup { Transform = go.transform, Text = text };
        }
    }
}
