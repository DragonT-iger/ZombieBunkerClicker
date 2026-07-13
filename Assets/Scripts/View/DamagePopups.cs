using System.Collections.Generic;
using UnityEngine;

namespace ZBD.View
{
    /// <summary>
    /// 월드 공간 숫자 팝업 풀 (위로 떠오르며 페이드아웃).
    /// 공격 데미지·벽 피해(ZombieHorde)와 탄약 배달(BunkerView)이 색만 달리해 공유한다.
    /// 소유자가 매 프레임 Animate(dt)를 호출해야 한다.
    /// </summary>
    public sealed class DamagePopups
    {
        const float PopupSeconds = 0.9f;
        const float PopupRiseSpeed = 0.9f;

        sealed class Popup
        {
            public Transform Transform;
            public TextMesh Text;
            public float Timer;
        }

        readonly List<Popup> _active = new List<Popup>();
        readonly Stack<Popup> _pool = new Stack<Popup>();
        readonly Transform _parent;
        readonly Color _color;
        Font _font;

        public DamagePopups(Transform parent, Color color)
        {
            _parent = parent;
            _color = color;
        }

        public void Show(Vector3 position, string text)
        {
            Popup p = _pool.Count > 0 ? _pool.Pop() : NewPopup();

            p.Transform.position = position;
            p.Text.text = text;
            p.Timer = PopupSeconds;
            p.Transform.gameObject.SetActive(true);
            _active.Add(p);
        }

        public void Animate(float dt)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var p = _active[i];
                p.Timer -= dt;
                p.Transform.position += Vector3.up * (PopupRiseSpeed * dt);

                var c = p.Text.color;
                c.a = Mathf.Clamp01(p.Timer / PopupSeconds);
                p.Text.color = c;

                if (p.Timer <= 0f)
                {
                    p.Transform.gameObject.SetActive(false);
                    _active.RemoveAt(i);
                    _pool.Push(p);
                }
            }
        }

        Popup NewPopup()
        {
            if (_font == null)
            {
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            var go = new GameObject("DamagePopup");
            go.transform.SetParent(_parent, false);
            var text = go.AddComponent<TextMesh>();
            text.font = _font;
            text.fontSize = 48;
            text.characterSize = 0.08f;
            text.anchor = TextAnchor.MiddleCenter;
            text.color = _color;

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.material = _font.material;
            renderer.sortingOrder = 30;

            return new Popup { Transform = go.transform, Text = text };
        }
    }
}
