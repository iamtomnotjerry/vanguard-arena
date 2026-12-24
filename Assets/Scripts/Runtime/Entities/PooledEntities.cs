using System.Collections.Generic;
using UnityEngine;
using VanguardArena.Core.Math;
using VanguardArena.Runtime.Rendering;
using VanguardArena.Runtime.Systems;

namespace VanguardArena.Runtime.Entities
{
    /// <summary>
    /// Pooled projectile supporting Bang Bang shells/missiles/buns AND Sky Mavis Axie companion bolts
    /// (with optional Cryo slow-on-hit) damaging both enemies and destructible crates.
    /// </summary>
    public sealed class ProjectileEntity : MonoBehaviour
    {
        private const float HitRadius = 0.28f;
        private const float MaxLifetime = 1.65f;

        private SpriteRenderer _renderer;
        private GameManager _game;
        private ArenaGridMap _map;
        private BangBangAtlasLibrary _atlas;
        private readonly HashSet<int> _hitEnemyIds = new HashSet<int>();

        private Vec2 _position;
        private Vec2 _direction;
        private float _speed;
        private float _damage;
        private int _pierceRemaining;
        private float _critChance;
        private float _critMultiplier;
        private float _slowDuration;
        private float _lifetime;
        private bool _spinVisual;

        public void InitializeVisuals(GameManager game, ArenaGridMap map, BangBangAtlasLibrary atlas, ProceduralSpriteLibrary fallback)
        {
            _game = game;
            _map = map;
            _atlas = atlas;

            _renderer = GetComponent<SpriteRenderer>();
            if (_renderer == null) _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sprite = fallback.ProjectileSprite;
            _renderer.sortingOrder = 11;
        }

        public void Spawn(
            Vec2 startPos,
            Vec2 direction,
            float speed,
            float damage,
            int pierceCount,
            float critChance,
            float critMultiplier,
            BulletVisualKind bulletKind,
            Color tint,
            float slowDuration = 0f)
        {
            _position = startPos;
            _direction = direction.Normalized;
            _speed = speed;
            _damage = damage;
            _pierceRemaining = Mathf.Max(1, pierceCount);
            _critChance = critChance;
            _critMultiplier = critMultiplier;
            _slowDuration = slowDuration;
            _lifetime = MaxLifetime;
            _hitEnemyIds.Clear();

            Sprite spr = _atlas != null ? _atlas.GetBullet(bulletKind) : null;
            if (spr != null)
            {
                _renderer.sprite = spr;
                _renderer.color = tint;
            }

            _spinVisual = bulletKind == BulletVisualKind.SteamedBun || bulletKind == BulletVisualKind.PlasmaShell;
            float scale = bulletKind == BulletVisualKind.ArtilleryMissile ? 0.92f
                : (bulletKind == BulletVisualKind.AxieBolt ? 0.72f : 0.85f);
            transform.localScale = new Vector3(scale, scale, 1f);
            transform.position = new Vector3(_position.X, _position.Y, 0f);

            float angleDeg = Mathf.Atan2(_direction.Y, _direction.X) * Mathf.Rad2Deg;
            float offset = bulletKind == BulletVisualKind.AxieBolt ? 0f : -90f;
            transform.rotation = Quaternion.Euler(0f, 0f, angleDeg + offset);
        }

        public bool TickProjectile(float dt, List<EnemyAgent> sharedQueryBuffer)
        {
            _lifetime -= dt;
            if (_lifetime <= 0f) return false;

            _position = _position + (_direction * (_speed * dt));
            transform.position = new Vector3(_position.X, _position.Y, 0f);
            if (_spinVisual)
            {
                transform.Rotate(0f, 0f, 480f * dt);
            }

            if (_map.IsPointBlocked(_position, 0.08f))
            {
                _game.SpawnExplosion(_position, 0.50f);
                return false;
            }

            if (_map.TryDamageCrateAt(_position, HitRadius, _damage, out bool crateDestroyed, out Vec2 cratePos))
            {
                if (crateDestroyed)
                {
                    _game.SpawnExplosion(cratePos, 1.05f);
                    _game.SpawnCrateLootDrop(cratePos);
                }
                else
                {
                    _game.SpawnExplosion(_position, 0.45f);
                }

                return false;
            }

            int hits = _game.QueryEnemiesInRadius(_position, HitRadius, sharedQueryBuffer);
            for (int i = 0; i < hits; i++)
            {
                EnemyAgent enemy = sharedQueryBuffer[i];
                if (enemy == null || !enemy.IsAlive || !_hitEnemyIds.Add(enemy.SpatialId)) continue;

                enemy.ApplyHit(_damage, _critChance, _critMultiplier, _direction, _slowDuration);
                _game.SpawnExplosion(_position, 0.54f);
                _pierceRemaining--;
                if (_pierceRemaining <= 0) return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Pooled pickup entity supporting XP Crystals and all 4 Sky Mavis Lunacia Potions
    /// (Health, Haste, Might, Energy) with magnetic pull toward the player.
    /// </summary>
    public sealed class XpGemEntity : MonoBehaviour
    {
        private SpriteRenderer _renderer;
        private ProceduralSpriteLibrary _procedural;
        private BangBangAtlasLibrary _atlas;
        private Vec2 _position;
        private int _xpValue;
        private LunaciaPotionKind _potionKind;
        private float _age;

        public void InitializeVisuals(BangBangAtlasLibrary atlas, ProceduralSpriteLibrary procedural)
        {
            _atlas = atlas;
            _procedural = procedural;
            _renderer = GetComponent<SpriteRenderer>();
            if (_renderer == null) _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sortingOrder = 4;
        }

        public void Spawn(Vec2 position, int xpValue, LunaciaPotionKind potionKind = LunaciaPotionKind.None)
        {
            _position = position;
            _xpValue = xpValue;
            _potionKind = potionKind;
            _age = 0f;

            if (potionKind != LunaciaPotionKind.None && _atlas != null)
            {
                _renderer.sprite = _atlas.GetPotion(potionKind);
                _renderer.color = Color.white;
                transform.localScale = new Vector3(0.92f, 0.92f, 1f);
            }
            else
            {
                _renderer.sprite = _procedural.XpGemSprite;
                bool highValue = xpValue >= 30;
                _renderer.color = highValue
                    ? new Color(1.0f, 0.84f, 0.22f, 1f)
                    : new Color(0.24f, 0.96f, 0.62f, 1f);
                float scale = highValue ? 0.50f : 0.36f;
                transform.localScale = new Vector3(scale, scale, 1f);
            }

            transform.position = new Vector3(_position.X, _position.Y, 0f);
        }

        public bool TickGem(float dt, PlayerController player)
        {
            _age += dt;
            if (_age > 35f) return false;

            Vec2 toPlayer = player.Position - _position;
            float distSq = toPlayer.SqrMagnitude;
            float pickupR = _potionKind != LunaciaPotionKind.None ? 3.1f : player.Stats.PickupRadius;

            if (distSq <= 0.78f * 0.78f)
            {
                if (_potionKind != LunaciaPotionKind.None) player.ApplyLunaciaPotion(_potionKind);
                else player.AddXp(_xpValue);
                return false;
            }

            if (distSq <= pickupR * pickupR)
            {
                float pullSpeed = Mathf.Lerp(9.5f, 16.5f, 1f - (Mathf.Sqrt(distSq) / pickupR));
                _position = _position + (toPlayer.Normalized * (pullSpeed * dt));
                transform.position = new Vector3(_position.X, _position.Y, 0f);
            }

            return true;
        }
    }

    /// <summary>
    /// Pooled multi-frame Bang Bang explosion effect (9-frame fiery blast or 18-frame plasma shockwave).
    /// </summary>
    public sealed class HitPulseEffect : MonoBehaviour
    {
        private SpriteRenderer _renderer;
        private Sprite[] _frames;
        private float _elapsed;
        private float _duration;

        public void InitializeVisuals(ProceduralSpriteLibrary fallback)
        {
            _renderer = GetComponent<SpriteRenderer>();
            if (_renderer == null) _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sprite = fallback.RingPulseSprite;
            _renderer.sortingOrder = 16;
        }

        public void SpawnAnimation(Vec2 position, Sprite[] frames, float scale, float duration)
        {
            _frames = frames;
            _elapsed = 0f;
            _duration = Mathf.Max(0.12f, duration);

            transform.position = new Vector3(position.X, position.Y, 0f);
            transform.localScale = new Vector3(scale, scale, 1f);
            _renderer.color = Color.white;
            if (_frames != null && _frames.Length > 0)
            {
                _renderer.sprite = _frames[0];
            }
        }

        public bool TickEffect(float dt)
        {
            _elapsed += dt;
            float t = _elapsed / _duration;
            if (t >= 1f) return false;

            if (_frames != null && _frames.Length > 0)
            {
                int idx = Mathf.Clamp(Mathf.FloorToInt(t * _frames.Length), 0, _frames.Length - 1);
                _renderer.sprite = _frames[idx];
            }

            return true;
        }
    }
}
