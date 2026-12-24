using System.Collections.Generic;
using UnityEngine;
using VanguardArena.Core.Waves;

namespace VanguardArena.Runtime.Data
{
    [CreateAssetMenu(fileName = "EnemyArchetype", menuName = "Vanguard Arena/Enemy Archetype")]
    public sealed class EnemyArchetypeSO : ScriptableObject
    {
        public EnemyArchetypeData Data = new EnemyArchetypeData();
    }

    [CreateAssetMenu(fileName = "WaveConfig", menuName = "Vanguard Arena/Wave Config")]
    public sealed class WaveConfigSO : ScriptableObject
    {
        public WaveConfigDocument Document = WaveConfigValidator.CreateDefaultDocument();

        public string ExportJson(bool prettyPrint = true)
        {
            return JsonUtility.ToJson(Document, prettyPrint);
        }

        public bool TryImportJson(string json, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "JSON input is empty.";
                return false;
            }

            try
            {
                WaveConfigDocument parsed = JsonUtility.FromJson<WaveConfigDocument>(json);
                if (parsed == null)
                {
                    error = "Failed to deserialize WaveConfigDocument.";
                    return false;
                }

                List<ValidationIssue> issues = WaveConfigValidator.Validate(parsed);
                for (int i = 0; i < issues.Count; i++)
                {
                    if (issues[i].IsError)
                    {
                        error = issues[i].ToString();
                        return false;
                    }
                }

                Document = parsed;
                return true;
            }
            catch (System.Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }

    [CreateAssetMenu(fileName = "ArenaBalance", menuName = "Vanguard Arena/Arena Balance")]
    public sealed class ArenaBalanceSO : ScriptableObject
    {
        [Header("Arena Dimensions (World Units)")]
        public int GridWidth = 34;
        public int GridHeight = 22;
        public float TileSize = 1.25f;

        [Header("Spatial Hash & Pooling")]
        public float SpatialCellSize = 3.0f;
        public int EnemyPoolPrewarm = 120;
        public int ProjectilePoolPrewarm = 160;
        public int XpGemPoolPrewarm = 120;
        public int HitPulsePoolPrewarm = 96;

        [Header("Camera")]
        public float CameraOrthoSize = 11.2f;
        public float CameraSmoothSpeed = 8.0f;
    }
}
