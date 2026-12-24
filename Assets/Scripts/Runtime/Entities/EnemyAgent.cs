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
        Staggered,
        BossTelegraph
    }

    /// <summary>
    /// Pooled AI enemy tank with 8-direction Bang Bang chassis, independent player-tracking turret,
    /// FiniteStateMachine (including Boss telegraph + radial volley), staggered A* pathfinding,
    /// and zero-GC SpatialHashGrid crowd separation.
    /// </summary>
    public sealed class EnemyAgent : MonoBehaviour, ISpatialEntity
    {
        private const float RepathInterval = 0.50f;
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
        private TankVisualKind _tankKind = TankVisualKind.FlyingWing;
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
        private float _hitFlashTimer;
        private float _bossSkillCooldown;
        private float _bossTelegraphTimer;
        private bool _isBoss;
        private int _pathWaypointIndex;
        private readonly List<GridCoord> _pathBuffer = new List<GridCoord>(32);

        public int SpatialId => _spatialId;
        public Vec2 Position => _position;
        public float CollisionRadius => _radius;
        public bool IsAlive => _currentHp > 0f && gameObject.activeSelf;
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

            // Red enemy team indicator ring under chassis
            var ringGo = new GameObject("EnemyRing");
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localScale = new Vector3(1.32f, 1.32f, 1f);
            _teamRingRenderer = ringGo.AddComponent<SpriteRenderer>();
            _teamRingRenderer.sprite = procedural.RingPulseSprite;
            _teamRingRenderer.color = new Color(1.0f, 0.24f, 0.28f, 0.55f);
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

            // Compact world-space HP bar (hidden while full HP)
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
            _radius = Mathf.Max(0.48f, archetype.Radius * 1.15f);
            _maxHp = archetype.MaxHp * hpMultiplier;
            _currentHp = _maxHp;
            _moveSpeed = archetype.MoveSpeed * speedMultiplier;
            _contactDamage = archetype.ContactDamage;
            _armor = archetype.Armor;
            _xpReward = archetype.XpReward;
            _scoreReward = archetype.ScoreReward;

            _isBoss = archetype.Shape == EnemyShapeKind.OctagonBoss || archetype.Radius >= 0.85f;

            // Map enemy archetypes to distinct authentic Bang Bang tank models
            switch (archetype.Shape)
            {
                case EnemyShapeKind.TriangleSwarmer:
                    _tankKind = TankVisualKind.FlyingWing;
                    _baseTint = new Color(1.0f, 0.90f, 0.90f, 1f);
                    break;
                case EnemyShapeKind.DiamondStalker:
                    _tankKind = TankVisualKind.Po;
                    _baseTint = Color.white;
                    break;
                case EnemyShapeKind.HexagonBrute:
                    _tankKind = TankVisualKind.Steel;
                    // Distinct cobalt-titanium tint ("War Machine") so player's red Steel tank always stands out
                    _baseTint = new Color(0.54f, 0.74f, 1.0f, 1f);
                    break;
                default: // Dreadnought Boss
                    _tankKind = TankVisualKind.Steel;
                    _baseTint = new Color(1.0f, 0.56f, 0.62f, 1f);
                    break;
            }

            float visualScale = _isBoss ? 1.65f : (archetype.Shape == EnemyShapeKind.HexagonBrute ? 1.16f : 0.94f);
            _bodyTransform.localScale = new Vector3(visualScale, visualScale, 1f);
            _turretTransform.localScale = new Vector3(visualScale, visualScale, 1f);
            _teamRingRenderer.transform.localScale = new Vector3(visualScale * 1.32f, visualScale * 1.32f, 1f);
            _teamRingRenderer.color = _isBoss
                ? new Color(1.0f, 0.16f, 0.56f, 0.78f)
                : new Color(1.0f, 0.24f, 0.28f, 0.50f);
            _hpBarRoot.localPosition = new Vector3(0f, visualScale * 0.76f, 0f);

            transform.position = new Vector3(_position.X, _position.Y, 0f);

            _knockbackVelocity = Vec2.Zero;
            _hitFlashTimer = 0f;
            _staggerTimer = 0f;
            _attackTimer = 0f;
            _animTime = (_spatialId % 12) * 0.1f;
            _bossSkillCooldown = 3.0f;
            _bossTelegraphTimer = 0f;
            _repathTimer = (_spatialId % 15) * 0.032f;
            _pathBuffer.Clear();
            _pathWaypointIndex = 0;

            _hpBarRoot.gameObject.SetActive(_isBoss);
            if (_isBoss) UpdateHpBar();
            _bodyRenderer.color = _baseTint;
            _turretRenderer.color = _baseTint;

            RefreshTankSprites();
            _fsm.SetInitialState(EnemyStateId.Chase);
        }

        public void TickAgent(float dt)
        {
            if (!IsAlive) return;

            _animTime += dt;
            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer -= dt;
                Color c = _hitFlashTimer > 0f ? new Color(1f, 0.95f, 0.55f, 1f) : _baseTint;
                _bodyRenderer.color = c;
                _turretRenderer.color = c;
            }

            _fsm.Tick(dt);
            transform.position = new Vector3(_position.X, _position.Y, 0f);
            RefreshTankSprites();
        }

        public void ApplyHit(float rawDamage, float critChance, float critMultiplier, Vec2 knockDir)
        {
            if (!IsAlive) return;

            float roll = Random.value;
            DamageResult dmg = DamageCalculator.Compute(rawDamage, _armor, critChance, critMultiplier, roll);
            _currentHp -= dmg.FinalDamage;
            _hitFlashTimer = 0.08f;
            Color flash = dmg.IsCritical ? new Color(1f, 0.92f, 0.25f, 1f) : new Color(1f, 0.78f, 0.78f, 1f);
            _bodyRenderer.color = flash;
            _turretRenderer.color = flash;

            _game.NotifyDamageDealt(_position, dmg.FinalDamage, dmg.IsCritical);

            if (_currentHp <= 0f)
            {
                if (_isBoss) _game.SpawnBigExplosion(_position, 1.85f);
                else _game.SpawnExplosion(_position, 1.05f);

                _game.SpawnDeathSparks(_position, _isBoss ? new Color(1f, 0.55f, 0.18f, 1f) : new Color(1f, 0.65f, 0.25f, 1f), _isBoss ? 14 : 5);
                _game.NotifyEnemyKilled(this, _position, _xpReward, _scoreReward, _isBoss);
                return;
            }

            UpdateHpBar();

            if (!_isBoss)
            {
                _knockbackVelocity = knockDir * 4.0f;
                _staggerTimer = 0.08f;
                _fsm.TransitionTo(EnemyStateId.Staggered);
            }
        }

        private void TickChase(float dt)
        {
            PlayerController player = _game.Player;
            if (player == null || !player.IsAlive) return;

            Vec2 toPlayer = player.Position - _position;
            float contactRange = _radius + player.Radius + 0.15f;
            if (toPlayer.SqrMagnitude <= contactRange * contactRange)
            {
                _fsm.TransitionTo(EnemyStateId.Attack);
                return;
            }

            if (_isBoss)
            {
                _bossSkillCooldown -= dt;
                if (_bossSkillCooldown <= 0f && toPlayer.SqrMagnitude <= 144f)
                {
                    _bossSkillCooldown = 4.0f;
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

            _position = _map.ResolveMovementCollision(_position + (steer * (_moveSpeed * dt)), _radius);
            _game.NotifyEnemyMoved(this);

            if (steer.SqrMagnitude > 0.01f)
            {
                _moveAngleDeg = Mathf.Atan2(steer.Y, steer.X) * Mathf.Rad2Deg;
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
            _bossTelegraphTimer = 0.65f;
            _game.SpawnExplosion(_position, 1.6f);
        }

        private void TickBossTelegraph(float dt)
        {
            _bossTelegraphTimer -= dt;
            float pulse = Mathf.PingPong(Time.time * 12f, 1f);
            Color c = Color.Lerp(_baseTint, new Color(1f, 0.35f, 0.35f, 1f), pulse);
            _bodyRenderer.color = c;
            _turretRenderer.color = c;

            if (_bossTelegraphTimer <= 0f)
            {
                _bodyRenderer.color = _baseTint;
                _turretRenderer.color = _baseTint;
                _game.SpawnBossRadialVolley(_position, count: 10, speed: 7.4f, damage: _contactDamage * 0.75f);
                _fsm.TransitionTo(EnemyStateId.Chase);
            }
        }

        private void RefreshTankSprites()
        {
            if (_atlas == null) return;
            Sprite bodySprite = _atlas.SampleTankBody(_tankKind, _moveAngleDeg, _animTime, true, out float residualDeg);
            if (bodySprite != null) _bodyRenderer.sprite = bodySprite;
            _bodyTransform.rotation = Quaternion.Euler(0f, 0f, residualDeg);

            Sprite turretSprite = _atlas.SampleTankTurret(_tankKind, 0f);
            if (turretSprite != null) _turretRenderer.sprite = turretSprite;

            PlayerController player = _game.Player;
            if (player != null)
            {
                Vec2 toPlayer = player.Position - _position;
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
