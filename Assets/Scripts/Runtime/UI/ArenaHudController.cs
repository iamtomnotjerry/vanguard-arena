using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VanguardArena.Core.Meta;
using VanguardArena.Core.Pooling;
using VanguardArena.Runtime.Entities;
using VanguardArena.Runtime.Events;
using VanguardArena.Runtime.Systems;

namespace VanguardArena.Runtime.UI
{
    /// <summary>
    /// Decoupled zero-GC combat uGUI HUD hosting the 5-Tab LiveOpsHubController,
    /// bottom-center 3-Skill Action Hotbar ([SPACE] Boost, [E] Axie Skill, [Q] Ultimate),
    /// dedicated Boss HP Bar, illustrated Axie Level-Up cards, Post-Run Loot Summary + Sponsor Revive,
    /// and the collapsible [F1] Engineering Profiler drawer.
    /// </summary>
    public sealed class ArenaHudController : MonoBehaviour
    {
        [SerializeField] private GameManager _gameManager;

        private Font _font;
        private Sprite _whiteSprite;
        private readonly StringBuilder _sb = new StringBuilder(256);
        private RectTransform _canvasRect;
        private RectTransform _damageLayer;
        private ObjectPool<FloatingDamageItem> _damagePopupPool;
        private readonly List<FloatingDamageItem> _activePopups = new List<FloatingDamageItem>(64);

        private LiveOpsHubController _hub;

        // Top-left combat vitals + Buff badge
        private GameObject _vitalsPanel;
        private Image _hpFill;
        private Text _hpText;
        private Image _xpFill;
        private Text _levelText;
        private GameObject _buffBadgeObj;
        private Text _buffBadgeText;

        // Top-center wave header + combo + streak toast
        private GameObject _wavePanel;
        private Text _waveTitleText;
        private Text _scoreText;
        private GameObject _bannerPanel;
        private Text _bannerText;

        // Bottom-center Active 3-Skill Action Hotbar ([SPACE], [E], [Q])
        private GameObject _skillBarPanel;
        private Image _skillDashFill;
        private Text _skillDashText;
        private Image _skillEFill;
        private Text _skillEText;
        private Image _skillQFill;
        private Text _skillQText;

        // Boss HP Bar (above Skill Bar)
        private GameObject _bossBarPanel;
        private Image _bossHpFill;
        private Text _bossTitleText;

        // Top-right compact pill + expandable Engineering Telemetry drawer
        private GameObject _telemetryPill;
        private Text _compactPillText;
        private GameObject _telemetryDrawer;
        private Text _telemetryText;
        private Text _poolBtnText;
        private Text _spatialBtnText;
        private Text _debugBtnText;
        private Text _muteBtnText;
        private bool _telemetryExpanded;

        // Dirty-check caches for zero-GC HUD updates
        private int _lastHpInt = -1;
        private int _lastMaxHpInt = -1;
        private int _lastXpInt = -1;
        private int _lastXpNextInt = -1;
        private int _lastLevelInt = -1;
        private int _lastSkillEPct = -1;
        private int _lastUltPct = -1;
        private int _lastHasteSec = -1;
        private int _lastMightSec = -1;
        private int _lastWaveSec = -1;
        private string _lastWaveTitle;
        private int _lastKills = -1;
        private int _lastScore = -1;
        private int _lastCombo = -1;
        private string _lastBanner;
        private int _lastBossHpInt = -1;
        private string _lastBossName;

        // Center combat modals
        private GameObject _levelUpModal;
        private GameObject _pauseModal;
        private GameObject _resultModal;
        private Text _resultHeaderText;
        private Text _resultSummaryText;
        private Image _resultGearIcon;
        private Text _resultGearText;
        private GameObject _reviveBtnObj;
        private readonly Image[] _upgradeCardArt = new Image[3];
        private readonly Text[] _upgradeTitles = new Text[3];
        private readonly Text[] _upgradeDescs = new Text[3];

        private void Awake()
        {
            if (_gameManager == null)
            {
                _gameManager = FindFirstObjectByType<GameManager>();
            }

            _font = (_gameManager != null && _gameManager.Atlas != null && _gameManager.Atlas.UiFont != null)
                ? _gameManager.Atlas.UiFont
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            tex.Apply();
            _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f));

            EnsureEventSystem();
            BuildCanvasHierarchy();
            HandlePhaseChanged(_gameManager != null ? _gameManager.CurrentPhase : GamePhase.Title);
        }

        private void OnEnable()
        {
            if (_gameManager == null) return;
            _gameManager.EventBus.PhaseChanged += HandlePhaseChanged;
            _gameManager.EventBus.HudUpdated += HandleHudUpdated;
            _gameManager.EventBus.TelemetryUpdated += HandleTelemetryUpdated;
            _gameManager.EventBus.LevelUpChoicesReady += HandleLevelUpChoices;
            _gameManager.EventBus.DamageDealt += HandleDamageDealt;
            _gameManager.EventBus.RunSettled += HandleRunSettled;
        }

        private void OnDisable()
        {
            if (_gameManager == null) return;
            _gameManager.EventBus.PhaseChanged -= HandlePhaseChanged;
            _gameManager.EventBus.HudUpdated -= HandleHudUpdated;
            _gameManager.EventBus.TelemetryUpdated -= HandleTelemetryUpdated;
            _gameManager.EventBus.LevelUpChoicesReady -= HandleLevelUpChoices;
            _gameManager.EventBus.DamageDealt -= HandleDamageDealt;
            _gameManager.EventBus.RunSettled -= HandleRunSettled;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1) && _gameManager.CurrentPhase != GamePhase.Title)
            {
                ToggleTelemetryDrawer();
            }

            if (_activePopups.Count == 0) return;
            Camera cam = Camera.main;
            float dt = Time.deltaTime;
            for (int i = _activePopups.Count - 1; i >= 0; i--)
            {
                FloatingDamageItem item = _activePopups[i];
                if (!item.TickPopup(dt, cam, _canvasRect))
                {
                    int last = _activePopups.Count - 1;
                    _activePopups[i] = _activePopups[last];
                    _activePopups.RemoveAt(last);
                    _damagePopupPool.Release(item);
                }
            }
        }

        private void ToggleTelemetryDrawer()
        {
            _telemetryExpanded = !_telemetryExpanded;
            if (_telemetryDrawer != null) _telemetryDrawer.SetActive(_telemetryExpanded);
            if (_telemetryExpanded) _gameManager?.ForceTelemetryRefresh();
        }

        private void HandlePhaseChanged(GamePhase phase)
        {
            bool inHub = phase == GamePhase.Title;
            if (_vitalsPanel != null) _vitalsPanel.SetActive(!inHub);
            if (_wavePanel != null) _wavePanel.SetActive(!inHub);
            if (_skillBarPanel != null) _skillBarPanel.SetActive(!inHub);
            if (_telemetryPill != null) _telemetryPill.SetActive(!inHub);

            if (inHub)
            {
                if (_telemetryDrawer != null)
                {
                    _telemetryExpanded = false;
                    _telemetryDrawer.SetActive(false);
                }

                if (_bossBarPanel != null) _bossBarPanel.SetActive(false);
                if (_bannerPanel != null) _bannerPanel.SetActive(false);
            }

            _hub?.SetVisible(inHub);
            _levelUpModal.SetActive(phase == GamePhase.LevelUpDraft);
            _pauseModal.SetActive(phase == GamePhase.Paused);
            _resultModal.SetActive(phase == GamePhase.Victory || phase == GamePhase.GameOver);
            if (_reviveBtnObj != null) _reviveBtnObj.SetActive(phase == GamePhase.GameOver && _gameManager.CanUseSponsorRevive);
        }

        private void HandleRunSettled(RunSummaryReward reward)
        {
            _resultHeaderText.text = reward.Victory ? "STAGE VICTORY!" : "SQUAD DEFEATED";
            _resultHeaderText.color = reward.Victory ? new Color(1.0f, 0.85f, 0.28f, 1f) : new Color(1.0f, 0.36f, 0.38f, 1f);

            _sb.Clear();
            _sb.Append("Gold Earned: +").Append(reward.GoldEarned)
               .Append("    |    Gems Earned: +").Append(reward.GemsEarned)
               .Append("\nCommander XP: +").Append(reward.CommanderXpEarned)
               .Append("    |    Pass XP: +").Append(reward.PassXpEarned);
            if (reward.LeveledUpCommander) _sb.Append("\nCOMMANDER LEVEL UP! (+15 Bonus Gems)");
            _resultSummaryText.text = _sb.ToString();

            if (reward.DroppedGear != null && _gameManager != null)
            {
                _resultGearIcon.sprite = _gameManager.Atlas.GetGearSprite(reward.DroppedGear.Slot, reward.DroppedGear.Rarity);
                _resultGearIcon.enabled = true;
                _resultGearText.text = $"LOOT DROP: [{reward.DroppedGear.Rarity}] {reward.DroppedGear.Name} ({LiveOpsHubController.FormatGearStat(reward.DroppedGear)})";
                _resultGearText.color = LiveOpsHubController.GetRarityColor(reward.DroppedGear.Rarity);
            }
            else
            {
                _resultGearIcon.enabled = false;
                _resultGearText.text = "Defeat 15+ enemies or clear the stage for guaranteed RPG Gear drops!";
                _resultGearText.color = new Color(0.72f, 0.84f, 0.94f, 1f);
            }
        }

        private void HandleDamageDealt(DamagePopupEvent evt)
        {
            if (_damagePopupPool == null || _activePopups.Count >= 48) return;
            FloatingDamageItem item = _damagePopupPool.Get();
            item.gameObject.SetActive(true);
            item.Spawn(evt.WorldPosition, evt.Damage, evt.IsCritical);
            _activePopups.Add(item);
        }

        private void HandleHudUpdated(PlayerHudSnapshot snap)
        {
            if (_gameManager.CurrentPhase == GamePhase.Title) return;

            float hp01 = snap.MaxHp > 0f ? Mathf.Clamp01(snap.Hp / snap.MaxHp) : 0f;
            _hpFill.fillAmount = hp01;
            int hpInt = Mathf.CeilToInt(snap.Hp);
            int maxHpInt = Mathf.CeilToInt(snap.MaxHp);
            if (hpInt != _lastHpInt || maxHpInt != _lastMaxHpInt)
            {
                _lastHpInt = hpInt;
                _lastMaxHpInt = maxHpInt;
                _sb.Clear();
                _sb.Append("HP ").Append(hpInt).Append(" / ").Append(maxHpInt);
                _hpText.text = _sb.ToString();
            }

            float xp01 = snap.XpToNext > 0 ? Mathf.Clamp01((float)snap.Xp / snap.XpToNext) : 0f;
            _xpFill.fillAmount = xp01;
            if (snap.Level != _lastLevelInt || snap.Xp != _lastXpInt || snap.XpToNext != _lastXpNextInt)
            {
                _lastLevelInt = snap.Level;
                _lastXpInt = snap.Xp;
                _lastXpNextInt = snap.XpToNext;
                _sb.Clear();
                _sb.Append("LV ").Append(snap.Level).Append("   XP ").Append(snap.Xp).Append('/').Append(snap.XpToNext);
                _levelText.text = _sb.ToString();
            }

            // Bottom-center 3-Skill Hotbar fills
            _skillDashFill.fillAmount = snap.DashCooldown01;
            _skillDashText.text = snap.DashCooldown01 >= 0.99f ? "BOOST\nREADY" : "BOOST\nWAIT";

            _skillEFill.fillAmount = snap.SkillECooldown01;
            int ePct = Mathf.FloorToInt(snap.SkillECooldown01 * 100f);
            if (ePct != _lastSkillEPct)
            {
                _lastSkillEPct = ePct;
                if (ePct >= 100)
                {
                    _skillEText.text = "AXIE [E]\nREADY!";
                    _skillEText.color = new Color(0.42f, 1.0f, 0.72f, 1f);
                }
                else
                {
                    _sb.Clear();
                    _sb.Append("AXIE [E]\n").Append(ePct).Append('%');
                    _skillEText.text = _sb.ToString();
                    _skillEText.color = Color.white;
                }
            }

            _skillQFill.fillAmount = snap.Ultimate01;
            int ultPct = Mathf.FloorToInt(snap.Ultimate01 * 100f);
            if (ultPct != _lastUltPct)
            {
                _lastUltPct = ultPct;
                _skillQFill.color = ultPct >= 100 ? new Color(1.0f, 0.82f, 0.16f, 1f) : new Color(0.66f, 0.32f, 0.98f, 1f);
                if (ultPct >= 100)
                {
                    _skillQText.text = "ULT [Q]\nREADY!";
                    _skillQText.color = new Color(1.0f, 0.94f, 0.40f, 1f);
                }
                else
                {
                    _sb.Clear();
                    _sb.Append("ULT [Q]\n").Append(ultPct).Append('%');
                    _skillQText.text = _sb.ToString();
                    _skillQText.color = Color.white;
                }
            }

            int hasteSec = Mathf.CeilToInt(snap.HasteRemaining);
            int mightSec = Mathf.CeilToInt(snap.MightRemaining);
            if (hasteSec != _lastHasteSec || mightSec != _lastMightSec)
            {
                _lastHasteSec = hasteSec;
                _lastMightSec = mightSec;
                bool anyBuff = hasteSec > 0 || mightSec > 0;
                _buffBadgeObj.SetActive(anyBuff);
                if (anyBuff)
                {
                    _sb.Clear();
                    if (hasteSec > 0) _sb.Append("HASTE ").Append(hasteSec).Append("s");
                    if (hasteSec > 0 && mightSec > 0) _sb.Append("  |  ");
                    if (mightSec > 0) _sb.Append("MIGHT ").Append(mightSec).Append("s");
                    _buffBadgeText.text = _sb.ToString();
                }
            }

            int waveSec = Mathf.CeilToInt(snap.WaveRemaining);
            if (waveSec != _lastWaveSec || !string.Equals(snap.WaveTitle, _lastWaveTitle, System.StringComparison.Ordinal))
            {
                _lastWaveSec = waveSec;
                _lastWaveTitle = snap.WaveTitle;
                _sb.Clear();
                _sb.Append(snap.WaveTitle).Append("   (").Append(waveSec).Append("s)");
                _waveTitleText.text = _sb.ToString();
            }

            if (snap.Kills != _lastKills || snap.Score != _lastScore || snap.ComboCount != _lastCombo)
            {
                _lastKills = snap.Kills;
                _lastScore = snap.Score;
                _lastCombo = snap.ComboCount;
                _sb.Clear();
                _sb.Append("KILLS: ").Append(snap.Kills).Append("   |   SCORE: ").Append(snap.Score);
                if (snap.ComboCount >= 2) _sb.Append("   |   ").Append(snap.ComboCount).Append("x COMBO");
                _scoreText.text = _sb.ToString();
            }

            if (!string.Equals(snap.StreakBanner, _lastBanner, System.StringComparison.Ordinal))
            {
                _lastBanner = snap.StreakBanner;
                bool show = !string.IsNullOrEmpty(snap.StreakBanner);
                _bannerPanel.SetActive(show);
                if (show) _bannerText.text = snap.StreakBanner;
            }

            bool hasBoss = snap.BossMaxHp > 0f && snap.BossHp > 0f;
            if (_bossBarPanel.activeSelf != hasBoss) _bossBarPanel.SetActive(hasBoss);
            if (hasBoss)
            {
                _bossHpFill.fillAmount = Mathf.Clamp01(snap.BossHp / snap.BossMaxHp);
                int bHp = Mathf.CeilToInt(snap.BossHp);
                if (bHp != _lastBossHpInt || !string.Equals(snap.BossName, _lastBossName, System.StringComparison.Ordinal))
                {
                    _lastBossHpInt = bHp;
                    _lastBossName = snap.BossName;
                    _sb.Clear();
                    _sb.Append(snap.BossName).Append("   (").Append(bHp).Append(" / ").Append(Mathf.CeilToInt(snap.BossMaxHp)).Append(')');
                    _bossTitleText.text = _sb.ToString();
                }
            }
        }

        private void HandleTelemetryUpdated(TelemetrySnapshot t)
        {
            if (_gameManager.CurrentPhase == GamePhase.Title) return;

            _sb.Clear();
            _sb.Append(Mathf.RoundToInt(t.Fps)).Append(" FPS  |  ")
               .Append(t.ActiveEnemies).Append(" Units  |  [F1] Dev");
            _compactPillText.text = _sb.ToString();

            if (!_telemetryExpanded) return;

            _sb.Clear();
            _sb.Append("FPS: ").Append(Mathf.RoundToInt(t.Fps)).Append("  (");
            AppendTenths(_sb, t.FrameTimeMs);
            _sb.Append(" ms)\n");
            _sb.Append("GC Alloc/Frame: ");
            AppendTenths(_sb, t.GcAllocKbPerFrame);
            _sb.Append(" KB\n");
            _sb.Append("Active: ").Append(t.ActiveEnemies).Append(" Units  |  ")
               .Append(t.ActiveProjectiles).Append(" Shots  |  ")
               .Append(t.ActiveXpGems).Append(" Drops\n");
            _sb.Append("Pool Reuse: ");
            AppendTenths(_sb, t.PoolHitRatePercent);
            _sb.Append("%\n");
            _sb.Append("Query Checks: ").Append(t.AvgQueryChecks)
               .Append(" vs Brute O(N): ").Append(t.BruteForceEquivalentChecks);
            _telemetryText.text = _sb.ToString();

            _poolBtnText.text = t.PoolingEnabled ? "Pool: ON [P]" : "Pool: OFF [P]";
            _spatialBtnText.text = t.SpatialGridEnabled ? "Spatial Grid: ON [H]" : "Brute O(N) [H]";
            _debugBtnText.text = t.DebugOverlayEnabled ? "Grid/A*: ON [G]" : "Grid/A*: OFF [G]";
            _muteBtnText.text = _gameManager.IsAudioMuted ? "Audio: OFF [M]" : "Audio: ON [M]";
        }

        private static void AppendTenths(StringBuilder sb, float value)
        {
            int scaled = Mathf.RoundToInt(Mathf.Max(0f, value) * 10f);
            sb.Append(scaled / 10).Append('.').Append(scaled % 10);
        }

        private void HandleLevelUpChoices(UpgradeChoiceInfo[] choices)
        {
            for (int i = 0; i < 3 && i < choices.Length; i++)
            {
                _upgradeTitles[i].text = $"[{i + 1}] {choices[i].Title}";
                _upgradeDescs[i].text = choices[i].Description;
                if (_upgradeCardArt[i] != null && _gameManager != null)
                {
                    Sprite art = _gameManager.Atlas.GetUpgradeCard(choices[i].Type);
                    _upgradeCardArt[i].sprite = art;
                    _upgradeCardArt[i].enabled = art != null;
                }
            }
        }

        private void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        private void BuildCanvasHierarchy()
        {
            var canvasGo = new GameObject("ArenaHudCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            RectTransform root = canvasGo.GetComponent<RectTransform>();
            _canvasRect = root;

            var dmgLayerGo = new GameObject("FloatingDamageLayer");
            dmgLayerGo.transform.SetParent(root, false);
            _damageLayer = dmgLayerGo.AddComponent<RectTransform>();
            _damageLayer.anchorMin = Vector2.zero;
            _damageLayer.anchorMax = Vector2.one;
            _damageLayer.offsetMin = Vector2.zero;
            _damageLayer.offsetMax = Vector2.zero;

            _damagePopupPool = new ObjectPool<FloatingDamageItem>(
                factory: () =>
                {
                    var go = new GameObject("DmgPopup");
                    go.transform.SetParent(_damageLayer, false);
                    var item = go.AddComponent<FloatingDamageItem>();
                    item.Initialize(_font);
                    go.SetActive(false);
                    return item;
                },
                onRelease: item => item.gameObject.SetActive(false),
                onDestroy: item => { if (item != null) Destroy(item.gameObject); },
                initialCapacity: 48,
                maxCapacity: 64);
            _damagePopupPool.Prewarm(48);

            BuildVitalsPanel(root);
            BuildWaveHeader(root);
            BuildSkillHotbar(root);
            BuildBossBar(root);
            BuildTelemetrySection(root);

            var hubGo = new GameObject("LiveOpsHubController");
            hubGo.transform.SetParent(root, false);
            _hub = hubGo.AddComponent<LiveOpsHubController>();
            _hub.Initialize(root, _gameManager, _font, _whiteSprite);

            BuildLevelUpModal(root);
            BuildPauseModal(root);
            BuildResultModal(root);
        }

        private void BuildVitalsPanel(RectTransform root)
        {
            RectTransform panel = CreatePanel(root, "VitalsPanel", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -16f), new Vector2(316f, 88f), new Color(0.05f, 0.08f, 0.14f, 0.88f));
            _vitalsPanel = panel.gameObject;

            _hpFill = CreateBar(panel, "HpBar", new Vector2(12f, -12f), new Vector2(292f, 22f),
                new Color(0.15f, 0.20f, 0.28f, 1f), new Color(0.92f, 0.25f, 0.32f, 1f));
            _hpText = CreateText(panel, "HpText", "HP 115 / 115", 13, TextAnchor.MiddleCenter, Color.white,
                new Vector2(12f, -12f), new Vector2(292f, 22f), FontStyle.Bold);

            _xpFill = CreateBar(panel, "XpBar", new Vector2(12f, -40f), new Vector2(292f, 14f),
                new Color(0.13f, 0.18f, 0.26f, 1f), new Color(0.18f, 0.86f, 0.56f, 1f));
            _levelText = CreateText(panel, "LevelText", "LV 1   XP 0/35", 12, TextAnchor.MiddleLeft, new Color(0.86f, 0.94f, 1f, 1f),
                new Vector2(12f, -58f), new Vector2(292f, 20f), FontStyle.Bold);

            RectTransform buffBadge = CreatePanel(panel, "BuffBadge", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -94f), new Vector2(316f, 26f), new Color(0.22f, 0.14f, 0.04f, 0.92f));
            _buffBadgeObj = buffBadge.gameObject;
            _buffBadgeText = CreateText(buffBadge, "BuffTxt", "", 12, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.88f, 0.34f, 1f), Vector2.zero, new Vector2(316f, 26f), FontStyle.Bold);
            _buffBadgeObj.SetActive(false);
        }

        private void BuildWaveHeader(RectTransform root)
        {
            RectTransform panel = CreatePanel(root, "WavePanel", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -16f), new Vector2(460f, 64f), new Color(0.05f, 0.08f, 0.14f, 0.88f));
            panel.pivot = new Vector2(0.5f, 1f);
            _wavePanel = panel.gameObject;

            _waveTitleText = CreateText(panel, "WaveTitle", "Wave 1 - Lunacia Breach (26s)", 16, TextAnchor.MiddleCenter,
                Color.white, new Vector2(10f, -6f), new Vector2(440f, 26f), FontStyle.Bold);
            _scoreText = CreateText(panel, "ScoreText", "KILLS: 0   |   SCORE: 0", 13, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.86f, 0.38f, 1f), new Vector2(10f, -34f), new Vector2(440f, 22f), FontStyle.Bold);

            RectTransform banner = CreatePanel(root, "StreakBanner", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -88f), new Vector2(540f, 34f), new Color(0.56f, 0.14f, 0.18f, 0.92f));
            banner.pivot = new Vector2(0.5f, 1f);
            _bannerPanel = banner.gameObject;
            _bannerText = CreateText(banner, "BannerText", "", 14, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.94f, 0.56f, 1f), Vector2.zero, new Vector2(540f, 34f), FontStyle.Bold);
            _bannerPanel.SetActive(false);
        }

        private void BuildSkillHotbar(RectTransform root)
        {
            RectTransform bar = CreatePanel(root, "SkillHotbar", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 16f), new Vector2(396f, 70f), new Color(0.05f, 0.08f, 0.14f, 0.90f));
            bar.pivot = new Vector2(0.5f, 0f);
            var barOut = bar.gameObject.AddComponent<Outline>();
            barOut.effectColor = new Color(0.24f, 0.46f, 0.72f, 0.75f);
            barOut.effectDistance = new Vector2(1.5f, -1.5f);
            _skillBarPanel = bar.gameObject;

            BuildSkillSlot(bar, "DashSlot", new Vector2(12f, -8f), new Color(0.18f, 0.68f, 0.92f, 1f),
                "BOOST\nREADY", out _skillDashFill, out _skillDashText, null);

            BuildSkillSlot(bar, "SkillESlot", new Vector2(140f, -8f), new Color(0.18f, 0.76f, 0.46f, 1f),
                "AXIE [E]\nREADY!", out _skillEFill, out _skillEText, () => _gameManager.Player?.TryTriggerTacticalSkill());

            BuildSkillSlot(bar, "UltQSlot", new Vector2(268f, -8f), new Color(0.66f, 0.32f, 0.98f, 1f),
                "ULT [Q]\n40%", out _skillQFill, out _skillQText, () => _gameManager.Player?.TryTriggerUltimate());
        }

        private void BuildSkillSlot(RectTransform parent, string name, Vector2 pos, Color fillColor, string label, out Image fill, out Text txt, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform slot = CreatePanel(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f),
                pos, new Vector2(116f, 54f), new Color(0.11f, 0.15f, 0.24f, 1f));
            if (onClick != null)
            {
                var btn = slot.gameObject.AddComponent<Button>();
                btn.targetGraphic = slot.GetComponent<Image>();
                btn.onClick.AddListener(onClick);
            }

            fill = CreateBar(slot, "Fill", new Vector2(4f, -42f), new Vector2(108f, 8f),
                new Color(0.06f, 0.08f, 0.14f, 1f), fillColor);
            txt = CreateText(slot, "Txt", label, 11, TextAnchor.MiddleCenter, Color.white,
                new Vector2(4f, -4f), new Vector2(108f, 36f), FontStyle.Bold);
        }

        private void BuildBossBar(RectTransform root)
        {
            RectTransform panel = CreatePanel(root, "BossBarPanel", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 96f), new Vector2(640f, 52f), new Color(0.09f, 0.04f, 0.08f, 0.92f));
            panel.pivot = new Vector2(0.5f, 0f);
            var outline = panel.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.95f, 0.22f, 0.42f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            _bossBarPanel = panel.gameObject;

            _bossTitleText = CreateText(panel, "BossTitle", "CHIMERA BOSS", 13, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.84f, 0.88f, 1f), new Vector2(12f, -4f), new Vector2(616f, 20f), FontStyle.Bold);
            _bossHpFill = CreateBar(panel, "BossHpBar", new Vector2(16f, -28f), new Vector2(608f, 16f),
                new Color(0.20f, 0.08f, 0.12f, 1f), new Color(0.96f, 0.18f, 0.38f, 1f));
            _bossBarPanel.SetActive(false);
        }

        private void BuildTelemetrySection(RectTransform root)
        {
            RectTransform pill = CreatePanel(root, "TelemetryPill", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-18f, -16f), new Vector2(252f, 36f), new Color(0.05f, 0.09f, 0.15f, 0.88f));
            pill.pivot = new Vector2(1f, 1f);
            _telemetryPill = pill.gameObject;
            var pillBtn = pill.gameObject.AddComponent<Button>();
            pillBtn.targetGraphic = pill.GetComponent<Image>();
            pillBtn.onClick.AddListener(ToggleTelemetryDrawer);

            _compactPillText = CreateText(pill, "PillLabel", "60 FPS  |  0 Units  |  [F1] Dev", 12,
                TextAnchor.MiddleCenter, new Color(0.45f, 0.90f, 1f, 1f), Vector2.zero, new Vector2(252f, 36f), FontStyle.Bold);

            RectTransform drawer = CreatePanel(root, "TelemetryDrawer", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-18f, -58f), new Vector2(326f, 286f), new Color(0.05f, 0.08f, 0.14f, 0.93f));
            drawer.pivot = new Vector2(1f, 1f);
            _telemetryDrawer = drawer.gameObject;

            CreateText(drawer, "TeleHeader", "ENGINEERING PROFILER & BENCHMARK", 11, TextAnchor.MiddleLeft,
                new Color(0.30f, 0.86f, 1f, 1f), new Vector2(12f, -10f), new Vector2(300f, 18f), FontStyle.Bold);

            _telemetryText = CreateText(drawer, "TeleBody", "", 12, TextAnchor.UpperLeft,
                new Color(0.90f, 0.94f, 0.98f, 1f), new Vector2(12f, -32f), new Vector2(302f, 88f), FontStyle.Normal);

            _poolBtnText = CreateActionButton(drawer, "PoolToggle", "Pool: ON [P]",
                new Vector2(12f, -124f), new Vector2(148f, 32f), new Color(0.13f, 0.26f, 0.40f, 1f),
                () => _gameManager.TogglePooling());

            _spatialBtnText = CreateActionButton(drawer, "SpatialToggle", "Spatial Grid: ON [H]",
                new Vector2(166f, -124f), new Vector2(148f, 32f), new Color(0.13f, 0.26f, 0.40f, 1f),
                () => _gameManager.ToggleSpatialGrid());

            _debugBtnText = CreateActionButton(drawer, "DebugToggle", "Grid/A*: OFF [G]",
                new Vector2(12f, -162f), new Vector2(148f, 32f), new Color(0.16f, 0.23f, 0.34f, 1f),
                () => _gameManager.ToggleDebugOverlay());

            CreateActionButton(drawer, "StressBtn", "+100 Mixed [T]",
                new Vector2(166f, -162f), new Vector2(148f, 32f), new Color(0.60f, 0.20f, 0.25f, 1f),
                () => _gameManager.SpawnStressBatch(100));

            _muteBtnText = CreateActionButton(drawer, "MuteBtn", "Audio: ON [M]",
                new Vector2(12f, -200f), new Vector2(148f, 32f), new Color(0.15f, 0.22f, 0.30f, 1f),
                () => _gameManager.ToggleAudioMute());

            CreateActionButton(drawer, "AimBtn", "Switch Aim [F]",
                new Vector2(166f, -200f), new Vector2(148f, 32f), new Color(0.15f, 0.22f, 0.30f, 1f),
                () => _gameManager.Player?.ToggleAimMode());

            CreateActionButton(drawer, "BossBtn", "Spawn Chimera Boss [B]",
                new Vector2(12f, -238f), new Vector2(302f, 32f), new Color(0.54f, 0.16f, 0.42f, 1f),
                () => _gameManager.SpawnBossNow());

            _telemetryDrawer.SetActive(false);
        }

        private void BuildLevelUpModal(RectTransform root)
        {
            RectTransform modal = CreateCenterModal(root, "LevelUpModal", new Vector2(736f, 380f));
            _levelUpModal = modal.gameObject;

            CreateText(modal, "LvHeader", "SQUAD LEVEL UP — CHOOSE AXIE / TANK MODULE", 21, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.85f, 0.30f, 1f), new Vector2(20f, -18f), new Vector2(696f, 34f), FontStyle.Bold);

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float x = 24f + (i * 234f);
                RectTransform card = CreatePanel(modal, $"UpgradeCard_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -66f), new Vector2(220f, 290f), new Color(0.11f, 0.16f, 0.25f, 1f));
                var outline = card.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.32f, 0.72f, 0.96f, 0.65f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);

                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card.GetComponent<Image>();
                btn.onClick.AddListener(() => _gameManager.SelectUpgrade(idx));

                var artGo = new GameObject("SkillCardArt");
                artGo.transform.SetParent(card, false);
                var artRect = artGo.AddComponent<RectTransform>();
                artRect.anchorMin = new Vector2(0.5f, 1f);
                artRect.anchorMax = new Vector2(0.5f, 1f);
                artRect.pivot = new Vector2(0.5f, 0.5f);
                artRect.anchoredPosition = new Vector2(0f, -76f);
                artRect.sizeDelta = new Vector2(118f, 118f);
                var artImg = artGo.AddComponent<Image>();
                artImg.preserveAspect = true;
                artImg.raycastTarget = false;
                _upgradeCardArt[i] = artImg;

                _upgradeTitles[i] = CreateText(card, "Title", $"[{i + 1}] Upgrade", 14, TextAnchor.MiddleCenter,
                    Color.white, new Vector2(10f, -148f), new Vector2(200f, 38f), FontStyle.Bold);
                _upgradeDescs[i] = CreateText(card, "Desc", "Bonus description", 12, TextAnchor.MiddleCenter,
                    new Color(0.72f, 0.89f, 0.98f, 1f), new Vector2(12f, -194f), new Vector2(196f, 76f), FontStyle.Normal);
            }

            _levelUpModal.SetActive(false);
        }

        private void BuildPauseModal(RectTransform root)
        {
            RectTransform modal = CreateCenterModal(root, "PauseModal", new Vector2(400f, 260f));
            _pauseModal = modal.gameObject;

            CreateText(modal, "PauseHeader", "BATTLE PAUSED", 24, TextAnchor.MiddleCenter,
                Color.white, new Vector2(20f, -24f), new Vector2(360f, 36f), FontStyle.Bold);

            CreateActionButton(modal, "ResumeBtn", "RESUME [ESC]",
                new Vector2(85f, -86f), new Vector2(230f, 42f), new Color(0.12f, 0.56f, 0.78f, 1f),
                () => _gameManager.TogglePause(), 15);
            CreateActionButton(modal, "RestartPauseBtn", "RESTART MISSION",
                new Vector2(85f, -138f), new Vector2(230f, 40f), new Color(0.24f, 0.30f, 0.40f, 1f),
                () => _gameManager.RestartRun(), 14);
            CreateActionButton(modal, "HubPauseBtn", "RETURN TO HUB & BAG",
                new Vector2(85f, -188f), new Vector2(230f, 40f), new Color(0.36f, 0.24f, 0.18f, 1f),
                () => _gameManager.ReturnToHangar(), 14);

            _pauseModal.SetActive(false);
        }

        private void BuildResultModal(RectTransform root)
        {
            RectTransform modal = CreateCenterModal(root, "ResultModal", new Vector2(560f, 396f));
            var outl = modal.gameObject.AddComponent<Outline>();
            outl.effectColor = new Color(1.0f, 0.82f, 0.28f, 0.8f);
            outl.effectDistance = new Vector2(2f, -2f);
            _resultModal = modal.gameObject;

            _resultHeaderText = CreateText(modal, "ResHeader", "STAGE VICTORY!", 28, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.85f, 0.28f, 1f), new Vector2(20f, -20f), new Vector2(520f, 40f), FontStyle.Bold);

            _resultSummaryText = CreateText(modal, "ResSummary", "", 15, TextAnchor.MiddleCenter,
                new Color(0.92f, 0.96f, 1f, 1f), new Vector2(24f, -70f), new Vector2(512f, 80f), FontStyle.Bold);

            RectTransform lootStrip = CreatePanel(modal, "LootStrip", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -162f), new Vector2(504f, 78f), new Color(0.10f, 0.14f, 0.22f, 1f));
            var iconGo = new GameObject("GearIcon");
            iconGo.transform.SetParent(lootStrip, false);
            var ir = iconGo.AddComponent<RectTransform>();
            ir.anchorMin = new Vector2(0f, 1f);
            ir.anchorMax = new Vector2(0f, 1f);
            ir.pivot = new Vector2(0f, 1f);
            ir.anchoredPosition = new Vector2(12f, -9f);
            ir.sizeDelta = new Vector2(60f, 60f);
            _resultGearIcon = iconGo.AddComponent<Image>();
            _resultGearIcon.preserveAspect = true;
            _resultGearIcon.enabled = false;
            _resultGearText = CreateText(lootStrip, "GearTxt", "", 13, TextAnchor.MiddleLeft, Color.white,
                new Vector2(84f, -8f), new Vector2(406f, 62f), FontStyle.Bold);

            RectTransform revivePanel = CreatePanel(modal, "SponsorReviveBtn", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(110f, -256f), new Vector2(340f, 44f), new Color(0.14f, 0.58f, 0.34f, 1f));
            var revBtn = revivePanel.gameObject.AddComponent<Button>();
            revBtn.targetGraphic = revivePanel.GetComponent<Image>();
            revBtn.onClick.AddListener(() => _gameManager.UseSponsorRevive());
            CreateText(revivePanel, "Lbl", "FREE SPONSOR REVIVE (100% HP + SHIELD)", 13, TextAnchor.MiddleCenter, Color.white,
                Vector2.zero, new Vector2(340f, 44f), FontStyle.Bold);
            _reviveBtnObj = revivePanel.gameObject;

            CreateActionButton(modal, "RetryBtn", "DEPLOY AGAIN",
                new Vector2(54f, -318f), new Vector2(214f, 48f), new Color(0.88f, 0.42f, 0.12f, 1f),
                () => _gameManager.RestartRun(), 15);
            CreateActionButton(modal, "HubBtn", "HUB (INVENTORY / SHOP)",
                new Vector2(292f, -318f), new Vector2(214f, 48f), new Color(0.18f, 0.36f, 0.58f, 1f),
                () => _gameManager.ReturnToHangar(), 13);

            _resultModal.SetActive(false);
        }

        private RectTransform CreateCenterModal(RectTransform root, string name, Vector2 size)
        {
            RectTransform rect = CreatePanel(root, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, size, new Color(0.05f, 0.08f, 0.14f, 0.95f));
            rect.pivot = new Vector2(0.5f, 0.5f);
            return rect;
        }

        private static RectTransform CreatePanel(
            RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 anchoredPos, Vector2 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.color = color;
            return rect;
        }

        private Image CreateBar(
            RectTransform parent, string name, Vector2 pos, Vector2 size, Color bgColor, Color fillColor)
        {
            RectTransform bg = CreatePanel(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size, bgColor);
            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(bg, false);
            var fillRect = fillGo.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            var fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = _whiteSprite;
            fillImg.color = fillColor;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillAmount = 1f;
            return fillImg;
        }

        private Text CreateText(
            RectTransform parent, string name, string content, int fontSize,
            TextAnchor align, Color color, Vector2 pos, Vector2 size, FontStyle style)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;

            var txt = go.AddComponent<Text>();
            txt.font = _font;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = color;
            txt.fontStyle = style;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            return txt;
        }

        private Text CreateActionButton(
            RectTransform parent, string name, string label, Vector2 pos, Vector2 size,
            Color bgColor, UnityEngine.Events.UnityAction onClick, int fontSize = 12)
        {
            RectTransform rect = CreatePanel(parent, name, new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size, bgColor);
            var btn = rect.gameObject.AddComponent<Button>();
            btn.targetGraphic = rect.GetComponent<Image>();
            btn.onClick.AddListener(onClick);

            var txt = CreateText(rect, "Label", label, fontSize, TextAnchor.MiddleCenter, Color.white,
                Vector2.zero, size, FontStyle.Bold);
            return txt;
        }
    }
}
