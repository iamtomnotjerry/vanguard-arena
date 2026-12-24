using System.Collections.Generic;
using UnityEngine;
using VanguardArena.Core.Waves;

namespace VanguardArena.Runtime.Rendering
{
    /// <summary>
    /// Generates crisp, anti-aliased procedural 2D sprites once and caches them so the game renders
    /// sharp geometric arcade visuals with zero external texture dependencies or missing-material artifacts.
    /// </summary>
    public sealed class ProceduralSpriteLibrary
    {
        private readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>(16);

        public Sprite PlayerSprite => GetOrCreate("player", () => BuildPolygonSprite(128, 3, 0f, true));
        public Sprite ProjectileSprite => GetOrCreate("projectile", () => BuildBoltSprite(64));
        public Sprite XpGemSprite => GetOrCreate("xpgem", () => BuildPolygonSprite(64, 4, 45f, false));
        public Sprite RingPulseSprite => GetOrCreate("pulse", () => BuildRingSprite(128));
        public Sprite ObstacleSprite => GetOrCreate("obstacle", () => BuildObstacleTileSprite(128));
        public Sprite SolidSquareSprite => GetOrCreate("square", () => BuildSolidSprite(16));
        public Sprite FloorTileSprite => GetOrCreate("floor", () => BuildFloorGridTileSprite(128));

        public Sprite GetEnemySprite(EnemyShapeKind kind)
        {
            switch (kind)
            {
                case EnemyShapeKind.DiamondStalker:
                    return GetOrCreate("enemy_diamond", () => BuildPolygonSprite(128, 4, 0f, false));
                case EnemyShapeKind.HexagonBrute:
                    return GetOrCreate("enemy_hex", () => BuildPolygonSprite(128, 6, 30f, false));
                case EnemyShapeKind.OctagonBoss:
                    return GetOrCreate("enemy_boss", () => BuildPolygonSprite(128, 8, 22.5f, false));
                default:
                    return GetOrCreate("enemy_tri", () => BuildPolygonSprite(128, 3, 0f, false));
            }
        }

        private Sprite GetOrCreate(string key, System.Func<Sprite> builder)
        {
            if (_cache.TryGetValue(key, out Sprite sprite) && sprite != null)
            {
                return sprite;
            }

            sprite = builder();
            _cache[key] = sprite;
            return sprite;
        }

        private static Sprite BuildPolygonSprite(int size, int sides, float rotationDeg, bool isPlayerChevron)
        {
            var tex = CreateTexture(size);
            float half = (size - 1) * 0.5f;
            float maxRadius = half * 0.84f;
            float rotRad = rotationDeg * Mathf.Deg2Rad;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = (x - half) / maxRadius;
                    float py = (y - half) / maxRadius;
                    float sd;

                    if (isPlayerChevron)
                    {
                        // Crisp forward-facing tactical chevron pointing +X
                        sd = SignedDistChevron(px, py);
                    }
                    else
                    {
                        float rx = (px * Mathf.Cos(rotRad)) - (py * Mathf.Sin(rotRad));
                        float ry = (px * Mathf.Sin(rotRad)) + (py * Mathf.Cos(rotRad));
                        sd = SignedDistRegularPolygon(rx, ry, sides);
                    }

                    float aa = 2.4f / size;
                    float fill = Mathf.Clamp01((-sd) / aa);
                    float rim = Mathf.Clamp01(1f - Mathf.Abs(sd + 0.08f) / 0.11f) * fill;
                    float glow = Mathf.Exp(-Mathf.Max(0f, sd) * 7.5f) * 0.28f;

                    float alpha = Mathf.Clamp01(Mathf.Max(fill, glow));
                    float luminance = Mathf.Lerp(0.76f, 1.0f, rim);
                    pixels[(y * size) + x] = new Color(luminance, luminance, luminance, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite BuildBoltSprite(int size)
        {
            var tex = CreateTexture(size);
            float half = (size - 1) * 0.5f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / (half * 0.88f);
                    float ny = (y - half) / (half * 0.36f);
                    float d = Mathf.Sqrt((nx * nx) + (ny * ny));
                    float core = Mathf.Clamp01((1f - d) * 4.5f);
                    float halo = Mathf.Exp(-Mathf.Max(0f, d - 0.5f) * 3.5f) * 0.55f;
                    float a = Mathf.Clamp01(Mathf.Max(core, halo));
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite BuildRingSprite(int size)
        {
            var tex = CreateTexture(size);
            float half = (size - 1) * 0.5f;
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / (half * 0.92f);
                    float ny = (y - half) / (half * 0.92f);
                    float d = Mathf.Sqrt((nx * nx) + (ny * ny));
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(d - 0.78f) / 0.16f);
                    float innerGlow = Mathf.Clamp01(1f - d) * 0.18f;
                    float a = Mathf.Clamp01(ring + innerGlow);
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite BuildObstacleTileSprite(int size)
        {
            var tex = CreateTexture(size);
            Color[] pixels = new Color[size * size];
            Color baseFill = new Color(0.14f, 0.19f, 0.27f, 1f);
            Color border = new Color(0.32f, 0.45f, 0.62f, 1f);
            Color stripe = new Color(0.18f, 0.25f, 0.35f, 1f);

            int b = Mathf.Max(4, size / 18);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < b || x >= size - b || y < b || y >= size - b;
                    bool isDiag = ((x + y) / 14) % 2 == 0;
                    pixels[(y * size) + x] = isBorder ? border : (isDiag ? stripe : baseFill);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite BuildFloorGridTileSprite(int size)
        {
            var tex = CreateTexture(size);
            tex.wrapMode = TextureWrapMode.Repeat;
            Color[] pixels = new Color[size * size];
            Color floor = new Color(0.055f, 0.075f, 0.115f, 1f);
            Color line = new Color(0.105f, 0.145f, 0.215f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isLine = x <= 1 || y <= 1;
                    pixels[(y * size) + x] = isLine ? line : floor;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite BuildSolidSprite(int size)
        {
            var tex = CreateTexture(size);
            Color[] pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Color.white;
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Texture2D CreateTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            return tex;
        }

        private static float SignedDistRegularPolygon(float x, float y, int sides)
        {
            float angle = Mathf.Atan2(y, x);
            float sector = (2f * Mathf.PI) / sides;
            float halfSector = sector * 0.5f;
            float localAngle = Mathf.Repeat(angle + halfSector, sector) - halfSector;
            float dist = Mathf.Sqrt((x * x) + (y * y));
            float apothem = Mathf.Cos(halfSector);
            return (dist * Mathf.Cos(localAngle)) - apothem;
        }

        private static float SignedDistChevron(float x, float y)
        {
            // Triangle pointing +X with rear notch
            float dTop = (0.45f * x + 0.89f * Mathf.Abs(y)) - 0.44f;
            float dBack = -x - 0.72f;
            float outer = Mathf.Max(dTop, dBack);
            float notch = -Mathf.Max(x + 0.30f, Mathf.Abs(y) - 0.34f);
            return Mathf.Max(outer, notch);
        }
    }
}
