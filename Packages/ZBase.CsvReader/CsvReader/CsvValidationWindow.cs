#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace CsvReader
{
    /// <summary>
    /// Editor window that lists every CSV data error collected during the last import batch,
    /// grouped by source file, with a shortcut to open the offending CSV. It is focused
    /// automatically after an import that produced errors (see <see cref="ShowIfErrors"/>) and
    /// is also reachable from Tools/Csv-Reader.
    /// </summary>
    public class CsvValidationWindow : EditorWindow
    {
        private Vector2 _scroll;

        [MenuItem("Tools/Csv-Reader/Validation Report")]
        public static void Open()
        {
            GetOrCreate().Show();
        }

        /// <summary>Focus/repaint the window if the last import produced errors. No-op otherwise.</summary>
        public static void ShowIfErrors()
        {
            if (CsvValidationReport.HasErrors == false)
            {
                return;
            }

            var window = GetOrCreate();
            window.Show();
            window.Focus();
            window.Repaint();
        }

        private static CsvValidationWindow GetOrCreate()
        {
            var window = GetWindow<CsvValidationWindow>();
            window.titleContent = new GUIContent("Csv Validation");
            window.minSize = new Vector2(440, 220);
            return window;
        }

        private void OnGUI()
        {
            var entries = CsvValidationReport.Entries;

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(
                    entries.Count == 0
                        ? "No CSV data errors."
                        : $"{CsvValidationReport.TotalCellErrors} data error(s) in {entries.Count} file(s).",
                    EditorStyles.boldLabel);

                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(entries.Count == 0))
                {
                    if (GUILayout.Button("Clear", EditorStyles.toolbarButton))
                    {
                        CsvValidationReport.Clear();
                    }
                }
            }

            if (entries.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "CSV imports that fail on bad cell values list every error here so you can fix them in one pass. " +
                    "Structural problems (missing column, empty file, unknown type) still fail fast in the Console.",
                    MessageType.Info);
                return;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            foreach (var entry in entries)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var label = string.IsNullOrEmpty(entry.FilePath) ? entry.ClassName : entry.FilePath;
                        EditorGUILayout.LabelField($"{label}  ({entry.CellErrors.Count})", EditorStyles.boldLabel);

                        GUILayout.FlexibleSpace();

                        using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(entry.FilePath)))
                        {
                            if (GUILayout.Button("Open CSV", GUILayout.Width(90)))
                            {
                                var asset = AssetDatabase.LoadMainAssetAtPath(entry.FilePath);
                                if (asset != null)
                                {
                                    EditorGUIUtility.PingObject(asset);
                                    AssetDatabase.OpenAsset(asset);
                                }
                            }
                        }
                    }

                    foreach (var cell in entry.CellErrors)
                    {
                        EditorGUILayout.LabelField(cell.ToString().TrimStart());
                    }
                }
            }

            EditorGUILayout.EndScrollView();
        }
    }
}
#endif
