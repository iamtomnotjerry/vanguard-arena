using System;

namespace VanguardArena.Core.Combat
{
    public enum UpgradeType
    {
        RapidFire,
        MultiShot,
        PiercingRounds,
        HighVelocity,
        VanguardArmor,
        OverchargeCrit,
        AxieOverdrive,
        ReactorCharge
    }

    public readonly struct DamageResult
    {
        public readonly float FinalDamage;
        public readonly bool IsCritical;

        public DamageResult(float finalDamage, bool isCritical)
        {
            FinalDamage = finalDamage;
            IsCritical = isCritical;
        }
    }

    /// <summary>
    /// Mutable runtime stat block for player combat + Axie companion upgrades.
    /// </summary>
    public struct PlayerCombatStats
    {
        public float MaxHp;
        public float CurrentHp;
        public float MoveSpeed;
        public float Armor;
        public float BaseDamage;
        public float FireInterval;
        public int ProjectilesPerShot;
        public int PierceCount;
        public float CritChance;
        public float CritMultiplier;
        public float PickupRadius;
        public float PetDamageMultiplier;
        public float PetFireRateMultiplier;
        public int PetExtraBolts;
        public float UltimateChargeRate;
        public float UltimateDamageMultiplier;

        public static PlayerCombatStats CreateDefault() => new PlayerCombatStats
        {
            MaxHp = 100f,
            CurrentHp = 100f,
            MoveSpeed = 6.8f,
            Armor = 10f,
            BaseDamage = 24f,
            FireInterval = 0.24f,
            ProjectilesPerShot = 1,
            PierceCount = 1,
            CritChance = 0.15f,
            CritMultiplier = 1.75f,
            PickupRadius = 2.8f,
            PetDamageMultiplier = 1.0f,
            PetFireRateMultiplier = 1.0f,
            PetExtraBolts = 0,
            UltimateChargeRate = 1.0f,
            UltimateDamageMultiplier = 1.0f
        };

        public void ApplyUpgrade(UpgradeType upgrade)
        {
            switch (upgrade)
            {
                case UpgradeType.RapidFire:
                    FireInterval = System.Math.Max(0.07f, FireInterval * 0.82f);
                    break;
                case UpgradeType.MultiShot:
                    ProjectilesPerShot = System.Math.Min(7, ProjectilesPerShot + 1);
                    break;
                case UpgradeType.PiercingRounds:
                    PierceCount = System.Math.Min(8, PierceCount + 1);
                    BaseDamage *= 1.12f;
                    break;
                case UpgradeType.HighVelocity:
                    MoveSpeed = System.Math.Min(12.5f, MoveSpeed + 0.9f);
                    PickupRadius += 0.6f;
                    break;
                case UpgradeType.VanguardArmor:
                    Armor += 18f;
                    MaxHp += 25f;
                    CurrentHp = System.Math.Min(MaxHp, CurrentHp + 35f);
                    break;
                case UpgradeType.OverchargeCrit:
                    CritChance = System.Math.Min(0.85f, CritChance + 0.12f);
                    CritMultiplier += 0.30f;
                    BaseDamage *= 1.10f;
                    break;
                case UpgradeType.AxieOverdrive:
                    PetFireRateMultiplier = System.Math.Min(3.0f, PetFireRateMultiplier * 1.32f);
                    PetDamageMultiplier = System.Math.Min(3.5f, PetDamageMultiplier * 1.25f);
                    PetExtraBolts = System.Math.Min(4, PetExtraBolts + 1);
                    break;
                case UpgradeType.ReactorCharge:
                    UltimateChargeRate = System.Math.Min(3.0f, UltimateChargeRate + 0.35f);
                    UltimateDamageMultiplier = System.Math.Min(3.0f, UltimateDamageMultiplier + 0.25f);
                    break;
            }
        }
    }

    /// <summary>
    /// Zero-GC kill combo & streak banner tracker driving score multipliers and combat feedback.
    /// </summary>
    public struct ComboTracker
    {
        private const float ComboWindowSeconds = 3.2f;

        public int Count { get; private set; }
        public int BestCombo { get; private set; }
        public float TimeRemaining { get; private set; }

        public float ScoreMultiplier
        {
            get
            {
                if (Count >= 20) return 3.0f;
                if (Count >= 10) return 2.2f;
                if (Count >= 5) return 1.6f;
                if (Count >= 2) return 1.25f;
                return 1.0f;
            }
        }

        public void Reset()
        {
            Count = 0;
            BestCombo = 0;
            TimeRemaining = 0f;
        }

        public string RegisterKill()
        {
            Count++;
            if (Count > BestCombo) BestCombo = Count;
            TimeRemaining = ComboWindowSeconds;

            switch (Count)
            {
                case 3: return "TRIPLE KILL!";
                case 5: return "RAMPAGE! 5x";
                case 10: return "UNSTOPPABLE! 10x";
                case 20: return "GODLIKE! 20x";
                case 35: return "LUNACIA LEGEND! 35x";
                default: return null;
            }
        }

        public void Tick(float dt)
        {
            if (Count <= 0) return;
            TimeRemaining -= dt;
            if (TimeRemaining <= 0f)
            {
                Count = 0;
                TimeRemaining = 0f;
            }
        }
    }

    /// <summary>
    /// Zero-GC active Ultimate [Q] charge meter (0..100).
    /// </summary>
    public struct UltimateMeter
    {
        public const float MaxCharge = 100f;

        public float Charge { get; private set; }
        public bool IsReady => Charge >= MaxCharge;
        public float Normalized01 => System.Math.Clamp(Charge / MaxCharge, 0f, 1f);

        public void Reset(float initialCharge = 35f)
        {
            Charge = System.Math.Clamp(initialCharge, 0f, MaxCharge);
        }

        public void AddCharge(float amount)
        {
            if (amount <= 0f) return;
            Charge = System.Math.Min(MaxCharge, Charge + amount);
        }

        public bool TryConsume()
        {
            if (!IsReady) return false;
            Charge = 0f;
            return true;
        }
    }

    /// <summary>
    /// Zero-GC Lunacia Potion buff timers (Haste & Might) applied cleanly on top of base stats.
    /// </summary>
    public struct BuffTimers
    {
        public float HasteRemaining { get; private set; }
        public float MightRemaining { get; private set; }

        public bool HasHaste => HasteRemaining > 0f;
        public bool HasMight => MightRemaining > 0f;

        public float MoveSpeedMultiplier => HasHaste ? 1.35f : 1.0f;
        public float FireRateMultiplier => HasHaste ? 1.38f : 1.0f;
        public float DamageMultiplier => HasMight ? 1.50f : 1.0f;
        public float BonusCritChance => HasMight ? 0.40f : 0.0f;

        public void Reset()
        {
            HasteRemaining = 0f;
            MightRemaining = 0f;
        }

        public void ApplyHaste(float duration)
        {
            HasteRemaining = System.Math.Max(HasteRemaining, duration);
        }

        public void ApplyMight(float duration)
        {
            MightRemaining = System.Math.Max(MightRemaining, duration);
        }

        public void Tick(float dt)
        {
            if (HasteRemaining > 0f) HasteRemaining = System.Math.Max(0f, HasteRemaining - dt);
            if (MightRemaining > 0f) MightRemaining = System.Math.Max(0f, MightRemaining - dt);
        }
    }

    public static class DamageCalculator
    {
        /// <summary>
        /// Calculates mitigated damage using hyperbolic armor scaling: 100 / (100 + armor).
        /// Keeps roll01 injectable so combat math is 100% deterministic in unit tests.
        /// </summary>
        public static DamageResult Compute(
            float rawDamage,
            float targetArmor,
            float critChance,
            float critMultiplier,
            float roll01)
        {
            if (rawDamage <= 0f)
            {
                return new DamageResult(0f, false);
            }

            float clampedArmor = System.Math.Max(0f, targetArmor);
            float mitigation = 100f / (100f + clampedArmor);
            bool isCrit = critChance > 0f && roll01 < critChance;
            float multiplier = isCrit ? System.Math.Max(1f, critMultiplier) : 1f;
            float finalDamage = System.Math.Max(1f, MathF.Round(rawDamage * mitigation * multiplier, 1));
            return new DamageResult(finalDamage, isCrit);
        }

        public static int XpRequiredForLevel(int level)
        {
            int safeLevel = System.Math.Max(1, level);
            return 35 + ((safeLevel - 1) * 25) + ((safeLevel - 1) * (safeLevel - 1) * 8);
        }
    }
}
