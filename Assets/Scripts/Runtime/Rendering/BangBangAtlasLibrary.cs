using System;
using System.Collections.Generic;
using UnityEngine;

namespace VanguardArena.Runtime.Rendering
{
    public enum TankVisualKind
    {
        Steel = 0,
        FlyingWing = 1,
        Po = 2
    }

    public enum BulletVisualKind
    {
        PlasmaShell = 0,
        ArtilleryMissile = 1,
        SteamedBun = 2,
        CryoBolt = 3
    }

    /// <summary>
    /// Runtime sprite-atlas parser and cache for authentic 8-directional Bang Bang tank bodies,
    /// independent rotating turrets, multi-frame explosions, bullets, destructible crates, and battlefields.
    /// Slices Texture2D atlases once at startup using exact JSON frame rectangles -> 0 B runtime allocation.
    /// </summary>
    public sealed class BangBangAtlasLibrary
    {
        [Serializable]
        private sealed class TankAnimJson
        {
            public int[] grid;
            public TankFrameJson[] frames;
        }

        [Serializable]
        private sealed class TankFrameJson
        {
            public int index;
            public int[] rect;
            public int[] pivot;
        }

        [Serializable]
        private sealed class FxAnimJson
        {
            public int count;
            public FxFrameJson[] frames;
        }

        [Serializable]
        private sealed class FxFrameJson
        {
            public int[] rect;
            public int[] pivot;
        }

        public sealed class TankSpriteSet
        {
            public Sprite[] BodyFrames;     // 8 directions * FramesPerDirection
            public int FramesPerDirection;
            public Sprite[] TurretFrames;   // 1 frame (Steel/Wing) or 6 frames (Po)
            public Sprite PreviewBody;
            public Sprite PreviewTurret;
        }

        private readonly Dictionary<TankVisualKind, TankSpriteSet> _tanks = new Dictionary<TankVisualKind, TankSpriteSet>(4);
        private readonly Dictionary<BulletVisualKind, Sprite> _bullets = new Dictionary<BulletVisualKind, Sprite>(4);
        private readonly Dictionary<int, Sprite> _crates = new Dictionary<int, Sprite>(4);

        private Font _uiFont;
        public Sprite[] ExplosionFrames { get; private set; }
        public Sprite[] BigExplosionFrames { get; private set; }
        public Sprite[] MuzzleFireFrames { get; private set; }
        public Sprite MedkitSprite { get; private set; }
        public Sprite Map4Background { get; private set; }
        public Sprite Map1Background { get; private set; }
        public Font UiFont
        {
            get
            {
                if (!IsLoaded) LoadAll();
                return _uiFont;
            }
        }

        public bool IsLoaded { get; private set; }

        public void LoadAll()
        {
            if (IsLoaded) return;

            _tanks[TankVisualKind.Steel] = LoadTankSet("steel", 100f);
            _tanks[TankVisualKind.FlyingWing] = LoadTankSet("flying-wing", 100f);
            _tanks[TankVisualKind.Po] = LoadTankSet("po", 95f);

            _bullets[BulletVisualKind.PlasmaShell] = LoadSingleSprite("Art/FX/bullet_baoliedan", 52f);
            _bullets[BulletVisualKind.ArtilleryMissile] = LoadSingleSprite("Art/FX/bullet_artillery", 90f);
            _bullets[BulletVisualKind.SteamedBun] = LoadSingleSprite("Art/FX/bullet_baozi", 68f);
            _bullets[BulletVisualKind.CryoBolt] = LoadSingleSprite("Art/FX/bullet_ice", 52f);

            ExplosionFrames = LoadFxStrip("Art/FX/blow_explosion", 90f);
            BigExplosionFrames = LoadFxStrip("Art/FX/blow_steel", 110f);
            MuzzleFireFrames = LoadUniformHorizontalStrip("Art/fx_fire", 5, 95f);

            _crates[2003] = LoadSingleSprite("Art/Props/npc-2003", 68f);
            _crates[2004] = LoadSingleSprite("Art/Props/npc-2004", 68f);
            _crates[2005] = LoadSingleSprite("Art/Props/npc-2005", 92f);
            _crates[2006] = LoadSingleSprite("Art/Props/npc-2006", 92f);
            MedkitSprite = LoadSingleSprite("Art/Props/npc-1008", 85f);

            Map4Background = LoadSingleSprite("Art/map4_bg", 50f);
            Map1Background = LoadSingleSprite("Art/map1_bg", 50f);

            _uiFont = Resources.Load<Font>("Art/BeVietnamPro-Bold");
            if (_uiFont == null)
            {
                _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            IsLoaded = true;
        }

        public TankSpriteSet GetTank(TankVisualKind kind)
        {
            if (!IsLoaded) LoadAll();
            if (_tanks.TryGetValue(kind, out TankSpriteSet set)) return set;
            return _tanks.TryGetValue(TankVisualKind.Steel, out TankSpriteSet fallback) ? fallback : null;
        }

        /// <summary>
        /// Selects exact directional frame (0=Up, clockwise every 45 deg) + animated locomotion cycle,
        /// returning the residual angle in degrees for smooth chassis interpolation.
        /// </summary>
        public Sprite SampleTankBody(TankVisualKind kind, float moveAngleDeg, float animTime, bool isMoving, out float residualAngleDeg)
        {
            TankSpriteSet set = GetTank(kind);
            if (set == null || set.BodyFrames == null || set.BodyFrames.Length == 0)
            {
                residualAngleDeg = 0f;
                return null;
            }

            // Convert Unity angle (0=+X, 90=+Y CCW) to Bang Bang clockwise angle (0=+Y/Up, 90=+X/Right)
            float cwFromUp = Mathf.Repeat(90f - moveAngleDeg, 360f);
            int dirIndex = Mathf.RoundToInt(cwFromUp / 45f) % 8;
            float snappedCw = dirIndex * 45f;
            float deltaCw = Mathf.DeltaAngle(snappedCw, cwFromUp);
            residualAngleDeg = -deltaCw * 0.22f; // subtle chassis lean without tilting 2.5D silhouettes

            int fpd = Mathf.Max(1, set.FramesPerDirection);
            int frameInDir = isMoving && fpd > 1 ? Mathf.FloorToInt(animTime * (fpd >= 6 ? 14f : 8f)) % fpd : 0;
            int idx = Mathf.Clamp((dirIndex * fpd) + frameInDir, 0, set.BodyFrames.Length - 1);
            return set.BodyFrames[idx];
        }

        public Sprite SampleTankTurret(TankVisualKind kind, float recoilPhase01)
        {
            TankSpriteSet set = GetTank(kind);
            if (set == null || set.TurretFrames == null || set.TurretFrames.Length == 0) return null;
            if (set.TurretFrames.Length == 1) return set.TurretFrames[0];

            int idx = Mathf.Clamp(Mathf.FloorToInt(recoilPhase01 * set.TurretFrames.Length), 0, set.TurretFrames.Length - 1);
            return set.TurretFrames[idx];
        }

        public Sprite GetBullet(BulletVisualKind kind)
        {
            if (!IsLoaded) LoadAll();
            return _bullets.TryGetValue(kind, out Sprite s) ? s : null;
        }

        public Sprite GetCrate(int templetId)
        {
            if (!IsLoaded) LoadAll();
            if (_crates.TryGetValue(templetId, out Sprite s) && s != null) return s;
            return _crates.TryGetValue(2003, out Sprite fallback) ? fallback : null;
        }

        private static TankSpriteSet LoadTankSet(string folderName, float pixelsPerUnit)
        {
            Sprite[] bodyFrames = LoadTankAtlas($"Art/Tanks/{folderName}/body", pixelsPerUnit, out int fpd);
            Sprite[] turretFrames = LoadTankAtlas($"Art/Tanks/{folderName}/turret", pixelsPerUnit, out _);

            return new TankSpriteSet
            {
                BodyFrames = bodyFrames,
                FramesPerDirection = Mathf.Max(1, fpd),
                TurretFrames = turretFrames,
                PreviewBody = bodyFrames != null && bodyFrames.Length > 0 ? bodyFrames[0] : null,
                PreviewTurret = turretFrames != null && turretFrames.Length > 0 ? turretFrames[0] : null
            };
        }

        private static Sprite[] LoadTankAtlas(string resourceFolder, float ppu, out int framesPerDirection)
        {
            framesPerDirection = 1;
            Texture2D tex = Resources.Load<Texture2D>($"{resourceFolder}/atlas-00");
            TextAsset jsonAsset = Resources.Load<TextAsset>($"{resourceFolder}/animation");
            if (tex == null || jsonAsset == null)
            {
                return Array.Empty<Sprite>();
            }

            TankAnimJson meta = JsonUtility.FromJson<TankAnimJson>(jsonAsset.text);
            if (meta == null || meta.frames == null || meta.frames.Length == 0)
            {
                return new[] { Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu) };
            }

            if (meta.grid != null && meta.grid.Length >= 2 && meta.grid[1] == 8)
            {
                framesPerDirection = Mathf.Max(1, meta.grid[0]);
            }
            else if (meta.frames.Length >= 8 && meta.frames.Length % 8 == 0)
            {
                framesPerDirection = meta.frames.Length / 8;
            }

            var sprites = new Sprite[meta.frames.Length];
            for (int i = 0; i < meta.frames.Length; i++)
            {
                TankFrameJson f = meta.frames[i];
                if (f == null || f.rect == null || f.rect.Length < 4) continue;

                float rx = f.rect[0];
                float ryTop = f.rect[1];
                float rw = Mathf.Min(f.rect[2], tex.width - rx);
                float rh = Mathf.Min(f.rect[3], tex.height - ryTop);
                float ryUnity = Mathf.Max(0f, tex.height - ryTop - rh);

                Vector2 pivot01 = new Vector2(0.5f, 0.5f);
                if (f.pivot != null && f.pivot.Length >= 2 && rw > 1f && rh > 1f)
                {
                    float px = Mathf.Clamp01(f.pivot[0] / rw);
                    float py = Mathf.Clamp01(1f - (f.pivot[1] / rh));
                    pivot01 = new Vector2(px, py);
                }

                sprites[i] = Sprite.Create(tex, new Rect(rx, ryUnity, rw, rh), pivot01, ppu);
            }

            return sprites;
        }

        private static Sprite[] LoadFxStrip(string resourceBasePath, float ppu)
        {
            Texture2D tex = Resources.Load<Texture2D>(resourceBasePath);
            TextAsset jsonAsset = Resources.Load<TextAsset>(resourceBasePath);
            if (tex == null || jsonAsset == null) return Array.Empty<Sprite>();

            FxAnimJson meta = JsonUtility.FromJson<FxAnimJson>(jsonAsset.text);
            if (meta == null || meta.frames == null || meta.frames.Length == 0) return Array.Empty<Sprite>();

            var sprites = new Sprite[meta.frames.Length];
            for (int i = 0; i < meta.frames.Length; i++)
            {
                FxFrameJson f = meta.frames[i];
                if (f == null || f.rect == null || f.rect.Length < 4) continue;

                float rx = f.rect[0];
                float ryTop = f.rect[1];
                float rw = Mathf.Min(f.rect[2], tex.width - rx);
                float rh = Mathf.Min(f.rect[3], tex.height - ryTop);
                float ryUnity = Mathf.Max(0f, tex.height - ryTop - rh);
                sprites[i] = Sprite.Create(tex, new Rect(rx, ryUnity, rw, rh), new Vector2(0.5f, 0.5f), ppu);
            }

            return sprites;
        }

        private static Sprite[] LoadUniformHorizontalStrip(string resourcePath, int frameCount, float ppu)
        {
            Texture2D tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null || frameCount < 1) return Array.Empty<Sprite>();

            float fw = (float)tex.width / frameCount;
            var sprites = new Sprite[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                sprites[i] = Sprite.Create(tex, new Rect(i * fw, 0f, fw, tex.height), new Vector2(0.5f, 0.25f), ppu);
            }

            return sprites;
        }

        private static Sprite LoadSingleSprite(string resourcePath, float ppu)
        {
            Texture2D tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu);
        }
    }
}
