using UnityEngine;
using VanguardArena.Core.Math;
using VanguardArena.Runtime.Audio;
using VanguardArena.Runtime.Rendering;
using VanguardArena.Runtime.Systems;

namespace VanguardArena.Runtime.Entities
{
    /// <summary>
    /// Orbiting Sky Mavis Axie Companion wingman (Buba Beast, Puffy Aquatic, Momo Bird, Olek Plant)
    /// rendering baked 6-frame Spine 3.8 animation, granting authentic class passives,
    /// and firing independent zero-GC projectiles using SpatialHashGrid targeting.
    /// </summary>
    public sealed class AxieCompanionController : MonoBehaviour
    {
        private GameManager _game;
        private PlayerController _owner;
        private BangBangAtlasLibrary _atlas;
        private SpriteRenderer _renderer;
        private SpriteRenderer _auraRenderer;

        private AxieCompanionKind _kind = AxieCompanionKind.Buba;
        private Vec2 _position;
        private float _orbitAngle;
        private float _animTime;
        private float _fireTimer;
        private float _healTimer;

        public AxieCompanionKind SelectedAxie => _kind;

        public void Initialize(GameManager game, PlayerController owner, BangBangAtlasLibrary atlas, ProceduralSpriteLibrary procedural)
        {
            _game = game;
            _owner = owner;
            _atlas = atlas;

            var auraGo = new GameObject("AxieAura");
            auraGo.transform.SetParent(transform, false);
            auraGo.transform.localScale = new Vector3(0.95f, 0.95f, 1f);
            _auraRenderer = auraGo.AddComponent<SpriteRenderer>();
            _auraRenderer.sprite = procedural.RingPulseSprite;
            _auraRenderer.sortingOrder = 11;

            var bodyGo = new GameObject("AxieSprite");
            bodyGo.transform.SetParent(transform, false);
            bodyGo.transform.localScale = new Vector3(0.92f, 0.92f, 1f);
            _renderer = bodyGo.AddComponent<SpriteRenderer>();
            _renderer.sortingOrder = 13;

            SelectAxie(AxieCompanionKind.Buba);
        }

        public void SelectAxie(AxieCompanionKind kind)
        {
            _kind = kind;
            if (_auraRenderer != null)
            {
                _auraRenderer.color = GetClassTint(kind, 0.45f);
            }

            if (_renderer != null && _atlas != null)
            {
                _renderer.sprite = _atlas.SampleAxie(_kind, 0f);
            }
        }

        public void ResetForNewRun()
        {
            _orbitAngle = 0.6f;
            _animTime = 0f;
            _fireTimer = 0.25f;
            _healTimer = 5.0f;
            if (_owner != null)
            {
                _position = _owner.Position + new Vec2(1.45f, 0.65f);
                transform.position = new Vector3(_position.X, _position.Y, 0f);
            }
        }

        public void TickCompanion(float dt)
        {
            if (_owner == null || !_owner.IsAlive) return;

            _animTime += dt;
            float orbitSpeed = _kind == AxieCompanionKind.Momo ? 2.45f : 1.75f;
            _orbitAngle += orbitSpeed * dt;
            float bobY = Mathf.Sin(_animTime * 6.5f) * 0.16f;
            Vec2 targetPos = _owner.Position + new Vec2(Mathf.Cos(_orbitAngle) * 1.55f, Mathf.Sin(_orbitAngle) * 1.15f + bobY);

            Vec2 delta = targetPos - _position;
            _position = _position + (delta * Mathf.Min(1f, dt * 8.5f));
            transform.position = new Vector3(_position.X, _position.Y, 0f);

            Sprite frame = _atlas.SampleAxie(_kind, _animTime);
            if (frame != null) _renderer.sprite = frame;

            // Olek Plant passive: periodic regenerative healing (+4 HP every 5s)
            if (_kind == AxieCompanionKind.Olek)
            {
                _healTimer -= dt;
                if (_healTimer <= 0f)
                {
                    _healTimer = 5.0f;
                    if (_owner.Stats.CurrentHp < _owner.Stats.MaxHp)
                    {
                        _owner.Heal(4f);
                    }
                }
            }

            // Independent zero-GC SpatialHashGrid enemy targeting & firing
            _fireTimer -= dt * _owner.Stats.PetFireRateMultiplier;
            float range = _kind == AxieCompanionKind.Momo ? 14.5f : 11.5f;
            EnemyAgent nearest = _game.FindNearestEnemy(_position, range);

            if (nearest != null)
            {
                Vec2 toEnemy = nearest.Position - _position;
                if (Mathf.Abs(toEnemy.X) > 0.08f)
                {
                    _renderer.flipX = toEnemy.X < 0f;
                }

                if (_fireTimer <= 0f && toEnemy.SqrMagnitude > 0.02f)
                {
                    FireAxieVolley(toEnemy.Normalized);
                }
            }
            else if (Mathf.Abs(delta.X) > 0.04f)
            {
                _renderer.flipX = delta.X < 0f;
            }
        }

        private void FireAxieVolley(Vec2 baseDir)
        {
            float baseInterval;
            float dmg;
            float speed;
            int bolts = 1 + _owner.Stats.PetExtraBolts;
            int pierce = 1;
            float slowDuration = 0f;
            float critBonus = 0f;

            switch (_kind)
            {
                case AxieCompanionKind.Puffy: // Aquatic: Cryo slow bolts
                    baseInterval = 0.68f;
                    dmg = 15f;
                    speed = 16.5f;
                    slowDuration = 2.4f;
                    break;
                case AxieCompanionKind.Momo: // Bird: Rapid twin feather bolts
                    baseInterval = 0.48f;
                    dmg = 13f;
                    speed = 19.5f;
                    bolts += 1;
                    break;
                case AxieCompanionKind.Olek: // Plant: Heavy piercing nature thorns
                    baseInterval = 0.85f;
                    dmg = 21f;
                    speed = 15.0f;
                    pierce = 3;
                    break;
                default: // Buba Beast: High-crit fiery beast bolts
                    baseInterval = 0.64f;
                    dmg = 20f;
                    speed = 17.5f;
                    critBonus = 0.25f;
                    break;
            }

            _fireTimer = baseInterval;
            dmg *= _owner.Stats.PetDamageMultiplier * _owner.ActiveBuffs.DamageMultiplier;
            float critChance = Mathf.Clamp01(_owner.Stats.CritChance + critBonus + _owner.ActiveBuffs.BonusCritChance);
            Color tint = GetClassTint(_kind, 1f);
            float baseAngle = Mathf.Atan2(baseDir.Y, baseDir.X);
            const float spread = 11f * Mathf.Deg2Rad;
            float start = -0.5f * (bolts - 1) * spread;

            _game.PlaySfx(_kind == AxieCompanionKind.Puffy ? SfxKind.FrostHit : SfxKind.MagicCast, 0.12f, 0.12f);

            for (int i = 0; i < bolts; i++)
            {
                float a = baseAngle + start + (i * spread);
                var dir = new Vec2(Mathf.Cos(a), Mathf.Sin(a));
                _game.SpawnProjectile(
                    _position + (dir * 0.42f),
                    dir,
                    speed,
                    dmg,
                    pierce,
                    critChance,
                    _owner.Stats.CritMultiplier,
                    BulletVisualKind.AxieBolt,
                    tint,
                    slowDuration);
            }
        }

        public static Color GetClassTint(AxieCompanionKind kind, float alpha)
        {
            switch (kind)
            {
                case AxieCompanionKind.Puffy: return new Color(0.24f, 0.90f, 1.0f, alpha);
                case AxieCompanionKind.Momo: return new Color(1.0f, 0.56f, 0.78f, alpha);
                case AxieCompanionKind.Olek: return new Color(0.45f, 0.96f, 0.35f, alpha);
                default: return new Color(1.0f, 0.68f, 0.18f, alpha); // Buba Beast gold-orange
            }
        }
    }
}
