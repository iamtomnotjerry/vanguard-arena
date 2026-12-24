using System;
using System.Collections.Generic;
using UnityEngine;
using VanguardArena.Core.Combat;
using VanguardArena.Core.Meta;

namespace VanguardArena.Runtime.Rendering
{
    public enum TankVisualKind
    {
        Steel = 0,
        FlyingWing = 1,
        Po = 2
    }

    public enum AxieCompanionKind
    {
        Buba = 0,   // Beast (+Crit & Fiery Bolts)
        Puffy = 1,  // Aquatic (+Dash Recharge & Cryo Slow Bolts)
        Momo = 2,   // Bird (+Speed/FireRate & Rapid Twin Feather Bolts)
        Olek = 3    // Plant (+MaxHP/Armor & Periodic Heal + Nature Thorns)
    }

    public enum ChimeraVisualKind
    {
        Slime = 0,
        Wolf = 1,
        Dryad = 2,
        Treant = 3,
        Werewolf = 4,
        BearDad = 5
    }

    public enum BulletVisualKind
    {
        PlasmaShell = 0,
        ArtilleryMissile = 1,
        SteamedBun = 2,
        CryoBolt = 3,
        AxieBolt = 4,
        DryadOrb = 5
    }

    public enum LunaciaPotionKind
    {
        None = 0,
        Health = 1,
        Haste = 2,
        Might = 3,
        Energy = 4
    }

    /// <summary>
    /// Runtime sprite-atlas parser and cache for authentic 8-directional Bang Bang tanks/maps/explosions
    /// AND baked 6-frame Sky Mavis Axie/Chimera Spine 3.8 strips, class icons, Lunacia potions, and skill cards.
    /// Slices all Texture2D atlases once on LoadAll() -> 0 B runtime allocation.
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
            public Sprite[] BodyFrames;
            public int FramesPerDirection;
            public Sprite[] TurretFrames;
            public Sprite PreviewBody;
            public Sprite PreviewTurret;
        }

        private readonly Dictionary<TankVisualKind, TankSpriteSet> _tanks = new Dictionary<TankVisualKind, TankSpriteSet>(4);
        private readonly Dictionary<AxieCompanionKind, Sprite[]> _axies = new Dictionary<AxieCompanionKind, Sprite[]>(4);
        private readonly Dictionary<AxieCompanionKind, Sprite> _axieClassIcons = new Dictionary<AxieCompanionKind, Sprite>(4);
        private readonly Dictionary<ChimeraVisualKind, Sprite[]> _chimeras = new Dictionary<ChimeraVisualKind, Sprite[]>(8);
        private readonly Dictionary<BulletVisualKind, Sprite> _bullets = new Dictionary<BulletVisualKind, Sprite>(8);
        private readonly Dictionary<int, Sprite> _crates = new Dictionary<int, Sprite>(4);
        private readonly Dictionary<LunaciaPotionKind, Sprite> _potions = new Dictionary<LunaciaPotionKind, Sprite>(4);
        private readonly Dictionary<UpgradeType, Sprite> _upgradeCards = new Dictionary<UpgradeType, Sprite>(8);
        private readonly Sprite[,] _gearSprites = new Sprite[4, 4];

        private Font _uiFont;
        public Sprite[] ExplosionFrames { get; private set; }
        public Sprite[] BigExplosionFrames { get; private set; }
        public Sprite[] MuzzleFireFrames { get; private set; }
        public Sprite MedkitSprite { get; private set; }
        public Sprite GoldIcon { get; private set; }
        public Sprite GemIcon { get; private set; }
        public Sprite HeartIcon { get; private set; }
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

            // Bang Bang 8-dir Tanks
            _tanks[TankVisualKind.Steel] = LoadTankSet("steel", 100f);
            _tanks[TankVisualKind.FlyingWing] = LoadTankSet("flying-wing", 100f);
            _tanks[TankVisualKind.Po] = LoadTankSet("po", 95f);

            // Baked 6-frame Sky Mavis Starter Axies
            _axies[AxieCompanionKind.Buba] = LoadUniformHorizontalStrip("Art/Axie/buba_strip", 6, 170f, 0.5f);
            _axies[AxieCompanionKind.Puffy] = LoadUniformHorizontalStrip("Art/Axie/puffy_strip", 6, 170f, 0.5f);
            _axies[AxieCompanionKind.Momo] = LoadUniformHorizontalStrip("Art/Axie/momo_strip", 6, 170f, 0.5f);
            _axies[AxieCompanionKind.Olek] = LoadUniformHorizontalStrip("Art/Axie/olek_strip", 6, 170f, 0.5f);

            _axieClassIcons[AxieCompanionKind.Buba] = LoadSingleSprite("Art/Axie/icon_beast", 64f);
            _axieClassIcons[AxieCompanionKind.Puffy] = LoadSingleSprite("Art/Axie/icon_aquatic", 64f);
            _axieClassIcons[AxieCompanionKind.Momo] = LoadSingleSprite("Art/Axie/icon_bird", 64f);
            _axieClassIcons[AxieCompanionKind.Olek] = LoadSingleSprite("Art/Axie/icon_plant", 64f);

            // Baked 6-frame Sky Mavis Chimeras & Bosses
            _chimeras[ChimeraVisualKind.Slime] = LoadUniformHorizontalStrip("Art/Axie/slime_strip", 6, 145f, 0.5f);
            _chimeras[ChimeraVisualKind.Wolf] = LoadUniformHorizontalStrip("Art/Axie/wolf_strip", 6, 155f, 0.5f);
            _chimeras[ChimeraVisualKind.Dryad] = LoadUniformHorizontalStrip("Art/Axie/dryad_strip", 6, 150f, 0.5f);
            _chimeras[ChimeraVisualKind.Treant] = LoadUniformHorizontalStrip("Art/Axie/treant_strip", 6, 155f, 0.5f);
            _chimeras[ChimeraVisualKind.Werewolf] = LoadUniformHorizontalStrip("Art/Axie/werewolf_strip", 6, 130f, 0.5f);
            _chimeras[ChimeraVisualKind.BearDad] = LoadUniformHorizontalStrip("Art/Axie/bear_dad_strip", 6, 125f, 0.5f);

            // Projectiles (Bang Bang + Warped Shooting FX)
            _bullets[BulletVisualKind.PlasmaShell] = LoadSingleSprite("Art/FX/bullet_baoliedan", 52f);
            _bullets[BulletVisualKind.ArtilleryMissile] = LoadSingleSprite("Art/FX/bullet_artillery", 90f);
            _bullets[BulletVisualKind.SteamedBun] = LoadSingleSprite("Art/FX/bullet_baozi", 68f);
            _bullets[BulletVisualKind.CryoBolt] = LoadSingleSprite("Art/FX/bullet_ice", 52f);
            _bullets[BulletVisualKind.AxieBolt] = LoadSingleSprite("Art/Axie/fx_bolt1", 32f) ?? _bullets[BulletVisualKind.CryoBolt];
            _bullets[BulletVisualKind.DryadOrb] = LoadSingleSprite("Art/Axie/fx_charged4", 30f) ?? _bullets[BulletVisualKind.CryoBolt];

            // Explosions & Muzzle Fire
            ExplosionFrames = LoadFxStrip("Art/FX/blow_explosion", 90f);
            BigExplosionFrames = LoadFxStrip("Art/FX/blow_steel", 110f);
            MuzzleFireFrames = LoadUniformHorizontalStrip("Art/fx_fire", 5, 95f, 0.25f);

            // Destructible Crates, Medkit & Lunacia Potions
            _crates[2003] = LoadSingleSprite("Art/Props/npc-2003", 68f);
            _crates[2004] = LoadSingleSprite("Art/Props/npc-2004", 68f);
            _crates[2005] = LoadSingleSprite("Art/Props/npc-2005", 92f);
            _crates[2006] = LoadSingleSprite("Art/Props/npc-2006", 92f);
            MedkitSprite = LoadSingleSprite("Art/Props/npc-1008", 85f);

            _potions[LunaciaPotionKind.Health] = LoadSingleSprite("Art/Axie/potion_health", 520f) ?? MedkitSprite;
            _potions[LunaciaPotionKind.Haste] = LoadSingleSprite("Art/Axie/potion_haste", 520f) ?? MedkitSprite;
            _potions[LunaciaPotionKind.Might] = LoadSingleSprite("Art/Axie/potion_might", 520f) ?? MedkitSprite;
            _potions[LunaciaPotionKind.Energy] = LoadSingleSprite("Art/Axie/potion_energy", 520f) ?? MedkitSprite;

            // Official Sky Mavis Axie Part Skill Cards for Level-Up Draft
            _upgradeCards[UpgradeType.RapidFire] = LoadSingleSprite("Art/Axie/card_rapid", 100f);
            _upgradeCards[UpgradeType.MultiShot] = LoadSingleSprite("Art/Axie/card_multi", 100f);
            _upgradeCards[UpgradeType.PiercingRounds] = LoadSingleSprite("Art/Axie/card_pierce", 100f);
            _upgradeCards[UpgradeType.HighVelocity] = LoadSingleSprite("Art/Axie/card_speed", 100f);
            _upgradeCards[UpgradeType.VanguardArmor] = LoadSingleSprite("Art/Axie/card_armor", 100f);
            _upgradeCards[UpgradeType.OverchargeCrit] = LoadSingleSprite("Art/Axie/card_crit", 100f);
            _upgradeCards[UpgradeType.AxieOverdrive] = LoadSingleSprite("Art/Axie/card_pet", 100f);
            _upgradeCards[UpgradeType.ReactorCharge] = LoadSingleSprite("Art/Axie/card_ult", 100f);

            // RPG Equipment Icons (4 Slots x 4 Rarities) & Currency Sprites
            string[] slotPrefixes = { "weapon", "armor", "helm", "shield" };
            for (int s = 0; s < 4; s++)
            {
                for (int r = 0; r < 4; r++)
                {
                    _gearSprites[s, r] = LoadSingleSprite($"Art/Gear/{slotPrefixes[s]}_{r}", 100f);
                }
            }

            GoldIcon = LoadSingleSprite("Art/Gear/currency_gold", 100f);
            GemIcon = LoadSingleSprite("Art/Gear/currency_gem", 100f);
            HeartIcon = LoadSingleSprite("Art/Gear/icon_heart", 100f);

            // Battlefield Maps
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

        public Sprite SampleAxie(AxieCompanionKind kind, float animTime)
        {
            if (!IsLoaded) LoadAll();
            if (!_axies.TryGetValue(kind, out Sprite[] frames) || frames == null || frames.Length == 0) return null;
            int idx = Mathf.FloorToInt(animTime * 9f) % frames.Length;
            return frames[idx];
        }

        public Sprite GetAxiePreview(AxieCompanionKind kind)
        {
            if (!IsLoaded) LoadAll();
            return _axies.TryGetValue(kind, out Sprite[] frames) && frames != null && frames.Length > 0 ? frames[0] : null;
        }

        public Sprite GetAxieClassIcon(AxieCompanionKind kind)
        {
            if (!IsLoaded) LoadAll();
            return _axieClassIcons.TryGetValue(kind, out Sprite icon) ? icon : null;
        }

        public Sprite SampleChimera(ChimeraVisualKind kind, float animTime)
        {
            if (!IsLoaded) LoadAll();
            if (!_chimeras.TryGetValue(kind, out Sprite[] frames) || frames == null || frames.Length == 0) return null;
            float fps = kind == ChimeraVisualKind.Slime || kind == ChimeraVisualKind.Wolf ? 10f : 7.5f;
            int idx = Mathf.FloorToInt(animTime * fps) % frames.Length;
            return frames[idx];
        }

        public Sprite GetPotion(LunaciaPotionKind kind)
        {
            if (!IsLoaded) LoadAll();
            return _potions.TryGetValue(kind, out Sprite s) ? s : MedkitSprite;
        }

        public Sprite GetUpgradeCard(UpgradeType type)
        {
            if (!IsLoaded) LoadAll();
            return _upgradeCards.TryGetValue(type, out Sprite s) ? s : null;
        }

        public Sprite GetGearSprite(GearSlot slot, GearRarity rarity)
        {
            if (!IsLoaded) LoadAll();
            int s = Mathf.Clamp((int)slot, 0, 3);
            int r = Mathf.Clamp((int)rarity, 0, 3);
            return _gearSprites[s, r];
        }

        public Sprite SampleTankBody(TankVisualKind kind, float moveAngleDeg, float animTime, bool isMoving, out float residualAngleDeg)
        {
            TankSpriteSet set = GetTank(kind);
            if (set == null || set.BodyFrames == null || set.BodyFrames.Length == 0)
            {
                residualAngleDeg = 0f;
                return null;
            }

            float cwFromUp = Mathf.Repeat(90f - moveAngleDeg, 360f);
            int dirIndex = Mathf.RoundToInt(cwFromUp / 45f) % 8;
            float snappedCw = dirIndex * 45f;
            float deltaCw = Mathf.DeltaAngle(snappedCw, cwFromUp);
            residualAngleDeg = -deltaCw * 0.22f;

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

        private static Sprite[] LoadUniformHorizontalStrip(string resourcePath, int frameCount, float ppu, float pivotY = 0.5f)
        {
            Texture2D tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null || frameCount < 1) return Array.Empty<Sprite>();

            float fw = (float)tex.width / frameCount;
            var sprites = new Sprite[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                sprites[i] = Sprite.Create(tex, new Rect(i * fw, 0f, fw, tex.height), new Vector2(0.5f, pivotY), ppu);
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
