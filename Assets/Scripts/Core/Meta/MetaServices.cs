using System;
using System.Collections.Generic;
using SysMath = System.Math;

namespace VanguardArena.Core.Meta
{
    /// <summary>
    /// Pure C# Live-Ops progression, RPG inventory/forge, permanent talent tree, gacha supply pity,
    /// Daily Missions, 10-tier Season Pass, Campaign Stages, and F2P Storefront services.
    /// Zero UnityEngine references -> 100% deterministic NUnit testability & backend-authoritative ready.
    /// </summary>
    public static class MetaProgressionService
    {
        public const int MaxGearLevel = 10;
        public const int MaxTalentLevel = 10;
        public const int MythicPityThreshold = 5;
        public const int StandardChestGoldCost = 150;
        public const int MythicChestGemCost = 80;
        public const int MaxSeasonPassTier = 10;
        public const int PassXpPerTier = 100;

        public static readonly StageDefinition[] Stages =
        {
            new StageDefinition(0, "Ch.1 Frozen Outpost", "Normal", 0, 2, 1.00f, 1.00f, 1.00f, 220, 25, 100),
            new StageDefinition(1, "Ch.2 Mossy Temple", "Hard", 1, 3, 1.28f, 1.08f, 1.35f, 380, 45, 240),
            new StageDefinition(2, "Ch.3 Citadel Siege", "Heroic", 0, 5, 1.60f, 1.15f, 1.75f, 650, 80, 420),
            new StageDefinition(3, "Ch.4 Lunacia Abyss", "Endless", 1, 0, 1.85f, 1.22f, 2.20f, 900, 120, 620)
        };

        public static readonly StoreSkuDefinition[] StoreCatalog =
        {
            new StoreSkuDefinition(
                "starter_pack_199", "Starter Vanguard Pack", "1x Epic Weapon + 300 Gems + 1,000 Gold",
                "$1.99 (Demo)", true, false, 1000, 300, false, true),
            new StoreSkuDefinition(
                "season_pass_499", "Lunacia Season Pass", "Unlocks 10 Premium Tiers + 25% Gold Boost",
                "$4.99 (Demo)", true, false, 200, 120, true, false),
            new StoreSkuDefinition(
                "gems_pouch_099", "Pouch of Lunacia Gems", "160 Lunacia Gems (2 Mythic Chests)",
                "$0.99 (Demo)", false, false, 0, 160, false, false),
            new StoreSkuDefinition(
                "gems_vault_499", "Commander Gem Vault", "850 Lunacia Gems (+25% Bonus)",
                "$4.99 (Demo)", false, false, 0, 850, false, false),
            new StoreSkuDefinition(
                "rewarded_supply_ad", "Sponsor Supply Drop", "Watch 3s Sponsor Preview -> +120 Gold & +15 Gems",
                "FREE AD", false, true, 120, 15, false, false)
        };

        public static PlayerProfileData CreateStarterProfile()
        {
            var profile = new PlayerProfileData
            {
                SchemaVersion = 1,
                CommanderLevel = 1,
                CommanderXp = 0,
                Gold = 360,
                Gems = 120,
                StandardChestKeys = 1,
                HighestStageCleared = 0,
                TalentLevels = new int[6]
            };

            // Give new players a clean starter kit so Inventory/Enhance/Forge is immediately fun
            GearItemData starterWeapon = CreateGearItem(profile, GearSlot.Weapon, GearRarity.Common);
            starterWeapon.Equipped = true;
            profile.Inventory.Add(starterWeapon);

            GearItemData starterArmor = CreateGearItem(profile, GearSlot.Armor, GearRarity.Common);
            starterArmor.Equipped = true;
            profile.Inventory.Add(starterArmor);

            // Seed 2 extra Common Weapons so players can test 3-to-1 Merge right away or after 1 chest!
            profile.Inventory.Add(CreateGearItem(profile, GearSlot.Weapon, GearRarity.Common));
            profile.Inventory.Add(CreateGearItem(profile, GearSlot.Shield, GearRarity.Rare));

            EnsureDailyMissions(profile);
            return profile;
        }

        public static void NormalizeProfile(PlayerProfileData profile)
        {
            if (profile == null) return;
            if (profile.TalentLevels == null || profile.TalentLevels.Length != 6)
            {
                var fixedTalents = new int[6];
                if (profile.TalentLevels != null)
                {
                    int copy = SysMath.Min(6, profile.TalentLevels.Length);
                    Array.Copy(profile.TalentLevels, fixedTalents, copy);
                }

                profile.TalentLevels = fixedTalents;
            }

            if (profile.Inventory == null) profile.Inventory = new List<GearItemData>();
            if (profile.DailyMissions == null) profile.DailyMissions = new List<MissionProgressData>();
            if (profile.ClaimedFreePassTiers == null) profile.ClaimedFreePassTiers = new List<int>();
            if (profile.ClaimedPremiumPassTiers == null) profile.ClaimedPremiumPassTiers = new List<int>();
            if (profile.Receipts == null) profile.Receipts = new List<PurchaseReceiptData>();
            EnsureDailyMissions(profile);
        }

        public static void EnsureDailyMissions(PlayerProfileData profile)
        {
            if (profile.DailyMissions != null && profile.DailyMissions.Count >= 4) return;
            profile.DailyMissions = new List<MissionProgressData>
            {
                new MissionProgressData { Kind = MissionKind.DefeatEnemies, Title = "Defeat 30 Enemies", Target = 30, GoldReward = 260, GemReward = 20, PassXpReward = 90 },
                new MissionProgressData { Kind = MissionKind.ReachCombo, Title = "Reach a 5x Kill Combo", Target = 5, GoldReward = 220, GemReward = 30, PassXpReward = 100 },
                new MissionProgressData { Kind = MissionKind.DefeatBoss, Title = "Defeat 1 Chimera Boss", Target = 1, GoldReward = 400, GemReward = 50, PassXpReward = 140 },
                new MissionProgressData { Kind = MissionKind.ClearStage, Title = "Clear Any Campaign Stage", Target = 1, GoldReward = 450, GemReward = 60, PassXpReward = 160 }
            };
        }

        public static bool IsStageUnlocked(PlayerProfileData profile, int stageIndex)
        {
            if (stageIndex <= 0) return true;
            return profile != null && profile.HighestStageCleared >= stageIndex;
        }

        public static int CommanderXpRequired(int level) => 120 + ((SysMath.Max(1, level) - 1) * 90);

        public static int GetSeasonPassTier(PlayerProfileData profile)
        {
            if (profile == null) return 1;
            return SysMath.Min(MaxSeasonPassTier, 1 + (profile.SeasonPassXp / PassXpPerTier));
        }

        // --- GEAR & INVENTORY ---

        public static float RarityMultiplier(GearRarity rarity)
        {
            switch (rarity)
            {
                case GearRarity.Rare: return 1.48f;
                case GearRarity.Epic: return 2.15f;
                case GearRarity.Legendary: return 3.10f;
                default: return 1.00f;
            }
        }

        public static GearItemData CreateGearItem(PlayerProfileData profile, GearSlot slot, GearRarity rarity)
        {
            string prefix = rarity == GearRarity.Legendary ? "Lunacia Mythic"
                : (rarity == GearRarity.Epic ? "Vanguard"
                : (rarity == GearRarity.Rare ? "Forged" : "Recruit"));
            string noun = slot == GearSlot.Weapon ? "Cannon Blade"
                : (slot == GearSlot.Armor ? "Plate Mail"
                : (slot == GearSlot.Helm ? "Tactical Helm" : "Aegis Shield"));

            return new GearItemData
            {
                Uid = $"G{profile.NextGearUid++}",
                Name = $"{prefix} {noun}",
                Slot = slot,
                Rarity = rarity,
                Level = 1,
                Equipped = false
            };
        }

        public static int GetEnhanceCost(GearItemData item)
        {
            if (item == null) return 0;
            int rarityBase = 65 + ((int)item.Rarity * 45);
            return rarityBase * item.Level;
        }

        public static int GetSalvageGold(GearItemData item)
        {
            if (item == null) return 0;
            int baseVal = 35 + ((int)item.Rarity * 55);
            return baseVal + ((item.Level - 1) * 30);
        }

        public static float GetGearPrimaryStat(GearItemData item)
        {
            if (item == null) return 0f;
            float scale = RarityMultiplier(item.Rarity) * (1f + ((item.Level - 1) * 0.22f));
            switch (item.Slot)
            {
                case GearSlot.Weapon: return MathF.Round(4.5f * scale, 1);   // +ATK
                case GearSlot.Armor: return MathF.Round(22f * scale, 1);     // +MaxHP
                case GearSlot.Helm: return MathF.Round(0.08f * scale, 2);    // +Ult Charge Rate
                case GearSlot.Shield: return MathF.Round(7.0f * scale, 1);   // +Armor
                default: return 0f;
            }
        }

        public static bool EquipItem(PlayerProfileData profile, string uid)
        {
            if (profile == null || string.IsNullOrEmpty(uid)) return false;
            GearItemData target = profile.Inventory.Find(x => x.Uid == uid);
            if (target == null) return false;

            for (int i = 0; i < profile.Inventory.Count; i++)
            {
                if (profile.Inventory[i].Slot == target.Slot)
                {
                    profile.Inventory[i].Equipped = false;
                }
            }

            target.Equipped = true;
            return true;
        }

        public static bool EnhanceItem(PlayerProfileData profile, string uid)
        {
            if (profile == null) return false;
            GearItemData item = profile.Inventory.Find(x => x.Uid == uid);
            if (item == null || item.Level >= MaxGearLevel) return false;

            int cost = GetEnhanceCost(item);
            if (profile.Gold < cost) return false;

            profile.Gold -= cost;
            item.Level++;
            return true;
        }

        public static int SalvageItem(PlayerProfileData profile, string uid)
        {
            if (profile == null) return 0;
            int idx = profile.Inventory.FindIndex(x => x.Uid == uid);
            if (idx < 0 || profile.Inventory[idx].Equipped) return 0;

            int refund = GetSalvageGold(profile.Inventory[idx]);
            profile.Inventory.RemoveAt(idx);
            profile.Gold += refund;
            return refund;
        }

        /// <summary>
        /// Merges 3 items sharing the exact same (Slot, Rarity) into 1 item of (Rarity + 1),
        /// preserving equipped status & highest enhancement level.
        /// </summary>
        public static GearItemData TryMergeThreeOfKind(PlayerProfileData profile, GearSlot slot, GearRarity rarity)
        {
            if (profile == null || rarity >= GearRarity.Legendary) return null;

            var matches = new List<GearItemData>(4);
            for (int i = 0; i < profile.Inventory.Count; i++)
            {
                GearItemData g = profile.Inventory[i];
                if (g.Slot == slot && g.Rarity == rarity) matches.Add(g);
                if (matches.Count == 3) break;
            }

            if (matches.Count < 3) return null;

            bool wasEquipped = false;
            int maxLv = 1;
            for (int i = 0; i < 3; i++)
            {
                if (matches[i].Equipped) wasEquipped = true;
                if (matches[i].Level > maxLv) maxLv = matches[i].Level;
                profile.Inventory.Remove(matches[i]);
            }

            GearItemData upgraded = CreateGearItem(profile, slot, rarity + 1);
            upgraded.Level = maxLv;
            upgraded.Equipped = wasEquipped;
            profile.Inventory.Add(upgraded);
            return upgraded;
        }

        public static int CountMergeCandidates(PlayerProfileData profile, GearSlot slot, GearRarity rarity)
        {
            if (profile == null || rarity >= GearRarity.Legendary) return 0;
            int count = 0;
            for (int i = 0; i < profile.Inventory.Count; i++)
            {
                if (profile.Inventory[i].Slot == slot && profile.Inventory[i].Rarity == rarity) count++;
            }

            return count;
        }

        // --- PERMANENT ARMORY TALENTS ---

        public static int GetTalentCost(int currentLevel)
        {
            return 90 + (currentLevel * 75) + (currentLevel * currentLevel * 20);
        }

        public static bool UpgradeTalent(PlayerProfileData profile, TalentKind kind)
        {
            if (profile == null) return false;
            NormalizeProfile(profile);
            int idx = (int)kind;
            int lv = profile.TalentLevels[idx];
            if (lv >= MaxTalentLevel) return false;

            int cost = GetTalentCost(lv);
            if (profile.Gold < cost) return false;

            profile.Gold -= cost;
            profile.TalentLevels[idx] = lv + 1;
            return true;
        }

        public static MetaStatBonuses ComputeMetaBonuses(PlayerProfileData profile)
        {
            if (profile == null) return new MetaStatBonuses(0, 0, 0, 0, 0, 0, 0, 0, 100);
            NormalizeProfile(profile);

            float dmg = (profile.CommanderLevel - 1) * 1.2f + (profile.TalentLevels[(int)TalentKind.AttackCore] * 3.0f);
            float hp = (profile.CommanderLevel - 1) * 8f + (profile.TalentLevels[(int)TalentKind.ReactiveHull] * 14f);
            float armor = profile.TalentLevels[(int)TalentKind.ReactiveHull] * 2.5f;
            float speed = profile.TalentLevels[(int)TalentKind.OverclockEngine] * 0.25f;
            float crit = profile.TalentLevels[(int)TalentKind.CritMatrix] * 0.03f;
            float ult = profile.TalentLevels[(int)TalentKind.OverclockEngine] * 0.05f;
            float pet = profile.TalentLevels[(int)TalentKind.AxieBond] * 0.14f;
            float goldMult = (profile.TalentLevels[(int)TalentKind.GreedScanner] * 0.10f) + (profile.HasPremiumPass ? 0.25f : 0f);

            for (int i = 0; i < profile.Inventory.Count; i++)
            {
                GearItemData g = profile.Inventory[i];
                if (!g.Equipped) continue;
                float stat = GetGearPrimaryStat(g);
                switch (g.Slot)
                {
                    case GearSlot.Weapon:
                        dmg += stat;
                        crit += 0.02f * ((int)g.Rarity + 1);
                        break;
                    case GearSlot.Armor:
                        hp += stat;
                        break;
                    case GearSlot.Helm:
                        ult += stat;
                        dmg += 1.5f * ((int)g.Rarity + 1);
                        break;
                    case GearSlot.Shield:
                        armor += stat;
                        hp += 8f * ((int)g.Rarity + 1);
                        break;
                }
            }

            int cp = 100
                + (int)MathF.Round(dmg * 11f)
                + (int)MathF.Round(hp * 1.2f)
                + (int)MathF.Round(armor * 4.5f)
                + (int)MathF.Round(crit * 260f)
                + (int)MathF.Round(pet * 120f)
                + (profile.CommanderLevel * 15);

            return new MetaStatBonuses(dmg, hp, armor, crit, speed, ult, pet, goldMult, cp);
        }

        // --- GACHA SUPPLY CHESTS (WITH PITY) ---

        public static GearItemData OpenStandardChest(PlayerProfileData profile, double roll01, int slotRoll0to3)
        {
            if (profile == null) return null;
            if (profile.StandardChestKeys > 0)
            {
                profile.StandardChestKeys--;
            }
            else if (profile.Gold >= StandardChestGoldCost)
            {
                profile.Gold -= StandardChestGoldCost;
            }
            else
            {
                return null;
            }

            GearRarity rarity = roll01 < 0.02 ? GearRarity.Legendary
                : (roll01 < 0.10 ? GearRarity.Epic
                : (roll01 < 0.38 ? GearRarity.Rare : GearRarity.Common));
            GearSlot slot = (GearSlot)(SysMath.Abs(slotRoll0to3) % 4);
            GearItemData item = CreateGearItem(profile, slot, rarity);
            profile.Inventory.Add(item);
            return item;
        }

        public static GearItemData OpenMythicChest(PlayerProfileData profile, double roll01, int slotRoll0to3)
        {
            if (profile == null || profile.Gems < MythicChestGemCost) return null;
            profile.Gems -= MythicChestGemCost;
            profile.MythicPityCounter++;

            GearRarity rarity;
            if (profile.MythicPityCounter >= MythicPityThreshold)
            {
                rarity = roll01 < 0.25 ? GearRarity.Legendary : GearRarity.Epic;
                profile.MythicPityCounter = 0;
            }
            else
            {
                rarity = roll01 < 0.12 ? GearRarity.Legendary
                    : (roll01 < 0.50 ? GearRarity.Epic : GearRarity.Rare);
                if (rarity >= GearRarity.Epic) profile.MythicPityCounter = 0;
            }

            GearSlot slot = (GearSlot)(SysMath.Abs(slotRoll0to3) % 4);
            GearItemData item = CreateGearItem(profile, slot, rarity);
            profile.Inventory.Add(item);
            return item;
        }

        // --- DAILY MISSIONS & 10-TIER SEASON PASS ---

        public static void RecordRunMissions(PlayerProfileData profile, int kills, int bestCombo, int bossesKilled, bool stageCleared)
        {
            if (profile == null) return;
            NormalizeProfile(profile);
            for (int i = 0; i < profile.DailyMissions.Count; i++)
            {
                MissionProgressData m = profile.DailyMissions[i];
                if (m.Claimed) continue;
                switch (m.Kind)
                {
                    case MissionKind.DefeatEnemies: m.Current = SysMath.Min(m.Target, m.Current + kills); break;
                    case MissionKind.ReachCombo: m.Current = SysMath.Min(m.Target, SysMath.Max(m.Current, bestCombo)); break;
                    case MissionKind.DefeatBoss: m.Current = SysMath.Min(m.Target, m.Current + bossesKilled); break;
                    case MissionKind.ClearStage: if (stageCleared) m.Current = SysMath.Min(m.Target, m.Current + 1); break;
                }
            }
        }

        public static bool ClaimMission(PlayerProfileData profile, MissionKind kind)
        {
            if (profile == null) return false;
            NormalizeProfile(profile);
            MissionProgressData m = profile.DailyMissions.Find(x => x.Kind == kind);
            if (m == null || m.Claimed || m.Current < m.Target) return false;

            m.Claimed = true;
            profile.Gold += m.GoldReward;
            profile.Gems += m.GemReward;
            profile.SeasonPassXp += m.PassXpReward;
            return true;
        }

        public static bool ClaimSeasonPassTier(PlayerProfileData profile, int tier, bool premiumTrack, out string rewardSummary)
        {
            rewardSummary = string.Empty;
            if (profile == null || tier < 1 || tier > MaxSeasonPassTier) return false;
            NormalizeProfile(profile);
            if (GetSeasonPassTier(profile) < tier) return false;

            if (premiumTrack)
            {
                if (!profile.HasPremiumPass || profile.ClaimedPremiumPassTiers.Contains(tier)) return false;
                profile.ClaimedPremiumPassTiers.Add(tier);
                if (tier == 5 || tier == 10)
                {
                    GearRarity r = tier == 10 ? GearRarity.Legendary : GearRarity.Epic;
                    GearItemData gear = CreateGearItem(profile, tier == 10 ? GearSlot.Weapon : GearSlot.Armor, r);
                    profile.Inventory.Add(gear);
                    profile.Gems += 60;
                    rewardSummary = $"{gear.Rarity} {gear.Name} + 60 Gems";
                }
                else
                {
                    int gems = 35 + (tier * 5);
                    profile.Gems += gems;
                    profile.Gold += 180;
                    rewardSummary = $"+{gems} Gems & +180 Gold";
                }

                return true;
            }
            else
            {
                if (profile.ClaimedFreePassTiers.Contains(tier)) return false;
                profile.ClaimedFreePassTiers.Add(tier);
                if (tier % 3 == 0)
                {
                    profile.StandardChestKeys++;
                    rewardSummary = "+1 Standard Chest Key";
                }
                else
                {
                    int gold = 140 + (tier * 25);
                    profile.Gold += gold;
                    rewardSummary = $"+{gold} Gold";
                }

                return true;
            }
        }

        // --- POST-RUN SETTLEMENT ---

        public static RunSummaryReward SettleRun(
            PlayerProfileData profile, int stageIndex, bool victory,
            int kills, int score, int bestCombo, int bossesKilled, double dropRoll01, int slotRoll0to3)
        {
            NormalizeProfile(profile);
            StageDefinition st = Stages[SysMath.Clamp(stageIndex, 0, Stages.Length - 1)];
            MetaStatBonuses bonuses = ComputeMetaBonuses(profile);

            int baseGold = (kills * 4) + (bossesKilled * 110) + (victory ? st.ClearGoldBonus : 0);
            int goldEarned = (int)MathF.Round(baseGold * st.LootMultiplier * (1f + bonuses.BonusGoldMult));
            int gemsEarned = (bossesKilled * 15) + (victory ? st.ClearGemBonus : (kills >= 20 ? 8 : 2));
            int cmdXp = 35 + (kills * 2) + (bossesKilled * 45) + (victory ? 120 : 0);
            int passXp = 30 + kills + (bossesKilled * 30) + (victory ? 80 : 0);

            profile.Gold += goldEarned;
            profile.Gems += gemsEarned;
            profile.SeasonPassXp += passXp;
            profile.TotalRuns++;
            profile.TotalKills += kills;
            if (score > profile.BestScore) profile.BestScore = score;
            if (bestCombo > profile.BestCombo) profile.BestCombo = bestCombo;

            if (victory && profile.HighestStageCleared < stageIndex + 1)
            {
                profile.HighestStageCleared = SysMath.Min(Stages.Length - 1, stageIndex + 1);
            }

            bool leveledUp = false;
            profile.CommanderXp += cmdXp;
            while (profile.CommanderXp >= CommanderXpRequired(profile.CommanderLevel))
            {
                profile.CommanderXp -= CommanderXpRequired(profile.CommanderLevel);
                profile.CommanderLevel++;
                profile.Gems += 15;
                leveledUp = true;
            }

            GearItemData dropped = null;
            if (victory || bossesKilled > 0 || kills >= 15)
            {
                GearRarity rarity = (victory && stageIndex >= 2 && dropRoll01 < 0.35) ? GearRarity.Epic
                    : ((victory || bossesKilled > 0) && dropRoll01 < 0.65 ? GearRarity.Rare : GearRarity.Common);
                dropped = CreateGearItem(profile, (GearSlot)(SysMath.Abs(slotRoll0to3) % 4), rarity);
                profile.Inventory.Add(dropped);
            }

            RecordRunMissions(profile, kills, bestCombo, bossesKilled, victory);
            return new RunSummaryReward(victory, goldEarned, gemsEarned, cmdXp, passXp, leveledUp, dropped);
        }

        // --- MONETIZATION STOREFRONT (SANDBOX / IAP READY) ---

        public static bool ProcessStorePurchase(PlayerProfileData profile, string skuId, string utcIsoNow, out string summary)
        {
            summary = string.Empty;
            if (profile == null || string.IsNullOrEmpty(skuId)) return false;
            NormalizeProfile(profile);

            StoreSkuDefinition? found = null;
            for (int i = 0; i < StoreCatalog.Length; i++)
            {
                if (string.Equals(StoreCatalog[i].SkuId, skuId, StringComparison.Ordinal))
                {
                    found = StoreCatalog[i];
                    break;
                }
            }

            if (!found.HasValue) return false;
            StoreSkuDefinition sku = found.Value;

            if (sku.SkuId == "starter_pack_199" && profile.StarterPackPurchased) return false;
            if (sku.SkuId == "season_pass_499" && profile.HasPremiumPass) return false;

            profile.Gold += sku.GrantGold;
            profile.Gems += sku.GrantGems;
            if (sku.GrantPremiumPass) profile.HasPremiumPass = true;
            if (sku.SkuId == "starter_pack_199") profile.StarterPackPurchased = true;
            if (sku.GrantEpicWeapon)
            {
                GearItemData epic = CreateGearItem(profile, GearSlot.Weapon, GearRarity.Epic);
                profile.Inventory.Add(epic);
            }

            profile.Receipts.Add(new PurchaseReceiptData
            {
                SkuId = sku.SkuId,
                TimestampUtc = utcIsoNow ?? "2026-12-24T00:00:00Z",
                PriceLabel = sku.PriceLabel
            });

            summary = $"Unlocked {sku.Title}!";
            return true;
        }
    }
}
