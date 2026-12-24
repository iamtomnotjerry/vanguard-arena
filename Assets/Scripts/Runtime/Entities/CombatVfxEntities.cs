using UnityEngine;
using UnityEngine.UI;
using VanguardArena.Core.Math;
using VanguardArena.Runtime.Rendering;
using VanguardArena.Runtime.Systems;

namespace VanguardArena.Runtime.Entities
{
    /// <summary>
    /// Pooled enemy plasma orb fired by Dreadnought Boss radial patterns.
    /// </summary>
    public sealed class EnemyProjectileEntity : MonoBehaviour
    {
        private const float HitRadius = 0.28f;
        private const float MaxLifetime = 2.8f;

        private SpriteRenderer _renderer;
        private ArenaGridMap _map;
        private BangBangAtlasLibrary _atlas;
        private ProceduralSpriteLibrary _sprites;
        private Vec2 _position;
        private Vec2 _velocity;
        private float _damage;
        private float _lifetime;

        public void InitializeVisuals(ArenaGridMap map, BangBangAtlasLibrary atlas, ProceduralSpriteLibrary sprites)
        {
            _map = map;
            _atlas = atlas;
            _sprites = sprites;
            _renderer = GetComponent<SpriteRenderer>();
            if (_renderer == null) _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sortingOrder = 11;
            transform.localScale = new Vector3(0.95f, 0.95f, 1f);
        }

        public void Spawn(
            Vec2 origin,
            Vec2 direction,
            float speed,
            float damage,
            BulletVisualKind visualKind = BulletVisualKind.CryoBolt,
            Color? tintOverride = null)
        {
            _position = origin;
            _velocity = direction.Normalized * speed;
            _damage = damage;
            _lifetime = MaxLifetime;

            Sprite spr = _atlas != null ? _atlas.GetBullet(visualKind) : null;
            _renderer.sprite = spr != null ? spr : _sprites.RingPulseSprite;
            _renderer.color = tintOverride ?? (visualKind == BulletVisualKind.DryadOrb
                ? new Color(0.84f, 0.42f, 1.0f, 1f)
                : new Color(1.0f, 0.50f, 0.68f, 1f));
            float scale = visualKind == BulletVisualKind.DryadOrb ? 0.78f : 0.95f;
            transform.localScale = new Vector3(scale, scale, 1f);

            transform.position = new Vector3(_position.X, _position.Y, 0f);
            float deg = Mathf.Atan2(direction.Y, direction.X) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, deg - (visualKind == BulletVisualKind.DryadOrb ? 0f : 90f));
        }

        public bool TickProjectile(float dt, PlayerController player)
        {
            _lifetime -= dt;
            if (_lifetime <= 0f) return false;

            _position = _position + (_velocity * dt);
            transform.position = new Vector3(_position.X, _position.Y, 0f);

            if (_map.IsPointBlocked(_position, 0.08f))
            {
                return false;
            }

            float hitDist = HitRadius + player.Radius;
            if (player.IsAlive && Vec2.DistanceSquared(_position, player.Position) <= hitDist * hitDist)
            {
                player.TakeDamage(_damage);
                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Pooled geometric spark particle spawned on enemy deaths for crisp arcade feedback with 0 GC churn.
    /// </summary>
    public sealed class SparkParticleEntity : MonoBehaviour
    {
        private SpriteRenderer _renderer;
        private Vec2 _position;
        private Vec2 _velocity;
        private Color _color;
        private float _elapsed;
        private float _duration;
        private float _initialScale;

        public void InitializeVisuals(ProceduralSpriteLibrary sprites)
        {
            _renderer = GetComponent<SpriteRenderer>();
            if (_renderer == null) _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sprite = sprites.XpGemSprite;
            _renderer.sortingOrder = 11;
        }

        public void Spawn(Vec2 position, Vec2 velocity, Color color, float scale = 0.26f, float duration = 0.30f)
        {
            _position = position;
            _velocity = velocity;
            _color = color;
            _initialScale = scale;
            _duration = duration;
            _elapsed = 0f;

            transform.position = new Vector3(_position.X, _position.Y, 0f);
            transform.localScale = new Vector3(scale, scale, 1f);
            _renderer.color = color;
        }

        public bool TickSpark(float dt)
        {
            _elapsed += dt;
            float t = _elapsed / _duration;
            if (t >= 1f) return false;

            _position = _position + (_velocity * dt);
            _velocity = _velocity * Mathf.Max(0f, 1f - (5.5f * dt));
            transform.position = new Vector3(_position.X, _position.Y, 0f);
            float s = _initialScale * (1f - (t * 0.85f));
            transform.localScale = new Vector3(s, s, 1f);
            _renderer.color = new Color(_color.r, _color.g, _color.b, (1f - t) * _color.a);
            return true;
        }
    }

    /// <summary>
    /// Pooled translucent silhouette ghost left behind during player dashes.
    /// </summary>
    public sealed class DashGhostEffect : MonoBehaviour
    {
        private SpriteRenderer _renderer;
        private float _elapsed;
        private const float Duration = 0.22f;

        public void InitializeVisuals(ProceduralSpriteLibrary sprites)
        {
            _renderer = GetComponent<SpriteRenderer>();
            if (_renderer == null) _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sprite = sprites.PlayerSprite;
            _renderer.sortingOrder = 7;
            transform.localScale = new Vector3(1.06f, 1.06f, 1f);
        }

        public void Spawn(Vec2 position, Sprite tankSprite, Quaternion rotation)
        {
            _elapsed = 0f;
            if (tankSprite != null) _renderer.sprite = tankSprite;
            transform.position = new Vector3(position.X, position.Y, 0f);
            transform.rotation = rotation;
            transform.localScale = new Vector3(1.20f, 1.20f, 1f);
            _renderer.color = new Color(0.32f, 0.92f, 1.0f, 0.50f);
        }

        public bool TickGhost(float dt)
        {
            _elapsed += dt;
            float t = _elapsed / Duration;
            if (t >= 1f) return false;

            _renderer.color = new Color(0.28f, 0.90f, 1.0f, 0.52f * (1f - t));
            return true;
        }
    }

    /// <summary>
    /// Pooled floating damage number using pre-cached integer strings (0..999) to prevent per-hit string allocations.
    /// </summary>
    public sealed class FloatingDamageItem : MonoBehaviour
    {
        private static readonly string[] CachedNumbers = BuildNumberCache();
        private static readonly string[] CachedCritNumbers = BuildCritNumberCache();

        private Text _text;
        private RectTransform _rect;
        private Vec2 _worldPos;
        private float _riseSpeed;
        private float _elapsed;
        private Color _baseColor;
        private const float Duration = 0.52f;

        public void Initialize(Font font)
        {
            _rect = gameObject.AddComponent<RectTransform>();
            _rect.sizeDelta = new Vector2(110f, 34f);

            _text = gameObject.AddComponent<Text>();
            _text.font = font;
            _text.alignment = TextAnchor.MiddleCenter;
            _text.raycastTarget = false;
            _text.fontStyle = FontStyle.Bold;
        }

        public void Spawn(Vec2 worldPos, float damage, bool isCrit)
        {
            _worldPos = worldPos + new Vec2(Random.Range(-0.22f, 0.22f), 0.35f);
            _riseSpeed = isCrit ? 2.2f : 1.55f;
            _elapsed = 0f;

            int rounded = Mathf.Clamp(Mathf.RoundToInt(damage), 0, 999);
            _text.text = isCrit ? CachedCritNumbers[rounded] : CachedNumbers[rounded];
            _text.fontSize = isCrit ? 24 : 17;
            _baseColor = isCrit ? new Color(1.0f, 0.88f, 0.24f, 1f) : new Color(0.95f, 0.97f, 1f, 0.95f);
            _text.color = _baseColor;
        }

        public bool TickPopup(float dt, Camera cam, RectTransform canvasRect)
        {
            _elapsed += dt;
            float t = _elapsed / Duration;
            if (t >= 1f) return false;

            _worldPos = new Vec2(_worldPos.X, _worldPos.Y + (_riseSpeed * dt));
            if (cam != null)
            {
                Vector3 vp = cam.WorldToViewportPoint(new Vector3(_worldPos.X, _worldPos.Y, 0f));
                Vector2 size = canvasRect.sizeDelta;
                _rect.anchoredPosition = new Vector2((vp.x - 0.5f) * size.x, (vp.y - 0.5f) * size.y);
            }

            _text.color = new Color(_baseColor.r, _baseColor.g, _baseColor.b, _baseColor.a * (1f - (t * t)));
            return true;
        }

        private static string[] BuildNumberCache()
        {
            var arr = new string[1000];
            for (int i = 0; i < arr.Length; i++) arr[i] = i.ToString();
            return arr;
        }

        private static string[] BuildCritNumberCache()
        {
            var arr = new string[1000];
            for (int i = 0; i < arr.Length; i++) arr[i] = i.ToString() + "!";
            return arr;
        }
    }
}
