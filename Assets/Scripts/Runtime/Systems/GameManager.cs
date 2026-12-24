using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using VanguardArena.Core.Combat;
using VanguardArena.Core.Math;
using VanguardArena.Core.Pooling;
using VanguardArena.Core.Spatial;
using VanguardArena.Core.Waves;
using VanguardArena.Runtime.Audio;
using VanguardArena.Runtime.Data;
using VanguardArena.Runtime.Entities;
using VanguardArena.Runtime.Events;
using VanguardArena.Runtime.Rendering;

namespace VanguardArena.Runtime.Systems
{
    /// <summary>
    /// Central simulation orchestrator pairing authentic Bang Bang 8-direction tanks, maps, audio, and explosions
    /// with zero-GC ObjectPool<T>, SpatialHashGrid<T>, AStarPathfinder, and live engineering telemetry toggles.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        [Header("Data-Driven Configs")]
        [SerializeField] private ArenaBalanceSO _balanceConfig;
        [SerializeField] private WaveConfigSO _waveConfig;

        [Header("Runtime Engineering Toggles")]
        [SerializeField] private bool _poolingEnabled = true;
        [SerializeField] private bool _spatialGridEnabled = true;
        [SerializeField] private bool _debugOverlayEnabled = false;

        private readonly GameEventBus _eventBus = new GameEventBus();
        private readonly ProceduralSpriteLibrary _sprites = new ProceduralSpriteLibrary();
        private readonly BangBangAtlasLibrary _atlas = new BangBangAtlasLibrary();

        private ArenaGridMap _arenaMap;
        private PlayerController _player;
        private ProceduralAudioLibrary _audio;
        private Camera _mainCamera;

        private Dictionary<string, EnemyArchetypeData> _archetypeLookup;
        private WaveConfigDocument _activeWaveDoc;
        private WaveDirector _waveDirector;
        private SpatialHashGrid<EnemyAgent> _spatialGrid;

        private ObjectPool<EnemyAgent> _enemyPool;
        private ObjectPool<ProjectileEntity> _projectilePool;
        private ObjectPool<EnemyProjectileEntity> _enemyProjectilePool;
        private ObjectPool<XpGemEntity> _xpGemPool;
        private ObjectPool<HitPulseEffect> _explosionPool;
        private ObjectPool<SparkParticleEntity> _sparkPool;
        private ObjectPool<DashGhostEffect> _dashGhostPool;

        private Transform _enemiesRoot;
        private Transform _projectilesRoot;
        private Transform _pickupsRoot;
        private Transform _vfxRoot;

        private readonly List<EnemyAgent> _activeEnemies = new List<EnemyAgent>(512);
        private readonly List<ProjectileEntity> _activeProjectiles = new List<ProjectileEntity>(256);
        private readonly List<EnemyProjectileEntity> _activeEnemyProjectiles = new List<EnemyProjectileEntity>(128);
        private readonly List<XpGemEntity> _activeXpGems = new List<XpGemEntity>(256);
        private readonly List<HitPulseEffect> _activeExplosions = new List<HitPulseEffect>(128);
        private readonly List<SparkParticleEntity> _activeSparks = new List<SparkParticleEntity>(256);
        private readonly List<DashGhostEffect> _activeDashGhosts = new List<DashGhostEffect>(32);

        private readonly List<SpawnInstruction> _spawnBuffer = new List<SpawnInstruction>(32);
        private readonly List<EnemyAgent> _queryScratch = new List<EnemyAgent>(64);
        private readonly List<EnemyAgent> _separationScratch = new List<EnemyAgent>(32);
        private readonly List<List<GridCoord>> _debugPathsBuffer = new List<List<GridCoord>>(16);

        private readonly UpgradeChoiceInfo[] _currentUpgradeChoices = new UpgradeChoiceInfo[3];
        private static readonly UpgradeChoiceInfo[] AllUpgradeDefs =
        {
            new UpgradeChoiceInfo(UpgradeType.RapidFire, "Autoloader Mk.II", "+18% cannon fire rate"),
            new UpgradeChoiceInfo(UpgradeType.MultiShot, "Twin-Barrel Mod", "+1 shell per volley"),
            new UpgradeChoiceInfo(UpgradeType.PiercingRounds, "AP Tungsten Core", "+1 pierce, +12% damage"),
            new UpgradeChoiceInfo(UpgradeType.HighVelocity, "Turbo Drive", "+0.9 speed, +0.6 magnet range"),
            new UpgradeChoiceInfo(UpgradeType.VanguardArmor, "Reactive Plating", "+18 armor, +25 HP, repair 35"),
            new UpgradeChoiceInfo(UpgradeType.OverchargeCrit, "Arc Overcharge", "+12% crit chance, +30% crit dmg")
        };

        private GamePhase _phase = GamePhase.Title;
        private int _nextSpatialEntityId = 1;
        private int _kills;
        private int _score;
        private float _hudEmitTimer;
        private float _telemetryEmitTimer;

        private float _cameraTrauma;
        private Vector3 _cameraAnchorPos = new Vector3(0f, 0f, -10f);

        private float _fpsSmoothed = 60f;
        private float _frameMsSmoothed = 16.6f;
        private int _frameQueryChecksAccum;
        private int _frameQueryCountAccum;
        private int _lastAvgQueryChecks;
        private int _repathsThisFrame;
        private const int MaxRepathsPerFrame = 6;
        private long _lastManagedBytes;
        private float _gcAllocKbSmoothed;
        private ProfilerRecorder _gcAllocRecorder;
        private bool _hasProfilerRecorder;

        public bool TryConsumeRepathBudget()
        {
            if (_repathsThisFrame >= MaxRepathsPerFrame) return false;
            _repathsThisFrame++;
            return true;
        }

        public GameEventBus EventBus => _eventBus;
        public PlayerController Player => _player;
        public BangBangAtlasLibrary Atlas => _atlas;
        public ArenaGridMap ArenaMap => _arenaMap;
        public GamePhase CurrentPhase => _phase;
        public bool PoolingEnabled => _poolingEnabled;
        public bool SpatialGridEnabled => _spatialGridEnabled;
        public bool DebugOverlayEnabled => _debugOverlayEnabled;
        public bool IsAudioMuted => _audio != null && _audio.IsMuted;

        private void Awake()
        {
            Application.targetFrameRate = 120;
            _atlas.LoadAll();
            LoadConfigsOrDefaults();
            SetupCamera();
            SetupWorldAndPools();
            SetupProfiler();
            _lastManagedBytes = GC.GetTotalMemory(false);
        }

        private void Start()
        {
            SetPhase(GamePhase.Title);
            EmitHudSnapshot();
            EmitTelemetrySnapshot();
        }

        private void OnDestroy()
        {
            if (_hasProfilerRecorder)
            {
                _gcAllocRecorder.Dispose();
                _hasProfilerRecorder = false;
            }
        }

        private void Update()
        {
            HandleGlobalHotkeys();
            SampleFrameTelemetry(Time.unscaledDeltaTime);

            if (_phase == GamePhase.Playing)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                TickSimulation(dt);
                UpdateCameraFollow(dt);
            }

            _hudEmitTimer += Time.unscaledDeltaTime;
            if (_hudEmitTimer >= 0.08f)
            {
                _hudEmitTimer = 0f;
                EmitHudSnapshot();
            }

            _telemetryEmitTimer += Time.unscaledDeltaTime;
            if (_telemetryEmitTimer >= 0.25f)
            {
                _telemetryEmitTimer = 0f;
                EmitTelemetrySnapshot();
            }
        }

        public void SelectPlayerTank(TankVisualKind kind)
        {
            _player?.SelectTank(kind);
        }

        public void SelectBattlefieldMap(int mapIndex)
        {
            _arenaMap?.LoadBattlefieldMap(mapIndex);
        }

        public void StartRun()
        {
            ClearActiveEntities();
            _arenaMap.ResetCratesForNewRun();
            _player.ResetForNewRun();
            _waveDirector.Reset();
            _kills = 0;
            _score = 0;
            _enemyPool.ResetTelemetry();
            _projectilePool.ResetTelemetry();
            _enemyProjectilePool.ResetTelemetry();
            _xpGemPool.ResetTelemetry();
            _explosionPool.ResetTelemetry();
            _sparkPool.ResetTelemetry();
            _dashGhostPool.ResetTelemetry();
            _cameraTrauma = 0f;
            _cameraAnchorPos = new Vector3(0f, 0f, -10f);
            _audio?.EnsureBgmPlaying();

            SetPhase(GamePhase.Playing);
            EmitHudSnapshot();
            EmitTelemetrySnapshot();
        }

        public void RestartRun() => StartRun();

        public void ReturnToHangar()
        {
            ClearActiveEntities();
            _player.ResetForNewRun();
            SetPhase(GamePhase.Title);
        }

        public void TogglePause()
        {
            if (_phase == GamePhase.Playing) SetPhase(GamePhase.Paused);
            else if (_phase == GamePhase.Paused) SetPhase(GamePhase.Playing);
        }

        public void TogglePooling()
        {
            _poolingEnabled = !_poolingEnabled;
            EmitTelemetrySnapshot();
        }

        public void ToggleSpatialGrid()
        {
            _spatialGridEnabled = !_spatialGridEnabled;
            EmitTelemetrySnapshot();
        }

        public void ToggleDebugOverlay()
        {
            _debugOverlayEnabled = !_debugOverlayEnabled;
            _arenaMap.SetDebugVisible(_debugOverlayEnabled);
            EmitTelemetrySnapshot();
        }

        public void ToggleAudioMute()
        {
            _audio?.ToggleMute();
            EmitTelemetrySnapshot();
        }

        public void ForceTelemetryRefresh() => EmitTelemetrySnapshot();

        public void SpawnStressBatch(int count)
        {
            if (_phase != GamePhase.Playing) StartRun();

            int clamped = Mathf.Clamp(count, 1, 250);
            for (int i = 0; i < clamped; i++)
            {
                string id = (i % 7 == 0) ? "brute" : ((i % 3 == 0) ? "stalker" : "swarmer");
                SpawnEnemy(id, 1f, 1f);
            }

            EmitTelemetrySnapshot();
        }

        public void SelectUpgrade(int optionIndex)
        {
            if (_phase != GamePhase.LevelUpDraft) return;
            int idx = Mathf.Clamp(optionIndex, 0, _currentUpgradeChoices.Length - 1);
            _player.ApplyUpgrade(_currentUpgradeChoices[idx].Type);
            SetPhase(GamePhase.Playing);
            EmitHudSnapshot();
        }

        public void TriggerLevelUpDraft()
        {
            int[] indices = { 0, 1, 2, 3, 4, 5 };
            for (int i = 0; i < 3; i++)
            {
                int swap = UnityEngine.Random.Range(i, indices.Length);
                int tmp = indices[i];
                indices[i] = indices[swap];
                indices[swap] = tmp;
                _currentUpgradeChoices[i] = AllUpgradeDefs[indices[i]];
            }

            SetPhase(GamePhase.LevelUpDraft);
            _eventBus.PublishLevelUpChoices(_currentUpgradeChoices);
        }

        public void NotifyPlayerDied()
        {
            SetPhase(GamePhase.GameOver);
            EmitHudSnapshot();
        }

        public void PlaySfx(SfxKind kind, float pitchJitter = 0.06f, float minInterval = 0.035f)
        {
            _audio?.Play(kind, pitchJitter, minInterval);
        }

        public void AddCameraTrauma(float amount)
        {
            _cameraTrauma = Mathf.Clamp01(_cameraTrauma + amount);
        }

        public void NotifyDamageDealt(Vec2 pos, float damage, bool isCrit)
        {
            PlaySfx(isCrit ? SfxKind.Crit : SfxKind.Hit, 0.08f, 0.04f);
            if (isCrit) AddCameraTrauma(0.14f);
            var evt = new DamagePopupEvent(pos, damage, isCrit);
            _eventBus.PublishDamageDealt(in evt);
        }

        public EnemyAgent FindNearestEnemy(Vec2 origin, float maxRadius)
        {
            _frameQueryCountAccum++;
            if (_spatialGridEnabled)
            {
                EnemyAgent nearest = _spatialGrid.FindNearest(origin, maxRadius);
                _frameQueryChecksAccum += _spatialGrid.LastQueryCandidatesChecked;
                return nearest;
            }

            EnemyAgent best = null;
            float bestDistSq = maxRadius * maxRadius;
            int count = _activeEnemies.Count;
            _frameQueryChecksAccum += count;
            for (int i = 0; i < count; i++)
            {
                EnemyAgent candidate = _activeEnemies[i];
                if (!candidate.IsAlive) continue;
                float dSq = Vec2.DistanceSquared(origin, candidate.Position);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = candidate;
                }
            }

            return best;
        }

        public int QueryEnemiesInRadius(Vec2 center, float radius, List<EnemyAgent> results)
        {
            _frameQueryCountAccum++;
            if (_spatialGridEnabled)
            {
                int found = _spatialGrid.QueryRadius(center, radius, results, includeEntityRadius: true);
                _frameQueryChecksAccum += _spatialGrid.LastQueryCandidatesChecked;
                return found;
            }

            results.Clear();
            int count = _activeEnemies.Count;
            _frameQueryChecksAccum += count;
            for (int i = 0; i < count; i++)
            {
                EnemyAgent e = _activeEnemies[i];
                if (!e.IsAlive) continue;
                float r = radius + e.CollisionRadius;
                if (Vec2.DistanceSquared(center, e.Position) <= r * r)
                {
                    results.Add(e);
                }
            }

            return results.Count;
        }

        public Vec2 ComputeEnemySeparation(EnemyAgent self)
        {
            float queryR = self.CollisionRadius * 1.45f;
            int neighbors = QueryEnemiesInRadius(self.Position, queryR, _separationScratch);
            if (neighbors <= 1) return Vec2.Zero;

            float pushX = 0f;
            float pushY = 0f;
            for (int i = 0; i < neighbors; i++)
            {
                EnemyAgent other = _separationScratch[i];
                if (ReferenceEquals(other, self)) continue;
                float dx = self.Position.X - other.Position.X;
                float dy = self.Position.Y - other.Position.Y;
                float distSq = (dx * dx) + (dy * dy);
                if (distSq > 1e-5f && distSq < 2.1f)
                {
                    float inv = 1f / Mathf.Sqrt(distSq);
                    pushX += dx * inv;
                    pushY += dy * inv;
                }
            }

            return new Vec2(pushX, pushY);
        }

        public void NotifyEnemyMoved(EnemyAgent enemy) => _spatialGrid.UpdatePosition(enemy);

        public void NotifyEnemyKilled(EnemyAgent enemy, Vec2 pos, int xpReward, int scoreReward, bool isBoss = false)
        {
            _kills++;
            _score += scoreReward;
            _spatialGrid.Remove(enemy);
            SpawnXpGem(pos, xpReward);
            if (isBoss) SpawnMedkitDrop(pos + new Vec2(0.55f, 0f));

            int idx = _activeEnemies.IndexOf(enemy);
            if (idx >= 0)
            {
                int last = _activeEnemies.Count - 1;
                _activeEnemies[idx] = _activeEnemies[last];
                _activeEnemies.RemoveAt(last);
            }

            ReleaseEnemy(enemy);
        }

        public void SpawnProjectile(
            Vec2 startPos, Vec2 dir, float speed, float damage,
            int pierceCount, float critChance, float critMultiplier, BulletVisualKind bulletKind)
        {
            ProjectileEntity proj = _poolingEnabled ? _projectilePool.Get() : CreateProjectileInstance();
            proj.gameObject.SetActive(true);
            proj.Spawn(startPos, dir, speed, damage, pierceCount, critChance, critMultiplier, bulletKind);
            _activeProjectiles.Add(proj);
        }

        public void SpawnExplosion(Vec2 position, float scale = 1.0f)
        {
            HitPulseEffect fx = _poolingEnabled ? _explosionPool.Get() : CreateExplosionInstance();
            fx.gameObject.SetActive(true);
            fx.SpawnAnimation(position, _atlas.ExplosionFrames, scale, 0.34f);
            _activeExplosions.Add(fx);
        }

        public void SpawnBigExplosion(Vec2 position, float scale = 1.35f)
        {
            HitPulseEffect fx = _poolingEnabled ? _explosionPool.Get() : CreateExplosionInstance();
            fx.gameObject.SetActive(true);
            fx.SpawnAnimation(position, _atlas.BigExplosionFrames, scale, 0.52f);
            _activeExplosions.Add(fx);
        }

        public void SpawnDashGhost(Vec2 pos, Sprite tankSprite, Quaternion rotation)
        {
            DashGhostEffect ghost = _poolingEnabled ? _dashGhostPool.Get() : CreateDashGhostInstance();
            ghost.gameObject.SetActive(true);
            ghost.Spawn(pos, tankSprite, rotation);
            _activeDashGhosts.Add(ghost);
        }

        public void SpawnDeathSparks(Vec2 pos, Color color, int count)
        {
            PlaySfx(count > 8 ? SfxKind.BossVolley : SfxKind.Kill, 0.10f, 0.05f);
            AddCameraTrauma(count > 8 ? 0.45f : 0.12f);
            for (int i = 0; i < count; i++)
            {
                float angle = (i * (Mathf.PI * 2f) / count) + UnityEngine.Random.Range(-0.35f, 0.35f);
                float speed = UnityEngine.Random.Range(3.2f, 7.6f);
                var vel = new Vec2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed);
                SparkParticleEntity spark = _poolingEnabled ? _sparkPool.Get() : CreateSparkInstance();
                spark.gameObject.SetActive(true);
                spark.Spawn(pos, vel, color, UnityEngine.Random.Range(0.22f, 0.36f), UnityEngine.Random.Range(0.24f, 0.40f));
                _activeSparks.Add(spark);
            }
        }

        public void SpawnBossRadialVolley(Vec2 origin, int count, float speed, float damage)
        {
            PlaySfx(SfxKind.BossVolley, 0.04f, 0.1f);
            AddCameraTrauma(0.30f);
            float step = (Mathf.PI * 2f) / Mathf.Max(1, count);
            float offset = UnityEngine.Random.Range(0f, step);
            for (int i = 0; i < count; i++)
            {
                float a = offset + (i * step);
                var dir = new Vec2(Mathf.Cos(a), Mathf.Sin(a));
                EnemyProjectileEntity orb = _poolingEnabled ? _enemyProjectilePool.Get() : CreateEnemyProjectileInstance();
                orb.gameObject.SetActive(true);
                orb.Spawn(origin + (dir * 0.95f), dir, speed, damage);
                _activeEnemyProjectiles.Add(orb);
            }
        }

        public void SpawnMedkitDrop(Vec2 position)
        {
            XpGemEntity pickup = _poolingEnabled ? _xpGemPool.Get() : CreateXpGemInstance();
            pickup.gameObject.SetActive(true);
            pickup.Spawn(position, 0, isMedkit: true);
            _activeXpGems.Add(pickup);
        }

        private void SpawnXpGem(Vec2 position, int xpValue)
        {
            XpGemEntity gem = _poolingEnabled ? _xpGemPool.Get() : CreateXpGemInstance();
            gem.gameObject.SetActive(true);
            gem.Spawn(position, xpValue, isMedkit: false);
            _activeXpGems.Add(gem);
        }

        private void SpawnEnemy(string archetypeId, float hpMult, float speedMult)
        {
            if (!_archetypeLookup.TryGetValue(archetypeId ?? "swarmer", out EnemyArchetypeData archetype))
            {
                archetype = _activeWaveDoc.Archetypes[0];
            }

            Vec2 spawnPos = _arenaMap.SamplePerimeterSpawnPoint(archetype.Radius);
            EnemyAgent enemy = _poolingEnabled ? _enemyPool.Get() : CreateEnemyInstance();
            enemy.gameObject.SetActive(true);
            enemy.Spawn(archetype, spawnPos, hpMult, speedMult);

            _activeEnemies.Add(enemy);
            _spatialGrid.Insert(enemy);
        }

        private void TickSimulation(float dt)
        {
            _repathsThisFrame = 0;
            _arenaMap.TickCrates(dt);
            _player.TickPlaying(dt);

            _waveDirector.Tick(dt, _spawnBuffer);
            for (int i = 0; i < _spawnBuffer.Count; i++)
            {
                SpawnInstruction inst = _spawnBuffer[i];
                SpawnEnemy(inst.ArchetypeId, inst.HpMultiplier, inst.SpeedMultiplier);
            }

            for (int i = _activeEnemies.Count - 1; i >= 0; i--)
            {
                _activeEnemies[i].TickAgent(dt);
            }

            for (int i = _activeProjectiles.Count - 1; i >= 0; i--)
            {
                ProjectileEntity proj = _activeProjectiles[i];
                if (!proj.TickProjectile(dt, _queryScratch))
                {
                    int last = _activeProjectiles.Count - 1;
                    _activeProjectiles[i] = _activeProjectiles[last];
                    _activeProjectiles.RemoveAt(last);
                    ReleaseProjectile(proj);
                }
            }

            for (int i = _activeXpGems.Count - 1; i >= 0; i--)
            {
                XpGemEntity gem = _activeXpGems[i];
                if (!gem.TickGem(dt, _player))
                {
                    int last = _activeXpGems.Count - 1;
                    _activeXpGems[i] = _activeXpGems[last];
                    _activeXpGems.RemoveAt(last);
                    ReleaseXpGem(gem);
                }
            }

            for (int i = _activeExplosions.Count - 1; i >= 0; i--)
            {
                HitPulseEffect fx = _activeExplosions[i];
                if (!fx.TickEffect(dt))
                {
                    int last = _activeExplosions.Count - 1;
                    _activeExplosions[i] = _activeExplosions[last];
                    _activeExplosions.RemoveAt(last);
                    ReleaseExplosion(fx);
                }
            }

            for (int i = _activeEnemyProjectiles.Count - 1; i >= 0; i--)
            {
                EnemyProjectileEntity orb = _activeEnemyProjectiles[i];
                if (!orb.TickProjectile(dt, _player))
                {
                    int last = _activeEnemyProjectiles.Count - 1;
                    _activeEnemyProjectiles[i] = _activeEnemyProjectiles[last];
                    _activeEnemyProjectiles.RemoveAt(last);
                    ReleaseEnemyProjectile(orb);
                }
            }

            for (int i = _activeSparks.Count - 1; i >= 0; i--)
            {
                SparkParticleEntity spark = _activeSparks[i];
                if (!spark.TickSpark(dt))
                {
                    int last = _activeSparks.Count - 1;
                    _activeSparks[i] = _activeSparks[last];
                    _activeSparks.RemoveAt(last);
                    ReleaseSpark(spark);
                }
            }

            for (int i = _activeDashGhosts.Count - 1; i >= 0; i--)
            {
                DashGhostEffect ghost = _activeDashGhosts[i];
                if (!ghost.TickGhost(dt))
                {
                    int last = _activeDashGhosts.Count - 1;
                    _activeDashGhosts[i] = _activeDashGhosts[last];
                    _activeDashGhosts.RemoveAt(last);
                    ReleaseDashGhost(ghost);
                }
            }

            if (_debugOverlayEnabled)
            {
                _debugPathsBuffer.Clear();
                int sampleCount = Mathf.Min(12, _activeEnemies.Count);
                for (int i = 0; i < sampleCount; i++)
                {
                    _debugPathsBuffer.Add(_activeEnemies[i].ActivePathForDebug);
                }

                _arenaMap.RenderDebugOverlay(_spatialGrid, _debugPathsBuffer);
            }
        }

        private void HandleGlobalHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_phase == GamePhase.Playing || _phase == GamePhase.Paused) TogglePause();
            }
            else if (Input.GetKeyDown(KeyCode.G)) ToggleDebugOverlay();
            else if (Input.GetKeyDown(KeyCode.P)) TogglePooling();
            else if (Input.GetKeyDown(KeyCode.H)) ToggleSpatialGrid();
            else if (Input.GetKeyDown(KeyCode.T)) SpawnStressBatch(100);
            else if (Input.GetKeyDown(KeyCode.M)) ToggleAudioMute();
            else if (Input.GetKeyDown(KeyCode.F)) _player?.ToggleAimMode();
            else if (_phase == GamePhase.LevelUpDraft)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) SelectUpgrade(0);
                else if (Input.GetKeyDown(KeyCode.Alpha2)) SelectUpgrade(1);
                else if (Input.GetKeyDown(KeyCode.Alpha3)) SelectUpgrade(2);
            }
            else if (_phase == GamePhase.Title && Input.GetKeyDown(KeyCode.Return))
            {
                StartRun();
            }
        }

        private void SampleFrameTelemetry(float unscaledDt)
        {
            if (unscaledDt <= 0.0001f) return;

            float instFps = 1f / unscaledDt;
            _fpsSmoothed = Mathf.Lerp(_fpsSmoothed, instFps, 0.12f);
            _frameMsSmoothed = Mathf.Lerp(_frameMsSmoothed, unscaledDt * 1000f, 0.12f);

            float frameGcKb = 0f;
            if (_hasProfilerRecorder && _gcAllocRecorder.Valid && _gcAllocRecorder.LastValue > 0)
            {
                frameGcKb = _gcAllocRecorder.LastValue / 1024f;
            }
            else
            {
                long nowBytes = GC.GetTotalMemory(false);
                long delta = nowBytes - _lastManagedBytes;
                _lastManagedBytes = nowBytes;
                if (delta > 0) frameGcKb = delta / 1024f;
            }

            _gcAllocKbSmoothed = Mathf.Lerp(_gcAllocKbSmoothed, frameGcKb, 0.15f);

            if (_frameQueryCountAccum > 0)
            {
                _lastAvgQueryChecks = Mathf.RoundToInt((float)_frameQueryChecksAccum / _frameQueryCountAccum);
                _frameQueryChecksAccum = 0;
                _frameQueryCountAccum = 0;
            }
        }

        private void LoadConfigsOrDefaults()
        {
            if (_balanceConfig == null) _balanceConfig = Resources.Load<ArenaBalanceSO>("ArenaBalance");
            if (_balanceConfig == null) _balanceConfig = ScriptableObject.CreateInstance<ArenaBalanceSO>();

            if (_waveConfig == null) _waveConfig = Resources.Load<WaveConfigSO>("WaveConfig");
            _activeWaveDoc = _waveConfig != null && _waveConfig.Document != null && _waveConfig.Document.Waves.Count > 0
                ? _waveConfig.Document
                : WaveConfigValidator.CreateDefaultDocument();

            _archetypeLookup = new Dictionary<string, EnemyArchetypeData>(_activeWaveDoc.Archetypes.Count, StringComparer.Ordinal);
            for (int i = 0; i < _activeWaveDoc.Archetypes.Count; i++)
            {
                EnemyArchetypeData a = _activeWaveDoc.Archetypes[i];
                _archetypeLookup[a.Id] = a;
            }

            _waveDirector = new WaveDirector(_activeWaveDoc.Waves);
        }

        private void SetupCamera()
        {
            _mainCamera = Camera.main;
            if (_mainCamera == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _mainCamera = camGo.AddComponent<Camera>();
            }

            _mainCamera.orthographic = true;
            _mainCamera.orthographicSize = 9.4f;
            _mainCamera.clearFlags = CameraClearFlags.SolidColor;
            _mainCamera.backgroundColor = new Color(0.05f, 0.08f, 0.12f, 1f);
            _mainCamera.transform.position = new Vector3(0f, 0f, -10f);
        }

        private void UpdateCameraFollow(float dt)
        {
            if (_mainCamera == null || _player == null) return;

            float camHalfH = _mainCamera.orthographicSize;
            float camHalfW = camHalfH * _mainCamera.aspect;
            float maxCamX = Mathf.Max(0f, _arenaMap.HalfWorldWidth - camHalfW);
            float maxCamY = Mathf.Max(0f, _arenaMap.HalfWorldHeight - camHalfH);
            Vector3 target = new Vector3(
                Mathf.Clamp(_player.Position.X, -maxCamX, maxCamX),
                Mathf.Clamp(_player.Position.Y, -maxCamY, maxCamY),
                -10f);
            _cameraAnchorPos = Vector3.Lerp(_cameraAnchorPos, target, dt * 7.5f);

            Vector3 shakeOffset = Vector3.zero;
            if (_cameraTrauma > 0.001f)
            {
                float mag = _cameraTrauma * _cameraTrauma * 0.42f;
                shakeOffset = new Vector3(
                    UnityEngine.Random.Range(-mag, mag),
                    UnityEngine.Random.Range(-mag, mag),
                    0f);
                _cameraTrauma = Mathf.Max(0f, _cameraTrauma - (dt * 2.4f));
            }

            _mainCamera.transform.position = _cameraAnchorPos + shakeOffset;
        }

        private void SetupWorldAndPools()
        {
            var mapGo = new GameObject("ArenaGridMap");
            _arenaMap = mapGo.AddComponent<ArenaGridMap>();
            _arenaMap.Initialize(_atlas, _sprites);

            _spatialGrid = new SpatialHashGrid<EnemyAgent>(_balanceConfig.SpatialCellSize, 512);

            _enemiesRoot = new GameObject("Pool_Enemies").transform;
            _projectilesRoot = new GameObject("Pool_Projectiles").transform;
            _pickupsRoot = new GameObject("Pool_Pickups").transform;
            _vfxRoot = new GameObject("Pool_Vfx").transform;

            _enemyPool = new ObjectPool<EnemyAgent>(
                CreateEnemyInstance,
                onRelease: e => e.gameObject.SetActive(false),
                onDestroy: e => { if (e != null) Destroy(e.gameObject); },
                initialCapacity: _balanceConfig.EnemyPoolPrewarm,
                maxCapacity: 600);
            _enemyPool.Prewarm(_balanceConfig.EnemyPoolPrewarm);

            _projectilePool = new ObjectPool<ProjectileEntity>(
                CreateProjectileInstance,
                onRelease: p => p.gameObject.SetActive(false),
                onDestroy: p => { if (p != null) Destroy(p.gameObject); },
                initialCapacity: _balanceConfig.ProjectilePoolPrewarm,
                maxCapacity: 500);
            _projectilePool.Prewarm(_balanceConfig.ProjectilePoolPrewarm);

            _xpGemPool = new ObjectPool<XpGemEntity>(
                CreateXpGemInstance,
                onRelease: g => g.gameObject.SetActive(false),
                onDestroy: g => { if (g != null) Destroy(g.gameObject); },
                initialCapacity: _balanceConfig.XpGemPoolPrewarm,
                maxCapacity: 500);
            _xpGemPool.Prewarm(_balanceConfig.XpGemPoolPrewarm);

            _explosionPool = new ObjectPool<HitPulseEffect>(
                CreateExplosionInstance,
                onRelease: h => h.gameObject.SetActive(false),
                onDestroy: h => { if (h != null) Destroy(h.gameObject); },
                initialCapacity: _balanceConfig.HitPulsePoolPrewarm,
                maxCapacity: 300);
            _explosionPool.Prewarm(_balanceConfig.HitPulsePoolPrewarm);

            _enemyProjectilePool = new ObjectPool<EnemyProjectileEntity>(
                CreateEnemyProjectileInstance,
                onRelease: p => p.gameObject.SetActive(false),
                onDestroy: p => { if (p != null) Destroy(p.gameObject); },
                initialCapacity: 60,
                maxCapacity: 240);
            _enemyProjectilePool.Prewarm(48);

            _sparkPool = new ObjectPool<SparkParticleEntity>(
                CreateSparkInstance,
                onRelease: s => s.gameObject.SetActive(false),
                onDestroy: s => { if (s != null) Destroy(s.gameObject); },
                initialCapacity: 128,
                maxCapacity: 400);
            _sparkPool.Prewarm(128);

            _dashGhostPool = new ObjectPool<DashGhostEffect>(
                CreateDashGhostInstance,
                onRelease: g => g.gameObject.SetActive(false),
                onDestroy: g => { if (g != null) Destroy(g.gameObject); },
                initialCapacity: 16,
                maxCapacity: 48);
            _dashGhostPool.Prewarm(12);

            var audioGo = new GameObject("BangBangAudio");
            _audio = audioGo.AddComponent<ProceduralAudioLibrary>();
            _audio.Initialize();

            var playerGo = new GameObject("VanguardTankPlayer");
            _player = playerGo.AddComponent<PlayerController>();
            _player.Initialize(this, _arenaMap, _atlas, _sprites);
        }

        private void SetupProfiler()
        {
#if !UNITY_WEBGL
            try
            {
                _gcAllocRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                _hasProfilerRecorder = _gcAllocRecorder.Valid;
            }
            catch
            {
                _hasProfilerRecorder = false;
            }
#endif
        }

        private EnemyAgent CreateEnemyInstance()
        {
            var go = new GameObject($"EnemyTank_{_nextSpatialEntityId}");
            go.transform.SetParent(_enemiesRoot, false);
            var agent = go.AddComponent<EnemyAgent>();
            agent.InitializeVisuals(this, _arenaMap, _atlas, _sprites, _nextSpatialEntityId++);
            go.SetActive(false);
            return agent;
        }

        private ProjectileEntity CreateProjectileInstance()
        {
            var go = new GameObject("Shell");
            go.transform.SetParent(_projectilesRoot, false);
            var proj = go.AddComponent<ProjectileEntity>();
            proj.InitializeVisuals(this, _arenaMap, _atlas, _sprites);
            go.SetActive(false);
            return proj;
        }

        private XpGemEntity CreateXpGemInstance()
        {
            var go = new GameObject("Pickup");
            go.transform.SetParent(_pickupsRoot, false);
            var gem = go.AddComponent<XpGemEntity>();
            gem.InitializeVisuals(_atlas, _sprites);
            go.SetActive(false);
            return gem;
        }

        private HitPulseEffect CreateExplosionInstance()
        {
            var go = new GameObject("Explosion");
            go.transform.SetParent(_vfxRoot, false);
            var fx = go.AddComponent<HitPulseEffect>();
            fx.InitializeVisuals(_sprites);
            go.SetActive(false);
            return fx;
        }

        private EnemyProjectileEntity CreateEnemyProjectileInstance()
        {
            var go = new GameObject("BossOrb");
            go.transform.SetParent(_projectilesRoot, false);
            var orb = go.AddComponent<EnemyProjectileEntity>();
            orb.InitializeVisuals(_arenaMap, _atlas, _sprites);
            go.SetActive(false);
            return orb;
        }

        private SparkParticleEntity CreateSparkInstance()
        {
            var go = new GameObject("Spark");
            go.transform.SetParent(_vfxRoot, false);
            var spark = go.AddComponent<SparkParticleEntity>();
            spark.InitializeVisuals(_sprites);
            go.SetActive(false);
            return spark;
        }

        private DashGhostEffect CreateDashGhostInstance()
        {
            var go = new GameObject("DashGhost");
            go.transform.SetParent(_vfxRoot, false);
            var ghost = go.AddComponent<DashGhostEffect>();
            ghost.InitializeVisuals(_sprites);
            go.SetActive(false);
            return ghost;
        }

        private void ReleaseEnemy(EnemyAgent e) { if (_poolingEnabled) _enemyPool.Release(e); else Destroy(e.gameObject); }
        private void ReleaseProjectile(ProjectileEntity p) { if (_poolingEnabled) _projectilePool.Release(p); else Destroy(p.gameObject); }
        private void ReleaseXpGem(XpGemEntity g) { if (_poolingEnabled) _xpGemPool.Release(g); else Destroy(g.gameObject); }
        private void ReleaseExplosion(HitPulseEffect h) { if (_poolingEnabled) _explosionPool.Release(h); else Destroy(h.gameObject); }
        private void ReleaseEnemyProjectile(EnemyProjectileEntity o) { if (_poolingEnabled) _enemyProjectilePool.Release(o); else Destroy(o.gameObject); }
        private void ReleaseSpark(SparkParticleEntity s) { if (_poolingEnabled) _sparkPool.Release(s); else Destroy(s.gameObject); }
        private void ReleaseDashGhost(DashGhostEffect g) { if (_poolingEnabled) _dashGhostPool.Release(g); else Destroy(g.gameObject); }

        private void ClearActiveEntities()
        {
            for (int i = _activeEnemies.Count - 1; i >= 0; i--) { _spatialGrid.Remove(_activeEnemies[i]); ReleaseEnemy(_activeEnemies[i]); }
            _activeEnemies.Clear();
            for (int i = _activeProjectiles.Count - 1; i >= 0; i--) ReleaseProjectile(_activeProjectiles[i]);
            _activeProjectiles.Clear();
            for (int i = _activeXpGems.Count - 1; i >= 0; i--) ReleaseXpGem(_activeXpGems[i]);
            _activeXpGems.Clear();
            for (int i = _activeExplosions.Count - 1; i >= 0; i--) ReleaseExplosion(_activeExplosions[i]);
            _activeExplosions.Clear();
            for (int i = _activeEnemyProjectiles.Count - 1; i >= 0; i--) ReleaseEnemyProjectile(_activeEnemyProjectiles[i]);
            _activeEnemyProjectiles.Clear();
            for (int i = _activeSparks.Count - 1; i >= 0; i--) ReleaseSpark(_activeSparks[i]);
            _activeSparks.Clear();
            for (int i = _activeDashGhosts.Count - 1; i >= 0; i--) ReleaseDashGhost(_activeDashGhosts[i]);
            _activeDashGhosts.Clear();
        }

        private void SetPhase(GamePhase next)
        {
            _phase = next;
            _eventBus.PublishPhase(next);
        }

        private void EmitHudSnapshot()
        {
            if (_player == null || _waveDirector == null) return;
            var snapshot = new PlayerHudSnapshot(
                _player.Stats.CurrentHp, _player.Stats.MaxHp, _player.Level, _player.Xp, _player.XpToNext,
                _player.DashCooldown01, _kills, _score,
                _waveDirector.DisplayWaveNumber, _waveDirector.CurrentWaveTitle, _waveDirector.WaveRemaining);
            _eventBus.PublishHud(in snapshot);
        }

        private void EmitTelemetrySnapshot()
        {
            int totalGets = _enemyPool.TotalGets + _projectilePool.TotalGets + _enemyProjectilePool.TotalGets +
                            _xpGemPool.TotalGets + _explosionPool.TotalGets + _sparkPool.TotalGets + _dashGhostPool.TotalGets;
            int totalHits = _enemyPool.PoolHits + _projectilePool.PoolHits + _enemyProjectilePool.PoolHits +
                            _xpGemPool.PoolHits + _explosionPool.PoolHits + _sparkPool.PoolHits + _dashGhostPool.PoolHits;
            float hitRate = !_poolingEnabled ? 0f : (totalGets == 0 ? 100f : (totalHits * 100f) / totalGets);

            var snapshot = new TelemetrySnapshot(
                _fpsSmoothed, _frameMsSmoothed, _gcAllocKbSmoothed,
                _activeEnemies.Count, _activeProjectiles.Count, _activeXpGems.Count,
                _poolingEnabled, hitRate, _spatialGridEnabled,
                _lastAvgQueryChecks, _activeEnemies.Count, _debugOverlayEnabled);
            _eventBus.PublishTelemetry(in snapshot);
        }
    }
}
