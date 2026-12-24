using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using VanguardArena.Core.Meta;
using VanguardArena.Runtime.Audio;
using VanguardArena.Runtime.Rendering;
using VanguardArena.Runtime.Systems;

namespace VanguardArena.Runtime.UI
{
    /// <summary>
    /// Full-featured 5-Tab Production Live-Ops Hub:
    /// 1) Campaign & Squad Deploy (4 Stages, 3 Bang Bang Tanks, 4 Sky Mavis Axie Companions)
    /// 2) Inventory & Forge (4 RPG Slots, 12-Slot Bag, Equip, Enhance +1..+10, 3-to-1 Merge, Salvage)
    /// 3) Armory Talents (6 Permanent Stat Upgrades Lv 0..10)
    /// 4) Shop & Supply Chests (Standard Gold Chest, Mythic Gem Chest w/ 5-Pull Pity, Sandbox IAP Store)
    /// 5) Daily Missions & 10-Tier Season Pass (Free & Premium Tracks)
    /// </summary>
    public sealed class LiveOpsHubController : MonoBehaviour
    {
        private GameManager _game;
        private PlayerProfileManager _pm;
        private BangBangAtlasLibrary _atlas;
        private Font _font;
        private Sprite _white;

        private GameObject _hubRoot;
        private int _activeTab;
        private string _selectedBagUid;

        // Top account header
        private Text _cmdLevelText;
        private Image _cmdXpFill;
        private Text _cpBadgeText;
        private Text _goldText;
        private Text _gemText;
        private Text _keyText;
        private Text _passBadgeText;
        private Text _toastText;

        // Navigation tab buttons & pages
        private readonly Image[] _tabBgs = new Image[5];
        private readonly GameObject[] _tabPages = new GameObject[5];

        // Tab 0: Deploy (Stages, Tanks, Axies)
        private readonly Image[] _stageBgs = new Image[4];
        private readonly Outline[] _stageOutlines = new Outline[4];
        private readonly Text[] _stageSubTexts = new Text[4];
        private readonly Image[] _tankBgs = new Image[3];
        private readonly Outline[] _tankOutlines = new Outline[3];
        private readonly Image[] _axieBgs = new Image[4];
        private readonly Outline[] _axieOutlines = new Outline[4];

        // Tab 1: Inventory & Forge
        private readonly Image[] _equipSlotBgs = new Image[4];
        private readonly Outline[] _equipSlotOutlines = new Outline[4];
        private readonly Image[] _equipSlotIcons = new Image[4];
        private readonly Text[] _equipSlotTexts = new Text[4];
        private Text _totalStatsText;

        private const int BagSlotCount = 12;
        private readonly GameObject[] _bagSlotGos = new GameObject[BagSlotCount];
        private readonly Image[] _bagSlotBgs = new Image[BagSlotCount];
        private readonly Outline[] _bagSlotOutlines = new Outline[BagSlotCount];
        private readonly Image[] _bagSlotIcons = new Image[BagSlotCount];
        private readonly Text[] _bagSlotLabels = new Text[BagSlotCount];
        private readonly string[] _bagSlotUids = new string[BagSlotCount];

        private Image _inspectorIcon;
        private Text _inspectorTitle;
        private Text _inspectorDesc;
        private Button _equipBtn;
        private Text _equipBtnText;
        private Button _enhanceBtn;
        private Text _enhanceBtnText;
        private Button _mergeBtn;
        private Text _mergeBtnText;
        private Button _salvageBtn;
        private Text _salvageBtnText;

        // Tab 2: Armory Talents (6)
        private readonly Text[] _talentLevelTexts = new Text[6];
        private readonly Image[] _talentFillBars = new Image[6];
        private readonly Text[] _talentBtnTexts = new Text[6];
        private readonly Image[] _talentBtnBgs = new Image[6];

        // Tab 3: Shop & Chests
        private Text _stdChestBtnText;
        private Text _mythicPityText;
        private Image _lootPreviewIcon;
        private Text _lootPreviewText;
        private readonly Text[] _storeBtnTexts = new Text[5];
        private readonly Image[] _storeBtnBgs = new Image[5];

        // Tab 4: Missions & Season Pass
        private readonly Text[] _missionTitleTexts = new Text[4];
        private readonly Image[] _missionFillBars = new Image[4];
        private readonly Text[] _missionBtnTexts = new Text[4];
        private readonly Image[] _missionBtnBgs = new Image[4];
        private Text _passHeaderText;
        private Image _passXpFill;
        private readonly Text[] _passFreeBtnTexts = new Text[5];
        private readonly Image[] _passFreeBtnBgs = new Image[5];
        private readonly Text[] _passVipBtnTexts = new Text[5];
        private readonly Image[] _passVipBtnBgs = new Image[5];

        private static readonly Color PanelDark = new Color(0.05f, 0.08f, 0.14f, 0.96f);
        private static readonly Color CardIdle = new Color(0.10f, 0.14f, 0.22f, 0.97f);
        private static readonly Color CardSelected = new Color(0.14f, 0.34f, 0.54f, 0.98f);
        private static readonly Color GoldAccent = new Color(1.0f, 0.82f, 0.28f, 1f);
        private static readonly Color BtnGreen = new Color(0.14f, 0.56f, 0.34f, 1f);
        private static readonly Color BtnBlue = new Color(0.16f, 0.42f, 0.72f, 1f);
        private static readonly Color BtnOrange = new Color(0.88f, 0.42f, 0.12f, 1f);
        private static readonly Color BtnPurple = new Color(0.50f, 0.22f, 0.76f, 1f);
        private static readonly Color BtnMuted = new Color(0.18f, 0.22f, 0.30f, 1f);

        public void Initialize(RectTransform canvasRoot, GameManager game, Font font, Sprite whiteSprite)
        {
            _game = game;
            _pm = game.ProfileManager;
            _atlas = game.Atlas;
            _font = font;
            _white = whiteSprite;

            BuildHubHierarchy(canvasRoot);
            _pm.ProfileChanged += RefreshAll;
            SelectTab(0);
            RefreshAll();
        }

        private void OnDestroy()
        {
            if (_pm != null) _pm.ProfileChanged -= RefreshAll;
        }

        public void SetVisible(bool visible)
        {
            if (_hubRoot != null) _hubRoot.SetActive(visible);
            if (visible) RefreshAll();
        }

        public void SelectTab(int tabIdx)
        {
            _activeTab = Mathf.Clamp(tabIdx, 0, _tabPages.Length - 1);
            for (int i = 0; i < _tabPages.Length; i++)
            {
                if (_tabPages[i] != null) _tabPages[i].SetActive(i == _activeTab);
                if (_tabBgs[i] != null) _tabBgs[i].color = i == _activeTab ? new Color(0.16f, 0.44f, 0.72f, 1f) : new Color(0.09f, 0.13f, 0.21f, 1f);
            }

            RefreshAll();
        }

        private void ShowToast(string msg)
        {
            if (_toastText != null) _toastText.text = msg;
        }

        private void BuildHubHierarchy(RectTransform root)
        {
            RectTransform frame = CreatePanel(root, "LiveOpsHubModal", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1260f, 792f), PanelDark);
            frame.pivot = new Vector2(0.5f, 0.5f);
            AddOutline(frame.gameObject, new Color(0.24f, 0.44f, 0.68f, 0.85f), 2f);
            _hubRoot = frame.gameObject;

            BuildTopAccountBar(frame);
            BuildNavTabs(frame);

            RectTransform contentArea = CreatePanel(frame, "TabContentArea", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -114f), new Vector2(1224f, 636f), new Color(0.07f, 0.10f, 0.17f, 0.92f));

            _tabPages[0] = BuildDeployPage(contentArea);
            _tabPages[1] = BuildInventoryPage(contentArea);
            _tabPages[2] = BuildTalentsPage(contentArea);
            _tabPages[3] = BuildShopPage(contentArea);
            _tabPages[4] = BuildMissionsPassPage(contentArea);

            // Bottom status toast bar
            RectTransform toastBar = CreatePanel(frame, "ToastBar", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -756f), new Vector2(1224f, 26f), new Color(0.08f, 0.12f, 0.20f, 0.95f));
            _toastText = CreateText(toastBar, "ToastTxt",
                "Welcome Commander! Equip Gear, Upgrade Talents, Open Lunacia Chests, or Press [ENTER] to Deploy.",
                12, TextAnchor.MiddleCenter, new Color(0.76f, 0.92f, 1f, 1f), Vector2.zero, new Vector2(1224f, 26f), FontStyle.Bold);
        }

        private void BuildTopAccountBar(RectTransform parent)
        {
            RectTransform bar = CreatePanel(parent, "TopAccountBar", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, 0f), new Vector2(1260f, 60f), new Color(0.04f, 0.06f, 0.11f, 1f));

            CreateText(bar, "Brand", "VANGUARD ARENA", 20, TextAnchor.MiddleLeft, GoldAccent,
                new Vector2(20f, -6f), new Vector2(230f, 28f), FontStyle.Bold);
            CreateText(bar, "SubBrand", "BANG BANG × SKY MAVIS LUNACIA", 10, TextAnchor.MiddleLeft, new Color(0.56f, 0.80f, 0.96f, 1f),
                new Vector2(20f, -34f), new Vector2(230f, 18f), FontStyle.Bold);

            // Commander Level + XP
            _cmdLevelText = CreateText(bar, "CmdLv", "CMD LV.1", 13, TextAnchor.MiddleLeft, Color.white,
                new Vector2(262f, -10f), new Vector2(140f, 20f), FontStyle.Bold);
            _cmdXpFill = CreateBar(bar, "CmdXpBar", new Vector2(262f, -34f), new Vector2(150f, 12f),
                new Color(0.14f, 0.18f, 0.28f, 1f), new Color(0.24f, 0.84f, 0.56f, 1f));

            // Combat Power Badge
            RectTransform cpPanel = CreatePanel(bar, "CpBadge", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(430f, -12f), new Vector2(146f, 36f), new Color(0.14f, 0.22f, 0.36f, 1f));
            AddOutline(cpPanel.gameObject, GoldAccent, 1.2f);
            _cpBadgeText = CreateText(cpPanel, "CpTxt", "CP 150", 14, TextAnchor.MiddleCenter, GoldAccent,
                Vector2.zero, new Vector2(146f, 36f), FontStyle.Bold);

            // Pass Status Badge
            RectTransform passPanel = CreatePanel(bar, "PassBadge", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(588f, -12f), new Vector2(144f, 36f), new Color(0.20f, 0.14f, 0.30f, 1f));
            _passBadgeText = CreateText(passPanel, "PassTxt", "PASS T1", 12, TextAnchor.MiddleCenter, new Color(0.92f, 0.78f, 1f, 1f),
                Vector2.zero, new Vector2(144f, 36f), FontStyle.Bold);

            // Currency Pills (Gold, Gems, Chest Keys)
            RectTransform goldPill = CreatePanel(bar, "GoldPill", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(752f, -12f), new Vector2(138f, 36f), new Color(0.14f, 0.14f, 0.18f, 1f));
            CreateLeftIcon(goldPill, _atlas.GoldIcon, new Vector2(8f, -6f), new Vector2(24f, 24f));
            _goldText = CreateText(goldPill, "GoldVal", "360", 14, TextAnchor.MiddleLeft, new Color(1f, 0.86f, 0.30f, 1f),
                new Vector2(38f, 0f), new Vector2(96f, 36f), FontStyle.Bold);

            RectTransform gemPill = CreatePanel(bar, "GemPill", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(900f, -12f), new Vector2(132f, 36f), new Color(0.12f, 0.15f, 0.22f, 1f));
            CreateLeftIcon(gemPill, _atlas.GemIcon, new Vector2(8f, -6f), new Vector2(24f, 24f));
            _gemText = CreateText(gemPill, "GemVal", "120", 14, TextAnchor.MiddleLeft, new Color(0.45f, 0.90f, 1f, 1f),
                new Vector2(38f, 0f), new Vector2(90f, 36f), FontStyle.Bold);

            RectTransform keyPill = CreatePanel(bar, "KeyPill", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(1042f, -12f), new Vector2(100f, 36f), new Color(0.14f, 0.16f, 0.22f, 1f));
            _keyText = CreateText(keyPill, "KeyVal", "KEYS: 1", 12, TextAnchor.MiddleCenter, new Color(0.95f, 0.84f, 0.52f, 1f),
                Vector2.zero, new Vector2(100f, 36f), FontStyle.Bold);

            CreateActionButton(bar, "ResetSaveBtn", "RESET", new Vector2(1154f, -14f), new Vector2(88f, 32f),
                new Color(0.32f, 0.14f, 0.18f, 1f), () =>
                {
                    _pm.ResetProfile();
                    _selectedBagUid = null;
                    ShowToast("Profile reset to fresh starter kit.");
                }, 11);
        }

        private void BuildNavTabs(RectTransform parent)
        {
            string[] labels = { "1. DEPLOY & CAMPAIGN", "2. INVENTORY & FORGE", "3. ARMORY UPGRADES", "4. SHOP & CHESTS", "5. MISSIONS & PASS" };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                float x = 18f + (i * 246f);
                RectTransform btnRect = CreatePanel(parent, $"Tab_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -66f), new Vector2(240f, 40f), CardIdle);
                _tabBgs[i] = btnRect.GetComponent<Image>();
                var btn = btnRect.gameObject.AddComponent<Button>();
                btn.targetGraphic = _tabBgs[i];
                btn.onClick.AddListener(() => SelectTab(idx));
                CreateText(btnRect, "Lbl", labels[i], 13, TextAnchor.MiddleCenter, Color.white,
                    Vector2.zero, new Vector2(240f, 40f), FontStyle.Bold);
            }
        }

        // ==================== TAB 0: CAMPAIGN & SQUAD DEPLOY ====================

        private GameObject BuildDeployPage(RectTransform parent)
        {
            RectTransform page = CreatePanel(parent, "Page_Deploy", new Vector2(0f, 1f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(1224f, 636f), Color.clear);

            // Row 1: 4 Campaign Stages
            CreateText(page, "H1", "CAMPAIGN STAGE (CLEAR STAGES TO UNLOCK HIGHER LOOT MULTIPLIERS)", 12, TextAnchor.MiddleLeft,
                new Color(0.56f, 0.86f, 1f, 1f), new Vector2(18f, -10f), new Vector2(1188f, 20f), FontStyle.Bold);

            for (int s = 0; s < 4; s++)
            {
                int stageIdx = s;
                StageDefinition st = MetaProgressionService.Stages[s];
                float x = 18f + (s * 300f);
                RectTransform card = CreatePanel(page, $"Stage_{s}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -34f), new Vector2(288f, 84f), CardIdle);
                _stageBgs[s] = card.GetComponent<Image>();
                _stageOutlines[s] = AddOutline(card.gameObject, GoldAccent, 2f);

                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = _stageBgs[s];
                btn.onClick.AddListener(() =>
                {
                    if (!MetaProgressionService.IsStageUnlocked(_pm.Profile, stageIdx))
                    {
                        ShowToast($"Clear {MetaProgressionService.Stages[stageIdx - 1].Name} first to unlock {st.Name}!");
                        return;
                    }

                    _game.SelectCampaignStage(stageIdx);
                    ShowToast($"Selected {st.Name} ({st.Difficulty}, {st.LootMultiplier:0.0}x Loot).");
                });

                CreateText(card, "Name", st.Name, 14, TextAnchor.MiddleLeft, Color.white,
                    new Vector2(12f, -8f), new Vector2(264f, 22f), FontStyle.Bold);
                _stageSubTexts[s] = CreateText(card, "Sub",
                    $"{st.Difficulty} · {(st.WavesToClear > 0 ? st.WavesToClear + " Waves" : "Endless")} · {st.LootMultiplier:0.0}x Loot\nClear: +{st.ClearGoldBonus}G / +{st.ClearGemBonus} Gems",
                    11, TextAnchor.UpperLeft, new Color(0.76f, 0.88f, 0.98f, 1f),
                    new Vector2(12f, -34f), new Vector2(264f, 44f), FontStyle.Normal);
            }

            // Row 2: 3 Bang Bang Tanks
            CreateText(page, "H2", "BANG BANG TANK & SIGNATURE ULTIMATE [Q]", 12, TextAnchor.MiddleLeft,
                new Color(0.56f, 0.86f, 1f, 1f), new Vector2(18f, -130f), new Vector2(1188f, 20f), FontStyle.Bold);

            TankVisualKind[] tankKinds = { TankVisualKind.Steel, TankVisualKind.FlyingWing, TankVisualKind.Po };
            string[] tankNames = { "STEEL (IRON)", "FLYING WING", "PANDA PO" };
            string[] tankSpecs =
            {
                "Plasma Cannon · [Q] Arc Reactor Nova\nHP 115 | Armor 14 | Crit 20%",
                "Pierce Missiles · [Q] Zero Buster Barrage\nHP 100 | Speed 7.9 | Pierce 2",
                "Bamboo Mortar · [Q] Dragon Warrior Slam\nHP 140 | Armor 24 | High DMG"
            };

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                TankVisualKind kind = tankKinds[i];
                float x = 18f + (i * 400f);
                RectTransform card = CreatePanel(page, $"Tank_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -154f), new Vector2(388f, 176f), CardIdle);
                _tankBgs[i] = card.GetComponent<Image>();
                _tankOutlines[i] = AddOutline(card.gameObject, GoldAccent, 2f);

                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = _tankBgs[i];
                btn.onClick.AddListener(() =>
                {
                    _game.SelectPlayerTank(kind);
                    ShowToast($"Equipped {tankNames[idx]} chassis.");
                });

                BangBangAtlasLibrary.TankSpriteSet set = _atlas.GetTank(kind);
                if (set != null && set.PreviewBody != null)
                {
                    CreateCenteredIcon(card, set.PreviewBody, new Vector2(0f, -48f), new Vector2(82f, 82f));
                    if (set.PreviewTurret != null) CreateCenteredIcon(card, set.PreviewTurret, new Vector2(0f, -48f), new Vector2(62f, 62f));
                }

                CreateText(card, "Name", tankNames[i], 15, TextAnchor.MiddleCenter, Color.white,
                    new Vector2(10f, -96f), new Vector2(368f, 24f), FontStyle.Bold);
                CreateText(card, "Specs", tankSpecs[i], 12, TextAnchor.MiddleCenter, new Color(0.76f, 0.88f, 0.98f, 1f),
                    new Vector2(10f, -122f), new Vector2(368f, 44f), FontStyle.Normal);
            }

            // Row 3: 4 Sky Mavis Axie Companions (+ [E] Active Tactical Skill!)
            CreateText(page, "H3", "SKY MAVIS AXIE COMPANION (ORBITING PET + ACTIVE SKILL [E] + CLASS PASSIVE)", 12, TextAnchor.MiddleLeft,
                GoldAccent, new Vector2(18f, -342f), new Vector2(1188f, 20f), FontStyle.Bold);

            AxieCompanionKind[] axieKinds = { AxieCompanionKind.Buba, AxieCompanionKind.Puffy, AxieCompanionKind.Momo, AxieCompanionKind.Olek };
            string[] axieNames = { "BUBA · BEAST", "PUFFY · AQUATIC", "MOMO · BIRD", "OLEK · PLANT" };
            string[] axieSpecs =
            {
                "[E] Inferno Roar (Might Surge)\nPassive: +15% Crit & Crit DMG",
                "[E] Tidal Freeze (AOE Slow 4s)\nPassive: Cryo Bolts · Fast Boost",
                "[E] Feather Tempest (14 Daggers)\nPassive: +12% Speed & Fire Rate",
                "[E] Verdant Sanctuary (+24 HP)\nPassive: +25 HP · Heal +4/5s"
            };

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                AxieCompanionKind axie = axieKinds[i];
                float x = 18f + (i * 300f);
                RectTransform card = CreatePanel(page, $"Axie_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -366f), new Vector2(288f, 174f), CardIdle);
                _axieBgs[i] = card.GetComponent<Image>();
                _axieOutlines[i] = AddOutline(card.gameObject, GoldAccent, 2f);

                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = _axieBgs[i];
                btn.onClick.AddListener(() =>
                {
                    _game.SelectPlayerAxie(axie);
                    ShowToast($"Assigned {axieNames[idx]} as active squad companion.");
                });

                CreateCenteredIcon(card, _atlas.GetAxiePreview(axie), new Vector2(0f, -46f), new Vector2(78f, 78f));
                Sprite badge = _atlas.GetAxieClassIcon(axie);
                if (badge != null) CreateRightBadgeIcon(card, badge, new Vector2(-10f, -10f), new Vector2(26f, 26f));

                CreateText(card, "Name", axieNames[i], 14, TextAnchor.MiddleCenter, Color.white,
                    new Vector2(8f, -92f), new Vector2(272f, 22f), FontStyle.Bold);
                CreateText(card, "Specs", axieSpecs[i], 11, TextAnchor.MiddleCenter, new Color(0.76f, 0.88f, 0.98f, 1f),
                    new Vector2(8f, -116f), new Vector2(272f, 46f), FontStyle.Normal);
            }

            // Bottom Deploy CTA + Controls strip
            CreateText(page, "CtrlTip", "CONTROLS:  WASD Move  ·  SPACE Boost Dash  ·  E Axie Skill  ·  Q / Right-Click Ultimate  ·  F Aim Mode  ·  F1 Dev Profiler",
                12, TextAnchor.MiddleLeft, new Color(0.68f, 0.82f, 0.94f, 1f), new Vector2(18f, -568f), new Vector2(860f, 44f), FontStyle.Normal);

            CreateActionButton(page, "DeployMissionBtn", "DEPLOY MISSION  [ENTER]",
                new Vector2(896f, -558f), new Vector2(310f, 58f), BtnOrange,
                () => _game.StartRun(), 18);

            return page.gameObject;
        }

        // ==================== TAB 1: INVENTORY & FORGE ====================

        private GameObject BuildInventoryPage(RectTransform parent)
        {
            RectTransform page = CreatePanel(parent, "Page_Inventory", new Vector2(0f, 1f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(1224f, 636f), Color.clear);

            // Left column: 4 Equipped Loadout Slots + Aggregate Stats
            CreateText(page, "EqHeader", "EQUIPPED GEAR LOADOUT", 13, TextAnchor.MiddleLeft, GoldAccent,
                new Vector2(20f, -14f), new Vector2(400f, 22f), FontStyle.Bold);

            string[] slotNames = { "WEAPON", "ARMOR", "HELM", "SHIELD" };
            for (int s = 0; s < 4; s++)
            {
                int slotIdx = s;
                RectTransform slotCard = CreatePanel(page, $"EquipSlot_{s}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(20f, -44f - (s * 94f)), new Vector2(400f, 84f), CardIdle);
                _equipSlotBgs[s] = slotCard.GetComponent<Image>();
                _equipSlotOutlines[s] = AddOutline(slotCard.gameObject, new Color(0.32f, 0.40f, 0.52f, 0.8f), 1.5f);

                var btn = slotCard.gameObject.AddComponent<Button>();
                btn.targetGraphic = _equipSlotBgs[s];
                btn.onClick.AddListener(() =>
                {
                    GearItemData eq = _pm.Profile.Inventory.Find(x => x.Equipped && (int)x.Slot == slotIdx);
                    if (eq != null)
                    {
                        _selectedBagUid = eq.Uid;
                        RefreshInventoryTab();
                    }
                });

                _equipSlotIcons[s] = CreateLeftIcon(slotCard, null, new Vector2(12f, -10f), new Vector2(64f, 64f));
                CreateText(slotCard, "SlotTag", slotNames[s], 10, TextAnchor.MiddleLeft, new Color(0.56f, 0.78f, 0.94f, 1f),
                    new Vector2(88f, -10f), new Vector2(296f, 16f), FontStyle.Bold);
                _equipSlotTexts[s] = CreateText(slotCard, "SlotInfo", "Empty Slot", 13, TextAnchor.UpperLeft, Color.white,
                    new Vector2(88f, -28f), new Vector2(296f, 48f), FontStyle.Bold);
            }

            RectTransform statsBox = CreatePanel(page, "TotalStatsBox", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -428f), new Vector2(400f, 188f), new Color(0.06f, 0.10f, 0.18f, 1f));
            AddOutline(statsBox.gameObject, new Color(0.22f, 0.45f, 0.70f, 0.75f), 1.5f);
            CreateText(statsBox, "StTitle", "TOTAL PERMANENT BONUS (GEAR + TALENTS)", 11, TextAnchor.MiddleLeft, GoldAccent,
                new Vector2(14f, -10f), new Vector2(372f, 20f), FontStyle.Bold);
            _totalStatsText = CreateText(statsBox, "StBody", "", 13, TextAnchor.UpperLeft, new Color(0.86f, 0.95f, 1f, 1f),
                new Vector2(14f, -36f), new Vector2(372f, 144f), FontStyle.Normal);

            // Right column: 12-Slot Bag Grid (4 cols x 3 rows) + Selected Item Forge Inspector
            CreateText(page, "BagHeader", "EQUIPMENT BAG (CLICK AN ITEM TO EQUIP, ENHANCE, MERGE 3-TO-1, OR SALVAGE)", 12, TextAnchor.MiddleLeft,
                new Color(0.56f, 0.86f, 1f, 1f), new Vector2(444f, -14f), new Vector2(760f, 22f), FontStyle.Bold);

            for (int i = 0; i < BagSlotCount; i++)
            {
                int slot = i;
                int col = i % 4;
                int row = i / 4;
                float x = 444f + (col * 192f);
                float y = -44f - (row * 124f);

                RectTransform cell = CreatePanel(page, $"BagCell_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, y), new Vector2(182f, 114f), CardIdle);
                _bagSlotGos[i] = cell.gameObject;
                _bagSlotBgs[i] = cell.GetComponent<Image>();
                _bagSlotOutlines[i] = AddOutline(cell.gameObject, new Color(0.28f, 0.36f, 0.48f, 0.75f), 1.5f);

                var btn = cell.gameObject.AddComponent<Button>();
                btn.targetGraphic = _bagSlotBgs[i];
                btn.onClick.AddListener(() =>
                {
                    if (!string.IsNullOrEmpty(_bagSlotUids[slot]))
                    {
                        _selectedBagUid = _bagSlotUids[slot];
                        RefreshInventoryTab();
                    }
                });

                _bagSlotIcons[i] = CreateCenteredIcon(cell, null, new Vector2(0f, -36f), new Vector2(58f, 58f));
                _bagSlotLabels[i] = CreateText(cell, "Lbl", "", 11, TextAnchor.MiddleCenter, Color.white,
                    new Vector2(6f, -72f), new Vector2(170f, 38f), FontStyle.Bold);
            }

            // Selected Item Forge Inspector Panel
            RectTransform inspector = CreatePanel(page, "GearInspector", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(444f, -428f), new Vector2(758f, 188f), new Color(0.08f, 0.12f, 0.21f, 1f));
            AddOutline(inspector.gameObject, GoldAccent, 1.5f);

            _inspectorIcon = CreateLeftIcon(inspector, null, new Vector2(18f, -20f), new Vector2(88f, 88f));
            _inspectorTitle = CreateText(inspector, "InspTitle", "Select a gear item above", 16, TextAnchor.MiddleLeft, GoldAccent,
                new Vector2(122f, -18f), new Vector2(616f, 26f), FontStyle.Bold);
            _inspectorDesc = CreateText(inspector, "InspDesc", "Equip items to boost Combat Power, enhance with Gold, or merge 3 identical rarity+slot items to evolve!",
                13, TextAnchor.UpperLeft, new Color(0.84f, 0.93f, 1f, 1f), new Vector2(122f, -48f), new Vector2(616f, 56f), FontStyle.Normal);

            _equipBtn = CreateActionButtonWithRef(inspector, "EquipBtn", "EQUIP", new Vector2(18f, -128f), new Vector2(172f, 44f), BtnBlue, out _equipBtnText, OnEquipClicked);
            _enhanceBtn = CreateActionButtonWithRef(inspector, "EnhanceBtn", "ENHANCE", new Vector2(202f, -128f), new Vector2(184f, 44f), BtnGreen, out _enhanceBtnText, OnEnhanceClicked);
            _mergeBtn = CreateActionButtonWithRef(inspector, "MergeBtn", "MERGE 3-TO-1", new Vector2(398f, -128f), new Vector2(176f, 44f), BtnPurple, out _mergeBtnText, OnMergeClicked);
            _salvageBtn = CreateActionButtonWithRef(inspector, "SalvageBtn", "SALVAGE", new Vector2(586f, -128f), new Vector2(154f, 44f), new Color(0.54f, 0.20f, 0.22f, 1f), out _salvageBtnText, OnSalvageClicked);

            return page.gameObject;
        }

        // ==================== TAB 2: PERMANENT ARMORY TALENTS ====================

        private GameObject BuildTalentsPage(RectTransform parent)
        {
            RectTransform page = CreatePanel(parent, "Page_Talents", new Vector2(0f, 1f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(1224f, 636f), Color.clear);

            CreateText(page, "TalHeader", "PERMANENT ARMORY UPGRADES (CARRIES OVER ACROSS ALL CAMPAIGN STAGES & RUNS)", 13, TextAnchor.MiddleLeft,
                GoldAccent, new Vector2(22f, -16f), new Vector2(1180f, 24f), FontStyle.Bold);

            string[] titles = { "ATTACK CORE", "REACTIVE HULL", "OVERCLOCK ENGINE", "CRIT MATRIX", "AXIE BOND", "GREED SCANNER" };
            string[] descs =
            {
                "+3.0 Permanent Base Attack per level.\nScales both Tank cannons and Ultimates.",
                "+14 Max HP and +2.5 Armor per level.\nLets your squad survive Boss volleys.",
                "+0.25 Move Speed and +5% Ult [Q] Charge\nrate per level for faster clears.",
                "+3% Permanent Critical Hit Chance per level.\nSynergizes directly with Buba Beast.",
                "+14% Sky Mavis Axie Companion Damage\nper level across all 4 Axie classes.",
                "+10% Bonus Gold earned from every battle\nand Boss clear for faster Gear forging."
            };
            Sprite[] icons =
            {
                _atlas.GetGearSprite(GearSlot.Weapon, GearRarity.Epic),
                _atlas.GetGearSprite(GearSlot.Armor, GearRarity.Epic),
                _atlas.GetPotion(LunaciaPotionKind.Haste),
                _atlas.GetPotion(LunaciaPotionKind.Might),
                _atlas.GetAxiePreview(AxieCompanionKind.Buba),
                _atlas.GoldIcon
            };

            for (int i = 0; i < 6; i++)
            {
                TalentKind kind = (TalentKind)i;
                int col = i % 3;
                int row = i / 3;
                float x = 22f + (col * 398f);
                float y = -56f - (row * 276f);

                RectTransform card = CreatePanel(page, $"Talent_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, y), new Vector2(382f, 256f), CardIdle);
                AddOutline(card.gameObject, new Color(0.24f, 0.42f, 0.64f, 0.75f), 1.5f);

                CreateLeftIcon(card, icons[i], new Vector2(18f, -18f), new Vector2(68f, 68f));
                CreateText(card, "Title", titles[i], 16, TextAnchor.MiddleLeft, Color.white,
                    new Vector2(98f, -18f), new Vector2(268f, 26f), FontStyle.Bold);
                _talentLevelTexts[i] = CreateText(card, "Lv", "LV 0 / 10", 13, TextAnchor.MiddleLeft, GoldAccent,
                    new Vector2(98f, -48f), new Vector2(268f, 22f), FontStyle.Bold);

                _talentFillBars[i] = CreateBar(card, "Bar", new Vector2(18f, -100f), new Vector2(346f, 14f),
                    new Color(0.14f, 0.18f, 0.28f, 1f), new Color(0.22f, 0.84f, 0.54f, 1f));

                CreateText(card, "Desc", descs[i], 12, TextAnchor.UpperLeft, new Color(0.78f, 0.90f, 0.98f, 1f),
                    new Vector2(18f, -124f), new Vector2(346f, 58f), FontStyle.Normal);

                RectTransform btnPanel = CreatePanel(card, "UpgBtn", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(18f, -194f), new Vector2(346f, 44f), BtnGreen);
                _talentBtnBgs[i] = btnPanel.GetComponent<Image>();
                var btn = btnPanel.gameObject.AddComponent<Button>();
                btn.targetGraphic = _talentBtnBgs[i];
                btn.onClick.AddListener(() =>
                {
                    if (_pm.UpgradeTalent(kind))
                    {
                        _game.PlaySfx(SfxKind.LevelUp, 0.04f, 0.08f);
                        ShowToast($"Upgraded {titles[(int)kind]} to Lv.{_pm.Profile.TalentLevels[(int)kind]}!");
                    }
                    else
                    {
                        ShowToast("Not enough Gold or talent already at max level (Lv.10).");
                    }
                });
                _talentBtnTexts[i] = CreateText(btnPanel, "Lbl", "UPGRADE", 14, TextAnchor.MiddleCenter, Color.white,
                    Vector2.zero, new Vector2(346f, 44f), FontStyle.Bold);
            }

            return page.gameObject;
        }

        // ==================== TAB 3: SHOP, GACHA SUPPLY CHESTS & MONETIZATION ====================

        private GameObject BuildShopPage(RectTransform parent)
        {
            RectTransform page = CreatePanel(parent, "Page_Shop", new Vector2(0f, 1f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(1224f, 636f), Color.clear);

            CreateText(page, "GachaH", "SUPPLY CHESTS (TRANSPARENT DROP RATES & 5-PULL EPIC+ PITY GUARANTEE)", 12, TextAnchor.MiddleLeft,
                GoldAccent, new Vector2(20f, -12f), new Vector2(1184f, 20f), FontStyle.Bold);

            // Standard Chest Card
            RectTransform stdCard = CreatePanel(page, "StdChest", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -38f), new Vector2(382f, 210f), CardIdle);
            AddOutline(stdCard.gameObject, new Color(0.32f, 0.62f, 0.92f, 0.85f), 1.5f);
            CreateLeftIcon(stdCard, _atlas.GetCrate(2005), new Vector2(16f, -18f), new Vector2(72f, 72f));
            CreateText(stdCard, "T", "STANDARD SUPPLY CHEST", 15, TextAnchor.MiddleLeft, Color.white,
                new Vector2(98f, -18f), new Vector2(270f, 24f), FontStyle.Bold);
            CreateText(stdCard, "D", "Rates: 62% Common · 28% Rare\n8% Epic · 2% Legendary\nUses Free Chest Key first!", 11, TextAnchor.UpperLeft,
                new Color(0.76f, 0.88f, 0.98f, 1f), new Vector2(98f, -46f), new Vector2(270f, 64f), FontStyle.Normal);
            _stdChestBtnText = CreateActionButton(stdCard, "OpenStd", "OPEN (150 GOLD)",
                new Vector2(18f, -148f), new Vector2(346f, 44f), BtnBlue, OnOpenStandardChest, 14);

            // Mythic Chest Card (Gem + Pity)
            RectTransform mythCard = CreatePanel(page, "MythChest", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(418f, -38f), new Vector2(388f, 210f), new Color(0.14f, 0.10f, 0.24f, 0.98f));
            AddOutline(mythCard.gameObject, GoldAccent, 2f);
            CreateLeftIcon(mythCard, _atlas.GetGearSprite(GearSlot.Weapon, GearRarity.Legendary), new Vector2(16f, -18f), new Vector2(72f, 72f));
            CreateText(mythCard, "T", "MYTHIC LUNACIA CHEST", 15, TextAnchor.MiddleLeft, GoldAccent,
                new Vector2(98f, -18f), new Vector2(276f, 24f), FontStyle.Bold);
            CreateText(mythCard, "D", "Guaranteed Rare+ Every Pull!\n50% Rare · 38% Epic · 12% Legendary", 11, TextAnchor.UpperLeft,
                new Color(0.92f, 0.84f, 1f, 1f), new Vector2(98f, -46f), new Vector2(276f, 42f), FontStyle.Normal);
            _mythicPityText = CreateText(mythCard, "Pity", "PITY COUNTER: 0 / 5 (EPIC+ GUARANTEED)", 11, TextAnchor.MiddleLeft,
                new Color(0.42f, 0.96f, 0.72f, 1f), new Vector2(18f, -114f), new Vector2(352f, 22f), FontStyle.Bold);
            CreateActionButton(mythCard, "OpenMyth", "OPEN MYTHIC (80 GEMS)",
                new Vector2(18f, -148f), new Vector2(352f, 44f), BtnPurple, OnOpenMythicChest, 14);

            // Live Loot Reveal Showcase Box
            RectTransform lootBox = CreatePanel(page, "LootRevealBox", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(822f, -38f), new Vector2(382f, 210f), new Color(0.08f, 0.11f, 0.18f, 1f));
            AddOutline(lootBox.gameObject, new Color(0.28f, 0.44f, 0.62f, 0.8f), 1.5f);
            CreateText(lootBox, "T", "LAST SUPPLY DROP", 12, TextAnchor.MiddleCenter, new Color(0.62f, 0.86f, 1f, 1f),
                new Vector2(10f, -10f), new Vector2(362f, 20f), FontStyle.Bold);
            _lootPreviewIcon = CreateCenteredIcon(lootBox, _atlas.GetGearSprite(GearSlot.Shield, GearRarity.Rare), new Vector2(0f, -86f), new Vector2(88f, 88f));
            _lootPreviewText = CreateText(lootBox, "Lbl", "Open a Supply Chest to roll new RPG gear!", 13, TextAnchor.MiddleCenter, Color.white,
                new Vector2(14f, -144f), new Vector2(354f, 54f), FontStyle.Bold);

            // Bottom Row: Production F2P Monetization Storefront (5 SKU Cards — Sandbox Checkout Ready)
            CreateText(page, "StoreH", "VANGUARD LIVE-OPS STOREFRONT (SANDBOX IAP & REWARDED AD DEMO — READY FOR UNITY IAP / STRIPE / RONIN)",
                12, TextAnchor.MiddleLeft, new Color(0.56f, 0.88f, 1f, 1f), new Vector2(20f, -264f), new Vector2(1184f, 20f), FontStyle.Bold);

            Sprite[] skuIcons =
            {
                _atlas.GetGearSprite(GearSlot.Weapon, GearRarity.Epic),
                _atlas.GetPotion(LunaciaPotionKind.Energy),
                _atlas.GemIcon,
                _atlas.GemIcon,
                _atlas.GoldIcon
            };

            for (int i = 0; i < MetaProgressionService.StoreCatalog.Length && i < 5; i++)
            {
                int idx = i;
                StoreSkuDefinition sku = MetaProgressionService.StoreCatalog[i];
                float x = 20f + (i * 239f);
                RectTransform card = CreatePanel(page, $"Sku_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -292f), new Vector2(228f, 316f), i <= 1 ? new Color(0.14f, 0.13f, 0.24f, 0.98f) : CardIdle);
                AddOutline(card.gameObject, i <= 1 ? GoldAccent : new Color(0.24f, 0.36f, 0.52f, 0.8f), i <= 1 ? 2f : 1.2f);

                CreateCenteredIcon(card, skuIcons[i], new Vector2(0f, -64f), new Vector2(74f, 74f));
                CreateText(card, "Name", sku.Title, 14, TextAnchor.MiddleCenter, i <= 1 ? GoldAccent : Color.white,
                    new Vector2(10f, -112f), new Vector2(208f, 38f), FontStyle.Bold);
                CreateText(card, "Desc", sku.Description, 12, TextAnchor.UpperCenter, new Color(0.78f, 0.90f, 0.98f, 1f),
                    new Vector2(12f, -158f), new Vector2(204f, 76f), FontStyle.Normal);

                RectTransform buyPanel = CreatePanel(card, "BuyBtn", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(14f, -252f), new Vector2(200f, 44f), sku.IsRewardedAd ? BtnGreen : BtnOrange);
                _storeBtnBgs[i] = buyPanel.GetComponent<Image>();
                var btn = buyPanel.gameObject.AddComponent<Button>();
                btn.targetGraphic = _storeBtnBgs[i];
                btn.onClick.AddListener(() =>
                {
                    if (_pm.PurchaseStoreSku(sku.SkuId, out string summary))
                    {
                        _game.PlaySfx(SfxKind.LevelUp, 0.03f, 0.08f);
                        ShowToast($"[Sandbox Receipt #{_pm.Profile.Receipts.Count}] {summary}");
                    }
                    else
                    {
                        ShowToast($"{sku.Title} is already owned on this account.");
                    }
                });
                _storeBtnTexts[i] = CreateText(buyPanel, "Lbl", sku.PriceLabel, 13, TextAnchor.MiddleCenter, Color.white,
                    Vector2.zero, new Vector2(200f, 44f), FontStyle.Bold);
            }

            return page.gameObject;
        }

        // ==================== TAB 4: DAILY MISSIONS & 10-TIER SEASON PASS ====================

        private GameObject BuildMissionsPassPage(RectTransform parent)
        {
            RectTransform page = CreatePanel(parent, "Page_Missions", new Vector2(0f, 1f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(1224f, 636f), Color.clear);

            // Left Column: 4 Daily Missions
            CreateText(page, "MH", "DAILY MISSIONS (EARN GOLD, GEMS & SEASON PASS XP)", 13, TextAnchor.MiddleLeft,
                GoldAccent, new Vector2(20f, -14f), new Vector2(560f, 22f), FontStyle.Bold);

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                RectTransform card = CreatePanel(page, $"Mission_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(20f, -46f - (i * 140f)), new Vector2(560f, 126f), CardIdle);
                AddOutline(card.gameObject, new Color(0.24f, 0.42f, 0.64f, 0.75f), 1.5f);

                _missionTitleTexts[i] = CreateText(card, "T", "Mission", 14, TextAnchor.UpperLeft, Color.white,
                    new Vector2(16f, -14f), new Vector2(360f, 48f), FontStyle.Bold);
                _missionFillBars[i] = CreateBar(card, "Bar", new Vector2(16f, -78f), new Vector2(360f, 16f),
                    new Color(0.14f, 0.18f, 0.28f, 1f), new Color(0.22f, 0.84f, 0.56f, 1f));

                RectTransform claimPanel = CreatePanel(card, "ClaimBtn", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(394f, -38f), new Vector2(148f, 48f), BtnMuted);
                _missionBtnBgs[i] = claimPanel.GetComponent<Image>();
                var btn = claimPanel.gameObject.AddComponent<Button>();
                btn.targetGraphic = _missionBtnBgs[i];
                btn.onClick.AddListener(() =>
                {
                    if (_pm.Profile.DailyMissions != null && idx < _pm.Profile.DailyMissions.Count)
                    {
                        MissionProgressData m = _pm.Profile.DailyMissions[idx];
                        if (_pm.ClaimMission(m.Kind))
                        {
                            _game.PlaySfx(SfxKind.LevelUp, 0.04f, 0.08f);
                            ShowToast($"Mission Claimed! +{m.GoldReward} Gold, +{m.GemReward} Gems, +{m.PassXpReward} Pass XP.");
                        }
                    }
                });
                _missionBtnTexts[i] = CreateText(claimPanel, "Lbl", "IN PROGRESS", 12, TextAnchor.MiddleCenter, Color.white,
                    Vector2.zero, new Vector2(148f, 48f), FontStyle.Bold);
            }

            // Right Column: 10-Tier Lunacia Season Pass (Display Milestone Tiers 1, 2, 3, 5, 10)
            RectTransform passBox = CreatePanel(page, "PassBox", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(604f, -14f), new Vector2(600f, 596f), new Color(0.08f, 0.10f, 0.18f, 1f));
            AddOutline(passBox.gameObject, GoldAccent, 1.8f);

            _passHeaderText = CreateText(passBox, "PH", "LUNACIA SEASON PASS — TIER 1 / 10", 16, TextAnchor.MiddleLeft,
                GoldAccent, new Vector2(18f, -14f), new Vector2(564f, 26f), FontStyle.Bold);
            _passXpFill = CreateBar(passBox, "PBar", new Vector2(18f, -48f), new Vector2(564f, 16f),
                new Color(0.14f, 0.18f, 0.28f, 1f), new Color(0.72f, 0.36f, 0.98f, 1f));

            int[] tiers = { 1, 2, 3, 5, 10 };
            string[] freeDescs = { "+165 Gold", "+190 Gold", "+1 Chest Key", "+265 Gold", "+390 Gold" };
            string[] vipDescs = { "+40 Gems + 180G", "+45 Gems + 180G", "+50 Gems + 180G", "EPIC ARMOR + 60G", "LEGENDARY WEAPON" };

            for (int r = 0; r < 5; r++)
            {
                int tier = tiers[r];
                RectTransform row = CreatePanel(passBox, $"TierRow_{tier}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(18f, -84f - (r * 98f)), new Vector2(564f, 86f), CardIdle);

                CreateText(row, "TNum", $"TIER\n{tier}", 14, TextAnchor.MiddleCenter, GoldAccent,
                    new Vector2(6f, -10f), new Vector2(66f, 66f), FontStyle.Bold);

                // Free Track button
                RectTransform freeBtnP = CreatePanel(row, "FreeBtn", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(82f, -14f), new Vector2(226f, 58f), BtnMuted);
                _passFreeBtnBgs[r] = freeBtnP.GetComponent<Image>();
                var fBtn = freeBtnP.gameObject.AddComponent<Button>();
                fBtn.targetGraphic = _passFreeBtnBgs[r];
                fBtn.onClick.AddListener(() =>
                {
                    if (_pm.ClaimSeasonPassTier(tier, false, out string msg))
                    {
                        _game.PlaySfx(SfxKind.BuffPickup, 0.04f, 0.08f);
                        ShowToast($"Season Pass Tier {tier} (Free): {msg}");
                    }
                });
                _passFreeBtnTexts[r] = CreateText(freeBtnP, "Lbl", $"FREE: {freeDescs[r]}", 12, TextAnchor.MiddleCenter, Color.white,
                    Vector2.zero, new Vector2(226f, 58f), FontStyle.Bold);

                // VIP Track button
                RectTransform vipBtnP = CreatePanel(row, "VipBtn", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(322f, -14f), new Vector2(226f, 58f), BtnMuted);
                _passVipBtnBgs[r] = vipBtnP.GetComponent<Image>();
                var vBtn = vipBtnP.gameObject.AddComponent<Button>();
                vBtn.targetGraphic = _passVipBtnBgs[r];
                vBtn.onClick.AddListener(() =>
                {
                    if (!_pm.Profile.HasPremiumPass)
                    {
                        SelectTab(3);
                        ShowToast("Unlock Lunacia Season Pass in the Shop tab to claim Premium Track rewards!");
                        return;
                    }

                    if (_pm.ClaimSeasonPassTier(tier, true, out string msg))
                    {
                        _game.PlaySfx(SfxKind.LevelUp, 0.03f, 0.08f);
                        ShowToast($"Season Pass Tier {tier} (VIP): {msg}");
                    }
                });
                _passVipBtnTexts[r] = CreateText(vipBtnP, "Lbl", $"VIP: {vipDescs[r]}", 12, TextAnchor.MiddleCenter, GoldAccent,
                    Vector2.zero, new Vector2(226f, 58f), FontStyle.Bold);
            }

            return page.gameObject;
        }

        // ==================== LIVE REFRESH LOGIC ====================

        private void RefreshAll()
        {
            if (_pm == null || _pm.Profile == null) return;
            PlayerProfileData p = _pm.Profile;
            MetaStatBonuses bonuses = _pm.CurrentBonuses;

            int xpReq = MetaProgressionService.CommanderXpRequired(p.CommanderLevel);
            _cmdLevelText.text = $"CMD LV.{p.CommanderLevel} ({p.CommanderXp}/{xpReq})";
            _cmdXpFill.fillAmount = Mathf.Clamp01((float)p.CommanderXp / xpReq);
            _cpBadgeText.text = $"CP {bonuses.CombatPower}";
            _goldText.text = p.Gold.ToString();
            _gemText.text = p.Gems.ToString();
            _keyText.text = $"KEYS: {p.StandardChestKeys}";
            _passBadgeText.text = p.HasPremiumPass
                ? $"VIP PASS T{MetaProgressionService.GetSeasonPassTier(p)}"
                : $"FREE PASS T{MetaProgressionService.GetSeasonPassTier(p)}";

            RefreshDeployTab(p);
            RefreshInventoryTab();
            RefreshTalentsTab(p);
            RefreshShopTab(p);
            RefreshMissionsPassTab(p);
        }

        private void RefreshDeployTab(PlayerProfileData p)
        {
            for (int s = 0; s < 4; s++)
            {
                bool unlocked = MetaProgressionService.IsStageUnlocked(p, s);
                bool selected = _game.ActiveStageIndex == s;
                _stageBgs[s].color = !unlocked ? new Color(0.08f, 0.09f, 0.14f, 0.9f) : (selected ? CardSelected : CardIdle);
                _stageOutlines[s].enabled = selected;

                StageDefinition st = MetaProgressionService.Stages[s];
                string status = !unlocked ? "LOCKED — Clear Previous Chapter"
                    : (p.HighestStageCleared > s ? $"CLEARED · {st.LootMultiplier:0.0}x Loot" : $"{st.Difficulty} · {st.LootMultiplier:0.0}x Loot");
                _stageSubTexts[s].text = $"{status}\nClear Bonus: +{st.ClearGoldBonus}G / +{st.ClearGemBonus} Gems";
            }

            int tankIdx = _game.Player != null ? (int)_game.Player.SelectedTank : p.SelectedTankIndex;
            for (int i = 0; i < 3; i++)
            {
                bool active = i == tankIdx;
                _tankBgs[i].color = active ? CardSelected : CardIdle;
                _tankOutlines[i].enabled = active;
            }

            int axieIdx = _game.Player != null ? (int)_game.Player.SelectedAxie : p.SelectedAxieIndex;
            for (int i = 0; i < 4; i++)
            {
                bool active = i == axieIdx;
                _axieBgs[i].color = active ? CardSelected : CardIdle;
                _axieOutlines[i].enabled = active;
            }
        }

        private void RefreshInventoryTab()
        {
            PlayerProfileData p = _pm.Profile;
            MetaStatBonuses b = _pm.CurrentBonuses;

            for (int s = 0; s < 4; s++)
            {
                GearItemData eq = p.Inventory.Find(x => x.Equipped && (int)x.Slot == s);
                if (eq != null)
                {
                    _equipSlotIcons[s].sprite = _atlas.GetGearSprite(eq.Slot, eq.Rarity);
                    _equipSlotIcons[s].enabled = true;
                    _equipSlotOutlines[s].effectColor = GetRarityColor(eq.Rarity);
                    _equipSlotTexts[s].text = $"{eq.Name} +{eq.Level}\n{FormatGearStat(eq)}";
                    _equipSlotTexts[s].color = GetRarityColor(eq.Rarity);
                }
                else
                {
                    _equipSlotIcons[s].enabled = false;
                    _equipSlotOutlines[s].effectColor = new Color(0.28f, 0.34f, 0.44f, 0.7f);
                    _equipSlotTexts[s].text = "Empty Slot — Select gear to equip";
                    _equipSlotTexts[s].color = new Color(0.62f, 0.70f, 0.80f, 1f);
                }
            }

            _totalStatsText.text =
                $"Combat Power (CP):  {b.CombatPower}\n" +
                $"Bonus Attack DMG:   +{b.FlatDamage:0.0}\n" +
                $"Bonus Max Health:   +{b.FlatMaxHp:0}\n" +
                $"Bonus Armor Rating: +{b.FlatArmor:0.0}\n" +
                $"Bonus Crit Chance:  +{b.BonusCritChance * 100f:0}%\n" +
                $"Axie Pet DMG Boost: +{b.BonusPetDamageMult * 100f:0}%\n" +
                $"Gold Drop Bonus:    +{b.BonusGoldMult * 100f:0}%";

            if (string.IsNullOrEmpty(_selectedBagUid) && p.Inventory.Count > 0)
            {
                _selectedBagUid = p.Inventory[0].Uid;
            }

            for (int i = 0; i < BagSlotCount; i++)
            {
                if (i < p.Inventory.Count)
                {
                    GearItemData item = p.Inventory[i];
                    _bagSlotUids[i] = item.Uid;
                    bool sel = item.Uid == _selectedBagUid;
                    _bagSlotIcons[i].sprite = _atlas.GetGearSprite(item.Slot, item.Rarity);
                    _bagSlotIcons[i].enabled = true;
                    _bagSlotBgs[i].color = sel ? CardSelected : CardIdle;
                    _bagSlotOutlines[i].effectColor = sel ? GoldAccent : GetRarityColor(item.Rarity);
                    string eqTag = item.Equipped ? "[EQ] " : "";
                    _bagSlotLabels[i].text = $"{eqTag}{item.Rarity}\n{item.Slot} +{item.Level}";
                    _bagSlotLabels[i].color = GetRarityColor(item.Rarity);
                }
                else
                {
                    _bagSlotUids[i] = null;
                    _bagSlotIcons[i].enabled = false;
                    _bagSlotBgs[i].color = new Color(0.07f, 0.09f, 0.15f, 0.85f);
                    _bagSlotOutlines[i].effectColor = new Color(0.18f, 0.22f, 0.30f, 0.6f);
                    _bagSlotLabels[i].text = "Empty";
                    _bagSlotLabels[i].color = new Color(0.42f, 0.48f, 0.58f, 1f);
                }
            }

            GearItemData selected = p.Inventory.Find(x => x.Uid == _selectedBagUid);
            if (selected != null)
            {
                _inspectorIcon.sprite = _atlas.GetGearSprite(selected.Slot, selected.Rarity);
                _inspectorIcon.enabled = true;
                _inspectorTitle.text = $"{selected.Name} +{selected.Level} ({selected.Rarity})";
                _inspectorTitle.color = GetRarityColor(selected.Rarity);
                int sameCount = MetaProgressionService.CountMergeCandidates(p, selected.Slot, selected.Rarity);
                _inspectorDesc.text = $"Slot: {selected.Slot}  |  Stat: {FormatGearStat(selected)}\nMerge Progress: {sameCount}/3 identical {selected.Rarity} {selected.Slot}s required to evolve rarity.";

                _equipBtnText.text = selected.Equipped ? "EQUIPPED" : "EQUIP";
                _equipBtn.interactable = !selected.Equipped;

                int enhCost = MetaProgressionService.GetEnhanceCost(selected);
                _enhanceBtnText.text = selected.Level >= MetaProgressionService.MaxGearLevel ? "MAX LV" : $"ENHANCE ({enhCost}G)";
                _enhanceBtn.interactable = selected.Level < MetaProgressionService.MaxGearLevel && p.Gold >= enhCost;

                bool canMerge = selected.Rarity < GearRarity.Legendary && sameCount >= 3;
                _mergeBtnText.text = selected.Rarity >= GearRarity.Legendary ? "MAX RARITY" : $"MERGE ({sameCount}/3)";
                _mergeBtn.interactable = canMerge;

                int salv = MetaProgressionService.GetSalvageGold(selected);
                _salvageBtnText.text = selected.Equipped ? "IN USE" : $"SALVAGE (+{salv}G)";
                _salvageBtn.interactable = !selected.Equipped;
            }
            else
            {
                _inspectorIcon.enabled = false;
                _inspectorTitle.text = "No item selected";
                _inspectorDesc.text = "Open a Supply Chest in the Shop tab or complete a Stage to loot RPG equipment.";
                _equipBtn.interactable = false;
                _enhanceBtn.interactable = false;
                _mergeBtn.interactable = false;
                _salvageBtn.interactable = false;
            }
        }

        private void RefreshTalentsTab(PlayerProfileData p)
        {
            for (int i = 0; i < 6; i++)
            {
                int lv = p.TalentLevels[i];
                _talentLevelTexts[i].text = $"LV {lv} / {MetaProgressionService.MaxTalentLevel}";
                _talentFillBars[i].fillAmount = (float)lv / MetaProgressionService.MaxTalentLevel;

                if (lv >= MetaProgressionService.MaxTalentLevel)
                {
                    _talentBtnTexts[i].text = "MAX LEVEL";
                    _talentBtnBgs[i].color = BtnMuted;
                }
                else
                {
                    int cost = MetaProgressionService.GetTalentCost(lv);
                    _talentBtnTexts[i].text = $"UPGRADE ({cost} GOLD)";
                    _talentBtnBgs[i].color = p.Gold >= cost ? BtnGreen : BtnMuted;
                }
            }
        }

        private void RefreshShopTab(PlayerProfileData p)
        {
            _stdChestBtnText.text = p.StandardChestKeys > 0
                ? $"USE FREE KEY ({p.StandardChestKeys} LEFT)"
                : $"OPEN ({MetaProgressionService.StandardChestGoldCost} GOLD)";
            _mythicPityText.text = $"PITY COUNTER: {p.MythicPityCounter} / {MetaProgressionService.MythicPityThreshold} (EPIC+ GUARANTEED)";

            for (int i = 0; i < MetaProgressionService.StoreCatalog.Length && i < 5; i++)
            {
                StoreSkuDefinition sku = MetaProgressionService.StoreCatalog[i];
                bool owned = (sku.SkuId == "starter_pack_199" && p.StarterPackPurchased) ||
                             (sku.SkuId == "season_pass_499" && p.HasPremiumPass);
                _storeBtnTexts[i].text = owned ? "OWNED / ACTIVE" : sku.PriceLabel;
                _storeBtnBgs[i].color = owned ? BtnMuted : (sku.IsRewardedAd ? BtnGreen : BtnOrange);
            }
        }

        private void RefreshMissionsPassTab(PlayerProfileData p)
        {
            for (int i = 0; i < 4 && i < p.DailyMissions.Count; i++)
            {
                MissionProgressData m = p.DailyMissions[i];
                _missionTitleTexts[i].text = $"{m.Title}  ({m.Current}/{m.Target})\nReward: +{m.GoldReward}G  ·  +{m.GemReward} Gems  ·  +{m.PassXpReward} Pass XP";
                _missionFillBars[i].fillAmount = m.Target > 0 ? Mathf.Clamp01((float)m.Current / m.Target) : 0f;

                if (m.Claimed)
                {
                    _missionBtnTexts[i].text = "CLAIMED";
                    _missionBtnBgs[i].color = BtnMuted;
                }
                else if (m.Current >= m.Target)
                {
                    _missionBtnTexts[i].text = "CLAIM REWARD";
                    _missionBtnBgs[i].color = BtnGreen;
                }
                else
                {
                    _missionBtnTexts[i].text = $"{m.Current} / {m.Target}";
                    _missionBtnBgs[i].color = BtnMuted;
                }
            }

            int curTier = MetaProgressionService.GetSeasonPassTier(p);
            int xpInTier = p.SeasonPassXp % MetaProgressionService.PassXpPerTier;
            _passHeaderText.text = $"LUNACIA SEASON PASS — TIER {curTier}/{MetaProgressionService.MaxSeasonPassTier} ({xpInTier}/{MetaProgressionService.PassXpPerTier} XP · {(p.HasPremiumPass ? "VIP" : "FREE")})";
            _passXpFill.fillAmount = curTier >= MetaProgressionService.MaxSeasonPassTier
                ? 1f
                : Mathf.Clamp01((float)xpInTier / MetaProgressionService.PassXpPerTier);

            int[] tiers = { 1, 2, 3, 5, 10 };
            string[] freeDescs = { "+165G", "+190G", "+1 Key", "+265G", "+390G" };
            string[] vipDescs = { "+40 Gem +180G", "+45 Gem +180G", "+50 Gem +180G", "EPIC ARMOR", "LEGEND WEAPON" };

            for (int r = 0; r < 5; r++)
            {
                int t = tiers[r];
                bool unlocked = curTier >= t;

                bool freeClaimed = p.ClaimedFreePassTiers.Contains(t);
                _passFreeBtnTexts[r].text = freeClaimed ? $"CLAIMED ({freeDescs[r]})" : (unlocked ? $"CLAIM {freeDescs[r]}" : $"LOCKED: {freeDescs[r]}");
                _passFreeBtnBgs[r].color = freeClaimed ? BtnMuted : (unlocked ? BtnGreen : new Color(0.12f, 0.14f, 0.20f, 1f));

                bool vipClaimed = p.ClaimedPremiumPassTiers.Contains(t);
                if (vipClaimed)
                {
                    _passVipBtnTexts[r].text = $"CLAIMED ({vipDescs[r]})";
                    _passVipBtnBgs[r].color = BtnMuted;
                }
                else if (unlocked && p.HasPremiumPass)
                {
                    _passVipBtnTexts[r].text = $"CLAIM VIP: {vipDescs[r]}";
                    _passVipBtnBgs[r].color = BtnOrange;
                }
                else
                {
                    _passVipBtnTexts[r].text = p.HasPremiumPass ? $"LOCKED: {vipDescs[r]}" : $"VIP PASS: {vipDescs[r]}";
                    _passVipBtnBgs[r].color = new Color(0.18f, 0.12f, 0.24f, 1f);
                }
            }
        }

        // ==================== ACTION HANDLERS ====================

        private void OnEquipClicked()
        {
            if (_pm.Equip(_selectedBagUid))
            {
                _game.PlaySfx(SfxKind.BuffPickup, 0.05f, 0.05f);
                ShowToast("Gear equipped! Combat Power updated.");
            }
        }

        private void OnEnhanceClicked()
        {
            if (_pm.Enhance(_selectedBagUid))
            {
                _game.PlaySfx(SfxKind.LevelUp, 0.05f, 0.05f);
                ShowToast("Gear Enhanced! Permanent stats boosted.");
            }
            else
            {
                ShowToast("Insufficient Gold to enhance this item.");
            }
        }

        private void OnMergeClicked()
        {
            GearItemData sel = _pm.Profile.Inventory.Find(x => x.Uid == _selectedBagUid);
            if (sel == null) return;
            GearItemData merged = _pm.Merge(sel.Slot, sel.Rarity);
            if (merged != null)
            {
                _selectedBagUid = merged.Uid;
                _game.PlaySfx(SfxKind.LevelUp, 0.02f, 0.05f);
                ShowToast($"FORGE SUCCESS! Merged 3 items into {merged.Rarity} {merged.Name} +{merged.Level}!");
            }
        }

        private void OnSalvageClicked()
        {
            int gold = _pm.Salvage(_selectedBagUid);
            if (gold > 0)
            {
                _selectedBagUid = _pm.Profile.Inventory.Count > 0 ? _pm.Profile.Inventory[0].Uid : null;
                _game.PlaySfx(SfxKind.XpPickup, 0.08f, 0.05f);
                ShowToast($"Salvaged gear for +{gold} Gold.");
            }
        }

        private void OnOpenStandardChest()
        {
            GearItemData item = _pm.OpenStandardChest();
            if (item == null)
            {
                ShowToast("Need 150 Gold or 1 Chest Key to open Standard Supply Chest.");
                return;
            }

            _game.PlaySfx(SfxKind.BuffPickup, 0.05f, 0.05f);
            DisplayLootPull(item);
        }

        private void OnOpenMythicChest()
        {
            GearItemData item = _pm.OpenMythicChest();
            if (item == null)
            {
                ShowToast("Need 80 Lunacia Gems to open Mythic Chest.");
                return;
            }

            _game.PlaySfx(SfxKind.LevelUp, 0.03f, 0.05f);
            DisplayLootPull(item);
        }

        private void DisplayLootPull(GearItemData item)
        {
            _selectedBagUid = item.Uid;
            _lootPreviewIcon.sprite = _atlas.GetGearSprite(item.Slot, item.Rarity);
            _lootPreviewIcon.enabled = true;
            _lootPreviewText.text = $"{item.Rarity.ToString().ToUpper()} DROP!\n{item.Name} ({FormatGearStat(item)})";
            _lootPreviewText.color = GetRarityColor(item.Rarity);
            ShowToast($"Supply Drop: [{item.Rarity}] {item.Name} added to Inventory!");
        }

        // ==================== UI HELPERS ====================

        public static Color GetRarityColor(GearRarity rarity)
        {
            switch (rarity)
            {
                case GearRarity.Rare: return new Color(0.35f, 0.76f, 1.0f, 1f);
                case GearRarity.Epic: return new Color(0.80f, 0.44f, 1.0f, 1f);
                case GearRarity.Legendary: return new Color(1.0f, 0.82f, 0.24f, 1f);
                default: return new Color(0.82f, 0.86f, 0.90f, 1f);
            }
        }

        public static string FormatGearStat(GearItemData g)
        {
            float v = MetaProgressionService.GetGearPrimaryStat(g);
            switch (g.Slot)
            {
                case GearSlot.Weapon: return $"+{v:0.0} ATK";
                case GearSlot.Armor: return $"+{v:0} Max HP";
                case GearSlot.Helm: return $"+{v * 100f:0}% Ult Rate";
                case GearSlot.Shield: return $"+{v:0.0} Armor";
                default: return string.Empty;
            }
        }

        private static Outline AddOutline(GameObject go, Color color, float dist)
        {
            var o = go.AddComponent<Outline>();
            o.effectColor = color;
            o.effectDistance = new Vector2(dist, -dist);
            return o;
        }

        private static RectTransform CreatePanel(RectTransform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<RectTransform>();
            r.anchorMin = aMin;
            r.anchorMax = aMax;
            r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = color;
            return r;
        }

        private Image CreateBar(RectTransform parent, string name, Vector2 pos, Vector2 size, Color bgColor, Color fillColor)
        {
            RectTransform bg = CreatePanel(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size, bgColor);
            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(bg, false);
            var fr = fillGo.AddComponent<RectTransform>();
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = Vector2.one;
            fr.offsetMin = Vector2.zero;
            fr.offsetMax = Vector2.zero;
            var fi = fillGo.AddComponent<Image>();
            fi.sprite = _white;
            fi.color = fillColor;
            fi.type = Image.Type.Filled;
            fi.fillMethod = Image.FillMethod.Horizontal;
            fi.fillAmount = 1f;
            return fi;
        }

        private Text CreateText(RectTransform parent, string name, string content, int size, TextAnchor align, Color color, Vector2 pos, Vector2 dims, FontStyle style)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<RectTransform>();
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = pos;
            r.sizeDelta = dims;
            var t = go.AddComponent<Text>();
            t.font = _font;
            t.text = content;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.fontStyle = style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private Text CreateActionButton(RectTransform parent, string name, string label, Vector2 pos, Vector2 size, Color bgColor, UnityEngine.Events.UnityAction onClick, int fontSize = 13)
        {
            CreateActionButtonWithRef(parent, name, label, pos, size, bgColor, out Text lbl, onClick, fontSize);
            return lbl;
        }

        private Button CreateActionButtonWithRef(RectTransform parent, string name, string label, Vector2 pos, Vector2 size, Color bgColor, out Text lbl, UnityEngine.Events.UnityAction onClick, int fontSize = 13)
        {
            RectTransform rect = CreatePanel(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size, bgColor);
            var btn = rect.gameObject.AddComponent<Button>();
            btn.targetGraphic = rect.GetComponent<Image>();
            btn.onClick.AddListener(onClick);
            lbl = CreateText(rect, "Label", label, fontSize, TextAnchor.MiddleCenter, Color.white, Vector2.zero, size, FontStyle.Bold);
            return btn;
        }

        private static Image CreateCenteredIcon(RectTransform parent, Sprite sprite, Vector2 pos, Vector2 size)
        {
            var go = new GameObject("Icon");
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<RectTransform>();
            r.anchorMin = new Vector2(0.5f, 1f);
            r.anchorMax = new Vector2(0.5f, 1f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.enabled = sprite != null;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        private static Image CreateLeftIcon(RectTransform parent, Sprite sprite, Vector2 pos, Vector2 size)
        {
            var go = new GameObject("Icon");
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<RectTransform>();
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.enabled = sprite != null;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        private static void CreateRightBadgeIcon(RectTransform parent, Sprite sprite, Vector2 pos, Vector2 size)
        {
            var go = new GameObject("Badge");
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<RectTransform>();
            r.anchorMin = new Vector2(1f, 1f);
            r.anchorMax = new Vector2(1f, 1f);
            r.pivot = new Vector2(1f, 1f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
        }
    }
}
