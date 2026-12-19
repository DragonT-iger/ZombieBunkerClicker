using System.Collections.Generic;
using UnityEngine;
using ZBD.Sim;

namespace ZBD.View
{
    /// <summary>
    /// 결정론적 ZombieState를 ID별 GameObject로 표현하는 탑다운 뷰.
    /// 이동·공격·피해 판정은 시뮬이 소유하고 이 클래스는 렌더 보간과 이벤트 연출만 담당한다.
    /// </summary>
    public sealed class ZombieHorde : MonoBehaviour
    {
        const float WalkSpeed = SimBalance.ZombieWalkPerTickMilli
            * SimBalance.TicksPerSecond / 1000f;
        const float DieSeconds = 0.8f;
        const float AttackSeconds = 0.36f;
        static readonly Color ShadowColor = new Color(0.11f, 0.05f, 0.04f, 0.35f);

        // 스프라이트 시트는 위에서부터 걷기, 공격, 사망 각 4칸이다.
        sealed class Motion
        {
            public readonly Sprite[] Walk, Attack, Death;

            public Motion(string name)
            {
                var texture = ArtLibrary.Load(name).texture;
                Walk = Row(texture, 0);
                Attack = Row(texture, 1);
                Death = Row(texture, 2);
            }

            static Sprite[] Row(Texture2D texture, int row)
            {
                var frames = new Sprite[4];
                float cell = texture.width / 4f;
                for (int i = 0; i < frames.Length; i++)
                {
                    var rect = new Rect(i * cell, (2 - row) * cell, cell, cell);
                    frames[i] = Sprite.Create(texture, rect, Vector2.one * 0.5f, cell, 0, SpriteMeshType.FullRect);
                }
                return frames;
            }
        }

        sealed class ZombieVisual
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public SpriteRenderer Shadow;
            public Motion Frames;
            public int WindupTicks;
            public int Id;
            public int SeenGeneration;
            public float StopRadius;    // 방벽 앞 정지 거리 (개체별 오프셋)
            public float DieTimer;      // 0보다 크면 사망 연출 중
            public float AttackTimer;   // 0보다 크면 제자리 내리치기 모션 중
        }

        readonly List<ZombieVisual> _active = new List<ZombieVisual>();
        readonly Dictionary<int, ZombieVisual> _byId = new Dictionary<int, ZombieVisual>();
        readonly List<ZombieVisual> _dying = new List<ZombieVisual>();
        readonly Stack<ZombieVisual> _pool = new Stack<ZombieVisual>();
        Motion _walker, _brute;

        SpriteRenderer _beam, _bullet;
        Vector2 _from, _to;
        float _flight;
        const float FlightSeconds = 0.14f;
        float _beamTimer;
        const float BeamSeconds = 0.18f;

        DamagePopups _damagePopups;     // 공격 데미지 숫자 (a/b/c 축약 표기)
        DamagePopups _wallHitPopups;    // 벽 피해 숫자 — 방벽에 도달한 좀비 개체별로 띄운다
        int _syncGeneration;

        public static ZombieHorde Create()
        {
            var go = new GameObject("ZombieHorde");
            var horde = go.AddComponent<ZombieHorde>();
            horde._walker = new Motion("walker_motion");
            horde._brute = new Motion("brute_motion");
            var beamGo = new GameObject("AttackBeam");
            beamGo.transform.SetParent(go.transform, false);
            horde._beam = beamGo.AddComponent<SpriteRenderer>();
            horde._beam.sprite = SpriteFactory.Rect(2, 2, new Color(1f, 0.9f, 0.5f), 0f, 99);
            horde._beam.sortingOrder = 25;
            beamGo.SetActive(false);
            horde._bullet = new GameObject("Bullet").AddComponent<SpriteRenderer>();
            horde._bullet.transform.SetParent(go.transform, false);
            horde._bullet.sprite = SpriteFactory.Disc;
            horde._bullet.color = new Color32(255, 233, 130, 255);
            horde._bullet.sortingOrder = 27;
            horde._bullet.enabled = false;

            horde._damagePopups = new DamagePopups(go.transform, new Color(1f, 0.9f, 0.45f));
            horde._wallHitPopups = new DamagePopups(go.transform, new Color(1f, 0.35f, 0.3f));

            return horde;
        }

        /// <summary>피격 대상에 따라 주포 탄환, 지원 무기 빔과 피해 숫자를 표시한다.</summary>
        public void ShowBunkerHit(int zombieId, BigNumber damage, UpgradeKind source, BunkerView bunker)
        {
            if (damage <= 0 || !_byId.TryGetValue(zombieId, out ZombieVisual zombie)) return;

            Vector2 to = zombie.Transform.position;
            if (source == UpgradeKind.Attack) bunker.QueueShot(to);
            else if (source != UpgradeKind.Pierce && source != UpgradeKind.Blast && source != UpgradeKind.Bounce)
                ShowBeam(source, bunker.SupportOrigin(source), to);

            float jx = (Random.value - 0.5f) * 0.7f;
            float jy = Random.value * 0.35f;
            _damagePopups.Show(new Vector3(to.x + jx, to.y + 0.4f + jy, -0.7f),
                NumberFormat.Compact(damage));
        }

        public void ShowBullet(Vector2 center, Vector2 to)
        {
            _from = center;
            _to = to;
            _flight = FlightSeconds;
            _bullet.transform.position = center;
            _bullet.transform.right = to - center;
            _bullet.transform.localScale = new Vector3(.19f, .068f, 1);
            _bullet.enabled = true;
        }

        void ShowBeam(UpgradeKind source, Vector2 center, Vector2 to)
        {
            if (source == UpgradeKind.Airstrike || source == UpgradeKind.Missile)
                center = to + Vector2.up * 4f;
            if (source == UpgradeKind.Mine || source == UpgradeKind.Gas || source == UpgradeKind.Thorns)
                center = to + Vector2.up * 0.35f;
            Vector2 mid = (center + to) * 0.5f;
            float dist = Vector2.Distance(center, to);
            float angle = Mathf.Atan2(to.y - center.y, to.x - center.x) * Mathf.Rad2Deg;

            var t = _beam.transform;
            t.position = new Vector3(mid.x, mid.y, -0.6f);
            t.rotation = Quaternion.Euler(0f, 0f, angle);
            t.localScale = new Vector3(dist / 0.2f, 0.4f, 1f); // 스프라이트 0.2 world 기준
            var color = source switch
            {
                UpgradeKind.Gas => Color.green,
                UpgradeKind.Drone or UpgradeKind.Fence => Color.cyan,
                UpgradeKind.Flame or UpgradeKind.Grenade or UpgradeKind.Mine => new Color(1, 0.36f, 0.12f),
                UpgradeKind.Sniper or UpgradeKind.Missile or UpgradeKind.Airstrike => Color.red,
                _ => Color.white
            };
            _beam.color = color;
            _beam.gameObject.SetActive(true);
            _beamTimer = BeamSeconds;
        }

        /// <summary>개별 좀비의 실제 타격 순간에 제자리 내리치기와 해당 피해 숫자를 표시한다.</summary>
        public void ShowWallHit(int zombieId, BigNumber damage)
        {
            if (damage <= 0 || !_byId.TryGetValue(zombieId, out ZombieVisual zombie)) return;

            zombie.AttackTimer = AttackSeconds;
            Vector3 at = zombie.Transform.position;
            float jx = (Random.value - 0.5f) * 0.3f;
            _wallHitPopups.Show(new Vector3(at.x + jx, at.y + 0.45f, -0.7f),
                "-" + NumberFormat.Compact(damage));
        }

        /// <summary>시뮬의 활성 좀비 ID 전체와 GameObject 풀을 일치시킨다.</summary>
        public void Sync(in BunkerState state)
        {
            _syncGeneration++;
            ZombieState[] agents = state.ZombieAgents;
            int count = agents == null ? 0 : Mathf.Min(state.Zombies, agents.Length);

            for (int i = 0; i < count; i++)
            {
                ZombieState agent = agents[i];
                if (!_byId.TryGetValue(agent.Id, out ZombieVisual visual))
                    visual = Spawn(in agent);
                visual.SeenGeneration = _syncGeneration;
                visual.StopRadius = agent.StopRadius;
                visual.WindupTicks = agent.ReachedWall ? agent.AttackCooldownTicks : 0;
            }

            for (int i = _active.Count - 1; i >= 0; i--)
                if (_active[i].SeenGeneration != _syncGeneration) Kill(i);
        }

        /// <summary>매 프레임 연출: 접근, 공격 제자리 내리치기, 사망 페이드.</summary>
        public void Animate(float dt, Color ambient)
        {
            Vector2 center = BunkerView.Center;

            for (int i = 0; i < _active.Count; i++)
            {
                var z = _active[i];
                Vector2 pos = z.Transform.position;
                Vector2 toCenter = center - pos;
                float dist = toCenter.magnitude;
                Vector2 direction = dist > Mathf.Epsilon ? toCenter / dist : Vector2.right;

                Sprite pose;
                if (z.AttackTimer > 0f)
                {
                    // 방벽 앞 위치는 유지하고 타격과 후속 자세만 교체한다.
                    float remaining = z.AttackTimer / AttackSeconds;
                    pose = z.Frames.Attack[remaining > 0.5f ? 2 : 3];
                    z.AttackTimer = Mathf.Max(0, z.AttackTimer - dt);
                }
                else if (dist > z.StopRadius + 0.0001f)
                {
                    float step = Mathf.Min(WalkSpeed * dt, dist - z.StopRadius);
                    pos += direction * step;
                    // 한 걸음 주기는 월드 1유닛. 개체별로 시작 발을 달리한다.
                    pose = z.Frames.Walk[(Mathf.FloorToInt((dist - step) * 4f) + z.Id) & 3];
                }
                else
                {
                    int ticks = z.WindupTicks;
                    pose = ticks > 0 && ticks <= 4
                        ? z.Frames.Attack[ticks > 2 ? 0 : 1]
                        : z.Frames.Walk[1];
                }
                if (z.Renderer.sprite != pose) z.Renderer.sprite = pose;

                z.Transform.position = new Vector3(pos.x, pos.y, -0.5f);
                z.Renderer.color = ambient;
                z.Renderer.sortingOrder = 20 - Mathf.Clamp(Mathf.RoundToInt(pos.y * 3), -6, 6);
            }

            _damagePopups.Animate(dt);
            _wallHitPopups.Animate(dt);

            if (_flight > 0f)
            {
                _flight = Mathf.Max(0, _flight - dt);
                _bullet.transform.position = Vector2.Lerp(_from, _to, 1 - _flight / FlightSeconds);
                _bullet.enabled = _flight > 0f;
            }
            if (_beamTimer > 0f)
            {
                _beamTimer -= dt;
                var c = _beam.color;
                c.a = Mathf.Clamp01(_beamTimer / BeamSeconds);
                _beam.color = c;
                if (_beamTimer <= 0f) _beam.gameObject.SetActive(false);
            }

            for (int i = _dying.Count - 1; i >= 0; i--)
            {
                var z = _dying[i];
                // 넘어지는 동안은 불투명하게, 바닥에 누운 마지막 자세에서만 페이드한다.
                float elapsed = DieSeconds - z.DieTimer;
                int frame = Mathf.Min(3, Mathf.FloorToInt(elapsed / 0.13f));
                z.Renderer.sprite = z.Frames.Death[frame];
                float alpha = Mathf.Clamp01(z.DieTimer / 0.24f);
                z.Renderer.color = new Color(ambient.r, ambient.g, ambient.b, alpha);
                var shade = ShadowColor;
                shade.a *= alpha;
                z.Shadow.color = shade;
                z.DieTimer -= dt;

                if (z.DieTimer <= 0f)
                {
                    z.Transform.gameObject.SetActive(false);
                    _dying.RemoveAt(i);
                    _pool.Push(z);
                }
            }
        }

        ZombieVisual Spawn(in ZombieState agent)
        {
            ZombieVisual z = _pool.Count > 0 ? _pool.Pop() : NewVisual();

            float angle = agent.AngleDegrees * Mathf.Deg2Rad;
            Vector2 spawnPos = BunkerView.Center
                + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * agent.Radius;

            Vector2 direction = (BunkerView.Center - spawnPos).normalized;
            z.Id = agent.Id;
            z.SeenGeneration = _syncGeneration;
            z.StopRadius = agent.StopRadius;
            z.DieTimer = 0f;
            z.AttackTimer = 0f;

            z.Frames = agent.IsBoss ? _brute : _walker;
            z.Renderer.sprite = z.Frames.Walk[0];
            // 그림의 실제 높이는 여백을 포함한 셀의 약 80%다.
            z.Transform.localScale = Vector3.one * (agent.IsBoss ? 1.40f : 0.9f);
            z.Transform.position = new Vector3(spawnPos.x, spawnPos.y, -0.5f);
            z.Transform.rotation = Quaternion.identity;
            z.Renderer.flipX = direction.x < 0f;
            z.Renderer.color = Color.white;
            z.Shadow.color = ShadowColor;
            z.Transform.gameObject.SetActive(true);

            _active.Add(z);
            _byId.Add(z.Id, z);
            return z;
        }

        void Kill(int index)
        {
            var z = _active[index];
            _active.RemoveAt(index);
            _byId.Remove(z.Id);
            z.DieTimer = DieSeconds;
            _dying.Add(z);
        }

        ZombieVisual NewVisual()
        {
            var go = new GameObject("Zombie");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 20;
            var shadow = new GameObject("Shade").AddComponent<SpriteRenderer>();
            shadow.transform.SetParent(go.transform, false);
            shadow.sprite = SpriteFactory.Disc;
            shadow.sortingOrder = 3;
            shadow.transform.localPosition = Vector3.down * 0.38f;
            shadow.transform.localScale = new Vector3(0.55f, 0.12f, 1f);
            return new ZombieVisual
            {
                Transform = go.transform,
                Renderer = sr,
                Shadow = shadow,
            };
        }
    }
}
