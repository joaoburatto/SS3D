using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>The converter's inspector with nothing picked: the table, its map tags and the rows that match nothing.</summary>
    internal static class Ss13TableOverview
    {
        /// <param name="usedRows">The rows some type in the map matched.</param>
        public static void Draw(Ss13ConversionTableSo table, Ss13MapConversionSo conversion, IEnumerable<int> usedRows)
        {
            Ss13ConverterTheme.Header("Conversion table");
            if (table == null)
            {
                GUILayout.Label("None: the /tg/ YAML maps the types.", Ss13ConverterTheme.Wrap);
                return;
            }

            HashSet<int> used = new(usedRows);
            List<int> unused = Enumerable.Range(0, table.Rows.Count).Where(i => !used.Contains(i)).ToList();
            GUILayout.Label(table.name, Ss13ConverterTheme.Title);
            EditorGUILayout.BeginHorizontal();
            Ss13ConverterTheme.Chip($"{table.Rows.Count} rows", Ss13ConverterTheme.Text);
            foreach (string tag in table.MapTags)
                Ss13ConverterTheme.Chip(tag, Ss13ConverterTheme.Info, "Map tag");
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            if (Ss13ConverterTheme.QuietButton("Table", "Table", "Select the table asset", Ss13ConverterTheme.Text))
                UnityEditor.Selection.activeObject = table;
            using (new EditorGUI.DisabledScope(conversion == null))
            {
                if (Ss13ConverterTheme.QuietButton("Map", "Map entry", "This map's saved settings, its SS13 codebase folder included",
                        Ss13ConverterTheme.Text))
                    UnityEditor.Selection.activeObject = conversion;
            }

            EditorGUILayout.EndHorizontal();

            if (unused.Count > 0)
            {
                Ss13ConverterTheme.Header($"{unused.Count} rows match nothing here");
                foreach (int i in unused)
                {
                    Ss13ConversionRow row = table.Rows[i];
                    GUILayout.Label(row.path + (string.IsNullOrEmpty(row.iconState) ? string.Empty : " {" + row.iconState + "}"),
                        Ss13ConverterTheme.Dim);
                }
            }

            GUILayout.Space(8);
            GUILayout.Label("Pick a type to see its sprite and row. ↑ ↓ move the pick; shift-click a path segment to open its folder.",
                Ss13ConverterTheme.Wrap);
        }
    }
}
