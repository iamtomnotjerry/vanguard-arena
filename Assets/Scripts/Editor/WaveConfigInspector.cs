using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VanguardArena.Core.Waves;
using VanguardArena.Runtime.Data;

namespace VanguardArena.Editor
{
    /// <summary>
    /// Custom Inspector for WaveConfigSO surfacing real-time Core validation status
    /// and a direct launch button into the Wave & Balance Designer EditorWindow.
    /// </summary>
    [CustomEditor(typeof(WaveConfigSO))]
    public sealed class WaveConfigInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var config = (WaveConfigSO)target;
            List<ValidationIssue> issues = WaveConfigValidator.Validate(config.Document);

            int errors = 0;
            int warnings = 0;
            for (int i = 0; i < issues.Count; i++)
            {
                if (issues[i].IsError) errors++;
                else warnings++;
            }

            EditorGUILayout.Space(4f);
            if (errors > 0)
            {
                EditorGUILayout.HelpBox($"Balance Validation Failed: {errors} error(s), {warnings} warning(s). Open Wave & Balance Designer to fix.", MessageType.Error);
            }
            else if (warnings > 0)
            {
                EditorGUILayout.HelpBox($"Balance Validation Passed with {warnings} warning(s).", MessageType.Warning);
            }
            else
            {
                int waveCount = config.Document?.Waves?.Count ?? 0;
                int archetypeCount = config.Document?.Archetypes?.Count ?? 0;
                EditorGUILayout.HelpBox($"Valid Config: {archetypeCount} enemy archetypes, {waveCount} waves — 0 errors.", MessageType.Info);
            }

            if (GUILayout.Button("Open Wave & Balance Designer Window", GUILayout.Height(30f)))
            {
                WaveBalanceDesignerWindow.OpenWindow();
            }

            EditorGUILayout.Space(6f);
            DrawDefaultInspector();
        }
    }
}
