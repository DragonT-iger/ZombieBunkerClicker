using UnityEngine;

namespace ZBD.View
{
    /// <summary>
    /// 런타임 단색 스프라이트 생성기 — 빔·HP 바·불빛 같은 플랫 요소 전용.
    /// 그림 있는 스프라이트(좀비·벙커)는 ArtLibrary(Resources/Art)에서 로드한다.
    /// </summary>
    public static class SpriteFactory
    {
        public const float PixelsPerUnit = 10f;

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

        static Sprite _disc;
        public static Sprite Disc
        {
            get
            {
                if (_disc != null) return _disc;
                const int size = 64;
                var tex = NewTexture(size, size);
                tex.filterMode = FilterMode.Bilinear;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = new Vector2(x - 31.5f, y - 31.5f).magnitude;
                        tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(31.5f - d)));
                    }
                tex.Apply();
                _disc = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f, size);
                return _disc;
            }
        }

        // 레벨 상승 효과에만 쓰는 투명한 테두리와 네 갈래 별.
        public static Sprite UpgradeEffect(bool ring)
        {
            int size = ring ? 192 : 64;
            var tex = NewTexture(size, size);
            tex.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = Mathf.Abs((2f * x + 1) / size - 1);
                    float v = Mathf.Abs((2f * y + 1) / size - 1);
                    float edge = ring
                        ? (.023f - Mathf.Abs(Mathf.Sqrt(u * u + v * v) - .95f)) * size
                        : (1 - Mathf.Sqrt(u) - Mathf.Sqrt(v)) * size;
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(edge)));
                }
            tex.Apply(false, true);
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, size, size), Vector2.one * .5f, size, 0, SpriteMeshType.FullRect);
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

        static Sprite ToSprite(Texture2D tex, int w, int h)
        {
            // 중심 피벗: 탑다운 배치/회전 기준
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, w, h),
                new Vector2(0.5f, 0.5f), PixelsPerUnit);
        }
    }
}
