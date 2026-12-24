using UnityEngine;
using VanguardArena.Core.Combat;
using VanguardArena.Core.Math;
using VanguardArena.Runtime.Audio;
using VanguardArena.Runtime.Rendering;
using VanguardArena.Runtime.Systems;

namespace VanguardArena.Runtime.Entities
{
    /// <summary>
    /// Authentic 2-layer Bang Bang tank controller (8-directional animated chassis + independent 360-deg turret
    /// with firing recoil, animated flame muzzle flash, and tank-specific weapon archetypes).
    /// </summary>
    public sealed class PlayerController : MonoBehaviour
    {
        private const float CollisionRadius = 0.62f;
        private const float DashDuration = 0.18f;
        private const float DashSpeedMultiplier = 2.85f;
        private const float DashCooldownSeconds = 1.60f;
        private const float InvulnAfterHitSeconds = 0.45f;
        private const float AutoAimRange = 14.5f;

        private SpriteRenderer _bodyRenderer;
        private Transform _bodyTransform;
        private SpriteRenderer _turretRenderer;
        private Transform _turretTransform;
        private SpriteRenderer _muzzleRenderer;
        private SpriteRenderer _ringRenderer;

        private GameManager _game;
        private ArenaGridMap _map;
        private BangBangAtlasLibrary _atlas;
        private PlayerCombatStats _stats;
        private TankVisualKind _selectedTank = TankVisualKind.Steel;
        private BulletVisualKind _bulletKind = BulletVisualKind.PlasmaShell;

        private Vec2 _position;
        private float _moveAngleDeg = 90f;
        private float _aimAngleDeg = 90f;
        private Vec2 _dashDir = Vec2.Up;
        private float _animTime;
        private float _fireTimer;
        private float _recoilTimer;
        private float _muzzleTimer;
        private float _dashTimer;
        private float _dashGhostTimer;
        private float _dashCooldownTimer;
        private float _invulnTimer;
        private float _hitFlashTimer;
        private bool _autoAimEnabled = true;

        private int _level = 1;
        private int _xp;
        private int _xpToNext;

        public Vec2 Position => _position;
        public float Radius => CollisionRadius;
        public ref PlayerCombatStats Stats => ref _stats;
        public int Level => _level;
        public int Xp => _xp;
        public int XpToNext => _xpToNext;
        public bool IsAlive => _stats.CurrentHp > 0f;
        public bool AutoAimEnabled => _autoAimEnabled;
        public TankVisualKind SelectedTank => _selectedTank;
        public float DashCooldown01 => 1f - Mathf.Clamp01(_dashCooldownTimer / DashCooldownSeconds);

        public void ToggleAimMode() => _autoAimEnabled = !_autoAimEnabled;

        public void Initialize(GameManager game, ArenaGridMap map, BangBangAtlasLibrary atlas, ProceduralSpriteLibrary procedural)
        {
            _game = game;
            _map = map;
            _atlas = atlas;

            // Friendly team ring under tank
            var ringGo = new GameObject("TeamRing");
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localScale = new Vector3(1.55f, 1.55f, 1f);
            _ringRenderer = ringGo.AddComponent<SpriteRenderer>();
            _ringRenderer.sprite = procedural.RingPulseSprite;
            _ringRenderer.color = new Color(0.18f, 0.88f, 1.0f, 0.58f);
            _ringRenderer.sortingOrder = 2;

            // 8-direction tank chassis
            var bodyGo = new GameObject("TankBody");
            bodyGo.transform.SetParent(transform, false);
            bodyGo.transform.localScale = new Vector3(1.22f, 1.22f, 1f);
            _bodyTransform = bodyGo.transform;
            _bodyRenderer = bodyGo.AddComponent<SpriteRenderer>();
            _bodyRenderer.sortingOrder = 10;

            // Independent 360-degree rotating turret (1:1 scale with body preserves exact 150x150 Flash registration)
            var turretGo = new GameObject("TankTurret");
            turretGo.transform.SetParent(transform, false);
            turretGo.transform.localScale = new Vector3(1.22f, 1.22f, 1f);
            _turretTransform = turretGo.transform;
            _turretRenderer = turretGo.AddComponent<SpriteRenderer>();
            _turretRenderer.sortingOrder = 12;

            // Muzzle flame flash attached to turret barrel tip (+Y local)
            var muzzleGo = new GameObject("MuzzleFlash");
            muzzleGo.transform.SetParent(_turretTransform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 0.62f, 0f);
            muzzleGo.transform.localScale = new Vector3(0.65f, 0.65f, 1f);
            _muzzleRenderer = muzzleGo.AddComponent<SpriteRenderer>();
            _muzzleRenderer.sortingOrder = 13;
            _muzzleRenderer.enabled = false;

            SelectTank(TankVisualKind.Steel);
            ResetForNewRun();
        }

        public void SelectTank(TankVisualKind tank)
        {
            _selectedTank = tank;
            switch (tank)
            {
                case TankVisualKind.FlyingWing:
                    _bulletKind = BulletVisualKind.ArtilleryMissile;
                    break;
                case TankVisualKind.Po:
                    _bulletKind = BulletVisualKind.SteamedBun;
                    break;
                default:
                    _bulletKind = BulletVisualKind.PlasmaShell;
                    break;
            }

            RefreshTankVisuals(false);
        }

        public void ResetForNewRun()
        {
            _stats = PlayerCombatStats.CreateDefault();
            // Apply authentic tank class specializations
            switch (_selectedTank)
            {
                case TankVisualKind.FlyingWing:
                    _stats.MoveSpeed = 7.9f;
                    _stats.FireInterval = 0.20f;
                    _stats.PierceCount = 2;
                    _stats.BaseDamage = 22f;
                    break;
                case TankVisualKind.Po:
                    _stats.MaxHp = 140f;
                    _stats.CurrentHp = 140f;
                    _stats.Armor = 24f;
                    _stats.MoveSpeed = 6.3f;
                    _stats.BaseDamage = 32f;
                    _stats.FireInterval = 0.28f;
                    break;
                default: // Steel (Iron Man)
                    _stats.MaxHp = 115f;
                    _stats.CurrentHp = 115f;
                    _stats.Armor = 14f;
                    _stats.MoveSpeed = 7.0f;
                    _stats.BaseDamage = 26f;
                    _stats.FireInterval = 0.23f;
                    _stats.CritChance = 0.20f;
                    break;
            }

            _position = Vec2.Zero;
            _moveAngleDeg = 90f;
            _aimAngleDeg = 90f;
            _animTime = 0f;
            _fireTimer = 0f;
            _recoilTimer = 0f;
            _muzzleTimer = 0f;
            _dashTimer = 0f;
            _dashCooldownTimer = 0f;
            _invulnTimer = 0f;
            _hitFlashTimer = 0f;
            _level = 1;
            _xp = 0;
            _xpToNext = DamageCalculator.XpRequiredForLevel(_level);

            transform.position = Vector3.zero;
            RefreshTankVisuals(false);
        }

        public void TickPlaying(float dt)
        {
            if (!IsAlive) return;

            if (_dashCooldownTimer > 0f) _dashCooldownTimer = Mathf.Max(0f, _dashCooldownTimer - dt);
            if (_invulnTimer > 0f) _invulnTimer = Mathf.Max(0f, _invulnTimer - dt);
            if (_hitFlashTimer > 0f) _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);
            if (_recoilTimer > 0f) _recoilTimer = Mathf.Max(0f, _recoilTimer - dt);
            if (_muzzleTimer > 0f) _muzzleTimer = Mathf.Max(0f, _muzzleTimer - dt);

            float ix = Input.GetAxisRaw("Horizontal");
            float iy = Input.GetAxisRaw("Vertical");
            var inputVec = new Vec2(ix, iy);
            bool isMoving = inputVec.SqrMagnitude > 0.01f;
            Vec2 moveDir = isMoving ? inputVec.Normalized : Vec2.Zero;

            if (isMoving)
            {
                _moveAngleDeg = Mathf.Atan2(moveDir.Y, moveDir.X) * Mathf.Rad2Deg;
                _animTime += dt;
            }

            if (Input.GetKeyDown(KeyCode.Space) && _dashCooldownTimer <= 0f && _dashTimer <= 0f)
            {
                float aimRad = _aimAngleDeg * Mathf.Deg2Rad;
                _dashDir = isMoving ? moveDir : new Vec2(Mathf.Cos(aimRad), Mathf.Sin(aimRad));
                _dashTimer = DashDuration;
                _dashGhostTimer = 0f;
                _dashCooldownTimer = DashCooldownSeconds;
                _invulnTimer = Mathf.Max(_invulnTimer, DashDuration + 0.10f);
                _game.SpawnBigExplosion(_position, 0.75f);
                _game.PlaySfx(SfxKind.Dash);
                _game.AddCameraTrauma(0.18f);
            }

            Vec2 velocity;
            if (_dashTimer > 0f)
            {
                _dashTimer -= dt;
                _dashGhostTimer -= dt;
                if (_dashGhostTimer <= 0f)
                {
                    _dashGhostTimer = 0.045f;
                    _game.SpawnDashGhost(_position, _bodyRenderer.sprite, _bodyTransform.rotation);
                }

                velocity = _dashDir * (_stats.MoveSpeed * DashSpeedMultiplier);
            }
            else
            {
                velocity = moveDir * _stats.MoveSpeed;
            }

            _position = _map.ResolveMovementCollision(_position + (velocity * dt), CollisionRadius);
            transform.position = new Vector3(_position.X, _position.Y, 0f);

            bool shouldFire = false;
            if (_autoAimEnabled)
            {
                EnemyAgent nearest = _game.FindNearestEnemy(_position, AutoAimRange);
                if (nearest != null)
                {
                    Vec2 toEnemy = nearest.Position - _position;
                    if (toEnemy.SqrMagnitude > 0.001f)
                    {
                        _aimAngleDeg = Mathf.Atan2(toEnemy.Y, toEnemy.X) * Mathf.Rad2Deg;
                    }

                    shouldFire = true;
                }
                else if (isMoving)
                {
                    _aimAngleDeg = _moveAngleDeg;
                }
            }
            else if (Camera.main != null)
            {
                Vector3 mouseWorld = Camera.main.ScreenToWorldPoint(Input.mousePosition);
                Vec2 toMouse = new Vec2(mouseWorld.x - _position.X, mouseWorld.y - _position.Y);
                if (toMouse.SqrMagnitude > 0.01f)
                {
                    _aimAngleDeg = Mathf.Atan2(toMouse.Y, toMouse.X) * Mathf.Rad2Deg;
                }

                shouldFire = Input.GetMouseButton(0) || _game.FindNearestEnemy(_position, AutoAimRange) != null;
            }

            if (shouldFire)
            {
                _fireTimer -= dt;
                if (_fireTimer <= 0f)
                {
                    _fireTimer = _stats.FireInterval;
                    FireVolley(_aimAngleDeg);
                }
            }

            RefreshTankVisuals(isMoving || _dashTimer > 0f);
        }

        public void TakeDamage(float rawAmount)
        {
            if (!IsAlive || _invulnTimer > 0f) return;

            DamageResult result = DamageCalculator.Compute(rawAmount, _stats.Armor, 0f, 1f, 1f);
            _stats.CurrentHp = Mathf.Max(0f, _stats.CurrentHp - result.FinalDamage);
            _invulnTimer = InvulnAfterHitSeconds;
            _hitFlashTimer = 0.16f;
            _game.SpawnExplosion(_position, 0.9f);
            _game.PlaySfx(SfxKind.PlayerHurt);
            _game.AddCameraTrauma(0.55f);

            if (_stats.CurrentHp <= 0f)
            {
                _game.SpawnBigExplosion(_position, 1.4f);
                _game.NotifyPlayerDied();
            }
        }

        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            _stats.CurrentHp = Mathf.Min(_stats.MaxHp, _stats.CurrentHp + amount);
            _game.PlaySfx(SfxKind.XpPickup, 0.04f, 0.05f);
        }

        public void AddXp(int amount)
        {
            if (!IsAlive || amount <= 0) return;
            _game.PlaySfx(SfxKind.XpPickup, 0.14f, 0.045f);
            _xp += amount;
            if (_xp >= _xpToNext)
            {
                _xp -= _xpToNext;
                _level++;
                _xpToNext = DamageCalculator.XpRequiredForLevel(_level);
                _game.PlaySfx(SfxKind.LevelUp, 0.01f, 0.2f);
                _game.TriggerLevelUpDraft();
            }
        }

        public void ApplyUpgrade(UpgradeType upgrade)
        {
            _stats.ApplyUpgrade(upgrade);
            _game.SpawnBigExplosion(_position, 1.0f);
        }

        private void FireVolley(float aimDeg)
        {
            int count = _stats.ProjectilesPerShot;
            float baseAngle = aimDeg * Mathf.Deg2Rad;
            const float spreadStepRad = 10f * Mathf.Deg2Rad;
            float startOffset = -0.5f * (count - 1) * spreadStepRad;

            _recoilTimer = 0.14f;
            _muzzleTimer = 0.11f;
            _game.PlaySfx(SfxKind.Shoot, 0.08f, 0.055f);

            for (int i = 0; i < count; i++)
            {
                float angle = baseAngle + startOffset + (i * spreadStepRad);
                var dir = new Vec2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vec2 spawnPos = _position + (dir * 0.72f);
                _game.SpawnProjectile(
                    spawnPos,
                    dir,
                    speed: _selectedTank == TankVisualKind.FlyingWing ? 20.5f : 17.8f,
                    damage: _stats.BaseDamage,
                    pierceCount: _stats.PierceCount,
                    critChance: _stats.CritChance,
                    critMultiplier: _stats.CritMultiplier,
                    bulletKind: _bulletKind);
            }
        }

        private void RefreshTankVisuals(bool isMoving)
        {
            if (_atlas == null || _bodyRenderer == null) return;

            Sprite bodySprite = _atlas.SampleTankBody(_selectedTank, _moveAngleDeg, _animTime, isMoving, out float residualDeg);
            if (bodySprite != null) _bodyRenderer.sprite = bodySprite;
            _bodyTransform.rotation = Quaternion.Euler(0f, 0f, residualDeg);

            float recoil01 = Mathf.Clamp01(_recoilTimer / 0.14f);
            Sprite turretSprite = _atlas.SampleTankTurret(_selectedTank, recoil01);
            if (turretSprite != null) _turretRenderer.sprite = turretSprite;

            // Turret sprites face UP (+Y = 90 deg), so subtract 90 deg to align barrel with _aimAngleDeg
            float aimRad = _aimAngleDeg * Mathf.Deg2Rad;
            _turretTransform.rotation = Quaternion.Euler(0f, 0f, _aimAngleDeg - 90f);
            float kick = recoil01 * 0.11f;
            _turretTransform.localPosition = new Vector3(-Mathf.Cos(aimRad) * kick, -Mathf.Sin(aimRad) * kick, 0f);

            // Animated flame muzzle flash
            Sprite[] fireFrames = _atlas.MuzzleFireFrames;
            if (_muzzleTimer > 0f && fireFrames != null && fireFrames.Length > 0)
            {
                float phase = 1f - Mathf.Clamp01(_muzzleTimer / 0.11f);
                int fIdx = Mathf.Clamp(Mathf.FloorToInt(phase * fireFrames.Length), 0, fireFrames.Length - 1);
                _muzzleRenderer.sprite = fireFrames[fIdx];
                _muzzleRenderer.enabled = true;
            }
            else
            {
                _muzzleRenderer.enabled = false;
            }

            Color tint = _hitFlashTimer > 0f
                ? new Color(1f, 0.45f, 0.45f, 1f)
                : (_dashTimer > 0f ? new Color(0.72f, 0.95f, 1f, 1f) : Color.white);
            _bodyRenderer.color = tint;
            _turretRenderer.color = tint;
        }
    }
}
