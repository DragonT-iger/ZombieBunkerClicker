using UnityEngine;

namespace ZBD.View
{
    /// <summary>
    /// 프로토타입용 런타임 픽셀 스프라이트 생성기.
    /// 이후 실제 아트(Aseprite)로 교체할 때 이 팩토리 호출부만 SpriteRenderer.sprite 할당으로 바꾸면 된다.
    /// </summary>
    public static class SpriteFactory
    {
        public const float PixelsPerUnit = 10f;

        /// <summary>원형 링 스프라이트 (방벽 표현용). 중심 피벗.</summary>
        public static Sprite Ring(int diameter, int thickness, Color color)
        {
            var tex = NewTexture(diameter, diameter);
            float center = (diameter - 1) * 0.5f;
            float outer = diameter * 0.5f;
            float inner = outer - thickness;

            for (int y = 0; y < diameter; y++)
            {
                for (int x = 0; x < diameter; x++)
                {
                    float dist = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                    if (dist <= outer && dist >= inner)
                    {
                        tex.SetPixel(x, y, color);
                    }
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, diameter, diameter),
                new Vector2(0.5f, 0.5f), PixelsPerUnit);
        }

        /// <summary>노이즈가 살짝 섞인 단색 사각형 스프라이트.</summary>
        public static Sprite Rect(int w, int h, Color color, float noise = 0.06f, int seed = 1)
        {
            var tex = NewTexture(w, h);
            var rng = new System.Random(seed);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float n = 1f - noise + (float)rng.NextDouble() * noise * 2f;
                    tex.SetPixel(x, y, new Color(color.r * n, color.g * n, color.b * n, color.a));
                }
            }
            tex.Apply();
            return ToSprite(tex, w, h);
        }

        /// <summary>간단한 좀비 실루엣 (머리 + 몸 + 팔 + 다리). variant로 색/체형 변화.</summary>
        public static Sprite Zombie(int variant)
        {
            const int w = 9, h = 14;
            var tex = NewTexture(w, h);
            var rng = new System.Random(variant * 7919 + 13);

            float hue = 0.28f + (float)rng.NextDouble() * 0.08f; // 녹색 계열
            Color body = Color.HSVToRGB(hue, 0.45f, 0.45f);
            Color skin = Color.HSVToRGB(hue, 0.5f, 0.62f);
            Color dark = body * 0.6f;

            // 다리 (y 0-4)
            FillRect(tex, 2, 0, 2, 5, dark);
            FillRect(tex, 5, 0, 2, 5, dark);
            // 몸통 (y 5-9)
            FillRect(tex, 1, 5, 7, 5, body);
            // 앞으로 뻗은 팔 (y 7-8, 좀비 특유의 자세 — 왼쪽 = 진행 방향)
            FillRect(tex, 0, 7, 2, 2, skin);
            // 머리 (y 10-13)
            FillRect(tex, 2, 10, 5, 4, skin);
            // 눈
            tex.SetPixel(2, 12, Color.black);
            // 부패 얼룩
            for (int i = 0; i < 5; i++)
            {
                tex.SetPixel(rng.Next(1, 8), rng.Next(5, 10), dark);
            }

            tex.Apply();
            return ToSprite(tex, w, h);
        }

        static Texture2D NewTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var clear = new Color(0, 0, 0, 0);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    tex.SetPixel(x, y, clear);
            return tex;
        }

        static void FillRect(Texture2D tex, int x, int y, int w, int h, Color c)
        {
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                    tex.SetPixel(xx, yy, c);
        }

        static Sprite ToSprite(Texture2D tex, int w, int h)
        {
            // 중심 피벗: 탑다운 배치/회전 기준
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, w, h),
                new Vector2(0.5f, 0.5f), PixelsPerUnit);
        }
    }
}
