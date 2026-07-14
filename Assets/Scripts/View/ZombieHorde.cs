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
        const float DieSeconds = 0.7f;
        // 공격 들이받기: 피해 틱에 맞춰 방벽 쪽으로 확 밀었다 돌아오는 모션
        const float LungeSeconds = 0.35f;
        const float LungeDepth = 0.3f;

        sealed class ZombieVisual
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Color BaseColor;
            public int Id;
            public int SeenGeneration;
            public float StopRadius;    // 방벽 앞 정지 거리 (개체별 오프셋)
            public float DieTimer;      // 0보다 크면 사망 연출 중
            public float AttackTimer;   // 0보다 크면 들이받기 모션 중
            public float BaseScale;     // 보스 구분용 기본 스케일 (펀치 효과 기준값)
        }

        readonly List<ZombieVisual> _active = new List<ZombieVisual>();
        readonly Dictionary<int, ZombieVisual> _byId = new Dictionary<int, ZombieVisual>();
        readonly List<ZombieVisual> _dying = new List<ZombieVisual>();
        readonly Stack<ZombieVisual> _pool = new Stack<ZombieVisual>();
        Sprite[] _variants;

        SpriteRenderer _beam;   // 자동 공격 빔 (재사용)
        float _beamTimer;
        const float BeamSeconds = 0.18f;

        DamagePopups _damagePopups;     // 공격 데미지 숫자 (a/b/c 축약 표기)
        DamagePopups _wallHitPopups;    // 벽 피해 숫자 — 방벽에 도달한 좀비 개체별로 띄운다
        int _syncGeneration;

        public static ZombieHorde Create()
        {
            var go = new GameObject("ZombieHorde");
            var horde = go.AddComponent<ZombieHorde>();
            // Kenney 팩 좀비 — hold(양팔 앞으로)가 주 포즈, stand는 가끔 섞이는 변형
            horde._variants = new[]
            {
                ArtLibrary.Load("zombie_hold"),
                ArtLibrary.Load("zombie_hold"),
                ArtLibrary.Load("zombie_stand"),
            };
            var beamGo = new GameObject("AttackBeam");
            beamGo.transform.SetParent(go.transform, false);
            horde._beam = beamGo.AddComponent<SpriteRenderer>();
            horde._beam.sprite = SpriteFactory.Rect(2, 2, new Color(1f, 0.9f, 0.5f), 0f, 99);
            horde._beam.sortingOrder = 25;
            beamGo.SetActive(false);

            horde._damagePopups = new DamagePopups(go.transform, new Color(1f, 0.9f, 0.45f));
            horde._wallHitPopups = new DamagePopups(go.transform, new Color(1f, 0.35f, 0.3f));

            return horde;
        }

        /// <summary>벙커 발사 이벤트를 해당 좀비 ID의 빔과 피해 숫자로 표시한다.</summary>
        public void ShowBunkerHit(int zombieId, BigNumber damage)
        {
            if (damage <= 0 || !_byId.TryGetValue(zombieId, out ZombieVisual zombie)) return;

            Vector2 center = BunkerView.Center;
            Vector2 to = zombie.Transform.position;
            Vector2 mid = (center + to) * 0.5f;
            float dist = Vector2.Distance(center, to);
            float angle = Mathf.Atan2(to.y - center.y, to.x - center.x) * Mathf.Rad2Deg;

            var t = _beam.transform;
            t.position = new Vector3(mid.x, mid.y, -0.6f);
            t.rotation = Quaternion.Euler(0f, 0f, angle);
            t.localScale = new Vector3(dist / 0.2f, 0.4f, 1f); // 스프라이트 0.2 world 기준
            var color = _beam.color;
            color.a = 1f;
            _beam.color = color;
            _beam.gameObject.SetActive(true);
            _beamTimer = BeamSeconds;

            float jx = (Random.value - 0.5f) * 0.7f;
            float jy = Random.value * 0.35f;
            _damagePopups.Show(new Vector3(to.x + jx, to.y + 0.4f + jy, -0.7f),
                NumberFormat.Compact(damage));
        }

        /// <summary>개별 좀비의 실제 타격 순간에 들이받기와 해당 피해 숫자를 표시한다.</summary>
        public void ShowWallHit(int zombieId, BigNumber damage)
        {
            if (damage <= 0 || !_byId.TryGetValue(zombieId, out ZombieVisual zombie)) return;

            zombie.AttackTimer = LungeSeconds;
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
            }

            for (int i = _active.Count - 1; i >= 0; i--)
                if (_active[i].SeenGeneration != _syncGeneration) Kill(i);
        }

        /// <summary>매 프레임 연출: 접근, 공격 들이받기, 사망 페이드.</summary>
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

                if (dist > z.StopRadius)
                {
                    // 접근: 현재 위치에서 중앙을 다시 겨냥해 곧장 걷는다.
                    // 포커스 복귀 등으로 dt가 튀어도(x 배속) 방벽을 관통해 반대편으로
                    // 넘어가지 않도록, 한 프레임 이동량을 남은 거리로 클램프한다.
                    float step = Mathf.Min(WalkSpeed * dt, dist - z.StopRadius);
                    pos += direction * step;

                    float facing = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                    z.Transform.rotation = Quaternion.Euler(0f, 0f, facing);
                }
                else
                {
                    // 방벽 도달: 시뮬의 개별 WallDamaged 이벤트가 올 때까지 벽 앞에서 대기한다.
                    pos = center + (pos - center).normalized * z.StopRadius;

                    float punch = 0f;
                    if (z.AttackTimer > 0f)
                    {
                        z.AttackTimer -= dt;
                        // 0→1→0 사인 곡선: 빠르게 밀고 들어갔다 제자리로
                        punch = Mathf.Sin(Mathf.Clamp01(1f - z.AttackTimer / LungeSeconds) * Mathf.PI);
                        pos += direction * (punch * LungeDepth);
                    }
                    float s = z.BaseScale * (1f + punch * 0.12f);
                    z.Transform.localScale = new Vector3(s, s, 1f);
                }

                z.Transform.position = new Vector3(pos.x, pos.y, -0.5f);
                z.Renderer.color = z.BaseColor * ambient;
            }

            _damagePopups.Animate(dt);
            _wallHitPopups.Animate(dt);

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
                z.DieTimer -= dt;
                float t = Mathf.Clamp01(z.DieTimer / DieSeconds);

                // 쓰러지며 페이드아웃
                z.Transform.rotation *= Quaternion.Euler(0f, 0f, 220f * dt);
                var c = z.BaseColor * ambient;
                c.a = t;
                z.Renderer.color = c;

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

            // 보스는 대형 + 붉은 기 — 풀 재사용 대비 매 스폰마다 리셋
            z.BaseScale = agent.IsBoss ? 2.2f : 1f;
            z.Transform.localScale = new Vector3(z.BaseScale, z.BaseScale, 1f);
            z.BaseColor = agent.IsBoss ? new Color(1f, 0.72f, 0.72f) : Color.white;

            z.Transform.position = new Vector3(spawnPos.x, spawnPos.y, -0.5f);
            // Kenney 스프라이트는 오른쪽(+X)을 보고 그려져 있음 → 진행 방향으로 회전
            float facing = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            z.Transform.rotation = Quaternion.Euler(0f, 0f, facing);
            z.Transform.gameObject.SetActive(true);
            z.Renderer.sprite = _variants[Mathf.Abs(agent.Id) % _variants.Length];
            z.Renderer.color = z.BaseColor;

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
            return new ZombieVisual
            {
                Transform = go.transform,
                Renderer = sr,
                BaseColor = Color.white,
            };
        }
    }
}
