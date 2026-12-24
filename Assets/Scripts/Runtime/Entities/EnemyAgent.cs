using System.Collections.Generic;
using UnityEngine;
using VanguardArena.Core.Combat;
using VanguardArena.Core.Math;
using VanguardArena.Core.Spatial;
using VanguardArena.Core.StateMachine;
using VanguardArena.Core.Waves;
using VanguardArena.Runtime.Rendering;
using VanguardArena.Runtime.Systems;

namespace VanguardArena.Runtime.Entities
{
    public enum EnemyStateId
    {
        Chase,
        Attack,
        RangedKite,
        Staggered,
        BossTelegraph
    }

    /// <summary>
    /// Unified pooled enemy supporting both 8-directional Bang Bang tanks and 6-frame animated
    /// Sky Mavis Chimeras (Slime, Wolf, Dryad Ranged Mage, Treant, Werewolf Boss, Bear Dad Boss),
    /// with LOS fast-path + frame-budgeted A*, Cryo slow status, and zero-GC SpatialHashGrid separation.
    /// </summary>
    public sealed class EnemyAgent : MonoBehaviour, ISpatialEntity
    {
        private const float RepathInterval = 0.52f;
        private const float AttackCooldown = 0.65f;

        private SpriteRenderer _bodyRenderer;
        private Transform _bodyTransform;
        private SpriteRenderer _turretRenderer;
        private Transform _turretTransform;
        private SpriteRenderer _teamRingRenderer;
        private Transform _hpBarRoot;
        private SpriteRenderer _hpFillRenderer;

        private GameManager _game;
        private ArenaGridMap _map;
        private BangBangAtlasLibrary _atlas;
        private FiniteStateMachine<EnemyStateId> _fsm;

        private int _spatialId;
        private bool _isChimera;
        private bool _isRangedCaster;
        private bool _isBoss;
        private bool _isBearDadBoss;
        private string _displayName = "Enemy";
        private TankVisualKind _tankKind = TankVisualKind.FlyingWing;
        private ChimeraVisualKind _chimeraKind = ChimeraVisualKind.Slime;

        private Vec2 _position;
        private Vec2 _knockbackVelocity;
        private float _moveAngleDeg = -90f;
        private float _animTime;
        private float _radius = 0.52f;
        private float _maxHp = 30f;
        private float _currentHp = 30f;
        private float _moveSpeed = 3.5f;
        private float _contactDamage = 8f;
        private float _armor;
        private int _xpReward = 10;
        private int _scoreReward = 25;
        private Color _baseTint = Color.white;

        private float _repathTimer;
        private float _staggerTimer;
        private float _attackTimer;
        private float _rangedCooldown;
        private float _hitFlashTimer;
        private float _slowTimer;
        private float _bossSkillCooldown;
        private float _bossTelegraphTimer;
        private int _pathWaypointIndex;
        private readonly List<GridCoord> _pathBuffer = new List<GridCoord>(32);

        public int SpatialId => _spatialId;
        public Vec2 Position => _position;
        public float CollisionRadius => _radius;
        public bool IsAlive => _currentHp > 0f && gameObject.activeSelf;
        public bool IsBoss => _isBoss;
        public string DisplayName => _displayName;
        public float CurrentHp => _currentHp;
        public float MaxHp => _maxHp;
        public List<GridCoord> ActivePathForDebug => _pathBuffer;

        private sealed class ChaseState : IState
        {
            private readonly EnemyAgent _agent;
            public ChaseState(EnemyAgent agent) => _agent = agent;
            public void OnEnter() { }
            public void OnTick(float dt) => _agent.TickChase(dt);
            public void OnExit() { }
        }

        private sealed class AttackState : IState
        {
            private readonly EnemyAgent _agent;
            public AttackState(EnemyAgent agent) => _agent = agent;
            public void OnEnter() => _agent._attackTimer = 0f;
            public void OnTick(float dt) => _agent.TickAttack(dt);
            public void OnExit() { }
        }

        private sealed class RangedKiteState : IState
        {
            private readonly EnemyAgent _agent;
            public RangedKiteState(EnemyAgent agent) => _agent = agent;
            public void OnEnter() { }
            public void OnTick(float dt) => _agent.TickRangedKite(dt);
            public void OnExit() { }
        }

        private sealed class StaggeredState : IState
        {
            private readonly EnemyAgent _agent;
            public StaggeredState(EnemyAgent agent) => _agent = agent;
            public void OnEnter() { }
            public void OnTick(float dt) => _agent.TickStaggered(dt);
            public void OnExit() { }
        }

        private sealed class BossTelegraphState : IState
        {
            private readonly EnemyAgent _agent;
            public BossTelegraphState(EnemyAgent agent) => _agent = agent;
            public void OnEnter() => _agent.EnterBossTelegraph();
            public void OnTick(float dt) => _agent.TickBossTelegraph(dt);
            public void OnExit() { }
        }

        public void InitializeVisuals(GameManager game, ArenaGridMap map, BangBangAtlasLibrary atlas, ProceduralSpriteLibrary procedural, int spatialId)
        {
            _game = game;
            _map = map;
            _atlas = atlas;
            _spatialId = spatialId;

            var ringGo = new GameObject("EnemyRing");
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localScale = new Vector3(1.32f, 1.32f, 1f);
            _teamRingRenderer = ringGo.AddComponent<SpriteRenderer>();
            _teamRingRenderer.sprite = procedural.RingPulseSprite;
            _teamRingRenderer.color = new Color(1.0f, 0.24f, 0.28f, 0.50f);
            _teamRingRenderer.sortingOrder = 1;

            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(transform, false);
            _bodyTransform = bodyGo.transform;
            _bodyRenderer = bodyGo.AddComponent<SpriteRenderer>();
            _bodyRenderer.sortingOrder = 5;

            var turretGo = new GameObject("Turret");
            turretGo.transform.SetParent(transform, false);
            _turretTransform = turretGo.transform;
            _turretRenderer = turretGo.AddComponent<SpriteRenderer>();
            _turretRenderer.sortingOrder = 6;

            var barObj = new GameObject("HpBar");
            barObj.transform.SetParent(transform, false);
            barObj.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            _hpBarRoot = barObj.transform;

            var bgObj = new GameObject("Bg");
            bgObj.transform.SetParent(_hpBarRoot, false);
            bgObj.transform.localScale = new Vector3(0.96f, 0.14f, 1f);
            var bgSr = bgObj.AddComponent<SpriteRenderer>();
            bgSr.sprite = procedural.SolidSquareSprite;
            bgSr.color = new Color(0.05f, 0.07f, 0.11f, 0.88f);
            bgSr.sortingOrder = 14;

            var fillObj = new GameObject("Fill");
            fillObj.transform.SetParent(_hpBarRoot, false);
            fillObj.transform.localScale = new Vector3(0.90f, 0.09f, 1f);
            _hpFillRenderer = fillObj.AddComponent<SpriteRenderer>();
            _hpFillRenderer.sprite = procedural.SolidSquareSprite;
            _hpFillRenderer.color = new Color(0.98f, 0.26f, 0.30f, 1f);
            _hpFillRenderer.sortingOrder = 15;

            _fsm = new FiniteStateMachine<EnemyStateId>();
            _fsm.RegisterState(EnemyStateId.Chase, new ChaseState(this));
            _fsm.RegisterState(EnemyStateId.Attack, new AttackState(this));
            _fsm.RegisterState(EnemyStateId.RangedKite, new RangedKiteState(this));
            _fsm.RegisterState(EnemyStateId.Staggered, new StaggeredState(this));
            _fsm.RegisterState(EnemyStateId.BossTelegraph, new BossTelegraphState(this));
        }

        public void Spawn(
            EnemyArchetypeData archetype,
            Vec2 spawnPosition,
            float hpMultiplier,
            float speedMultiplier)
        {
            _position = spawnPosition;
            _displayName = archetype.DisplayName ?? "Enemy";
            _radius = Mathf.Max(0.45f, archetype.Radius * 1.12f);
            _maxHp = archetype.MaxHp * hpMultiplier;
            _currentHp = _maxHp;
            _moveSpeed = archetype.MoveSpeed * speedMultiplier;
            _contactDamage = archetype.ContactDamage;
            _armor = archetype.Armor;
            _xpReward = archetype.XpReward;
            _scoreReward = archetype.ScoreReward;

            _isBoss = archetype.Shape == EnemyShapeKind.OctagonBoss || archetype.Shape == EnemyShapeKind.WerewolfBoss || archetype.Radius >= 0.85f;
            _isBearDadBoss = archetype.Shape == EnemyShapeKind.OctagonBoss;
            _isRangedCaster = archetype.Shape == EnemyShapeKind.ChimeraDryad;
            _isChimera = false;
            float visualScale = 0.96f;

            switch (archetype.Shape)
            {
                case EnemyShapeKind.ChimeraSlime:
                    _isChimera = true;
                    _chimeraKind = ChimeraVisualKind.Slime;
                    _baseTint = Color.white;
                    visualScale = 0.92f;
                    break;
                case EnemyShapeKind.ChimeraWolf:
                    _isChimera = true;
                    _chimeraKind = ChimeraVisualKind.Wolf;
                    _baseTint = Color.white;
                    visualScale = 1.05f;
                    break;
                case EnemyShapeKind.ChimeraDryad:
                    _isChimera = true;
                    _chimeraKind = ChimeraVisualKind.Dryad;
                    _baseTint = Color.white;
                    visualScale = 1.08f;
                    break;
                case EnemyShapeKind.ChimeraTreant:
                    _isChimera = true;
                    _chimeraKind = ChimeraVisualKind.Treant;
                    _baseTint = Color.white;
                    visualScale = 1.24f;
                    break;
                case EnemyShapeKind.WerewolfBoss:
                    _isChimera = true;
                    _chimeraKind = ChimeraVisualKind.Werewolf;
                    _baseTint = Color.white;
                    visualScale = 1.56f;
                    break;
                case EnemyShapeKind.OctagonBoss:
                    _isChimera = true;
                    _chimeraKind = ChimeraVisualKind.BearDad;
                    _baseTint = Color.white;
                    visualScale = 1.72f;
                    break;
                case EnemyShapeKind.TriangleSwarmer:
                    _tankKind = TankVisualKind.FlyingWing;
                    _baseTint = new Color(1.0f, 0.90f, 0.90f, 1f);
                    visualScale = 0.94f;
                    break;
                case EnemyShapeKind.DiamondStalker:
                    _tankKind = TankVisualKind.Po;
                    _baseTint = Color.white;
                    visualScale = 0.94f;
                    break;
                default: // HexagonBrute -> Cobalt War-Machine Steel
                    _tankKind = TankVisualKind.Steel;
                    _baseTint = new Color(0.54f, 0.74f, 1.0f, 1f);
                    visualScale = 1.16f;
                    break;
            }

            _turretRenderer.enabled = !_isChimera;
            _bodyRenderer.flipX = false;
            _bodyTransform.localScale = new Vector3(visualScale, visualScale, 1f);
            _turretTransform.localScale = new Vector3(visualScale, visualScale, 1f);
            _teamRingRenderer.transform.localScale = new Vector3(visualScale * (_isChimera ? 1.05f : 1.30f), visualScale * (_isChimera ? 1.05f : 1.30f), 1f);
            _teamRingRenderer.color = _isBoss
                ? new Color(1.0f, 0.16f, 0.56f, 0.82f)
                : (_isRangedCaster ? new Color(0.76f, 0.34f, 1.0f, 0.58f) : new Color(1.0f, 0.24f, 0.28f, 0.45f));
            _hpBarRoot.localPosition = new Vector3(0f, visualScale * (_isChimera ? 0.88f : 0.76f), 0f);

            transform.position = new Vector3(_position.X, _position.Y, 0f);

            _knockbackVelocity = Vec2.Zero;
            _hitFlashTimer = 0f;
            _slowTimer = 0f;
            _staggerTimer = 0f;
            _attackTimer = 0f;
            _rangedCooldown = 1.1f;
            _animTime = (_spatialId % 12) * 0.1f;
            _bossSkillCooldown = 3.2f;
            _bossTelegraphTimer = 0f;
            _repathTimer = (_spatialId % 15) * 0.032f;
            _pathBuffer.Clear();
            _pathWaypointIndex = 0;

            _hpBarRoot.gameObject.SetActive(_isBoss);
            if (_isBoss) UpdateHpBar();
            _bodyRenderer.color = _baseTint;
            _turretRenderer.color = _baseTint;

            RefreshVisuals();
            _fsm.SetInitialState(EnemyStateId.Chase);
        }

        public void TickAgent(float dt)
        {
            if (!IsAlive) return;

            float speedScale = _slowTimer > 0f ? 0.58f : 1f;
            _animTime += dt * speedScale;

            if (_slowTimer > 0f) _slowTimer = Mathf.Max(0f, _slowTimer - dt);

            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer -= dt;
                Color c = _hitFlashTimer > 0f ? new Color(1f, 0.95f, 0.55f, 1f) : GetStatusTint();
                _bodyRenderer.color = c;
                if (!_isChimera) _turretRenderer.color = c;
            }
            else
            {
                Color c = GetStatusTint();
                _bodyRenderer.color = c;
                if (!_isChimera) _turretRenderer.color = c;
            }

            _fsm.Tick(dt);
            transform.position = new Vector3(_position.X, _position.Y, 0f);
            RefreshVisuals();
        }

        public void ApplyHit(float rawDamage, float critChance, float critMultiplier, Vec2 knockDir, float slowDuration = 0f, float knockForce = 4.0f)
        {
            if (!IsAlive) return;

            if (slowDuration > 0f)
            {
                _slowTimer = Mathf.Max(_slowTimer, slowDuration);
            }

            float roll = Random.value;
            DamageResult dmg = DamageCalculator.Compute(rawDamage, _armor, critChance, critMultiplier, roll);
            _currentHp -= dmg.FinalDamage;
            _hitFlashTimer = 0.08f;
            Color flash = dmg.IsCritical ? new Color(1f, 0.92f, 0.25f, 1f) : new Color(1f, 0.78f, 0.78f, 1f);
            _bodyRenderer.color = flash;
            if (!_isChimera) _turretRenderer.color = flash;

            _game.NotifyDamageDealt(_position, dmg.FinalDamage, dmg.IsCritical);

            if (_currentHp <= 0f)
            {
                if (_isBoss) _game.SpawnBigExplosion(_position, 1.95f);
                else _game.SpawnExplosion(_position, 1.05f);

                _game.SpawnDeathSparks(_position, _isBoss ? new Color(1f, 0.45f, 0.22f, 1f) : new Color(1f, 0.65f, 0.25f, 1f), _isBoss ? 16 : 5);
                _game.NotifyEnemyKilled(this, _position, _xpReward, _scoreReward, _isBoss);
                return;
            }

            UpdateHpBar();

            if (!_isBoss)
            {
                _knockbackVelocity = knockDir * knockForce;
                _staggerTimer = 0.08f;
                _fsm.TransitionTo(EnemyStateId.Staggered);
            }
        }

        private Color GetStatusTint()
        {
            if (_slowTimer > 0f)
            {
                return Color.Lerp(_baseTint, new Color(0.42f, 0.88f, 1.0f, 1f), 0.55f);
            }

            return _baseTint;
        }

        private void TickChase(float dt)
        {
            PlayerController player = _game.Player;
            if (player == null || !player.IsAlive) return;

            Vec2 toPlayer = player.Position - _position;
            float distSq = toPlayer.SqrMagnitude;
            float contactRange = _radius + player.Radius + 0.15f;
            if (distSq <= contactRange * contactRange)
            {
                _fsm.TransitionTo(EnemyStateId.Attack);
                return;
            }

            // Dryad Arcane Mage switches to RangedKite when within 7.8u with clear LOS
            if (_isRangedCaster && distSq <= 7.8f * 7.8f && _map.HasDirectLineOfSight(_position, player.Position, 0.2f))
            {
                _fsm.TransitionTo(EnemyStateId.RangedKite);
                return;
            }

            if (_isBoss)
            {
                _bossSkillCooldown -= dt;
                if (_bossSkillCooldown <= 0f && distSq <= 169f)
                {
                    _bossSkillCooldown = _isBearDadBoss ? 4.4f : 3.6f;
                    _fsm.TransitionTo(EnemyStateId.BossTelegraph);
                    return;
                }
            }

            _repathTimer -= dt;
            if (_repathTimer <= 0f)
            {
                if (_map.HasDirectLineOfSight(_position, player.Position, _radius))
                {
                    _pathBuffer.Clear();
                    _repathTimer = 0.35f;
                }
                else if (_game.TryConsumeRepathBudget())
                {
                    _repathTimer = RepathInterval + ((_spatialId % 7) * 0.05f);
                    GridCoord startCell = _map.WorldToGrid(_position);
                    GridCoord goalCell = _map.WorldToGrid(player.Position);
                    if (_map.Pathfinder.TryFindPath(startCell, goalCell, _pathBuffer, maxExpandedNodes: 420) && _pathBuffer.Count > 1)
                    {
                        _pathWaypointIndex = 1;
                    }
                    else
                    {
                        _pathBuffer.Clear();
                    }
                }
            }

            Vec2 desiredDir;
            if (_pathBuffer.Count > 1 && _pathWaypointIndex < _pathBuffer.Count)
            {
                Vec2 wp = _map.GridToWorldCenter(_pathBuffer[_pathWaypointIndex]);
                Vec2 toWp = wp - _position;
                if (toWp.SqrMagnitude < 0.38f * 0.38f && _pathWaypointIndex < _pathBuffer.Count - 1)
                {
                    _pathWaypointIndex++;
                    wp = _map.GridToWorldCenter(_pathBuffer[_pathWaypointIndex]);
                    toWp = wp - _position;
                }

                desiredDir = toWp.SqrMagnitude > 1e-4f ? toWp.Normalized : toPlayer.Normalized;
            }
            else
            {
                desiredDir = toPlayer.Normalized;
            }

            Vec2 separation = _game.ComputeEnemySeparation(this);
            Vec2 steer = (desiredDir + (separation * 0.90f)).Normalized;
            float speed = _moveSpeed * (_slowTimer > 0f ? 0.58f : 1f);

            _position = _map.ResolveMovementCollision(_position + (steer * (speed * dt)), _radius);
            _game.NotifyEnemyMoved(this);

            if (steer.SqrMagnitude > 0.01f)
            {
                _moveAngleDeg = Mathf.Atan2(steer.Y, steer.X) * Mathf.Rad2Deg;
            }
        }

        private void TickRangedKite(float dt)
        {
            PlayerController player = _game.Player;
            if (player == null || !player.IsAlive) return;

            Vec2 toPlayer = player.Position - _position;
            float distSq = toPlayer.SqrMagnitude;
            if (distSq > 9.4f * 9.4f || !_map.HasDirectLineOfSight(_position, player.Position, 0.2f))
            {
                _fsm.TransitionTo(EnemyStateId.Chase);
                return;
            }

            Vec2 dirToPlayer = toPlayer.Normalized;
            _moveAngleDeg = Mathf.Atan2(dirToPlayer.Y, dirToPlayer.X) * Mathf.Rad2Deg;

            // Gently strafe or back away if player rushes closer than 4.2u
            Vec2 strafe = new Vec2(-dirToPlayer.Y, dirToPlayer.X) * ((_spatialId % 2 == 0) ? 0.55f : -0.55f);
            Vec2 desired = distSq < 4.2f * 4.2f ? (-dirToPlayer + (strafe * 0.6f)).Normalized : strafe.Normalized;
            Vec2 separation = _game.ComputeEnemySeparation(this);
            Vec2 steer = (desired + (separation * 0.8f)).Normalized;
            float speed = _moveSpeed * 0.68f * (_slowTimer > 0f ? 0.58f : 1f);

            _position = _map.ResolveMovementCollision(_position + (steer * (speed * dt)), _radius);
            _game.NotifyEnemyMoved(this);

            _rangedCooldown -= dt * (_slowTimer > 0f ? 0.65f : 1f);
            if (_rangedCooldown <= 0f)
            {
                _rangedCooldown = 2.15f;
                _game.SpawnDryadOrb(_position + (dirToPlayer * 0.6f), dirToPlayer, speed: 7.4f, damage: _contactDamage);
            }
        }

        private void TickAttack(float dt)
        {
            PlayerController player = _game.Player;
            if (player == null || !player.IsAlive) return;

            float contactRange = _radius + player.Radius + 0.25f;
            if (Vec2.DistanceSquared(_position, player.Position) > contactRange * contactRange)
            {
                _fsm.TransitionTo(EnemyStateId.Chase);
                return;
            }

            _attackTimer -= dt;
            if (_attackTimer <= 0f)
            {
                _attackTimer = AttackCooldown;
                player.TakeDamage(_contactDamage);
            }
        }

        private void TickStaggered(float dt)
        {
            _staggerTimer -= dt;
            _position = _map.ResolveMovementCollision(_position + (_knockbackVelocity * dt), _radius);
            _knockbackVelocity = _knockbackVelocity * Mathf.Max(0f, 1f - (10f * dt));
            _game.NotifyEnemyMoved(this);

            if (_staggerTimer <= 0f)
            {
                _fsm.TransitionTo(EnemyStateId.Chase);
            }
        }

        private void EnterBossTelegraph()
        {
            _bossTelegraphTimer = _isBearDadBoss ? 0.72f : 0.58f;
            _game.SpawnExplosion(_position, 1.75f);
        }

        private void TickBossTelegraph(float dt)
        {
            _bossTelegraphTimer -= dt;
            float pulse = Mathf.PingPong(Time.time * 14f, 1f);
            Color c = Color.Lerp(_baseTint, new Color(1f, 0.30f, 0.38f, 1f), pulse);
            _bodyRenderer.color = c;
            if (!_isChimera) _turretRenderer.color = c;

            if (_bossTelegraphTimer <= 0f)
            {
                _bodyRenderer.color = GetStatusTint();
                if (!_isChimera) _turretRenderer.color = GetStatusTint();

                if (_isBearDadBoss)
                {
                    _game.SpawnBossRadialVolley(_position, count: 14, speed: 7.2f, damage: _contactDamage * 0.78f);
                    _game.SpawnBossMinions(_position, "slime", 3);
                }
                else
                {
                    _game.SpawnBossRadialVolley(_position, count: 10, speed: 8.6f, damage: _contactDamage * 0.75f);
                }

                _fsm.TransitionTo(EnemyStateId.Chase);
            }
        }

        private void RefreshVisuals()
        {
            if (_atlas == null) return;

            if (_isChimera)
            {
                Sprite frame = _atlas.SampleChimera(_chimeraKind, _animTime);
                if (frame != null) _bodyRenderer.sprite = frame;
                _bodyTransform.rotation = Quaternion.identity;

                PlayerController player = _game.Player;
                if (player != null)
                {
                    float dx = player.Position.X - _position.X;
                    if (Mathf.Abs(dx) > 0.1f) _bodyRenderer.flipX = dx < 0f;
                }
                return;
            }

            Sprite bodySprite = _atlas.SampleTankBody(_tankKind, _moveAngleDeg, _animTime, true, out float residualDeg);
            if (bodySprite != null) _bodyRenderer.sprite = bodySprite;
            _bodyTransform.rotation = Quaternion.Euler(0f, 0f, residualDeg);

            Sprite turretSprite = _atlas.SampleTankTurret(_tankKind, 0f);
            if (turretSprite != null) _turretRenderer.sprite = turretSprite;

            PlayerController p = _game.Player;
            if (p != null)
            {
                Vec2 toPlayer = p.Position - _position;
                float aimDeg = Mathf.Atan2(toPlayer.Y, toPlayer.X) * Mathf.Rad2Deg;
                _turretTransform.rotation = Quaternion.Euler(0f, 0f, aimDeg - 90f);
            }
        }

        private void UpdateHpBar()
        {
            if (_hpBarRoot == null || _hpFillRenderer == null) return;
            _hpBarRoot.gameObject.SetActive(true);
            float ratio = Mathf.Clamp01(_currentHp / _maxHp);
            _hpFillRenderer.transform.localScale = new Vector3(0.90f * ratio, 0.09f, 1f);
            _hpFillRenderer.transform.localPosition = new Vector3(-0.45f * (1f - ratio), 0f, 0f);
            _hpBarRoot.rotation = Quaternion.identity;
        }
    }
}
