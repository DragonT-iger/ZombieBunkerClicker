using UnityEngine;
using ZBD.Sim;

namespace ZBD.View
{
    /// <summary>흙바닥, 콘크리트 벙커, 방벽 체력과 탄약 배달 표시.</summary>
    public sealed class BunkerView : MonoBehaviour
    {
        /// <summary>벙커 중심 (월드).</summary>
        public static readonly Vector2 Center = Vector2.zero;
        const float HpBarWidth = 1.24f;
        const float HpBarY = 1.08f;
        SpriteRenderer _body, _hpFill, _hpBack, _leftEye, _rightEye;
        SpriteRenderer _ground;
        public static readonly Vector2 Muzzle = new Vector2(-0.56f, -0.10f);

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
            _ground = NewSprite("Dirt", SpriteFactory.Rect(2, 2, Color.white, 0), Vector3.zero, 0);
            _ground.transform.localScale = new Vector3(180, 120, 1);
            var rng = new System.Random(42);
            for (int i = 0; i < 65; i++)
            {
                float x = (float)rng.NextDouble() * 8 - 4;
                float y = (float)rng.NextDouble() * 6 - 3;
                float w = 0.03f + (float)rng.NextDouble() * 0.08f;
                var tint = i % 3 == 0 ? new Color(1, 0.8f, 0.58f, 0.13f) : new Color(0.12f, 0.07f, 0.06f, 0.24f);
                Oval("Pebble", x, y, w, w * 0.48f, tint, 1);
                if (i % 4 == 0) Oval("Chip", x + w, y - w * 0.3f, w * 0.5f, w * 0.3f, tint, 1);
            }

            Oval("Shade", 0, -0.57f, 2.3f, 0.42f, new Color(0.1f, 0.05f, 0.04f, 0.4f), 4);
            _body = NewSprite("Pillbox", ArtLibrary.Load("pillbox"), Vector3.up * 0.05f, 10);
            _body.transform.localScale = Vector3.one * (2.16f / _body.sprite.bounds.size.x);
            _leftEye = Oval("LeftEye", -0.103f, -0.10f, 0.049f, 0.049f, Color.clear, 11);
            _rightEye = Oval("RightEye", 0.016f, -0.10f, 0.049f, 0.049f, Color.clear, 11);

            var bar = SpriteFactory.Rect(2, 2, Color.white, 0);
            _hpBack = NewSprite("HpBarBack", bar, Vector3.up * HpBarY, 28);
            _hpBack.color = new Color(0.12f, 0.08f, 0.07f);
            _hpBack.transform.localScale = new Vector3((HpBarWidth + 0.05f) / 0.2f, 0.64f, 1);
            _hpFill = NewSprite("HpBarFill", bar, Vector3.up * HpBarY, 29);
        }

        SpriteRenderer Oval(string name, float x, float y, float width, float height, Color color, int order)
        {
            var sr = NewSprite(name, SpriteFactory.Disc, new Vector3(x, y, 0), order);
            sr.transform.localScale = new Vector3(width, height, 1);
            sr.color = color;
            return sr;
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
            var ground = Color.Lerp(new Color(0.55f, 0.33f, 0.24f), new Color(0.22f, 0.20f, 0.29f), nightBlend);
            var twilight = state.Theme == SessionTheme.Dusk
                ? new Color(0.70f, 0.32f, 0.21f) : new Color(0.52f, 0.38f, 0.45f);
            _ground.color = Color.Lerp(ground, twilight, 4f * nightBlend * (1f - nightBlend));
            float hp01 = Mathf.Clamp01((float)BigNumber.Ratio(state.WallHp, state.MaxWallHp));
            _body.color = Color.Lerp(new Color(1f, 0.54f, 0.48f), Color.white, hp01) * ambient;
            _leftEye.color = _rightEye.color = new Color(1f, 0.84f, 0.36f, nightBlend);
            _hpBack.enabled = _hpFill.enabled = state.SessionActive;

            // 벽 HP 바: 좌측 기준으로 채움
            float fillW = HpBarWidth * hp01;
            _hpFill.transform.localScale = new Vector3(Mathf.Max(0.01f, fillW / 0.2f), 0.40f, 1f);
            _hpFill.transform.position = new Vector3(
                Center.x - HpBarWidth * 0.5f + fillW * 0.5f, Center.y + HpBarY, -0.35f);
            _hpFill.color = hp01 > 0.35f ? UI.UiFactory.HpGreen : UI.UiFactory.Danger;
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
