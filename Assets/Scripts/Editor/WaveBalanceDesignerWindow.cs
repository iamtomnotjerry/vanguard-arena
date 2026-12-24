using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using VanguardArena.Core.Waves;
using VanguardArena.Runtime.Data;

namespace VanguardArena.Editor
{
    /// <summary>
    /// Custom Unity EditorWindow enabling designers to author enemy archetypes and waves,
    /// preview total wave threat/spawn curves, run shared Core validation, and import/export JSON.
    /// Open via: Tools -> Vanguard Arena -> Wave & Balance Designer
    /// </summary>
    public sealed class WaveBalanceDesignerWindow : EditorWindow
    {
        private WaveConfigSO _targetConfig;
        private Vector2 _leftScroll;
        private Vector2 _rightScroll;
        private int _selectedTab;
        private int _selectedWaveIndex;
        private List<ValidationIssue> _lastIssues = new List<ValidationIssue>();

        private static readonly string[] Tabs = { "Waves & Spawn Curve", "Enemy Archetypes", "Validation & JSON" };

        [MenuItem("Tools/Vanguard Arena/Wave & Balance Designer")]
        public static void OpenWindow()
        {
            var window = GetWindow<WaveBalanceDesignerWindow>("Wave & Balance Designer");
            window.minSize = new Vector2(820f, 520f);
            window.AutoBindDefaultConfig();
            window.Show();
        }

        private void OnEnable()
        {
            AutoBindDefaultConfig();
        }

        private void AutoBindDefaultConfig()
        {
            if (_targetConfig != null) return;
            _targetConfig = AssetDatabase.LoadAssetAtPath<WaveConfigSO>("Assets/Resources/WaveConfig.asset");
            if (_targetConfig == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:WaveConfigSO");
                if (guids.Length > 0)
                {
                    _targetConfig = AssetDatabase.LoadAssetAtPath<WaveConfigSO>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }
            }

            RunValidation();
        }

        private void OnGUI()
        {
            DrawTopToolbar();

            if (_targetConfig == null)
            {
                EditorGUILayout.HelpBox("No WaveConfigSO asset assigned. Click 'Create Default Asset' to generate Assets/Resources/WaveConfig.asset.", MessageType.Info);
                if (GUILayout.Button("Create Default WaveConfig Asset", GUILayout.Height(32f)))
                {
                    _targetConfig = ArenaProjectBuilder.EnsureWaveConfigAsset();
                    RunValidation();
                }
                return;
            }

            if (_targetConfig.Document == null)
            {
                _targetConfig.Document = WaveConfigValidator.CreateDefaultDocument();
            }

            _selectedTab = GUILayout.Toolbar(_selectedTab, Tabs, GUILayout.Height(26f));
            EditorGUILayout.Space(6f);

            switch (_selectedTab)
            {
                case 0:
                    DrawWavesTab();
                    break;
                case 1:
                    DrawArchetypesTab();
                    break;
                default:
                    DrawValidationAndJsonTab();
                    break;
            }
        }

        private void DrawTopToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                EditorGUI.BeginChangeCheck();
                _targetConfig = (WaveConfigSO)EditorGUILayout.ObjectField("Config Asset", _targetConfig, typeof(WaveConfigSO), false, GUILayout.Width(340f));
                if (EditorGUI.EndChangeCheck())
                {
                    RunValidation();
                }

                GUILayout.FlexibleSpace();

                int errors = CountIssues(true);
                int warns = CountIssues(false);
                Color prevColor = GUI.contentColor;
                GUI.contentColor = errors > 0 ? new Color(1f, 0.4f, 0.4f) : (warns > 0 ? new Color(1f, 0.85f, 0.35f) : new Color(0.45f, 0.95f, 0.6f));
                GUILayout.Label($"Errors: {errors}  |  Warnings: {warns}", EditorStyles.boldLabel);
                GUI.contentColor = prevColor;

                if (GUILayout.Button("Validate", EditorStyles.toolbarButton, GUILayout.Width(72f)))
                {
                    RunValidation();
                }

                if (GUILayout.Button("Save Asset", EditorStyles.toolbarButton, GUILayout.Width(80f)))
                {
                    EditorUtility.SetDirty(_targetConfig);
                    AssetDatabase.SaveAssets();
                    RunValidation();
                }
            }
        }

        private void DrawWavesTab()
        {
            WaveConfigDocument doc = _targetConfig.Document;
            DrawSpawnCurveChart(doc);
            EditorGUILayout.Space(8f);

            using (new EditorGUILayout.HorizontalScope())
            {
                // Left pane: wave list
                using (new EditorGUILayout.VerticalScope("box", GUILayout.Width(240f)))
                {
                    EditorGUILayout.LabelField("Defined Waves", EditorStyles.boldLabel);
                    _leftScroll = EditorGUILayout.BeginScrollView(_leftScroll);

                    for (int i = 0; i < doc.Waves.Count; i++)
                    {
                        WaveDefinitionData w = doc.Waves[i];
                        int totalMobs = SumWaveEnemies(w);
                        GUIStyle style = i == _selectedWaveIndex ? EditorStyles.miniButtonMid : EditorStyles.miniButton;
                        if (GUILayout.Button($"W{w.WaveNumber}: {totalMobs} mobs ({w.DurationSeconds:0}s)", style, GUILayout.Height(26f)))
                        {
                            _selectedWaveIndex = i;
                        }
                    }

                    EditorGUILayout.EndScrollView();

                    if (GUILayout.Button("+ Add Wave", GUILayout.Height(26f)))
                    {
                        Undo.RecordObject(_targetConfig, "Add Wave");
                        int nextNum = doc.Waves.Count + 1;
                        doc.Waves.Add(new WaveDefinitionData
                        {
                            WaveNumber = nextNum,
                            Title = $"Wave {nextNum} - Custom Sector",
                            DurationSeconds = 30f,
                            HpMultiplier = 1f + ((nextNum - 1) * 0.2f),
                            SpeedMultiplier = 1f + ((nextNum - 1) * 0.05f),
                            Groups = new List<WaveSpawnGroupData>
                            {
                                new WaveSpawnGroupData { ArchetypeId = doc.Archetypes.Count > 0 ? doc.Archetypes[0].Id : "swarmer", Count = 30, SpawnInterval = 0.55f, StartDelay = 0.5f }
                            }
                        });
                        _selectedWaveIndex = doc.Waves.Count - 1;
                        MarkDirtyAndValidate();
                    }
                }

                // Right pane: wave details
                using (new EditorGUILayout.VerticalScope("box"))
                {
                    if (doc.Waves.Count == 0)
                    {
                        EditorGUILayout.LabelField("No waves configured.");
                        return;
                    }

                    _selectedWaveIndex = Mathf.Clamp(_selectedWaveIndex, 0, doc.Waves.Count - 1);
                    WaveDefinitionData wave = doc.Waves[_selectedWaveIndex];

                    _rightScroll = EditorGUILayout.BeginScrollView(_rightScroll);
                    EditorGUI.BeginChangeCheck();

                    wave.WaveNumber = EditorGUILayout.IntField("Wave Number", wave.WaveNumber);
                    wave.Title = EditorGUILayout.TextField("Display Title", wave.Title);
                    wave.DurationSeconds = EditorGUILayout.FloatField("Duration (sec)", wave.DurationSeconds);
                    wave.HpMultiplier = EditorGUILayout.FloatField("HP Multiplier", wave.HpMultiplier);
                    wave.SpeedMultiplier = EditorGUILayout.FloatField("Speed Multiplier", wave.SpeedMultiplier);

                    EditorGUILayout.Space(8f);
                    EditorGUILayout.LabelField("Spawn Groups", EditorStyles.boldLabel);

                    string[] archetypeIds = GetArchetypeIds(doc);
                    for (int g = 0; g < wave.Groups.Count; g++)
                    {
                        WaveSpawnGroupData grp = wave.Groups[g];
                        using (new EditorGUILayout.VerticalScope("helpbox"))
                        {
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                EditorGUILayout.LabelField($"Group #{g + 1}", EditorStyles.boldLabel);
                                if (GUILayout.Button("Remove", GUILayout.Width(68f)))
                                {
                                    wave.Groups.RemoveAt(g);
                                    MarkDirtyAndValidate();
                                    break;
                                }
                            }

                            int currentIdx = System.Array.IndexOf(archetypeIds, grp.ArchetypeId);
                            if (currentIdx >= 0 && archetypeIds.Length > 0)
                            {
                                int picked = EditorGUILayout.Popup("Archetype", currentIdx, archetypeIds);
                                grp.ArchetypeId = archetypeIds[picked];
                            }
                            else
                            {
                                grp.ArchetypeId = EditorGUILayout.TextField("Archetype Id", grp.ArchetypeId);
                            }

                            grp.Count = EditorGUILayout.IntField("Spawn Count", grp.Count);
                            grp.SpawnInterval = EditorGUILayout.FloatField("Spawn Interval (s)", grp.SpawnInterval);
                            grp.StartDelay = EditorGUILayout.FloatField("Start Delay (s)", grp.StartDelay);
                        }
                    }

                    if (GUILayout.Button("+ Add Spawn Group"))
                    {
                        wave.Groups.Add(new WaveSpawnGroupData
                        {
                            ArchetypeId = archetypeIds.Length > 0 ? archetypeIds[0] : "swarmer",
                            Count = 15,
                            SpawnInterval = 0.8f,
                            StartDelay = 2f
                        });
                        MarkDirtyAndValidate();
                    }

                    if (EditorGUI.EndChangeCheck())
                    {
                        MarkDirtyAndValidate();
                    }

                    EditorGUILayout.EndScrollView();
                }
            }
        }

        private void DrawSpawnCurveChart(WaveConfigDocument doc)
        {
            Rect chartRect = GUILayoutUtility.GetRect(10f, 88f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(chartRect, new Color(0.11f, 0.14f, 0.19f, 1f));

            if (doc.Waves.Count == 0) return;

            int maxTotal = 1;
            for (int i = 0; i < doc.Waves.Count; i++)
            {
                maxTotal = Mathf.Max(maxTotal, SumWaveEnemies(doc.Waves[i]));
            }

            float pad = 10f;
            float usableW = chartRect.width - (pad * 2f);
            float usableH = chartRect.height - 28f;
            float barSlot = usableW / doc.Waves.Count;
            float barW = Mathf.Clamp(barSlot * 0.65f, 18f, 90f);

            for (int i = 0; i < doc.Waves.Count; i++)
            {
                int total = SumWaveEnemies(doc.Waves[i]);
                float ratio = (float)total / maxTotal;
                float h = Mathf.Max(6f, usableH * ratio);
                float x = chartRect.x + pad + (i * barSlot) + ((barSlot - barW) * 0.5f);
                float y = chartRect.yMax - 20f - h;

                Color barCol = i == _selectedWaveIndex
                    ? new Color(0.24f, 0.82f, 0.98f, 1f)
                    : new Color(0.24f, 0.50f, 0.68f, 0.9f);
                EditorGUI.DrawRect(new Rect(x, y, barW, h), barCol);
                GUI.Label(new Rect(x - 6f, chartRect.yMax - 18f, barW + 12f, 16f), $"W{doc.Waves[i].WaveNumber} ({total})", EditorStyles.centeredGreyMiniLabel);
            }
        }

        private void DrawArchetypesTab()
        {
            WaveConfigDocument doc = _targetConfig.Document;
            _rightScroll = EditorGUILayout.BeginScrollView(_rightScroll);
            EditorGUI.BeginChangeCheck();

            for (int i = 0; i < doc.Archetypes.Count; i++)
            {
                EnemyArchetypeData a = doc.Archetypes[i];
                using (new EditorGUILayout.VerticalScope("box"))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"{a.DisplayName} ({a.Id})", EditorStyles.boldLabel);
                        if (doc.Archetypes.Count > 1 && GUILayout.Button("Delete", GUILayout.Width(64f)))
                        {
                            doc.Archetypes.RemoveAt(i);
                            MarkDirtyAndValidate();
                            break;
                        }
                    }

                    a.Id = EditorGUILayout.TextField("Id", a.Id);
                    a.DisplayName = EditorGUILayout.TextField("Display Name", a.DisplayName);
                    a.Shape = (EnemyShapeKind)EditorGUILayout.EnumPopup("Geometry Shape", a.Shape);
                    a.ColorHex = EditorGUILayout.TextField("Hex Color", a.ColorHex);
                    a.MaxHp = EditorGUILayout.FloatField("Max HP", a.MaxHp);
                    a.MoveSpeed = EditorGUILayout.FloatField("Move Speed", a.MoveSpeed);
                    a.ContactDamage = EditorGUILayout.FloatField("Contact Damage", a.ContactDamage);
                    a.Armor = EditorGUILayout.FloatField("Armor", a.Armor);
                    a.Radius = EditorGUILayout.FloatField("Collision Radius", a.Radius);
                    a.XpReward = EditorGUILayout.IntField("XP Reward", a.XpReward);
                    a.ScoreReward = EditorGUILayout.IntField("Score Reward", a.ScoreReward);
                }
            }

            if (GUILayout.Button("+ Add Enemy Archetype", GUILayout.Height(28f)))
            {
                doc.Archetypes.Add(new EnemyArchetypeData
                {
                    Id = $"unit_{doc.Archetypes.Count + 1}",
                    DisplayName = $"Custom Unit {doc.Archetypes.Count + 1}"
                });
                MarkDirtyAndValidate();
            }

            if (EditorGUI.EndChangeCheck())
            {
                MarkDirtyAndValidate();
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawValidationAndJsonTab()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Export Balance JSON...", GUILayout.Height(28f)))
                {
                    string path = EditorUtility.SaveFilePanel("Export Wave Config JSON", Application.dataPath, "vanguard_waves", "json");
                    if (!string.IsNullOrEmpty(path))
                    {
                        File.WriteAllText(path, _targetConfig.ExportJson(true));
                        Debug.Log($"[WaveBalanceDesigner] Exported wave config to {path}");
                    }
                }

                if (GUILayout.Button("Import Balance JSON...", GUILayout.Height(28f)))
                {
                    string path = EditorUtility.OpenFilePanel("Import Wave Config JSON", Application.dataPath, "json");
                    if (!string.IsNullOrEmpty(path))
                    {
                        string json = File.ReadAllText(path);
                        if (_targetConfig.TryImportJson(json, out string err))
                        {
                            MarkDirtyAndValidate();
                            Debug.Log($"[WaveBalanceDesigner] Imported wave config from {path}");
                        }
                        else
                        {
                            EditorUtility.DisplayDialog("Import Rejected by Validator", err, "OK");
                        }
                    }
                }

                if (GUILayout.Button("Reset to Defaults", GUILayout.Height(28f)))
                {
                    _targetConfig.Document = WaveConfigValidator.CreateDefaultDocument();
                    MarkDirtyAndValidate();
                }
            }

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Validation Report (Shared Core WaveConfigValidator)", EditorStyles.boldLabel);

            if (_lastIssues.Count == 0)
            {
                EditorGUILayout.HelpBox("All archetypes and wave schedules passed validation with 0 errors and 0 warnings.", MessageType.Info);
            }
            else
            {
                for (int i = 0; i < _lastIssues.Count; i++)
                {
                    ValidationIssue issue = _lastIssues[i];
                    EditorGUILayout.HelpBox(issue.ToString(), issue.IsError ? MessageType.Error : MessageType.Warning);
                }
            }
        }

        private void RunValidation()
        {
            _lastIssues = _targetConfig == null
                ? new List<ValidationIssue>()
                : WaveConfigValidator.Validate(_targetConfig.Document);
        }

        private void MarkDirtyAndValidate()
        {
            EditorUtility.SetDirty(_targetConfig);
            RunValidation();
        }

        private int CountIssues(bool errors)
        {
            int count = 0;
            for (int i = 0; i < _lastIssues.Count; i++)
            {
                if (_lastIssues[i].IsError == errors) count++;
            }
            return count;
        }

        private static int SumWaveEnemies(WaveDefinitionData wave)
        {
            int sum = 0;
            if (wave?.Groups == null) return 0;
            for (int i = 0; i < wave.Groups.Count; i++)
            {
                sum += Mathf.Max(0, wave.Groups[i].Count);
            }
            return sum;
        }

        private static string[] GetArchetypeIds(WaveConfigDocument doc)
        {
            var ids = new string[doc.Archetypes.Count];
            for (int i = 0; i < doc.Archetypes.Count; i++)
            {
                ids[i] = doc.Archetypes[i].Id;
            }
            return ids;
        }
    }
}
