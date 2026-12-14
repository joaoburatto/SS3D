using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// A picked folder's panel: what it holds, a sprite of each type inside, the row for the folder itself (it converts
    /// every type inside without a row of its own) and the rows inside that win over it, which can be folded into it.
    /// </summary>
    internal static class Ss13FolderPanel
    {
        private const int ThumbsShown = 42;
        private const float Thumb = 38f;
        private const float Gap = 3f;
        private const int RowsShown = 12;

        /// <param name="select">Picks a type clicked in the panel.</param>
        /// <param name="changed">Re-matches after a table edit.</param>
        /// <param name="width">The inspector's room inside its padding.</param>
        public static void Draw(Ss13TypeFolder folder, Ss13ConversionTableSo table, SerializedObject tableObject,
            Ss13SpritePreview preview, string sourceRoot, Action<Ss13TypeCount> select, Action changed, float width)
        {
            DrawHead(folder);
            DrawThumbs(folder, preview, sourceRoot, select, width - 24f);
            if (table == null)
            {
                GUILayout.Label("Pick a conversion table to add a row for the folder.", Ss13ConverterTheme.Wrap);
                return;
            }

            DrawFolderRow(folder, table, tableObject, preview, changed);
            DrawRowsInside(folder, table, tableObject, changed);
        }

        private static void DrawHead(Ss13TypeFolder folder)
        {
            EditorGUILayout.BeginHorizontal();
            Rect icon = GUILayoutUtility.GetRect(18f, 18f, GUILayout.Width(18f), GUILayout.Height(20f));
            Ss13ConverterTheme.DrawIcon(new Rect(icon.x, icon.y + 1f, 18f, 18f), "FolderOpen",
                Ss13ConverterTheme.ColorOf(Ss13TypeCount.LayerOf(folder.Path)));
            Rect path = GUILayoutUtility.GetRect(10f, 20f, GUILayout.ExpandWidth(true), GUILayout.Height(20f));
            Ss13PathLabel.Draw(path, folder.Path + "/", 1, Ss13TypeCount.LayerOf(folder.Path), false);
            EditorGUILayout.EndHorizontal();
            GUILayout.Label($"{folder.TypeCount:N0} types · {folder.AtomCount:N0} atoms", Ss13ConverterTheme.Dim);
            Rect meter = GUILayoutUtility.GetRect(10f, 6f, GUILayout.ExpandWidth(true), GUILayout.Height(6f));
            Ss13ConverterTheme.Meter(meter, folder.AtomCount, folder.AtomsIn);

            EditorGUILayout.BeginHorizontal();
            foreach (CensusStatus status in Ss13ConverterTheme.AllStatuses)
            {
                int atoms = folder.AtomsIn(status);
                if (atoms > 0)
                    Ss13ConverterTheme.Chip(atoms.ToString("N0"), Ss13ConverterTheme.ColorOf(status), status + " atoms");
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        // The most used types inside, as sprites edged with their status; click one to pick it.
        private static void DrawThumbs(Ss13TypeFolder folder, Ss13SpritePreview preview, string sourceRoot, Action<Ss13TypeCount> select,
            float gridWidth)
        {
            List<Ss13TypeCount> types = folder.AllTypes().OrderByDescending(type => type.Count).Take(ThumbsShown).ToList();
            int columns = Mathf.Max(1, Mathf.FloorToInt((gridWidth + Gap) / (Thumb + Gap)));
            int rows = (types.Count + columns - 1) / columns;
            GUILayout.Space(6);
            Rect area = GUILayoutUtility.GetRect(gridWidth, rows * (Thumb + Gap), GUILayout.Width(gridWidth));
            for (int i = 0; i < types.Count; i++)
            {
                Ss13TypeCount type = types[i];
                Rect rect = new(area.x + (i % columns * (Thumb + Gap)), area.y + (i / columns * (Thumb + Gap)), Thumb, Thumb);
                preview.DrawThumb(rect, sourceRoot, type, true);
                Ss13ConverterTheme.Fill(new Rect(rect.x, rect.yMax - 3f, rect.width, 3f), Ss13ConverterTheme.ColorOf(type.Status));
                if (rect.Contains(Event.current.mousePosition))
                    Ss13ConverterTheme.Outline(rect, Ss13ConverterTheme.Active);
                GUIContent tip = new(string.Empty, $"{type.Label}\n{type.Count:N0} atoms · {type.Status}");
                if (GUI.Button(rect, tip, GUIStyle.none))
                    select(type);
            }

            int more = folder.TypeCount - types.Count;
            if (more > 0)
                GUILayout.Label($"+{more} less used", Ss13ConverterTheme.Dim);
        }

        private static void DrawFolderRow(Ss13TypeFolder folder, Ss13ConversionTableSo table, SerializedObject tableObject,
            Ss13SpritePreview preview, Action changed)
        {
            int index = Ss13RowEditing.FindRow(table, folder.Path, string.Empty);
            EditorGUILayout.BeginVertical(Ss13ConverterTheme.SectionBox);
            if (index < 0)
            {
                Ss13ConverterTheme.Header("Folder row");
                GUILayout.Label("Converts every type inside without a row of its own.", Ss13ConverterTheme.Wrap);
                if (Ss13ConverterTheme.MainButton("Plus", "Add folder row", folder.Path))
                {
                    Ss13RowEditing.AddRow(tableObject, folder.Path, string.Empty, null);
                    changed();
                }

                EditorGUILayout.EndVertical();
                return;
            }

            EditorGUILayout.BeginHorizontal();
            Ss13ConverterTheme.Header("Folder row", $"Table row {index + 1}");
            GUILayout.FlexibleSpace();
            bool remove = Ss13ConverterTheme.IconButton("Trash", "Remove the folder row", Ss13ConverterTheme.Danger);
            EditorGUILayout.EndHorizontal();
            SerializedProperty row = Ss13RowEditing.Rows(tableObject).GetArrayElementAtIndex(index);
            if (Ss13RowForm.Draw(tableObject, row, preview))
                changed();
            EditorGUILayout.EndVertical();
            if (remove)
            {
                Ss13RowEditing.RemoveRows(tableObject, new int[] { index });
                changed();
            }
        }

        private static void DrawRowsInside(Ss13TypeFolder folder, Ss13ConversionTableSo table, SerializedObject tableObject, Action changed)
        {
            List<int> inside = Ss13RowEditing.RowsInside(table, folder.Path);
            if (inside.Count == 0)
                return;

            EditorGUILayout.BeginVertical(Ss13ConverterTheme.SectionBox);
            Ss13ConverterTheme.Header($"{inside.Count} rows inside", "They win over the folder row");
            foreach (int i in inside.Take(RowsShown))
            {
                Ss13ConversionRow row = table.Rows[i];
                string state = string.IsNullOrEmpty(row.iconState) ? string.Empty : " {" + row.iconState + "}";
                string target = row.target != null ? row.target.name : "nothing";
                string path = row.path.Length > folder.Path.Length ? row.path.Substring(folder.Path.Length + 1) : row.path;
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(path + state, Ss13ConverterTheme.Body);
                GUILayout.Label("→ " + target, Ss13ConverterTheme.Dim, GUILayout.Width(120));
                EditorGUILayout.EndHorizontal();
            }

            if (inside.Count > RowsShown)
                GUILayout.Label($"+{inside.Count - RowsShown} more", Ss13ConverterTheme.Dim);

            bool hasFolderRow = Ss13RowEditing.FindRow(table, folder.Path, string.Empty) >= 0;
            GUILayout.Space(4);
            using (new EditorGUI.DisabledScope(!hasFolderRow))
            {
                bool fold = Ss13ConverterTheme.QuietButton("Collection", $"Fold {inside.Count} into the folder row",
                    "Remove the rows inside, so the folder row converts their types too. Undo brings them back.", Ss13ConverterTheme.Warn);
                if (fold && EditorUtility.DisplayDialog("Fold rows",
                        $"Remove {inside.Count} rows inside {folder.Path}? Their types then take the folder row's target. " +
                        "Undo (Ctrl+Z) brings them back.", "Remove", "Cancel"))
                {
                    Ss13RowEditing.RemoveRows(tableObject, inside);
                    changed();
                }
            }

            EditorGUILayout.EndVertical();
        }
    }
}
