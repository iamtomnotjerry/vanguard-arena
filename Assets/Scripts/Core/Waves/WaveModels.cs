using System;
using System.Collections.Generic;

namespace VanguardArena.Core.Waves
{
    public enum EnemyShapeKind
    {
        TriangleSwarmer = 0,
        DiamondStalker = 1,
        HexagonBrute = 2,
        OctagonBoss = 3
    }

    [Serializable]
    public sealed class EnemyArchetypeData
    {
        public string Id = "swarmer";
        public string DisplayName = "Swarmer";
        public float MaxHp = 32f;
        public float MoveSpeed = 3.6f;
        public float ContactDamage = 8f;
        public float Armor = 0f;
        public float Radius = 0.42f;
        public int XpReward = 10;
        public int ScoreReward = 25;
        public EnemyShapeKind Shape = EnemyShapeKind.TriangleSwarmer;
        public string ColorHex = "#FF5A5F";
    }

    [Serializable]
    public sealed class WaveSpawnGroupData
    {
        public string ArchetypeId = "swarmer";
        public int Count = 20;
        public float SpawnInterval = 0.55f;
        public float StartDelay = 0f;
    }

    [Serializable]
    public sealed class WaveDefinitionData
    {
        public int WaveNumber = 1;
        public string Title = "Wave 1 - Perimeter Probe";
        public float DurationSeconds = 30f;
        public float HpMultiplier = 1.0f;
        public float SpeedMultiplier = 1.0f;
        public List<WaveSpawnGroupData> Groups = new List<WaveSpawnGroupData>();
    }

    [Serializable]
    public sealed class WaveConfigDocument
    {
        public int SchemaVersion = 1;
        public List<EnemyArchetypeData> Archetypes = new List<EnemyArchetypeData>();
        public List<WaveDefinitionData> Waves = new List<WaveDefinitionData>();
    }

    public readonly struct ValidationIssue
    {
        public readonly bool IsError;
        public readonly string Context;
        public readonly string Message;

        public ValidationIssue(bool isError, string context, string message)
        {
            IsError = isError;
            Context = context;
            Message = message;
        }

        public override string ToString() => $"[{(IsError ? "ERROR" : "WARN")}] {Context}: {Message}";
    }

    /// <summary>
    /// Shared config validator executed both in NUnit tests and inside the custom Unity EditorWindow
    /// so designers catch broken references or invalid balance numbers before entering Play Mode.
    /// </summary>
    public static class WaveConfigValidator
    {
        public static List<ValidationIssue> Validate(WaveConfigDocument doc)
        {
            var issues = new List<ValidationIssue>();
            if (doc == null)
            {
                issues.Add(new ValidationIssue(true, "Document", "Wave config document is null."));
                return issues;
            }

            var archetypeIds = new HashSet<string>(StringComparer.Ordinal);
            if (doc.Archetypes == null || doc.Archetypes.Count == 0)
            {
                issues.Add(new ValidationIssue(true, "Archetypes", "At least one enemy archetype is required."));
            }
            else
            {
                for (int i = 0; i < doc.Archetypes.Count; i++)
                {
                    EnemyArchetypeData a = doc.Archetypes[i];
                    string ctx = $"Archetype[{i}] ({a?.Id ?? "null"})";
                    if (a == null || string.IsNullOrWhiteSpace(a.Id))
                    {
                        issues.Add(new ValidationIssue(true, ctx, "Archetype Id cannot be empty."));
                        continue;
                    }

                    if (!archetypeIds.Add(a.Id))
                    {
                        issues.Add(new ValidationIssue(true, ctx, $"Duplicate archetype Id '{a.Id}'."));
                    }

                    if (a.MaxHp <= 0f)
                    {
                        issues.Add(new ValidationIssue(true, ctx, "MaxHp must be > 0."));
                    }

                    if (a.MoveSpeed <= 0f)
                    {
                        issues.Add(new ValidationIssue(true, ctx, "MoveSpeed must be > 0."));
                    }

                    if (a.Radius <= 0.05f)
                    {
                        issues.Add(new ValidationIssue(true, ctx, "Collision radius must be > 0.05."));
                    }

                    if (a.ContactDamage < 0f)
                    {
                        issues.Add(new ValidationIssue(true, ctx, "ContactDamage cannot be negative."));
                    }
                }
            }

            if (doc.Waves == null || doc.Waves.Count == 0)
            {
                issues.Add(new ValidationIssue(true, "Waves", "At least one wave definition is required."));
                return issues;
            }

            for (int w = 0; w < doc.Waves.Count; w++)
            {
                WaveDefinitionData wave = doc.Waves[w];
                string wCtx = $"Wave {wave?.WaveNumber ?? (w + 1)}";
                if (wave == null)
                {
                    issues.Add(new ValidationIssue(true, wCtx, "Wave entry is null."));
                    continue;
                }

                if (wave.DurationSeconds < 5f)
                {
                    issues.Add(new ValidationIssue(true, wCtx, "DurationSeconds must be >= 5s."));
                }

                if (wave.HpMultiplier <= 0f || wave.SpeedMultiplier <= 0f)
                {
                    issues.Add(new ValidationIssue(true, wCtx, "HP and Speed multipliers must be > 0."));
                }

                if (wave.Groups == null || wave.Groups.Count == 0)
                {
                    issues.Add(new ValidationIssue(false, wCtx, "Wave has no spawn groups."));
                    continue;
                }

                for (int g = 0; g < wave.Groups.Count; g++)
                {
                    WaveSpawnGroupData group = wave.Groups[g];
                    string gCtx = $"{wCtx}/Group[{g}]";
                    if (group == null)
                    {
                        issues.Add(new ValidationIssue(true, gCtx, "Spawn group is null."));
                        continue;
                    }

                    if (!archetypeIds.Contains(group.ArchetypeId ?? string.Empty))
                    {
                        issues.Add(new ValidationIssue(true, gCtx, $"Unknown ArchetypeId '{group.ArchetypeId}'."));
                    }

                    if (group.Count <= 0)
                    {
                        issues.Add(new ValidationIssue(true, gCtx, "Spawn count must be > 0."));
                    }

                    if (group.SpawnInterval <= 0.02f)
                    {
                        issues.Add(new ValidationIssue(false, gCtx, "SpawnInterval <= 0.02s may cause burst lag."));
                    }

                    if (group.StartDelay < 0f || group.StartDelay >= wave.DurationSeconds)
                    {
                        issues.Add(new ValidationIssue(false, gCtx, "StartDelay is outside the wave duration window."));
                    }
                }
            }

            return issues;
        }

        public static WaveConfigDocument CreateDefaultDocument()
        {
            return new WaveConfigDocument
            {
                SchemaVersion = 1,
                Archetypes = new List<EnemyArchetypeData>
                {
                    new EnemyArchetypeData
                    {
                        Id = "swarmer",
                        DisplayName = "Swarmer",
                        MaxHp = 32f,
                        MoveSpeed = 3.5f,
                        ContactDamage = 7f,
                        Armor = 0f,
                        Radius = 0.40f,
                        XpReward = 10,
                        ScoreReward = 25,
                        Shape = EnemyShapeKind.TriangleSwarmer,
                        ColorHex = "#FF5A5F"
                    },
                    new EnemyArchetypeData
                    {
                        Id = "stalker",
                        DisplayName = "Stalker",
                        MaxHp = 52f,
                        MoveSpeed = 4.6f,
                        ContactDamage = 11f,
                        Armor = 8f,
                        Radius = 0.44f,
                        XpReward = 16,
                        ScoreReward = 45,
                        Shape = EnemyShapeKind.DiamondStalker,
                        ColorHex = "#FF9F1C"
                    },
                    new EnemyArchetypeData
                    {
                        Id = "brute",
                        DisplayName = "Armored Brute",
                        MaxHp = 150f,
                        MoveSpeed = 2.3f,
                        ContactDamage = 18f,
                        Armor = 35f,
                        Radius = 0.62f,
                        XpReward = 35,
                        ScoreReward = 90,
                        Shape = EnemyShapeKind.HexagonBrute,
                        ColorHex = "#B565FF"
                    },
                    new EnemyArchetypeData
                    {
                        Id = "boss",
                        DisplayName = "Dreadnought Boss",
                        MaxHp = 680f,
                        MoveSpeed = 2.6f,
                        ContactDamage = 26f,
                        Armor = 45f,
                        Radius = 0.95f,
                        XpReward = 140,
                        ScoreReward = 500,
                        Shape = EnemyShapeKind.OctagonBoss,
                        ColorHex = "#FF2E93"
                    }
                },
                Waves = new List<WaveDefinitionData>
                {
                    new WaveDefinitionData
                    {
                        WaveNumber = 1,
                        Title = "Wave 1 - Perimeter Probe",
                        DurationSeconds = 28f,
                        HpMultiplier = 1.0f,
                        SpeedMultiplier = 1.0f,
                        Groups = new List<WaveSpawnGroupData>
                        {
                            new WaveSpawnGroupData { ArchetypeId = "swarmer", Count = 32, SpawnInterval = 0.72f, StartDelay = 0.5f },
                            new WaveSpawnGroupData { ArchetypeId = "stalker", Count = 6, SpawnInterval = 2.8f, StartDelay = 10f }
                        }
                    },
                    new WaveDefinitionData
                    {
                        WaveNumber = 2,
                        Title = "Wave 2 - Flank Pressure",
                        DurationSeconds = 34f,
                        HpMultiplier = 1.18f,
                        SpeedMultiplier = 1.06f,
                        Groups = new List<WaveSpawnGroupData>
                        {
                            new WaveSpawnGroupData { ArchetypeId = "swarmer", Count = 50, SpawnInterval = 0.52f, StartDelay = 0.4f },
                            new WaveSpawnGroupData { ArchetypeId = "stalker", Count = 16, SpawnInterval = 1.6f, StartDelay = 5f },
                            new WaveSpawnGroupData { ArchetypeId = "brute", Count = 5, SpawnInterval = 5.0f, StartDelay = 9f }
                        }
                    },
                    new WaveDefinitionData
                    {
                        WaveNumber = 3,
                        Title = "Wave 3 - Armored Siege",
                        DurationSeconds = 40f,
                        HpMultiplier = 1.38f,
                        SpeedMultiplier = 1.12f,
                        Groups = new List<WaveSpawnGroupData>
                        {
                            new WaveSpawnGroupData { ArchetypeId = "swarmer", Count = 75, SpawnInterval = 0.40f, StartDelay = 0.3f },
                            new WaveSpawnGroupData { ArchetypeId = "stalker", Count = 24, SpawnInterval = 1.25f, StartDelay = 4f },
                            new WaveSpawnGroupData { ArchetypeId = "brute", Count = 12, SpawnInterval = 2.8f, StartDelay = 6f }
                        }
                    },
                    new WaveDefinitionData
                    {
                        WaveNumber = 4,
                        Title = "Wave 4 - Dreadnought Assault",
                        DurationSeconds = 45f,
                        HpMultiplier = 1.60f,
                        SpeedMultiplier = 1.18f,
                        Groups = new List<WaveSpawnGroupData>
                        {
                            new WaveSpawnGroupData { ArchetypeId = "boss", Count = 1, SpawnInterval = 1.0f, StartDelay = 2f },
                            new WaveSpawnGroupData { ArchetypeId = "swarmer", Count = 95, SpawnInterval = 0.34f, StartDelay = 0.5f },
                            new WaveSpawnGroupData { ArchetypeId = "stalker", Count = 30, SpawnInterval = 1.1f, StartDelay = 5f },
                            new WaveSpawnGroupData { ArchetypeId = "brute", Count = 14, SpawnInterval = 2.5f, StartDelay = 8f }
                        }
                    }
                }
            };
        }
    }

    public readonly struct SpawnInstruction
    {
        public readonly string ArchetypeId;
        public readonly float HpMultiplier;
        public readonly float SpeedMultiplier;

        public SpawnInstruction(string archetypeId, float hpMultiplier, float speedMultiplier)
        {
            ArchetypeId = archetypeId;
            HpMultiplier = hpMultiplier;
            SpeedMultiplier = speedMultiplier;
        }
    }

    /// <summary>
    /// Deterministic wave scheduler that emits SpawnInstruction structs into a reusable buffer
    /// (zero allocations per Tick) and loops endlessly with progressive scaling after the final defined wave.
    /// </summary>
    public sealed class WaveDirector
    {
        private readonly List<WaveDefinitionData> _waves;
        private readonly List<int> _groupSpawnedCounts = new List<int>(8);
        private readonly List<float> _groupNextSpawnTimes = new List<float>(8);

        public int CurrentWaveIndex { get; private set; }
        public int DisplayWaveNumber { get; private set; }
        public string CurrentWaveTitle { get; private set; }
        public float WaveElapsed { get; private set; }
        public float CurrentWaveDuration { get; private set; }
        public int EndlessLoopCount { get; private set; }

        public float WaveRemaining => System.Math.Max(0f, CurrentWaveDuration - WaveElapsed);

        public WaveDirector(List<WaveDefinitionData> waves)
        {
            if (waves == null || waves.Count == 0)
            {
                throw new ArgumentException("At least one wave definition is required.", nameof(waves));
            }

            _waves = waves;
            StartWave(0, 0);
        }

        public void Reset()
        {
            StartWave(0, 0);
        }

        public bool Tick(float deltaTime, List<SpawnInstruction> outSpawns)
        {
            outSpawns.Clear();
            if (deltaTime <= 0f)
            {
                return false;
            }

            WaveElapsed += deltaTime;
            WaveDefinitionData wave = _waves[CurrentWaveIndex];
            float loopScaleHp = 1f + (EndlessLoopCount * 0.45f);
            float loopScaleSpeed = 1f + (EndlessLoopCount * 0.08f);

            int groupCount = wave.Groups.Count;
            for (int i = 0; i < groupCount; i++)
            {
                WaveSpawnGroupData group = wave.Groups[i];
                while (_groupSpawnedCounts[i] < group.Count && WaveElapsed >= _groupNextSpawnTimes[i])
                {
                    outSpawns.Add(new SpawnInstruction(
                        group.ArchetypeId,
                        wave.HpMultiplier * loopScaleHp,
                        wave.SpeedMultiplier * loopScaleSpeed));
                    _groupSpawnedCounts[i]++;
                    _groupNextSpawnTimes[i] += System.Math.Max(0.05f, group.SpawnInterval);
                }
            }

            if (WaveElapsed >= CurrentWaveDuration)
            {
                int nextIdx = CurrentWaveIndex + 1;
                int nextLoop = EndlessLoopCount;
                if (nextIdx >= _waves.Count)
                {
                    nextIdx = 0;
                    nextLoop++;
                }

                StartWave(nextIdx, nextLoop);
                return true;
            }

            return false;
        }

        private void StartWave(int index, int loopCount)
        {
            CurrentWaveIndex = index;
            EndlessLoopCount = loopCount;
            WaveDefinitionData wave = _waves[index];
            DisplayWaveNumber = (loopCount * _waves.Count) + index + 1;
            CurrentWaveTitle = loopCount == 0 ? wave.Title : $"Wave {DisplayWaveNumber} - Escalation Tier {loopCount + 1}";
            WaveElapsed = 0f;
            CurrentWaveDuration = wave.DurationSeconds;

            _groupSpawnedCounts.Clear();
            _groupNextSpawnTimes.Clear();
            for (int i = 0; i < wave.Groups.Count; i++)
            {
                _groupSpawnedCounts.Add(0);
                _groupNextSpawnTimes.Add(wave.Groups[i].StartDelay);
            }
        }
    }
}
