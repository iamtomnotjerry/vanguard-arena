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
        OverchargeCrit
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
    /// Mutable runtime stat block for player combat upgrades.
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
            PickupRadius = 2.8f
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
            }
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
