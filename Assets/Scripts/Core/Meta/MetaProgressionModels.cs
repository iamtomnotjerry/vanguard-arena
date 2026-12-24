using System;
using System.Collections.Generic;

namespace VanguardArena.Core.Meta
{
    public enum GearSlot
    {
        Weapon = 0,
        Armor = 1,
        Helm = 2,
        Shield = 3
    }

    public enum GearRarity
    {
        Common = 0,
        Rare = 1,
        Epic = 2,
        Legendary = 3
    }

    public enum TalentKind
    {
        AttackCore = 0,
        ReactiveHull = 1,
        OverclockEngine = 2,
        CritMatrix = 3,
        AxieBond = 4,
        GreedScanner = 5
    }

    public enum MissionKind
    {
        DefeatEnemies = 0,
        ReachCombo = 1,
        DefeatBoss = 2,
        ClearStage = 3
    }

    [Serializable]
    public sealed class GearItemData
    {
        public string Uid;
        public string Name;
        public GearSlot Slot;
        public GearRarity Rarity;
        public int Level = 1;
        public bool Equipped;
    }

    [Serializable]
    public sealed class MissionProgressData
    {
        public MissionKind Kind;
        public string Title;
        public int Current;
        public int Target;
        public int GoldReward;
        public int GemReward;
        public int PassXpReward;
        public bool Claimed;
    }

    [Serializable]
    public sealed class PurchaseReceiptData
    {
        public string SkuId;
        public string TimestampUtc;
        public string PriceLabel;
    }

    /// <summary>
    /// Persistent Unity JsonUtility-compatible player profile holding long-term account level,
    /// dual currencies (Gold/Gems), RPG gear inventory, permanent Armory talents, campaign unlocks,
    /// Daily Missions, Season Pass progress, Gacha pity counter, and IAP receipt ledger.
    /// </summary>
    [Serializable]
    public sealed class PlayerProfileData
    {
        public int SchemaVersion = 1;
        public int CommanderLevel = 1;
        public int CommanderXp = 0;
        public int Gold = 320;
        public int Gems = 120;
        public int StandardChestKeys = 1;

        public int HighestStageCleared = 0; // 0 = Stage 1 unlocked, 1 = Stage 2 unlocked, etc.
        public int SelectedStageIndex = 0;
        public int SelectedTankIndex = 0;
        public int SelectedAxieIndex = 0;
        public int SelectedMapIndex = 0;

        public int MythicPityCounter = 0; // Guaranteed Epic+ every 5 Mythic Chest pulls
        public int TotalRuns = 0;
        public int TotalKills = 0;
        public int BestScore = 0;
        public int BestCombo = 0;

        public int SeasonPassXp = 0;
        public bool HasPremiumPass = false;
        public bool StarterPackPurchased = false;
        public List<int> ClaimedFreePassTiers = new List<int>();
        public List<int> ClaimedPremiumPassTiers = new List<int>();

        public int NextGearUid = 100;
        public List<GearItemData> Inventory = new List<GearItemData>();
        public int[] TalentLevels = new int[6]; // indexed by (int)TalentKind
        public List<MissionProgressData> DailyMissions = new List<MissionProgressData>();
        public List<PurchaseReceiptData> Receipts = new List<PurchaseReceiptData>();
    }

    public readonly struct MetaStatBonuses
    {
        public readonly float FlatDamage;
        public readonly float FlatMaxHp;
        public readonly float FlatArmor;
        public readonly float BonusCritChance;
        public readonly float BonusMoveSpeed;
        public readonly float BonusUltChargeRate;
        public readonly float BonusPetDamageMult;
        public readonly float BonusGoldMult;
        public readonly int CombatPower;

        public MetaStatBonuses(
            float flatDamage, float flatMaxHp, float flatArmor, float bonusCritChance,
            float bonusMoveSpeed, float bonusUltChargeRate, float bonusPetDamageMult,
            float bonusGoldMult, int combatPower)
        {
            FlatDamage = flatDamage;
            FlatMaxHp = flatMaxHp;
            FlatArmor = flatArmor;
            BonusCritChance = bonusCritChance;
            BonusMoveSpeed = bonusMoveSpeed;
            BonusUltChargeRate = bonusUltChargeRate;
            BonusPetDamageMult = bonusPetDamageMult;
            BonusGoldMult = bonusGoldMult;
            CombatPower = combatPower;
        }
    }

    public readonly struct StageDefinition
    {
        public readonly int Index;
        public readonly string Name;
        public readonly string Difficulty;
        public readonly int MapIndex;
        public readonly int WavesToClear; // 0 = Endless Abyss
        public readonly float HpScale;
        public readonly float SpeedScale;
        public readonly float LootMultiplier;
        public readonly int ClearGoldBonus;
        public readonly int ClearGemBonus;
        public readonly int RecommendedCp;

        public StageDefinition(
            int index, string name, string difficulty, int mapIndex, int wavesToClear,
            float hpScale, float speedScale, float lootMultiplier,
            int clearGoldBonus, int clearGemBonus, int recommendedCp)
        {
            Index = index;
            Name = name;
            Difficulty = difficulty;
            MapIndex = mapIndex;
            WavesToClear = wavesToClear;
            HpScale = hpScale;
            SpeedScale = speedScale;
            LootMultiplier = lootMultiplier;
            ClearGoldBonus = clearGoldBonus;
            ClearGemBonus = clearGemBonus;
            RecommendedCp = recommendedCp;
        }
    }

    public readonly struct StoreSkuDefinition
    {
        public readonly string SkuId;
        public readonly string Title;
        public readonly string Description;
        public readonly string PriceLabel;
        public readonly bool OneTimeOnly;
        public readonly bool IsRewardedAd;
        public readonly int GrantGold;
        public readonly int GrantGems;
        public readonly bool GrantPremiumPass;
        public readonly bool GrantEpicWeapon;

        public StoreSkuDefinition(
            string skuId, string title, string description, string priceLabel,
            bool oneTimeOnly, bool isRewardedAd, int grantGold, int grantGems,
            bool grantPremiumPass, bool grantEpicWeapon)
        {
            SkuId = skuId;
            Title = title;
            Description = description;
            PriceLabel = priceLabel;
            OneTimeOnly = oneTimeOnly;
            IsRewardedAd = isRewardedAd;
            GrantGold = grantGold;
            GrantGems = grantGems;
            GrantPremiumPass = grantPremiumPass;
            GrantEpicWeapon = grantEpicWeapon;
        }
    }

    public readonly struct RunSummaryReward
    {
        public readonly bool Victory;
        public readonly int GoldEarned;
        public readonly int GemsEarned;
        public readonly int CommanderXpEarned;
        public readonly int PassXpEarned;
        public readonly bool LeveledUpCommander;
        public readonly GearItemData DroppedGear;

        public RunSummaryReward(
            bool victory, int goldEarned, int gemsEarned, int commanderXpEarned,
            int passXpEarned, bool leveledUpCommander, GearItemData droppedGear)
        {
            Victory = victory;
            GoldEarned = goldEarned;
            GemsEarned = gemsEarned;
            CommanderXpEarned = commanderXpEarned;
            PassXpEarned = passXpEarned;
            LeveledUpCommander = leveledUpCommander;
            DroppedGear = droppedGear;
        }
    }
}
