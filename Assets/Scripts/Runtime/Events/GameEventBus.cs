using System;
using VanguardArena.Core.Combat;

namespace VanguardArena.Runtime.Events
{
    public enum GamePhase
    {
        Title,
        Playing,
        LevelUpDraft,
        Paused,
        GameOver
    }

    public readonly struct PlayerHudSnapshot
    {
        public readonly float Hp;
        public readonly float MaxHp;
        public readonly int Level;
        public readonly int Xp;
        public readonly int XpToNext;
        public readonly float DashCooldown01;
        public readonly int Kills;
        public readonly int Score;
        public readonly int WaveNumber;
        public readonly string WaveTitle;
        public readonly float WaveRemaining;

        public PlayerHudSnapshot(
            float hp, float maxHp, int level, int xp, int xpToNext,
            float dashCooldown01, int kills, int score,
            int waveNumber, string waveTitle, float waveRemaining)
        {
            Hp = hp;
            MaxHp = maxHp;
            Level = level;
            Xp = xp;
            XpToNext = xpToNext;
            DashCooldown01 = dashCooldown01;
            Kills = kills;
            Score = score;
            WaveNumber = waveNumber;
            WaveTitle = waveTitle;
            WaveRemaining = waveRemaining;
        }
    }

    public readonly struct TelemetrySnapshot
    {
        public readonly float Fps;
        public readonly float FrameTimeMs;
        public readonly float GcAllocKbPerFrame;
        public readonly int ActiveEnemies;
        public readonly int ActiveProjectiles;
        public readonly int ActiveXpGems;
        public readonly bool PoolingEnabled;
        public readonly float PoolHitRatePercent;
        public readonly bool SpatialGridEnabled;
        public readonly int AvgQueryChecks;
        public readonly int BruteForceEquivalentChecks;
        public readonly bool DebugOverlayEnabled;

        public TelemetrySnapshot(
            float fps, float frameTimeMs, float gcAllocKbPerFrame,
            int activeEnemies, int activeProjectiles, int activeXpGems,
            bool poolingEnabled, float poolHitRatePercent,
            bool spatialGridEnabled, int avgQueryChecks, int bruteForceEquivalentChecks,
            bool debugOverlayEnabled)
        {
            Fps = fps;
            FrameTimeMs = frameTimeMs;
            GcAllocKbPerFrame = gcAllocKbPerFrame;
            ActiveEnemies = activeEnemies;
            ActiveProjectiles = activeProjectiles;
            ActiveXpGems = activeXpGems;
            PoolingEnabled = poolingEnabled;
            PoolHitRatePercent = poolHitRatePercent;
            SpatialGridEnabled = spatialGridEnabled;
            AvgQueryChecks = avgQueryChecks;
            BruteForceEquivalentChecks = bruteForceEquivalentChecks;
            DebugOverlayEnabled = debugOverlayEnabled;
        }
    }

    public readonly struct UpgradeChoiceInfo
    {
        public readonly UpgradeType Type;
        public readonly string Title;
        public readonly string Description;

        public UpgradeChoiceInfo(UpgradeType type, string title, string description)
        {
            Type = type;
            Title = title;
            Description = description;
        }
    }

    public readonly struct DamagePopupEvent
    {
        public readonly VanguardArena.Core.Math.Vec2 WorldPosition;
        public readonly float Damage;
        public readonly bool IsCritical;

        public DamagePopupEvent(VanguardArena.Core.Math.Vec2 worldPosition, float damage, bool isCritical)
        {
            WorldPosition = worldPosition;
            Damage = damage;
            IsCritical = isCritical;
        }
    }

    /// <summary>
    /// Decoupled typed C# event bus separating core gameplay simulation from uGUI HUD presentation.
    /// </summary>
    public sealed class GameEventBus
    {
        public event Action<GamePhase> PhaseChanged;
        public event Action<PlayerHudSnapshot> HudUpdated;
        public event Action<TelemetrySnapshot> TelemetryUpdated;
        public event Action<UpgradeChoiceInfo[]> LevelUpChoicesReady;
        public event Action<DamagePopupEvent> DamageDealt;

        public void PublishPhase(GamePhase phase) => PhaseChanged?.Invoke(phase);
        public void PublishHud(in PlayerHudSnapshot snapshot) => HudUpdated?.Invoke(snapshot);
        public void PublishTelemetry(in TelemetrySnapshot snapshot) => TelemetryUpdated?.Invoke(snapshot);
        public void PublishLevelUpChoices(UpgradeChoiceInfo[] choices) => LevelUpChoicesReady?.Invoke(choices);
        public void PublishDamageDealt(in DamagePopupEvent evt) => DamageDealt?.Invoke(evt);
    }
}
