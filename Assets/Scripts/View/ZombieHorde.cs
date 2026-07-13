using System.Collections.Generic;
using UnityEngine;
using ZBD.Sim;

namespace ZBD.View
{
    /// <summary>
    /// 좀비 떼 비주얼 (탑다운). 시뮬의 좀비 수(state.Zombies)에 맞춰 개체를 스폰/제거하고,
    /// 사방(랜덤 각도)에서 중앙 벙커를 향해 걸어와 방벽 링 앞에서 공격 모션을 반복한다.
    /// 좀비는 세션 중에만 존재한다 — 시뮬이 웨이브마다 스폰하고 세션 종료 시 0으로 만들며 뷰는 그걸 따라간다.
    /// </summary>
    public sealed class ZombieHorde : MonoBehaviour
    {
        const int MaxVisible = 30;      // 시뮬 수가 커져도 화면엔 이만큼만
        const float SpawnRadiusMin = 7f;
        const float SpawnRadiusMax = 10f;
        const float WalkSpeed = 1.2f;
        const float DieSeconds = 0.7f;

        sealed class ZombieVisual
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Color BaseColor;
            public Vector2 Direction;   // 중앙을 향한 단위 벡터
            public float StopRadius;    // 방벽 앞 정지 거리 (개체별 오프셋)
            public float BobPhase;
            public float DieTimer;      // 0보다 크면 사망 연출 중
        }

        readonly List<ZombieVisual> _active = new List<ZombieVisual>();
        readonly List<ZombieVisual> _dying = new List<ZombieVisual>();
        readonly Stack<ZombieVisual> _pool = new Stack<ZombieVisual>();
        Sprite[] _variants;

        SpriteRenderer _beam;   // 자동 공격 빔 (재사용)
        float _beamTimer;
        const float BeamSeconds = 0.18f;

        DamagePopups _damagePopups;     // 공격 데미지 숫자 (a/b/c 축약 표기)
        DamagePopups _wallHitPopups;    // 벽 피해 숫자 — 방벽에 도달한 좀비 개체별로 띄운다
        readonly List<ZombieVisual> _attackers = new List<ZombieVisual>(); // ShowWallDamage 재사용 버퍼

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

        /// <summary>
        /// 자동 공격 연출: 벙커에서 방벽 근처 좀비에게 빔을 쏘고,
        /// 이번 프레임의 발사별 데미지를 각각 축약 표기(10a, 10b…)로 띄운다.
        /// 겹치지 않게 살짝 흩뿌린다. 틱 이벤트로 호출.
        /// </summary>
        public void ShowAttack(IReadOnlyList<int> damages)
        {
            if (_active.Count == 0 || damages.Count == 0) return;

            // 가장 가까운(방벽에 붙은) 개체 우선 — 시뮬의 "맨 앞 좀비"에 해당
            Vector2 center = BunkerView.Center;
            Vector2 to = _active[ClosestActiveIndex()].Transform.position;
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

            for (int i = 0; i < damages.Count; i++)
            {
                if (damages[i] <= 0) continue;
                float jx = (Random.value - 0.5f) * 0.7f;
                float jy = Random.value * 0.35f;
                _damagePopups.Show(new Vector3(to.x + jx, to.y + 0.4f + jy, -0.7f),
                    NumberFormat.Compact(damages[i]));
            }
        }

        /// <summary>
        /// 벽이 받은 피해를 방벽에 도달한 좀비 개체별로 나눠 각자 머리 위에 띄운다.
        /// 시뮬은 틱당 합산 피해 하나만 주므로 뷰에서 분배한다 (피해 &lt; 개체 수면 일부만 1씩).
        /// 아직 도달한 개체가 없으면 방벽 위 한 곳에 합산 표기. 틱 이벤트로 호출.
        /// </summary>
        public void ShowWallDamage(int total)
        {
            if (total <= 0) return;

            Vector2 center = BunkerView.Center;
            _attackers.Clear();
            for (int i = 0; i < _active.Count; i++)
            {
                var z = _active[i];
                float dist = Vector2.Distance(z.Transform.position, center);
                if (dist <= z.StopRadius + 0.1f) _attackers.Add(z);
            }

            if (_attackers.Count == 0)
            {
                float angle = Random.value * Mathf.PI * 2f;
                Vector2 pos = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle))
                    * (BunkerView.WallRadius + 0.2f);
                _wallHitPopups.Show(new Vector3(pos.x, pos.y, -0.7f),
                    "-" + NumberFormat.Compact(total));
                return;
            }

            int count = Mathf.Min(_attackers.Count, total);
            int share = total / count;
            int remainder = total % count;
            for (int i = 0; i < count; i++)
            {
                int amount = share + (i < remainder ? 1 : 0);
                Vector3 at = _attackers[i].Transform.position;
                float jx = (Random.value - 0.5f) * 0.3f;
                _wallHitPopups.Show(new Vector3(at.x + jx, at.y + 0.45f, -0.7f),
                    "-" + NumberFormat.Compact(amount));
            }
        }

        /// <summary>시뮬 좀비 수와 화면 개체 수를 맞춘다. 틱 후 호출.
        /// 보스 웨이브 중 새로 나타나는 개체는 보스 비주얼로 스폰한다.</summary>
        public void Sync(int simCount, bool bossWave)
        {
            int target = Mathf.Min(simCount, MaxVisible);

            while (_active.Count < target) Spawn(bossWave);
            // 시뮬은 맨 앞 좀비부터 죽이므로, 뷰도 빔이 겨냥한 가장 가까운 개체를 제거한다.
            while (_active.Count > target) Kill(ClosestActiveIndex());
        }

        /// <summary>벙커 중심에 가장 가까운 활성 개체 인덱스 (빔 타겟·사망 연출 공용).</summary>
        int ClosestActiveIndex()
        {
            Vector2 center = BunkerView.Center;
            int closest = 0;
            float best = float.MaxValue;
            for (int i = 0; i < _active.Count; i++)
            {
                float d = Vector2.SqrMagnitude((Vector2)_active[i].Transform.position - center);
                if (d < best) { best = d; closest = i; }
            }
            return closest;
        }

        /// <summary>매 프레임 연출: 접근, 공격 들이받기, 사망 페이드.</summary>
        public void Animate(float dt, Color ambient)
        {
            float time = Time.time;
            Vector2 center = BunkerView.Center;

            for (int i = 0; i < _active.Count; i++)
            {
                var z = _active[i];
                Vector2 pos = z.Transform.position;
                float dist = Vector2.Distance(pos, center);

                if (dist > z.StopRadius)
                {
                    // 접근: 중앙으로 걷기 + 절뚝이는 좌우 흔들림
                    Vector2 side = new Vector2(-z.Direction.y, z.Direction.x);
                    pos += z.Direction * (WalkSpeed * dt);
                    pos += side * (Mathf.Sin(time * 6f + z.BobPhase) * 0.15f * dt);
                }
                else
                {
                    // 방벽 도달: 정지 — 피해는 시뮬이 넣고, 연출은 피해 숫자 팝업이 담당
                    pos = center + (pos - center).normalized * z.StopRadius;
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

        void Spawn(bool boss)
        {
            ZombieVisual z = _pool.Count > 0 ? _pool.Pop() : NewVisual();

            // 사방 랜덤 각도에서 등장
            float angle = Random.value * Mathf.PI * 2f;
            float radius = Random.Range(SpawnRadiusMin, SpawnRadiusMax);
            Vector2 spawnPos = BunkerView.Center
                + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

            z.Direction = (BunkerView.Center - spawnPos).normalized;
            z.StopRadius = BunkerView.WallRadius + 0.35f + Random.value * 0.5f;
            z.BobPhase = Random.value * 10f;
            z.DieTimer = 0f;

            // 보스는 대형 + 붉은 기 — 풀 재사용 대비 매 스폰마다 리셋
            float scale = boss ? 2.2f : 1f;
            z.Transform.localScale = new Vector3(scale, scale, 1f);
            z.BaseColor = boss ? new Color(1f, 0.72f, 0.72f) : Color.white;

            z.Transform.position = new Vector3(spawnPos.x, spawnPos.y, -0.5f);
            // Kenney 스프라이트는 오른쪽(+X)을 보고 그려져 있음 → 진행 방향으로 회전
            float facing = Mathf.Atan2(z.Direction.y, z.Direction.x) * Mathf.Rad2Deg;
            z.Transform.rotation = Quaternion.Euler(0f, 0f, facing);
            z.Transform.gameObject.SetActive(true);
            z.Renderer.sprite = _variants[Random.Range(0, _variants.Length)];
            z.Renderer.color = z.BaseColor;

            _active.Add(z);
        }

        void Kill(int index)
        {
            var z = _active[index];
            _active.RemoveAt(index);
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
