using UnityEngine;
using ZBD.Sim;

namespace ZBD.View
{
    /// <summary>
    /// 벙커/지형 비주얼. 시뮬 상태를 읽어 표현만 한다 (로직 없음).
    /// 레이아웃: 지면 y=GroundY, 벙커 왼쪽, 방벽이 그 앞, 좀비는 오른쪽에서 접근.
    /// </summary>
    public sealed class BunkerView : MonoBehaviour
    {
        public const float GroundY = -1f;
        public const float WallX = -2.2f;

        SpriteRenderer _wall;
        SpriteRenderer _window;
        Color _wallBaseColor;
        SpriteRenderer[] _tinted; // 낮밤 앰비언트를 받는 스프라이트들
        Color[] _baseColors;

        public static BunkerView Create()
        {
            var go = new GameObject("BunkerView");
            var view = go.AddComponent<BunkerView>();
            view.Build();
            return view;
        }

        void Build()
        {
            // 지면
            var ground = NewSprite("Ground", SpriteFactory.Rect(220, 70, new Color(0.30f, 0.26f, 0.22f), 0.10f, 2),
                new Vector3(0f, GroundY - 7f, 5f), 0);

            // 벙커 본체
            var body = NewSprite("BunkerBody", SpriteFactory.Rect(34, 26, new Color(0.45f, 0.46f, 0.48f), 0.08f, 3),
                new Vector3(-4.8f, GroundY, 0f), 10);

            // 지붕
            var roof = NewSprite("BunkerRoof", SpriteFactory.Rect(38, 5, new Color(0.32f, 0.33f, 0.35f), 0.08f, 4),
                new Vector3(-4.8f, GroundY + 2.6f, 0f), 11);

            // 문
            var door = NewSprite("BunkerDoor", SpriteFactory.Rect(7, 12, new Color(0.28f, 0.20f, 0.12f), 0.05f, 5),
                new Vector3(-3.9f, GroundY, -0.1f), 12);

            // 창문 — 밤에 불이 켜짐 (앰비언트 미적용, 자체 발광 느낌)
            _window = NewSprite("BunkerWindow", SpriteFactory.Rect(6, 5, new Color(1f, 0.85f, 0.4f), 0f, 6),
                new Vector3(-5.6f, GroundY + 1.2f, -0.1f), 12);

            // 방벽 (수리 대상)
            _wall = NewSprite("Wall", SpriteFactory.Rect(6, 22, new Color(0.52f, 0.38f, 0.22f), 0.12f, 7),
                new Vector3(WallX, GroundY, -0.2f), 13);
            _wallBaseColor = _wall.color;

            _tinted = new[] { ground, body, roof, door, _wall };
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
            // 앰비언트 적용
            for (int i = 0; i < _tinted.Length; i++)
            {
                _tinted[i].color = _baseColors[i] * ambient;
            }

            // 벽: HP가 낮을수록 어둡고 붉게, 높이도 줄어듦
            float hp01 = Mathf.Clamp01((float)state.WallHp / SimBalance.MaxWallHp);
            var damaged = Color.Lerp(new Color(0.35f, 0.15f, 0.10f), _wallBaseColor, hp01);
            _wall.color = damaged * ambient;
            var s = _wall.transform.localScale;
            s.y = Mathf.Lerp(0.35f, 1f, hp01);
            _wall.transform.localScale = s;

            // 창문 불빛: 밤에만
            var w = _window.color;
            w.a = nightBlend;
            _window.color = w;
        }
    }
}
