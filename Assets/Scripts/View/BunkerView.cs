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
        const float HpBarY = 1.35f;
        SpriteRenderer _hpFill, _hpBack, _cap, _flash;
        SpriteRenderer _barrel;
        SpriteRenderer _body;
        int _appearance = -1;
        float _angle = -150f, _recoil;
        Vector2 _muzzle;
        SpriteRenderer _ground, _leftEye, _rightEye;
        Transform _drone, _turret;
        SpriteRenderer _barrier;
        float _orbit;

        const float SwapTime = .13f, UpgradeDuration = .59f;
        readonly SpriteRenderer[] _stars = new SpriteRenderer[8];
        SpriteRenderer _ring;
        float _upgradeTime = UpgradeDuration, _startStretch;
        bool _inBattle;
        Vector2 _bodyHome, _capHome, _lift;

        float AimAngle(Vector2 target)
        {
            var delta = target - (BunkerArt.Pivot / BunkerArt.Ppu + _lift);
            return Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
        }

        public event System.Action<Vector2, Vector2> MainShot;
        Vector2? _pendingShot, _followingShot;

        // 배속 중에도 돌고 있는 표적을 유지하고 밀린 연출은 가장 최근 한 발만 보관한다.
        public void QueueShot(Vector2 target)
        {
            if (_pendingShot.HasValue) _followingShot = target;
            else _pendingShot = target;
        }

        public Vector2 SupportOrigin(UpgradeKind source) => source switch
        {
            UpgradeKind.Drone => _drone.position,
            UpgradeKind.Turret => _turret.position,
            _ => Center
        };

        void PoseGun()
        {
            var rot = Quaternion.Euler(0, 0, _angle);
            Vector2 direction = rot * Vector3.right;
            float kick = _recoil / .18f;
            var pose = BunkerArt.GunPose(_appearance, direction, kick * kick);
            _barrel.sortingOrder = direction.y > 0 ? 8 : 10;
            _barrel.transform.rotation = rot;
            _barrel.transform.position = pose.center / BunkerArt.Ppu + _lift;
            _barrel.transform.localScale = new Vector3(pose.width / (_barrel.sprite.rect.width - 4), 1, 1);
            _muzzle = pose.tip / BunkerArt.Ppu + _lift;
            float flame = BunkerArt.FlashScale(_appearance);
            _flash.transform.localScale = Vector3.one * flame;
            _flash.sortingOrder = direction.y > 0 ? 8 : 13;
            _flash.transform.rotation = rot;
            _flash.transform.position = _muzzle + direction * (19 * flame / BunkerArt.Ppu);
            _flash.enabled = _recoil > 0.106f;
        }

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
            _ground = NewSprite("Dirt", SpriteFactory.Rect(2, 2, Color.white, 0), Vector3.zero, -50);
            _ground.transform.localScale = new Vector3(180, 120, 1);
            var rng = new System.Random(42);
            for (int i = 0; i < 65; i++)
            {
                float x = (float)rng.NextDouble() * 8 - 4;
                float y = (float)rng.NextDouble() * 6 - 3;
                float w = 0.03f + (float)rng.NextDouble() * 0.08f;
                var tint = i % 3 == 0 ? new Color(1, 0.8f, 0.58f, 0.13f) : new Color(0.12f, 0.07f, 0.06f, 0.24f);
                Oval("Pebble", x, y, w, w * 0.48f, tint, -49);
                if (i % 4 == 0) Oval("Chip", x + w, y - w * 0.3f, w * 0.5f, w * 0.3f, tint, -49);
            }

            _body = NewSprite("Shell", null, Vector3.zero, 5);
            _leftEye = Oval("LeftEye", -54 / BunkerArt.Ppu, -74 / BunkerArt.Ppu, .066f, .08f, Color.clear, 6);
            _rightEye = Oval("RightEye", -22 / BunkerArt.Ppu, -76 / BunkerArt.Ppu, .066f, .08f, Color.clear, 6);
            _cap = NewSprite("Cap", null, Vector3.zero, 9);
            _barrel = NewSprite("MainBarrel", null, Vector3.zero, 10);
            SetAppearance(1);
            _flash = NewSprite("Flash", BunkerArt.Get(BunkerArt.Flash).sprite, Vector3.zero, 13);
            PoseGun();

            _ring = NewSprite("UpgradeRing", SpriteFactory.UpgradeEffect(true), Vector3.down * .38f, 4);
            _ring.enabled = false;
            var star = SpriteFactory.UpgradeEffect(false);
            for (int i = 0; i < _stars.Length; i++)
            {
                _stars[i] = NewSprite("UpgradeStar", star, Vector3.zero, 13);
                _stars[i].enabled = false;
            }

            _barrier = Oval("Barrier", 0, 0, 2.6f, 2.3f, new Color(0.25f, 0.86f, 1, 0.26f), -41);
            _turret = Oval("Turret", 0.95f, -0.35f, 0.42f, 0.42f, new Color32(29, 36, 40, 255), 12).transform;
            Oval("TurretTop", 0.95f, -0.33f, 0.32f, 0.32f, UI.UiFactory.AccentDim, 13)
                .transform.SetParent(_turret, true);
            var barrel = NewSprite("Barrel", SpriteFactory.Rect(2, 2, Color.white, 0),
                new Vector3(1.16f, -0.33f, 0), 14);
            barrel.color = UI.UiFactory.PanelDark;
            barrel.transform.localScale = new Vector3(1.6f, 0.48f, 1);
            barrel.transform.SetParent(_turret, true);
            _drone = Oval("Drone", 0, 0, 0.32f, 0.23f, UI.UiFactory.PanelDark, 30).transform;
            Oval("Sensor", 0, 0, 0.14f, 0.12f, Color.cyan, 32).transform.SetParent(_drone, true);
            for (int side = -1; side <= 1; side += 2)
            {
                Oval("Rotor", 0.19f * side, 0, 0.2f, 0.16f, UI.UiFactory.PanelMid, 31)
                    .transform.SetParent(_drone, true);
                Oval("Hub", 0.19f * side, 0, 0.09f, 0.08f, UI.UiFactory.Accent, 32)
                    .transform.SetParent(_drone, true);
            }

            var bar = SpriteFactory.Rect(2, 2, Color.white, 0);
            _hpBack = NewSprite("HpBarBack", bar, Vector3.up * HpBarY, 28);
            _hpBack.color = new Color(0.12f, 0.08f, 0.07f);
            _hpBack.transform.localScale = new Vector3((HpBarWidth + 0.05f) / 0.2f, 0.64f, 1);
            _hpFill = NewSprite("HpBarFill", bar, Vector3.up * HpBarY, 29);
        }

        void SetAppearance(int level)
        {
            if (_appearance == level) return;
            _appearance = level;
            var body = BunkerArt.Get(BunkerArt.Body(level));
            _body.sprite = body.sprite;
            _body.transform.localPosition = _bodyHome = body.Center / BunkerArt.Ppu;
            var cap = BunkerArt.Get(BunkerArt.Cap(level));
            _cap.sprite = cap.sprite;
            _cap.transform.localPosition = _capHome = cap.Center / BunkerArt.Ppu;
            _barrel.sprite = BunkerArt.Get(BunkerArt.Barrel(level)).sprite;
        }

        // 전투 배속과 무관한 짧은 준비 동작 후 가장 눌린 순간 외장을 교체한다.
        void AnimateUpgrade(in BunkerState state, float seconds)
        {
            int level = state.SessionActive ? state.BunkerLevel : state.PermanentBunkerLevel;
            if (!_inBattle || !state.SessionActive || level < _appearance)
            {
                if (_inBattle != state.SessionActive || level < _appearance)
                {
                    _recoil = 0;
                }
                if (!state.SessionActive || level < _appearance) _pendingShot = _followingShot = null;
                _inBattle = state.SessionActive;
                SetAppearance(level);
                if (_upgradeTime >= UpgradeDuration) return;
                _upgradeTime = UpgradeDuration;
            }
            else
            {
                if (level != _appearance && _upgradeTime >= SwapTime)
                {
                    _startStretch = _body.transform.localScale.y - 1;
                    _upgradeTime = 0;
                }
                if (_upgradeTime >= UpgradeDuration) return;
                float previous = _upgradeTime;
                _upgradeTime = Mathf.Min(UpgradeDuration, _upgradeTime + seconds);
                if (previous < SwapTime && _upgradeTime >= SwapTime) SetAppearance(level);
            }

            float t = Mathf.InverseLerp(SwapTime, UpgradeDuration, _upgradeTime);
            float press = Mathf.SmoothStep(0, 1, _upgradeTime / SwapTime)
                * (1 - Mathf.SmoothStep(0, 1, t * 5));
            float spring = Mathf.Sin(t * Mathf.PI * 2) * (1 - t) * (1 - t);
            float stretch = _upgradeTime < SwapTime
                ? Mathf.Lerp(_startStretch, -.12f, press)
                : .17f * spring - .12f * press;
            _body.transform.localScale = new Vector3(1 - stretch * .46f, 1 + stretch, 1);
            // 고정된 바닥과 HP 바 사이에서 본체만 변형하고 눈과 포탑은 부착점을 따라간다.
            _body.transform.localPosition = _bodyHome + Vector2.up * ((_bodyHome.y + .82f) * stretch);
            _leftEye.transform.localPosition = EyePosition(-54, -74, stretch);
            _rightEye.transform.localPosition = EyePosition(-22, -76, stretch);
            _lift = Vector2.up * (stretch * 1.05f);
            _cap.transform.localPosition = _capHome + _lift;

            bool burst = t > 0 && t < 1;
            _ring.enabled = burst;
            float radius = 1 - (1 - t) * (1 - t);
            _ring.transform.localScale = new Vector3(2.05f + radius * 1.9f, 1.1f + radius * 1.3f, 1);
            _ring.color = new Color(1, .89f, .53f, (1 - t) * .95f);
            for (int i = 0; i < _stars.Length; i++)
            {
                var star = _stars[i];
                star.enabled = burst;
                if (!burst) continue;
                float angle = (i + .5f) * Mathf.PI / 4;
                float side = Mathf.Cos(angle);
                star.transform.localPosition = new Vector3(side * (1.08f + .72f * radius),
                    Mathf.Sin(angle) * .86f + .52f * t - .21f, 0);
                float size = Mathf.Sin(Mathf.PI * Mathf.Pow(t, .7f)) * (i % 2 == 0 ? .36f : .24f);
                star.transform.localScale = new Vector3(size * .78f, size, 1);
                star.color = i % 2 == 0 ? new Color(1, .86f, .34f) : Color.white;
            }
        }

        static Vector2 EyePosition(float x, float y, float stretch) =>
            new Vector2(x / BunkerArt.Ppu * (1 - stretch * .46f),
                y / BunkerArt.Ppu * (1 + stretch) + .82f * stretch);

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
        public void UpdateVisuals(in BunkerState state, Color ambient, float nightBlend, float dt, float? realSeconds = null)
        {
            if (gameObject.activeSelf != state.SessionActive) gameObject.SetActive(state.SessionActive);
            _barrier.enabled = state.SessionActive && state.BarrierHp > 0;
            _turret.gameObject.SetActive(state.SessionActive && state.Rank(UpgradeKind.Turret) > 0);
            _drone.gameObject.SetActive(state.SessionActive && state.Rank(UpgradeKind.Drone) > 0);
            _orbit = (_orbit + dt * 1.8f) % (2 * Mathf.PI);
            _drone.position = new Vector3(1.55f * Mathf.Cos(_orbit), 1.35f * Mathf.Sin(_orbit), -0.45f);
            var ground = Color.Lerp(new Color(0.55f, 0.33f, 0.24f), new Color(0.22f, 0.20f, 0.29f), nightBlend);
            var twilight = state.Theme == SessionTheme.Dusk
                ? new Color(0.70f, 0.32f, 0.21f) : new Color(0.52f, 0.38f, 0.45f);
            _ground.color = Color.Lerp(ground, twilight, 4f * nightBlend * (1f - nightBlend));
            float hp01 = Mathf.Clamp01((float)BigNumber.Ratio(state.WallHp, state.MaxWallHp));
            var tint = Color.Lerp(new Color(1f, 0.54f, 0.48f), Color.white, hp01) * ambient;
            AnimateUpgrade(in state, realSeconds ?? dt);
            _body.color = tint;
            _leftEye.color = _rightEye.color = new Color(1, .84f, .36f, nightBlend);
            _cap.color = tint;
            _barrel.color = tint;
            _recoil = Mathf.Max(0, _recoil - dt);
            Vector2? aim = _pendingShot;
            if (!aim.HasValue && _recoil <= .106f && state.SessionActive && state.Zombies > 0)
            {
                int index = Simulator.MainTargetIndex(in state);
                if (index >= 0)
                {
                    var z = state.ZombieAgents[index];
                    float rad = z.AngleDegrees * Mathf.Deg2Rad;
                    aim = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * z.Radius;
                }
            }
            bool fired = false;
            if (aim.HasValue && dt > 0)
            {
                float desired = AimAngle(aim.Value);
                float step = Mathf.Min(18f, (realSeconds ?? dt) * 900f);
                _angle = Mathf.MoveTowardsAngle(_angle, desired, step);
                if (_pendingShot.HasValue && Mathf.Abs(Mathf.DeltaAngle(_angle, desired)) < .01f)
                {
                    _recoil = .18f;
                    _pendingShot = _followingShot;
                    _followingShot = null;
                    fired = true;
                }
                else if (_pendingShot.HasValue) _recoil = Mathf.Min(_recoil, .106f);
            }
            PoseGun();
            if (fired) MainShot?.Invoke(_muzzle, aim.Value);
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
