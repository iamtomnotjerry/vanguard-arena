using UnityEngine;
using VanguardArena.Core.Combat;
using VanguardArena.Core.Math;
using VanguardArena.Core.Meta;
using VanguardArena.Runtime.Audio;
using VanguardArena.Runtime.Rendering;
using VanguardArena.Runtime.Systems;

namespace VanguardArena.Runtime.Entities
{
    /// <summary>
    /// Authentic 2-layer Bang Bang tank controller paired with Sky Mavis Axie companion passives,
    /// active tank signature Ultimate [Q] / Right-Click, Lunacia potion buffs, and boost dash.
    /// </summary>
    public sealed class PlayerController : MonoBehaviour
    {
        private const float CollisionRadius = 0.62f;
        private const float DashDuration = 0.18f;
        private const float DashSpeedMultiplier = 2.85f;
        private const float DashCooldownSeconds = 1.60f;
        private const float TacticalSkillCooldownSeconds = 8.0f;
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
        private UltimateMeter _ultimate;
        private BuffTimers _buffs;

        private TankVisualKind _selectedTank = TankVisualKind.Steel;
        private AxieCompanionKind _selectedAxie = AxieCompanionKind.Buba;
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
        private float _skillECooldownTimer;
        private float _invulnTimer;
        private float _hitFlashTimer;
        private float _ultBurstTimer;
        private int _ultBurstShotsRemaining;
        private bool _autoAimEnabled = true;

        private int _level = 1;
        private int _xp;
        private int _xpToNext;

        public Vec2 Position => _position;
        public float Radius => CollisionRadius;
        public ref PlayerCombatStats Stats => ref _stats;
        public ref BuffTimers ActiveBuffs => ref _buffs;
        public int Level => _level;
        public int Xp => _xp;
        public int XpToNext => _xpToNext;
        public bool IsAlive => _stats.CurrentHp > 0f;
        public bool AutoAimEnabled => _autoAimEnabled;
        public TankVisualKind SelectedTank => _selectedTank;
        public AxieCompanionKind SelectedAxie => _selectedAxie;
        public float Ultimate01 => _ultimate.Normalized01;
        public bool IsUltimateReady => _ultimate.IsReady;
        public float SkillECooldown01 => 1f - Mathf.Clamp01(_skillECooldownTimer / TacticalSkillCooldownSeconds);
        public bool IsSkillEReady => _skillECooldownTimer <= 0.01f;

        public float DashCooldown01
        {
            get
            {
                float cd = _selectedAxie == AxieCompanionKind.Puffy ? DashCooldownSeconds * 0.80f : DashCooldownSeconds;
                return 1f - Mathf.Clamp01(_dashCooldownTimer / cd);
            }
        }

        public void ToggleAimMode() => _autoAimEnabled = !_autoAimEnabled;

        public void Initialize(GameManager game, ArenaGridMap map, BangBangAtlasLibrary atlas, ProceduralSpriteLibrary procedural)
        {
            _game = game;
            _map = map;
            _atlas = atlas;

            var ringGo = new GameObject("TeamRing");
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localScale = new Vector3(1.55f, 1.55f, 1f);
            _ringRenderer = ringGo.AddComponent<SpriteRenderer>();
            _ringRenderer.sprite = procedural.RingPulseSprite;
            _ringRenderer.color = new Color(0.18f, 0.88f, 1.0f, 0.58f);
            _ringRenderer.sortingOrder = 2;

            var bodyGo = new GameObject("TankBody");
            bodyGo.transform.SetParent(transform, false);
            bodyGo.transform.localScale = new Vector3(1.22f, 1.22f, 1f);
            _bodyTransform = bodyGo.transform;
            _bodyRenderer = bodyGo.AddComponent<SpriteRenderer>();
            _bodyRenderer.sortingOrder = 10;

            var turretGo = new GameObject("TankTurret");
            turretGo.transform.SetParent(transform, false);
            turretGo.transform.localScale = new Vector3(1.22f, 1.22f, 1f);
            _turretTransform = turretGo.transform;
            _turretRenderer = turretGo.AddComponent<SpriteRenderer>();
            _turretRenderer.sortingOrder = 12;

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

        public void SelectAxie(AxieCompanionKind axie)
        {
            _selectedAxie = axie;
        }

        public void ResetForNewRun() => ResetForNewRun(default);

        public void ResetForNewRun(MetaStatBonuses meta)
        {
            _stats = PlayerCombatStats.CreateDefault();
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

            // Apply permanent RPG Gear + Armory Talent bonuses!
            _stats.BaseDamage += meta.FlatDamage;
            _stats.MaxHp += meta.FlatMaxHp;
            _stats.CurrentHp = _stats.MaxHp;
            _stats.Armor += meta.FlatArmor;
            _stats.CritChance = Mathf.Min(0.85f, _stats.CritChance + meta.BonusCritChance);
            _stats.MoveSpeed = Mathf.Min(12.5f, _stats.MoveSpeed + meta.BonusMoveSpeed);
            _stats.UltimateChargeRate += meta.BonusUltChargeRate;
            _stats.PetDamageMultiplier += meta.BonusPetDamageMult;

            // Apply selected Sky Mavis Axie Companion passive synergy
            switch (_selectedAxie)
            {
                case AxieCompanionKind.Buba: // Beast
                    _stats.CritChance = Mathf.Min(0.85f, _stats.CritChance + 0.15f);
                    _stats.CritMultiplier += 0.25f;
                    break;
                case AxieCompanionKind.Momo: // Bird
                    _stats.MoveSpeed *= 1.12f;
                    _stats.FireInterval *= 0.88f;
                    break;
                case AxieCompanionKind.Olek: // Plant
                    _stats.MaxHp += 25f;
                    _stats.CurrentHp = _stats.MaxHp;
                    _stats.Armor += 12f;
                    break;
                case AxieCompanionKind.Puffy: // Aquatic
                    _stats.UltimateChargeRate += 0.15f;
                    break;
            }

            _ultimate.Reset(initialCharge: 40f);
            _buffs.Reset();

            _position = Vec2.Zero;
            _moveAngleDeg = 90f;
            _aimAngleDeg = 90f;
            _animTime = 0f;
            _fireTimer = 0f;
            _recoilTimer = 0f;
            _muzzleTimer = 0f;
            _dashTimer = 0f;
            _dashCooldownTimer = 0f;
            _skillECooldownTimer = 0f;
            _invulnTimer = 0f;
            _hitFlashTimer = 0f;
            _ultBurstShotsRemaining = 0;
            _ultBurstTimer = 0f;
            _level = 1;
            _xp = 0;
            _xpToNext = DamageCalculator.XpRequiredForLevel(_level);

            transform.position = Vector3.zero;
            RefreshTankVisuals(false);
        }

        public void ReviveInPlace()
        {
            _stats.CurrentHp = _stats.MaxHp;
            _invulnTimer = 2.6f;
            _hitFlashTimer = 0f;
            _game.SpawnBigExplosion(_position, 2.2f);
            _game.PlaySfx(SfxKind.LevelUp, 0.02f, 0.1f);
            _game.ApplyUltimateShockwave(_position, radius: 6.5f, damage: _stats.BaseDamage * 2.5f, knockback: 9.0f);
            _game.AnnounceBanner("SQUAD REVIVED! FULL HP + SHIELD", 2.8f);
        }

        public void TryTriggerTacticalSkill()
        {
            if (!IsAlive || _skillECooldownTimer > 0f) return;
            _skillECooldownTimer = TacticalSkillCooldownSeconds;
            float dmg = _stats.BaseDamage * 1.65f * _buffs.DamageMultiplier;

            switch (_selectedAxie)
            {
                case AxieCompanionKind.Puffy: // Tidal Freeze
                    _game.PlaySfx(SfxKind.FrostHit, 0.04f, 0.05f);
                    _game.SpawnExplosion(_position, 2.2f);
                    _game.ApplyUltimateShockwave(_position, radius: 7.5f, damage: dmg * 1.3f, knockback: 3.5f, slowSeconds: 4.0f);
                    _game.AnnounceBanner("AXIE SKILL [E]: PUFFY TIDAL FREEZE!");
                    break;

                case AxieCompanionKind.Momo: // Feather Tempest
                    _game.PlaySfx(SfxKind.MagicCast, 0.06f, 0.05f);
                    FireRadialUltimate(14, BulletVisualKind.AxieBolt, 20.5f, dmg * 0.95f, 3, new Color(1.0f, 0.56f, 0.80f, 1f));
                    _game.AnnounceBanner("AXIE SKILL [E]: MOMO FEATHER TEMPEST!");
                    break;

                case AxieCompanionKind.Olek: // Verdant Sanctuary
                    Heal(24f);
                    _invulnTimer = Mathf.Max(_invulnTimer, 1.15f);
                    _game.PlaySfx(SfxKind.BuffPickup, 0.04f, 0.05f);
                    _game.SpawnExplosion(_position, 1.8f);
                    FireRadialUltimate(10, BulletVisualKind.AxieBolt, 15.5f, dmg * 1.05f, 4, new Color(0.45f, 0.96f, 0.35f, 1f));
                    _game.AnnounceBanner("AXIE SKILL [E]: OLEK VERDANT SANCTUARY (+24 HP)!");
                    break;

                default: // Buba Beast — Inferno Roar
                    _buffs.ApplyMight(4.0f);
                    _buffs.ApplyHaste(3.5f);
                    _game.PlaySfx(SfxKind.UltLaser, 0.05f, 0.05f);
                    _game.SpawnBigExplosion(_position, 1.4f);
                    FireRadialUltimate(10, BulletVisualKind.AxieBolt, 18.5f, dmg * 1.15f, 2, new Color(1.0f, 0.62f, 0.14f, 1f));
                    _game.AnnounceBanner("AXIE SKILL [E]: BUBA INFERNO ROAR!");
                    break;
            }
        }

        public void AddUltimateCharge(float baseAmount)
        {
            _ultimate.AddCharge(baseAmount * _stats.UltimateChargeRate);
        }

        public void ApplyLunaciaPotion(LunaciaPotionKind kind)
        {
            _game.PlaySfx(SfxKind.BuffPickup, 0.06f, 0.06f);
            switch (kind)
            {
                case LunaciaPotionKind.Health:
                    Heal(35f);
                    _game.AnnounceBanner("+35 HP LUNACIA ELIXIR!");
                    break;
                case LunaciaPotionKind.Haste:
                    _buffs.ApplyHaste(7.5f);
                    _game.AnnounceBanner("HASTE POTION! +35% SPD & FIRE RATE");
                    break;
                case LunaciaPotionKind.Might:
                    _buffs.ApplyMight(7.5f);
                    _game.AnnounceBanner("MIGHT POTION! +50% DMG & CRIT");
                    break;
                case LunaciaPotionKind.Energy:
                    _ultimate.AddCharge(55f);
                    _game.AnnounceBanner("ENERGY POTION! +55% ULTIMATE");
                    break;
            }
        }

        public void TryTriggerUltimate()
        {
            if (!IsAlive || !_ultimate.TryConsume()) return;

            _invulnTimer = Mathf.Max(_invulnTimer, 0.85f);
            float mult = _stats.UltimateDamageMultiplier * _buffs.DamageMultiplier;

            switch (_selectedTank)
            {
                case TankVisualKind.FlyingWing:
                    // Zero Buster Barrage: 3 rapid sweeping fan waves of piercing missiles
                    _ultBurstShotsRemaining = 3;
                    _ultBurstTimer = 0f;
                    _game.PlaySfx(SfxKind.UltLaser, 0.04f, 0.05f);
                    _game.AddCameraTrauma(0.45f);
                    _game.AnnounceBanner("ULTIMATE: ZERO BUSTER BARRAGE!");
                    break;

                case TankVisualKind.Po:
                    // Dragon Warrior Slam: AOE shockwave + 16 radial buns
                    _game.PlaySfx(SfxKind.UltNova, 0.03f, 0.05f);
                    _game.AddCameraTrauma(0.65f);
                    _game.SpawnBigExplosion(_position, 2.5f);
                    _game.ApplyUltimateShockwave(_position, radius: 6.8f, damage: _stats.BaseDamage * 3.8f * mult, knockback: 9.5f);
                    FireRadialUltimate(16, BulletVisualKind.SteamedBun, 16.5f, _stats.BaseDamage * 1.6f * mult, 3, Color.white);
                    _game.AnnounceBanner("ULTIMATE: DRAGON WARRIOR SLAM!");
                    break;

                default: // Steel (Iron Man) — Arc Reactor Nova
                    _game.PlaySfx(SfxKind.UltNova, 0.04f, 0.05f);
                    _game.AddCameraTrauma(0.60f);
                    _game.SpawnBigExplosion(_position, 2.3f);
                    _game.ApplyUltimateShockwave(_position, radius: 5.5f, damage: _stats.BaseDamage * 2.8f * mult, knockback: 6.5f);
                    FireRadialUltimate(20, BulletVisualKind.PlasmaShell, 21.0f, _stats.BaseDamage * 1.9f * mult, 4, new Color(0.45f, 0.92f, 1.0f, 1f));
                    _game.AnnounceBanner("ULTIMATE: ARC REACTOR NOVA!");
                    break;
            }
        }

        public void TickPlaying(float dt)
        {
            if (!IsAlive) return;

            _buffs.Tick(dt);
            _ultimate.AddCharge(dt * 2.8f * _stats.UltimateChargeRate); // gentle passive trickle

            if (_dashCooldownTimer > 0f) _dashCooldownTimer = Mathf.Max(0f, _dashCooldownTimer - dt);
            if (_skillECooldownTimer > 0f) _skillECooldownTimer = Mathf.Max(0f, _skillECooldownTimer - dt);
            if (_invulnTimer > 0f) _invulnTimer = Mathf.Max(0f, _invulnTimer - dt);
            if (_hitFlashTimer > 0f) _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);
            if (_recoilTimer > 0f) _recoilTimer = Mathf.Max(0f, _recoilTimer - dt);
            if (_muzzleTimer > 0f) _muzzleTimer = Mathf.Max(0f, _muzzleTimer - dt);

            if (Input.GetKeyDown(KeyCode.E))
            {
                TryTriggerTacticalSkill();
            }

            if (Input.GetKeyDown(KeyCode.Q) || Input.GetMouseButtonDown(1))
            {
                TryTriggerUltimate();
            }

            if (_ultBurstShotsRemaining > 0)
            {
                _ultBurstTimer -= dt;
                if (_ultBurstTimer <= 0f)
                {
                    _ultBurstTimer = 0.14f;
                    _ultBurstShotsRemaining--;
                    FireWingBarrageWave();
                }
            }

            float ix = Input.GetAxisRaw("Horizontal");
            float iy = Input.GetAxisRaw("Vertical");
            var inputVec = new Vec2(ix, iy);
            bool isMoving = inputVec.SqrMagnitude > 0.01f;
            Vec2 moveDir = isMoving ? inputVec.Normalized : Vec2.Zero;

            if (isMoving)
            {
                _moveAngleDeg = Mathf.Atan2(moveDir.Y, moveDir.X) * Mathf.Rad2Deg;
                _animTime += dt * _buffs.MoveSpeedMultiplier;
            }

            float effectiveDashCd = _selectedAxie == AxieCompanionKind.Puffy ? DashCooldownSeconds * 0.80f : DashCooldownSeconds;
            if (Input.GetKeyDown(KeyCode.Space) && _dashCooldownTimer <= 0f && _dashTimer <= 0f)
            {
                float aimRad = _aimAngleDeg * Mathf.Deg2Rad;
                _dashDir = isMoving ? moveDir : new Vec2(Mathf.Cos(aimRad), Mathf.Sin(aimRad));
                _dashTimer = DashDuration;
                _dashGhostTimer = 0f;
                _dashCooldownTimer = effectiveDashCd;
                _invulnTimer = Mathf.Max(_invulnTimer, DashDuration + 0.10f);
                _game.SpawnBigExplosion(_position, 0.75f);
                _game.PlaySfx(SfxKind.Dash);
                _game.AddCameraTrauma(0.18f);
            }

            float moveSpeed = _stats.MoveSpeed * _buffs.MoveSpeedMultiplier;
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

                velocity = _dashDir * (moveSpeed * DashSpeedMultiplier);
            }
            else
            {
                velocity = moveDir * moveSpeed;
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
                _fireTimer -= dt * _buffs.FireRateMultiplier;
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

        private void FireWingBarrageWave()
        {
            float baseRad = _aimAngleDeg * Mathf.Deg2Rad;
            const int missiles = 7;
            const float step = 9.5f * Mathf.Deg2Rad;
            float start = -0.5f * (missiles - 1) * step;
            float dmg = _stats.BaseDamage * 1.45f * _stats.UltimateDamageMultiplier * _buffs.DamageMultiplier;
            _game.PlaySfx(SfxKind.UltLaser, 0.08f, 0.05f);

            for (int i = 0; i < missiles; i++)
            {
                float a = baseRad + start + (i * step);
                var dir = new Vec2(Mathf.Cos(a), Mathf.Sin(a));
                _game.SpawnProjectile(
                    _position + (dir * 0.85f), dir, 24.5f, dmg, pierceCount: 4,
                    Mathf.Clamp01(_stats.CritChance + 0.35f), _stats.CritMultiplier,
                    BulletVisualKind.ArtilleryMissile, new Color(1.0f, 0.86f, 0.35f, 1f), 0f);
            }
        }

        private void FireRadialUltimate(int count, BulletVisualKind kind, float speed, float damage, int pierce, Color tint)
        {
            float step = (Mathf.PI * 2f) / Mathf.Max(1, count);
            for (int i = 0; i < count; i++)
            {
                float a = i * step;
                var dir = new Vec2(Mathf.Cos(a), Mathf.Sin(a));
                _game.SpawnProjectile(
                    _position + (dir * 0.85f), dir, speed, damage, pierce,
                    Mathf.Clamp01(_stats.CritChance + 0.40f), _stats.CritMultiplier,
                    kind, tint, 0f);
            }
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

            float damage = _stats.BaseDamage * _buffs.DamageMultiplier;
            float crit = Mathf.Clamp01(_stats.CritChance + _buffs.BonusCritChance);
            Color tint = _buffs.HasMight ? new Color(1.0f, 0.78f, 0.32f, 1f) : Color.white;

            for (int i = 0; i < count; i++)
            {
                float angle = baseAngle + startOffset + (i * spreadStepRad);
                var dir = new Vec2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vec2 spawnPos = _position + (dir * 0.72f);
                _game.SpawnProjectile(
                    spawnPos,
                    dir,
                    speed: _selectedTank == TankVisualKind.FlyingWing ? 20.5f : 17.8f,
                    damage: damage,
                    pierceCount: _stats.PierceCount,
                    critChance: crit,
                    critMultiplier: _stats.CritMultiplier,
                    bulletKind: _bulletKind,
                    tint: tint,
                    slowDuration: 0f);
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

            float aimRad = _aimAngleDeg * Mathf.Deg2Rad;
            _turretTransform.rotation = Quaternion.Euler(0f, 0f, _aimAngleDeg - 90f);
            float kick = recoil01 * 0.11f;
            _turretTransform.localPosition = new Vector3(-Mathf.Cos(aimRad) * kick, -Mathf.Sin(aimRad) * kick, 0f);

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

            if (_ringRenderer != null)
            {
                _ringRenderer.color = _buffs.HasMight
                    ? new Color(1.0f, 0.72f, 0.18f, 0.72f)
                    : (_buffs.HasHaste ? new Color(0.28f, 1.0f, 0.72f, 0.68f) : new Color(0.18f, 0.88f, 1.0f, 0.58f));
            }

            Color tint = _hitFlashTimer > 0f
                ? new Color(1f, 0.45f, 0.45f, 1f)
                : (_dashTimer > 0f ? new Color(0.72f, 0.95f, 1f, 1f) : Color.white);
            _bodyRenderer.color = tint;
            _turretRenderer.color = tint;
        }
    }
}
