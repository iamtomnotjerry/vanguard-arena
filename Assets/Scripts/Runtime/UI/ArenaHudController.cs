using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VanguardArena.Core.Pooling;
using VanguardArena.Runtime.Entities;
using VanguardArena.Runtime.Events;
using VanguardArena.Runtime.Rendering;
using VanguardArena.Runtime.Systems;

namespace VanguardArena.Runtime.UI
{
    /// <summary>
    /// Decoupled uGUI HUD featuring a Bang Bang Tank Hangar & Map Selector launch screen,
    /// clean combat vitals, pooled zero-GC floating damage popups, and a collapsible [F1] Engineering Telemetry drawer.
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

        // Top-left combat vitals
        private GameObject _vitalsPanel;
        private Image _hpFill;
        private Text _hpText;
        private Image _xpFill;
        private Text _levelText;
        private Image _dashFill;

        // Top-center wave header
        private GameObject _wavePanel;
        private Text _waveTitleText;
        private Text _scoreText;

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
        private int _lastWaveSec = -1;
        private string _lastWaveTitle;
        private int _lastKills = -1;
        private int _lastScore = -1;

        // Hangar / Tank Select + Map Select highlights
        private readonly Image[] _tankCardBgs = new Image[3];
        private readonly Outline[] _tankCardOutlines = new Outline[3];
        private readonly Image[] _mapBtnBgs = new Image[2];
        private readonly Outline[] _mapBtnOutlines = new Outline[2];
        private int _selectedTankIdx;
        private int _selectedMapIdx;

        // Center modals
        private GameObject _titleModal;
        private GameObject _levelUpModal;
        private GameObject _pauseModal;
        private GameObject _gameOverModal;
        private Text _gameOverSummaryText;
        private readonly Text[] _upgradeTitles = new Text[3];
        private readonly Text[] _upgradeDescs = new Text[3];

        private static readonly Color CardIdle = new Color(0.10f, 0.14f, 0.22f, 0.96f);
        private static readonly Color CardSelected = new Color(0.14f, 0.36f, 0.56f, 0.98f);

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
            RefreshHangarSelections();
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
        }

        private void OnDisable()
        {
            if (_gameManager == null) return;
            _gameManager.EventBus.PhaseChanged -= HandlePhaseChanged;
            _gameManager.EventBus.HudUpdated -= HandleHudUpdated;
            _gameManager.EventBus.TelemetryUpdated -= HandleTelemetryUpdated;
            _gameManager.EventBus.LevelUpChoicesReady -= HandleLevelUpChoices;
            _gameManager.EventBus.DamageDealt -= HandleDamageDealt;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1))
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
            bool inHangar = phase == GamePhase.Title;
            if (_vitalsPanel != null) _vitalsPanel.SetActive(!inHangar);
            if (_wavePanel != null) _wavePanel.SetActive(!inHangar);
            if (_telemetryPill != null) _telemetryPill.SetActive(!inHangar);
            if (inHangar && _telemetryDrawer != null)
            {
                _telemetryExpanded = false;
                _telemetryDrawer.SetActive(false);
            }

            _titleModal.SetActive(inHangar);
            _levelUpModal.SetActive(phase == GamePhase.LevelUpDraft);
            _pauseModal.SetActive(phase == GamePhase.Paused);
            _gameOverModal.SetActive(phase == GamePhase.GameOver);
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

            _dashFill.fillAmount = snap.DashCooldown01;

            int waveSec = Mathf.CeilToInt(snap.WaveRemaining);
            if (waveSec != _lastWaveSec || !string.Equals(snap.WaveTitle, _lastWaveTitle, System.StringComparison.Ordinal))
            {
                _lastWaveSec = waveSec;
                _lastWaveTitle = snap.WaveTitle;
                _sb.Clear();
                _sb.Append(snap.WaveTitle).Append("   (").Append(waveSec).Append("s)");
                _waveTitleText.text = _sb.ToString();
            }

            if (snap.Kills != _lastKills || snap.Score != _lastScore)
            {
                _lastKills = snap.Kills;
                _lastScore = snap.Score;
                _sb.Clear();
                _sb.Append("KILLS: ").Append(snap.Kills).Append("   |   SCORE: ").Append(snap.Score);
                _scoreText.text = _sb.ToString();
            }

            if (_gameManager.CurrentPhase == GamePhase.GameOver)
            {
                _sb.Clear();
                _sb.Append("Reached Wave ").Append(snap.WaveNumber)
                   .Append("\nEnemy Tanks Destroyed: ").Append(snap.Kills)
                   .Append("\nFinal Score: ").Append(snap.Score);
                _gameOverSummaryText.text = _sb.ToString();
            }
        }

        private void HandleTelemetryUpdated(TelemetrySnapshot t)
        {
            if (_gameManager.CurrentPhase == GamePhase.Title) return;

            _sb.Clear();
            _sb.Append(Mathf.RoundToInt(t.Fps)).Append(" FPS  |  ")
               .Append(t.ActiveEnemies).Append(" Tanks  |  [F1] Dev");
            _compactPillText.text = _sb.ToString();

            if (!_telemetryExpanded) return;

            _sb.Clear();
            _sb.Append("FPS: ").Append(Mathf.RoundToInt(t.Fps)).Append("  (");
            AppendTenths(_sb, t.FrameTimeMs);
            _sb.Append(" ms)\n");
            _sb.Append("GC Alloc/Frame: ");
            AppendTenths(_sb, t.GcAllocKbPerFrame);
            _sb.Append(" KB\n");
            _sb.Append("Active: ").Append(t.ActiveEnemies).Append(" Tank  |  ")
               .Append(t.ActiveProjectiles).Append(" Shell  |  ")
               .Append(t.ActiveXpGems).Append(" Drop\n");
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
            BuildTelemetrySection(root);
            BuildHangarTitleModal(root);
            BuildLevelUpModal(root);
            BuildPauseModal(root);
            BuildGameOverModal(root);
        }

        private void BuildVitalsPanel(RectTransform root)
        {
            RectTransform panel = CreatePanel(root, "VitalsPanel", new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -16f), new Vector2(300f, 108f), new Color(0.05f, 0.08f, 0.14f, 0.86f));
            _vitalsPanel = panel.gameObject;

            _hpFill = CreateBar(panel, "HpBar", new Vector2(12f, -14f), new Vector2(276f, 22f),
                new Color(0.15f, 0.20f, 0.28f, 1f), new Color(0.92f, 0.25f, 0.32f, 1f));
            _hpText = CreateText(panel, "HpText", "HP 115 / 115", 13, TextAnchor.MiddleCenter, Color.white,
                new Vector2(12f, -14f), new Vector2(276f, 22f), FontStyle.Bold);

            _xpFill = CreateBar(panel, "XpBar", new Vector2(12f, -44f), new Vector2(276f, 16f),
                new Color(0.13f, 0.18f, 0.26f, 1f), new Color(0.18f, 0.86f, 0.56f, 1f));
            _levelText = CreateText(panel, "LevelText", "LV 1   XP 0/35", 12, TextAnchor.MiddleLeft, new Color(0.86f, 0.94f, 1f, 1f),
                new Vector2(12f, -64f), new Vector2(210f, 18f), FontStyle.Bold);

            CreateText(panel, "DashLabel", "BOOST [SPACE]", 11, TextAnchor.MiddleLeft, new Color(0.54f, 0.86f, 1f, 1f),
                new Vector2(12f, -84f), new Vector2(106f, 16f), FontStyle.Bold);
            _dashFill = CreateBar(panel, "DashBar", new Vector2(120f, -87f), new Vector2(168f, 10f),
                new Color(0.13f, 0.18f, 0.26f, 1f), new Color(0.24f, 0.78f, 0.98f, 1f));
        }

        private void BuildWaveHeader(RectTransform root)
        {
            RectTransform panel = CreatePanel(root, "WavePanel", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -16f), new Vector2(410f, 64f), new Color(0.05f, 0.08f, 0.14f, 0.86f));
            panel.pivot = new Vector2(0.5f, 1f);
            _wavePanel = panel.gameObject;

            _waveTitleText = CreateText(panel, "WaveTitle", "Wave 1 - Perimeter Probe (28s)", 16, TextAnchor.MiddleCenter,
                Color.white, new Vector2(10f, -6f), new Vector2(390f, 26f), FontStyle.Bold);
            _scoreText = CreateText(panel, "ScoreText", "KILLS: 0   |   SCORE: 0", 13, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.86f, 0.38f, 1f), new Vector2(10f, -34f), new Vector2(390f, 22f), FontStyle.Bold);
        }

        private void BuildTelemetrySection(RectTransform root)
        {
            // Compact unobtrusive pill by default (keeps battlefield wide open)
            RectTransform pill = CreatePanel(root, "TelemetryPill", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-18f, -16f), new Vector2(252f, 36f), new Color(0.05f, 0.09f, 0.15f, 0.88f));
            pill.pivot = new Vector2(1f, 1f);
            _telemetryPill = pill.gameObject;
            var pillBtn = pill.gameObject.AddComponent<Button>();
            pillBtn.targetGraphic = pill.GetComponent<Image>();
            pillBtn.onClick.AddListener(ToggleTelemetryDrawer);

            _compactPillText = CreateText(pill, "PillLabel", "60 FPS  |  0 Tanks  |  [F1] Dev", 12,
                TextAnchor.MiddleCenter, new Color(0.45f, 0.90f, 1f, 1f), Vector2.zero, new Vector2(252f, 36f), FontStyle.Bold);

            // Expandable Engineering Benchmark Drawer
            RectTransform drawer = CreatePanel(root, "TelemetryDrawer", new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-18f, -58f), new Vector2(326f, 250f), new Color(0.05f, 0.08f, 0.14f, 0.92f));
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

            CreateActionButton(drawer, "StressBtn", "+100 Tanks [T]",
                new Vector2(166f, -162f), new Vector2(148f, 32f), new Color(0.60f, 0.20f, 0.25f, 1f),
                () => _gameManager.SpawnStressBatch(100));

            _muteBtnText = CreateActionButton(drawer, "MuteBtn", "Audio: ON [M]",
                new Vector2(12f, -202f), new Vector2(148f, 32f), new Color(0.15f, 0.22f, 0.30f, 1f),
                () => _gameManager.ToggleAudioMute());

            CreateActionButton(drawer, "AimBtn", "Switch Aim [F]",
                new Vector2(166f, -202f), new Vector2(148f, 32f), new Color(0.15f, 0.22f, 0.30f, 1f),
                () => _gameManager.Player?.ToggleAimMode());

            _telemetryDrawer.SetActive(false);
        }

        private void BuildHangarTitleModal(RectTransform root)
        {
            RectTransform modal = CreateCenterModal(root, "HangarModal", new Vector2(780f, 520f));
            _titleModal = modal.gameObject;

            CreateText(modal, "GameTitle", "VANGUARD TANK ARENA", 34, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.84f, 0.28f, 1f), new Vector2(20f, -18f), new Vector2(740f, 46f), FontStyle.Bold);
            CreateText(modal, "Sub", "Select Your Tank & Battlefield  |  WASD Move · SPACE Boost · Auto/Mouse Aim [F] · Dev Profiler [F1]",
                13, TextAnchor.MiddleCenter, new Color(0.76f, 0.86f, 0.96f, 1f),
                new Vector2(20f, -64f), new Vector2(740f, 24f), FontStyle.Normal);

            // 3 Real Tank Cards with live Bang Bang tank body + turret sprite previews!
            TankVisualKind[] kinds = { TankVisualKind.Steel, TankVisualKind.FlyingWing, TankVisualKind.Po };
            string[] names = { "STEEL (IRON)", "FLYING WING", "PANDA PO" };
            string[] specs =
            {
                "Balanced · Plasma Cannon\nHP 115 | Armor 14 | Crit 20%",
                "High Speed · Pierce Missiles\nHP 100 | Speed 7.9 | Pierce 2",
                "Heavy Tank · Bamboo Buns\nHP 140 | Armor 24 | High DMG"
            };

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                TankVisualKind kind = kinds[i];
                float x = 26f + (i * 246f);
                RectTransform card = CreatePanel(modal, $"TankCard_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -104f), new Vector2(232f, 232f), CardIdle);
                _tankCardBgs[i] = card.GetComponent<Image>();
                var cardOutline = card.gameObject.AddComponent<Outline>();
                cardOutline.effectColor = new Color(1.0f, 0.82f, 0.28f, 0.95f);
                cardOutline.effectDistance = new Vector2(2f, -2f);
                _tankCardOutlines[i] = cardOutline;

                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = _tankCardBgs[i];
                btn.onClick.AddListener(() =>
                {
                    _selectedTankIdx = idx;
                    _gameManager.SelectPlayerTank(kind);
                    RefreshHangarSelections();
                });

                // Real tank preview (Body + Turret layered cleanly)
                BangBangAtlasLibrary.TankSpriteSet set = _gameManager != null ? _gameManager.Atlas.GetTank(kind) : null;
                if (set != null && set.PreviewBody != null)
                {
                    var bodyImgGo = new GameObject("PreviewBody");
                    bodyImgGo.transform.SetParent(card, false);
                    var bRect = bodyImgGo.AddComponent<RectTransform>();
                    bRect.anchorMin = new Vector2(0.5f, 1f);
                    bRect.anchorMax = new Vector2(0.5f, 1f);
                    bRect.pivot = new Vector2(0.5f, 0.5f);
                    bRect.anchoredPosition = new Vector2(0f, -72f);
                    bRect.sizeDelta = new Vector2(96f, 96f);
                    var bImg = bodyImgGo.AddComponent<Image>();
                    bImg.sprite = set.PreviewBody;
                    bImg.preserveAspect = true;
                    bImg.raycastTarget = false;

                    if (set.PreviewTurret != null)
                    {
                        var tImgGo = new GameObject("PreviewTurret");
                        tImgGo.transform.SetParent(card, false);
                        var tRect = tImgGo.AddComponent<RectTransform>();
                        tRect.anchorMin = new Vector2(0.5f, 1f);
                        tRect.anchorMax = new Vector2(0.5f, 1f);
                        tRect.pivot = new Vector2(0.5f, 0.5f);
                        tRect.anchoredPosition = new Vector2(0f, -72f);
                        tRect.sizeDelta = new Vector2(72f, 72f);
                        var tImg = tImgGo.AddComponent<Image>();
                        tImg.sprite = set.PreviewTurret;
                        tImg.preserveAspect = true;
                        tImg.raycastTarget = false;
                    }
                }

                CreateText(card, "Name", names[i], 16, TextAnchor.MiddleCenter, Color.white,
                    new Vector2(10f, -134f), new Vector2(212f, 26f), FontStyle.Bold);
                CreateText(card, "Specs", specs[i], 12, TextAnchor.MiddleCenter, new Color(0.75f, 0.88f, 0.98f, 1f),
                    new Vector2(10f, -162f), new Vector2(212f, 54f), FontStyle.Normal);
            }

            // 2 Battlefield Map Selector Buttons
            CreateText(modal, "MapLabel", "BATTLEFIELD MAP", 12, TextAnchor.MiddleCenter,
                new Color(0.60f, 0.82f, 0.96f, 1f), new Vector2(20f, -348f), new Vector2(740f, 22f), FontStyle.Bold);

            string[] mapNames = { "FROZEN FORTRESS (ICE)", "JUNGLE RUINS (TEMPLE)" };
            for (int m = 0; m < 2; m++)
            {
                int mapIdx = m;
                float x = 140f + (m * 256f);
                RectTransform mCard = CreatePanel(modal, $"MapBtn_{m}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -374f), new Vector2(244f, 44f), CardIdle);
                _mapBtnBgs[m] = mCard.GetComponent<Image>();
                var mapOutline = mCard.gameObject.AddComponent<Outline>();
                mapOutline.effectColor = new Color(1.0f, 0.82f, 0.28f, 0.95f);
                mapOutline.effectDistance = new Vector2(2f, -2f);
                _mapBtnOutlines[m] = mapOutline;
                var btn = mCard.gameObject.AddComponent<Button>();
                btn.targetGraphic = _mapBtnBgs[m];
                btn.onClick.AddListener(() =>
                {
                    _selectedMapIdx = mapIdx;
                    _gameManager.SelectBattlefieldMap(mapIdx);
                    RefreshHangarSelections();
                });

                CreateText(mCard, "Label", mapNames[m], 13, TextAnchor.MiddleCenter, Color.white,
                    Vector2.zero, new Vector2(244f, 44f), FontStyle.Bold);
            }

            CreateActionButton(modal, "StartBtn", "DEPLOY TANK  [ENTER]",
                new Vector2(250f, -440f), new Vector2(280f, 56f), new Color(0.88f, 0.42f, 0.12f, 1f),
                () => _gameManager.StartRun(), 18);
        }

        private void RefreshHangarSelections()
        {
            for (int i = 0; i < _tankCardBgs.Length; i++)
            {
                bool active = i == _selectedTankIdx;
                if (_tankCardBgs[i] != null) _tankCardBgs[i].color = active ? CardSelected : CardIdle;
                if (_tankCardOutlines[i] != null) _tankCardOutlines[i].enabled = active;
            }

            for (int m = 0; m < _mapBtnBgs.Length; m++)
            {
                bool active = m == _selectedMapIdx;
                if (_mapBtnBgs[m] != null) _mapBtnBgs[m].color = active ? CardSelected : CardIdle;
                if (_mapBtnOutlines[m] != null) _mapBtnOutlines[m].enabled = active;
            }
        }

        private void BuildLevelUpModal(RectTransform root)
        {
            RectTransform modal = CreateCenterModal(root, "LevelUpModal", new Vector2(680f, 300f));
            _levelUpModal = modal.gameObject;

            CreateText(modal, "LvHeader", "TANK LEVEL UP — CHOOSE UPGRADE", 22, TextAnchor.MiddleCenter,
                new Color(1.0f, 0.85f, 0.30f, 1f), new Vector2(20f, -20f), new Vector2(640f, 36f), FontStyle.Bold);

            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float x = 24f + (i * 216f);
                RectTransform card = CreatePanel(modal, $"UpgradeCard_{i}", new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -76f), new Vector2(200f, 192f), new Color(0.11f, 0.16f, 0.25f, 1f));

                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card.GetComponent<Image>();
                btn.onClick.AddListener(() => _gameManager.SelectUpgrade(idx));

                _upgradeTitles[i] = CreateText(card, "Title", $"[{i + 1}] Upgrade", 15, TextAnchor.MiddleCenter,
                    Color.white, new Vector2(10f, -24f), new Vector2(180f, 44f), FontStyle.Bold);
                _upgradeDescs[i] = CreateText(card, "Desc", "Bonus description", 13, TextAnchor.MiddleCenter,
                    new Color(0.70f, 0.88f, 0.98f, 1f), new Vector2(12f, -84f), new Vector2(176f, 74f), FontStyle.Normal);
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
            CreateActionButton(modal, "RestartPauseBtn", "RESTART BATTLE",
                new Vector2(85f, -138f), new Vector2(230f, 40f), new Color(0.24f, 0.30f, 0.40f, 1f),
                () => _gameManager.RestartRun(), 14);
            CreateActionButton(modal, "HangarPauseBtn", "CHANGE TANK / MAP",
                new Vector2(85f, -188f), new Vector2(230f, 40f), new Color(0.32f, 0.24f, 0.20f, 1f),
                () => _gameManager.ReturnToHangar(), 14);

            _pauseModal.SetActive(false);
        }

        private void BuildGameOverModal(RectTransform root)
        {
            RectTransform modal = CreateCenterModal(root, "GameOverModal", new Vector2(460f, 300f));
            _gameOverModal = modal.gameObject;

            CreateText(modal, "GoHeader", "TANK DESTROYED", 26, TextAnchor.MiddleCenter,
                new Color(1f, 0.36f, 0.38f, 1f), new Vector2(20f, -22f), new Vector2(420f, 40f), FontStyle.Bold);

            _gameOverSummaryText = CreateText(modal, "GoSummary", "", 16, TextAnchor.MiddleCenter,
                new Color(0.92f, 0.95f, 0.98f, 1f), new Vector2(30f, -76f), new Vector2(400f, 92f), FontStyle.Normal);

            CreateActionButton(modal, "RetryBtn", "DEPLOY AGAIN",
                new Vector2(40f, -196f), new Vector2(180f, 48f), new Color(0.88f, 0.42f, 0.12f, 1f),
                () => _gameManager.RestartRun(), 15);
            CreateActionButton(modal, "ChangeTankBtn", "HANGAR",
                new Vector2(240f, -196f), new Vector2(180f, 48f), new Color(0.22f, 0.30f, 0.42f, 1f),
                () => _gameManager.ReturnToHangar(), 15);

            _gameOverModal.SetActive(false);
        }

        private RectTransform CreateCenterModal(RectTransform root, string name, Vector2 size)
        {
            RectTransform rect = CreatePanel(root, name, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, size, new Color(0.05f, 0.08f, 0.14f, 0.94f));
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
