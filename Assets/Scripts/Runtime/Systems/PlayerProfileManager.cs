using System;
using UnityEngine;
using VanguardArena.Core.Meta;

namespace VanguardArena.Runtime.Systems
{
    /// <summary>
    /// Persistent Live-Ops profile service backed by PlayerPrefs JSON (IndexedDB on WebGL).
    /// Mediates Inventory/Forge, Armory Talents, Gacha Supply Chests, Daily Missions,
    /// 10-Tier Season Pass, and Sandbox Storefront purchases cleanly via Pure C# Core services.
    /// </summary>
    public sealed class PlayerProfileManager
    {
        private const string SaveKey = "VanguardArena_LiveOps_Profile_v1";

        private PlayerProfileData _profile;
        public PlayerProfileData Profile
        {
            get
            {
                if (_profile == null) LoadOrCreate();
                return _profile;
            }
        }
        public MetaStatBonuses CurrentBonuses => MetaProgressionService.ComputeMetaBonuses(Profile);

        public event Action ProfileChanged;

        public void LoadOrCreate()
        {
            string raw = PlayerPrefs.GetString(SaveKey, string.Empty);
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    _profile = JsonUtility.FromJson<PlayerProfileData>(raw);
                    if (_profile != null && _profile.SchemaVersion >= 1)
                    {
                        MetaProgressionService.NormalizeProfile(_profile);
                        return;
                    }
                }
                catch
                {
                    // Fall back to fresh starter profile if storage is malformed
                }
            }

            _profile = MetaProgressionService.CreateStarterProfile();
            Save();
        }

        public void Save()
        {
            if (_profile == null) return;
            try
            {
                string json = JsonUtility.ToJson(_profile);
                PlayerPrefs.SetString(SaveKey, json);
                PlayerPrefs.Save();
            }
            catch
            {
                // Non-fatal in private browsing storage quotas
            }
        }

        public void ResetProfile()
        {
            _profile = MetaProgressionService.CreateStarterProfile();
            Save();
            NotifyChanged();
        }

        public void SetSquadSelection(int stageIdx, int tankIdx, int axieIdx, int mapIdx)
        {
            _profile.SelectedStageIndex = Mathf.Clamp(stageIdx, 0, MetaProgressionService.Stages.Length - 1);
            _profile.SelectedTankIndex = Mathf.Clamp(tankIdx, 0, 2);
            _profile.SelectedAxieIndex = Mathf.Clamp(axieIdx, 0, 3);
            _profile.SelectedMapIndex = Mathf.Clamp(mapIdx, 0, 1);
            Save();
            NotifyChanged();
        }

        public bool Equip(string uid)
        {
            if (!MetaProgressionService.EquipItem(_profile, uid)) return false;
            Save();
            NotifyChanged();
            return true;
        }

        public bool Enhance(string uid)
        {
            if (!MetaProgressionService.EnhanceItem(_profile, uid)) return false;
            Save();
            NotifyChanged();
            return true;
        }

        public int Salvage(string uid)
        {
            int gold = MetaProgressionService.SalvageItem(_profile, uid);
            if (gold <= 0) return 0;
            Save();
            NotifyChanged();
            return gold;
        }

        public GearItemData Merge(GearSlot slot, GearRarity rarity)
        {
            GearItemData item = MetaProgressionService.TryMergeThreeOfKind(_profile, slot, rarity);
            if (item == null) return null;
            Save();
            NotifyChanged();
            return item;
        }

        public bool UpgradeTalent(TalentKind kind)
        {
            if (!MetaProgressionService.UpgradeTalent(_profile, kind)) return false;
            Save();
            NotifyChanged();
            return true;
        }

        public GearItemData OpenStandardChest()
        {
            GearItemData item = MetaProgressionService.OpenStandardChest(_profile, UnityEngine.Random.value, UnityEngine.Random.Range(0, 4));
            if (item == null) return null;
            Save();
            NotifyChanged();
            return item;
        }

        public GearItemData OpenMythicChest()
        {
            GearItemData item = MetaProgressionService.OpenMythicChest(_profile, UnityEngine.Random.value, UnityEngine.Random.Range(0, 4));
            if (item == null) return null;
            Save();
            NotifyChanged();
            return item;
        }

        public bool ClaimMission(MissionKind kind)
        {
            if (!MetaProgressionService.ClaimMission(_profile, kind)) return false;
            Save();
            NotifyChanged();
            return true;
        }

        public bool ClaimSeasonPassTier(int tier, bool premium, out string summary)
        {
            if (!MetaProgressionService.ClaimSeasonPassTier(_profile, tier, premium, out summary)) return false;
            Save();
            NotifyChanged();
            return true;
        }

        public bool PurchaseStoreSku(string skuId, out string summary)
        {
            string utc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            if (!MetaProgressionService.ProcessStorePurchase(_profile, skuId, utc, out summary)) return false;
            Save();
            NotifyChanged();
            return true;
        }

        public RunSummaryReward SettleRun(int stageIdx, bool victory, int kills, int score, int bestCombo, int bossesKilled)
        {
            RunSummaryReward reward = MetaProgressionService.SettleRun(
                _profile, stageIdx, victory, kills, score, bestCombo, bossesKilled,
                UnityEngine.Random.value, UnityEngine.Random.Range(0, 4));
            Save();
            NotifyChanged();
            return reward;
        }

        private void NotifyChanged() => ProfileChanged?.Invoke();
    }
}
