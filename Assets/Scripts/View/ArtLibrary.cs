using UnityEngine;

namespace ZBD.View
{
    /// <summary>
    /// Resources/Art 스프라이트 로더. 임포트 설정은 ArtImportSettings가 관리한다.
    /// </summary>
    public static class ArtLibrary
    {
        public static Sprite Load(string name)
        {
            var sprite = Resources.Load<Sprite>("Art/" + name);
            if (sprite == null)
            {
                Debug.LogError($"[Art] Resources/Art/{name}.png 스프라이트를 찾을 수 없습니다.");
            }
            return sprite;
        }
    }

    // 벙커 그림의 공통 좌표계. 원점은 본체 중앙, 양의 Y는 위쪽이다.
    public static class BunkerArt
    {
        public const float Ppu = 148f;
        const int LevelsPerStyle = 7;
        const int Styles = 5;
        const int Bodies = LevelsPerStyle * Styles;
        public const int Flash = Bodies + Styles * 2;
        public static int Body(int level) => Mathf.Clamp(level, 1, Bodies) - 1;
        public static int Cap(int level) => Bodies + 2 * (Body(level) / LevelsPerStyle);
        public static int Barrel(int level) => Cap(level) + 1;
        static int Style(int level) => Body(level) / LevelsPerStyle;
        public static float FlashScale(int level) => 1f + .18f * Style(level);

        // 로비와 전투에서 같은 단일 포신을 사용한다. 반동은 길이를 바꾸지 않고 포신을 뒤로 민다.
        public static (Vector2 center, Vector2 tip, float width) GunPose(int level, Vector2 direction, float recoil)
        {
            int style = Style(level);
            float horizontal = 105 + style * 14 + (style > 0 ? 17 : 0);
            float vertical = 74 + style * 7;
            float reach = Mathf.Sqrt(horizontal * horizontal * direction.x * direction.x
                + vertical * vertical * direction.y * direction.y);
            float start = 25 + 10 * direction.y + style * 2;
            float width = reach - start;
            float end = reach - recoil * (12 + style * 3);
            return (Pivot + direction * (end - width * .5f), Pivot + direction * end, width);
        }

        public static readonly Vector2 Pivot = new Vector2(5, 47);
        [System.Serializable]
        public class Part
        {
            public string name;
            public int x, y, w, h, left, top;
            [System.NonSerialized] public Sprite sprite;
            public Vector2 Center => new Vector2(left + w * 0.5f, -top - h * 0.5f);
        }

        [System.Serializable]
        class Layout { public Part[] parts = null; }
        static Part[] _parts;
        public static Part Get(int index)
        {
            if (_parts == null || !_parts[0].sprite)
            {
                var data = Resources.Load<TextAsset>("Art/bunker_layout");
                _parts = JsonUtility.FromJson<Layout>(data.text).parts;
                var atlas = ArtLibrary.Load("bunker_parts").texture;
                foreach (var p in _parts)
                {
                    var rect = new Rect(p.x, atlas.height - p.y - p.h, p.w, p.h);
                    p.sprite = Sprite.Create(atlas, rect, Vector2.one * 0.5f, Ppu, 0, SpriteMeshType.FullRect);
                    p.sprite.name = p.name;
                }
            }
            return _parts[index];
        }
    }
}
