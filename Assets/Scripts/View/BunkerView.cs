using UnityEngine;
using ZBD.Sim;

namespace ZBD.View
{
    /// <summary>
    /// 탑다운 벙커 비주얼 (Kenney 팩 스프라이트 — ArtLibrary 로드). 벙커는 화면 중앙(0,0),
    /// 방벽은 벙커를 둘러싼 크레이트 바리케이드 링. 잔디 지면·수풀 데코,
    /// 벽 HP 바(월드)와 탄약 배달 팝업도 담당한다. 시뮬 상태를 읽어 표현만 한다 (로직 없음).
    /// 벽 피해 숫자는 좀비 위치를 아는 ZombieHorde가 개체별로 띄운다.
    /// </summary>
    public sealed class BunkerView : MonoBehaviour
    {
        /// <summary>벙커 중심 (월드).</summary>
        public static readonly Vector2 Center = Vector2.zero;
        /// <summary>방벽 링 반지름 — 좀비가 멈추는 거리.</summary>
        public const float WallRadius = 1.4f;

        const float HpBarWidth = 1.6f;
        const float HpBarY = 1.7f;
        const int WallCrateCount = 14;  // 방벽 링을 이루는 크레이트 수

        SpriteRenderer[] _wallCrates;
        SpriteRenderer _window;
        SpriteRenderer[] _tinted;
        Color[] _baseColors;

        SpriteRenderer _hpFill;

        DamagePopups _ammoPopups; // 탄약 배달 도착 표시

        public static BunkerView Create()
        {
            var go = new GameObject("BunkerView");
            var view = go.AddComponent<BunkerView>();
            view._ammoPopups = new DamagePopups(go.transform, new Color(0.45f, 0.85f, 1f));
            view.Build();
            return view;
        }

        void Build()
        {
            var tinted = new System.Collections.Generic.List<SpriteRenderer>();

            BuildGround(tinted);
            BuildBunker(tinted);
            BuildWallCrates();

            // 벽 HP 바 (월드, 벙커 위 — 자체발광이라 앰비언트 미적용, 좀비(20)보다 위에 그린다)
            NewSprite("HpBarBack", SpriteFactory.Rect(2, 2, new Color(0f, 0f, 0f, 0.6f), 0f, 7),
                new Vector3(Center.x, Center.y + HpBarY, -0.3f), 30)
                .transform.localScale = new Vector3(HpBarWidth / 0.2f + 0.3f, 1.0f, 1f);
            _hpFill = NewSprite("HpBarFill", SpriteFactory.Rect(2, 2, Color.white, 0f, 8),
                new Vector3(Center.x, Center.y + HpBarY, -0.35f), 31);

            _tinted = tinted.ToArray();
            _baseColors = new Color[_tinted.Length];
            for (int i = 0; i < _tinted.Length; i++) _baseColors[i] = _tinted[i].color;
        }

        /// <summary>잔디 지면 + 시드 고정 난수로 산포한 데코 (수풀·잔디 변화·보급 크레이트).</summary>
        void BuildGround(System.Collections.Generic.List<SpriteRenderer> tinted)
        {
            // 지면: 카메라(0,-2, 세로 화면)보다 넉넉하게 잔디 타일 반복
            var ground = NewSprite("Ground", ArtLibrary.Load("tile_grass"),
                new Vector3(Center.x, Center.y - 2f, 0.9f), 0);
            ground.drawMode = SpriteDrawMode.Tiled;
            ground.size = new Vector2(18f, 22f);
            tinted.Add(ground);

            var rng = new System.Random(20260713);

            // 잔디 색 변화 패치: 1유닛 격자에 스냅해 타일 패턴처럼 보이게
            var grass2 = ArtLibrary.Load("tile_grass2");
            for (int i = 0; i < 10; i++)
            {
                Vector2 p = RandomDecorPos(rng, snapToGrid: true);
                tinted.Add(NewSprite("GrassVar" + i, grass2, new Vector3(p.x, p.y, 0.85f), 1));
            }

            // 수풀 (초록 위주, 가끔 주황)
            var bush = ArtLibrary.Load("bush");
            var bushOrange = ArtLibrary.Load("bush_orange");
            for (int i = 0; i < 7; i++)
            {
                Vector2 p = RandomDecorPos(rng, snapToGrid: false);
                var sr = NewSprite("Bush" + i, i % 3 == 2 ? bushOrange : bush,
                    new Vector3(p.x, p.y, 0.8f), 2);
                float s = 0.6f + (float)rng.NextDouble() * 0.5f;
                sr.transform.localScale = new Vector3(s, s, 1f);
                tinted.Add(sr);
            }

            // 흩어진 보급 크레이트
            var crateSmall = ArtLibrary.Load("crate_small");
            for (int i = 0; i < 3; i++)
            {
                Vector2 p = RandomDecorPos(rng, snapToGrid: false);
                var sr = NewSprite("DecoCrate" + i, crateSmall, new Vector3(p.x, p.y, 0.8f), 2);
                sr.transform.rotation = Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 90f);
                sr.transform.localScale = new Vector3(0.4f, 0.4f, 1f);
                tinted.Add(sr);
            }
        }

        /// <summary>벙커·방벽 주변을 피해 화면 영역 안에서 데코 위치를 뽑는다.</summary>
        static Vector2 RandomDecorPos(System.Random rng, bool snapToGrid)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                float x = ((float)rng.NextDouble() - 0.5f) * 7f;
                float y = -2f + ((float)rng.NextDouble() - 0.5f) * 9f;
                if (snapToGrid) { x = Mathf.Round(x); y = Mathf.Round(y); }
                if ((new Vector2(x, y) - Center).magnitude > 2.4f) return new Vector2(x, y);
            }
            return new Vector2(3f, 2.5f);
        }

        /// <summary>벙커 본체 (콘크리트 + 지붕 + 해치 + 밤 불빛).</summary>
        void BuildBunker(System.Collections.Generic.List<SpriteRenderer> tinted)
        {
            // 본체: 콘크리트 타일 — 방벽 링(1.4) 안에 대각선까지 들어오는 크기
            var body = NewSprite("BunkerBody", ArtLibrary.Load("tile_concrete"),
                new Vector3(Center.x, Center.y, 0f), 10);
            body.drawMode = SpriteDrawMode.Tiled;
            body.size = new Vector2(1.8f, 1.8f);
            tinted.Add(body);

            // 지붕 디테일 (어두운 아스팔트 인셋)
            var roof = NewSprite("BunkerRoof", ArtLibrary.Load("tile_roof"),
                new Vector3(Center.x, Center.y, -0.05f), 11);
            roof.transform.localScale = new Vector3(1.0f, 1.0f, 1f);
            tinted.Add(roof);

            // 해치(출입구) 표시
            var hatch = NewSprite("BunkerHatch", ArtLibrary.Load("crate_small"),
                new Vector3(Center.x, Center.y - 0.35f, -0.1f), 12);
            hatch.transform.localScale = new Vector3(0.5f, 0.5f, 1f);
            tinted.Add(hatch);

            // 밤에 켜지는 불빛 (자체발광 — 앰비언트 미적용)
            _window = NewSprite("BunkerLight", SpriteFactory.Rect(3, 3, new Color(1f, 0.85f, 0.4f), 0f, 6),
                new Vector3(Center.x + 0.25f, Center.y + 0.25f, -0.1f), 12);
        }

        /// <summary>방벽: 크레이트 바리케이드 링 (수리 대상) — 시뮬 벽 HP를 반영.</summary>
        void BuildWallCrates()
        {
            _wallCrates = new SpriteRenderer[WallCrateCount];
            var crate = ArtLibrary.Load("crate");
            for (int i = 0; i < WallCrateCount; i++)
            {
                float a = i * Mathf.PI * 2f / WallCrateCount;
                var pos = new Vector3(
                    Center.x + Mathf.Cos(a) * WallRadius,
                    Center.y + Mathf.Sin(a) * WallRadius, -0.2f);
                var sr = NewSprite("WallCrate" + i, crate, pos, 13);
                sr.transform.rotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                sr.transform.localScale = new Vector3(0.5f, 0.5f, 1f);
                _wallCrates[i] = sr;
            }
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

        /// <summary>매 프레임: 벽 HP 표현 + 낮밤 앰비언트 틴트. dt는 배속이 적용된 뷰 시간.</summary>
        public void UpdateVisuals(in BunkerState state, Color ambient, float nightBlend, float dt)
        {
            for (int i = 0; i < _tinted.Length; i++)
            {
                _tinted[i].color = _baseColors[i] * ambient;
            }

            // 방벽 크레이트: HP가 낮을수록 붉고 투명하게
            float hp01 = Mathf.Clamp01((float)BigNumber.Ratio(state.WallHp, state.MaxWallHp));
            var damaged = Color.Lerp(new Color(0.85f, 0.30f, 0.22f), Color.white, hp01);
            damaged.a = Mathf.Lerp(0.3f, 1f, hp01);
            var crateColor = damaged * ambient;
            for (int i = 0; i < _wallCrates.Length; i++) _wallCrates[i].color = crateColor;

            // 벽 HP 바: 좌측 기준으로 채움
            float fillW = HpBarWidth * hp01;
            _hpFill.transform.localScale = new Vector3(Mathf.Max(0.01f, fillW / 0.2f), 0.7f, 1f);
            _hpFill.transform.position = new Vector3(
                Center.x - HpBarWidth * 0.5f + fillW * 0.5f, Center.y + HpBarY, -0.35f);
            _hpFill.color = hp01 > 0.35f
                ? new Color(0.15f, 0.85f, 0.55f)
                : new Color(0.90f, 0.30f, 0.25f);

            // 불빛: 밤에만
            var w = _window.color;
            w.a = nightBlend;
            _window.color = w;

            _ammoPopups.Animate(dt);
        }

        /// <summary>탄약 배달 도착을 벙커 위에 띄운다 (위로 떠오르며 페이드).</summary>
        public void ShowAmmoDelivery(int amount)
        {
            _ammoPopups.Show(new Vector3(Center.x, Center.y + 0.7f, -0.7f),
                $"+{NumberFormat.Compact(amount)} 탄약");
        }
    }
}
