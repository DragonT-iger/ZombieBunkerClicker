using System.Collections.Generic;
using UnityEngine;

namespace ZBD.View
{
    /// <summary>
    /// 좀비 떼 비주얼. 시뮬의 좀비 수(state.Zombies)에 맞춰 개체를 스폰/제거하고
    /// 오른쪽에서 방벽까지 걸어와 공격 모션을 반복한다. 로직은 전부 시뮬에 있고 여긴 연출만.
    /// </summary>
    public sealed class ZombieHorde : MonoBehaviour
    {
        const int MaxVisible = 30;      // 시뮬 수가 커져도 화면엔 이만큼만
        const float SpawnX = 10f;
        const float WalkSpeed = 1.2f;
        const float DieSeconds = 0.7f;

        sealed class ZombieVisual
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Color BaseColor;
            public float TargetX;
            public float BobPhase;
            public float DieTimer; // 0보다 크면 사망 연출 중
        }

        readonly List<ZombieVisual> _active = new List<ZombieVisual>();
        readonly List<ZombieVisual> _dying = new List<ZombieVisual>();
        readonly Stack<ZombieVisual> _pool = new Stack<ZombieVisual>();
        Sprite[] _variants;

        public static ZombieHorde Create()
        {
            var go = new GameObject("ZombieHorde");
            var horde = go.AddComponent<ZombieHorde>();
            horde._variants = new[]
            {
                SpriteFactory.Zombie(0),
                SpriteFactory.Zombie(1),
                SpriteFactory.Zombie(2),
            };
            return horde;
        }

        /// <summary>시뮬 좀비 수와 화면 개체 수를 맞춘다. 틱 후 호출.</summary>
        public void Sync(int simCount)
        {
            int target = Mathf.Min(simCount, MaxVisible);

            while (_active.Count < target) Spawn();
            while (_active.Count > target) Kill(_active.Count - 1);
        }

        /// <summary>매 프레임 연출: 걷기, 공격 흔들림, 사망 페이드.</summary>
        public void Animate(float dt, Color ambient)
        {
            float time = Time.time;

            for (int i = 0; i < _active.Count; i++)
            {
                var z = _active[i];
                var pos = z.Transform.position;

                if (pos.x > z.TargetX)
                {
                    // 접근: 걷기 + 절뚝이는 상하 흔들림
                    pos.x -= WalkSpeed * dt;
                    pos.y = BunkerView.GroundY + Mathf.Abs(Mathf.Sin(time * 6f + z.BobPhase)) * 0.06f;
                }
                else
                {
                    // 방벽 도달: 공격 모션 (앞뒤 들이받기)
                    pos.x = z.TargetX + Mathf.Sin(time * 8f + z.BobPhase) * 0.06f - 0.03f;
                    pos.y = BunkerView.GroundY;
                }
                z.Transform.position = pos;
                z.Renderer.color = z.BaseColor * ambient;
            }

            for (int i = _dying.Count - 1; i >= 0; i--)
            {
                var z = _dying[i];
                z.DieTimer -= dt;
                float t = Mathf.Clamp01(z.DieTimer / DieSeconds);

                // 뒤로 넘어지며 페이드아웃
                z.Transform.rotation = Quaternion.Euler(0f, 0f, -80f * (1f - t));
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

        void Spawn()
        {
            ZombieVisual z = _pool.Count > 0 ? _pool.Pop() : NewVisual();

            int index = _active.Count;
            // 방벽 앞에 줄지어 서도록 개체별 목표 오프셋
            z.TargetX = BunkerView.WallX + 0.55f + (index % 6) * 0.38f + (index / 6) * 0.15f;
            z.BobPhase = Random.value * 10f;
            z.DieTimer = 0f;

            z.Transform.position = new Vector3(SpawnX + Random.value * 3f, BunkerView.GroundY, -0.5f);
            z.Transform.rotation = Quaternion.identity;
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
