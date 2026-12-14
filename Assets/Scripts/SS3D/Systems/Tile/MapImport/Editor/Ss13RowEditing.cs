using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// Edits a conversion table's rows through its <see cref="SerializedObject"/>, so every change is one Undo step and
    /// marks the asset dirty.
    /// </summary>
    internal static class Ss13RowEditing
    {
        private static readonly string[] Fields =
            { "original", "path", "iconState", "phase", "kind", "target", "extra", "status", "note" };

        public static SerializedProperty Rows(SerializedObject table)
        {
            table.Update();
            return table.FindProperty("rows");
        }

        /// <returns>True when a field changed; the change is already applied.</returns>
        public static bool DrawFields(SerializedObject table, SerializedProperty row)
        {
            EditorGUI.BeginChangeCheck();
            foreach (string field in Fields)
                EditorGUILayout.PropertyField(row.FindPropertyRelative(field));
            if (!EditorGUI.EndChangeCheck())
                return false;

            table.ApplyModifiedProperties();
            return true;
        }

        /// <summary>The row for exactly this path and icon state; -1 when there is none.</summary>
        public static int FindRow(Ss13ConversionTableSo table, string path, string iconState)
        {
            for (int i = 0; i < table.Rows.Count; i++)
            {
                Ss13ConversionRow row = table.Rows[i];
                if (row.path == path && (row.iconState ?? string.Empty) == iconState)
                    return i;
            }

            return -1;
        }

        /// <summary>The rows for types inside <paramref name="folder"/>: they win over a row for the folder itself.</summary>
        public static List<int> RowsInside(Ss13ConversionTableSo table, string folder)
        {
            List<int> inside = new();
            for (int i = 0; i < table.Rows.Count; i++)
            {
                Ss13ConversionRow row = table.Rows[i];
                bool folderRow = row.path == folder && string.IsNullOrEmpty(row.iconState);
                if (!folderRow && Ss13TypeMapEntry.IsPathOrSubtype(row.path, folder))
                    inside.Add(i);
            }

            return inside;
        }

        /// <param name="copyFrom">A row to copy the rest from; null fills in <see cref="ConversionGuess"/>'s guesses.</param>
        /// <param name="target">The SS3D asset it places; when given, it replaces the copied or empty target.</param>
        public static void AddRow(SerializedObject table, string path, string iconState, SerializedProperty copyFrom,
            TileObjectSo target = null)
        {
            SerializedProperty rows = Rows(table);
            int index = rows.arraySize;
            rows.InsertArrayElementAtIndex(index);
            SerializedProperty row = rows.GetArrayElementAtIndex(index);
            row.FindPropertyRelative("path").stringValue = path;
            row.FindPropertyRelative("iconState").stringValue = iconState;
            row.FindPropertyRelative("original").stringValue = ConversionGuess.OriginalFor(path, iconState);
            row.FindPropertyRelative("note").stringValue = string.Empty;
            if (copyFrom != null)
            {
                foreach (string field in new string[] { "phase", "kind", "status" })
                    row.FindPropertyRelative(field).enumValueIndex = copyFrom.FindPropertyRelative(field).enumValueIndex;
                row.FindPropertyRelative("target").objectReferenceValue = copyFrom.FindPropertyRelative("target").objectReferenceValue;
                row.FindPropertyRelative("extra").objectReferenceValue = copyFrom.FindPropertyRelative("extra").objectReferenceValue;
            }
            else
            {
                SetEnum(row.FindPropertyRelative("phase"), ConversionGuess.PhaseFor(path));
                SetEnum(row.FindPropertyRelative("kind"), ConversionGuess.KindFor(path));
                SetEnum(row.FindPropertyRelative("status"), ConversionStatus.Placeholder);
                row.FindPropertyRelative("target").objectReferenceValue = null;
                row.FindPropertyRelative("extra").objectReferenceValue = null;
            }

            if (target != null)
                row.FindPropertyRelative("target").objectReferenceValue = target;
            table.ApplyModifiedProperties();
        }

        public static void SetTarget(SerializedObject table, int rowIndex, TileObjectSo target)
        {
            SerializedProperty rows = Rows(table);
            if (rowIndex < 0 || rowIndex >= rows.arraySize)
                return;
            rows.GetArrayElementAtIndex(rowIndex).FindPropertyRelative("target").objectReferenceValue = target;
            table.ApplyModifiedProperties();
        }

        /// <summary>Removes the rows, highest index first so the others keep their place; one Undo step.</summary>
        public static void RemoveRows(SerializedObject table, IEnumerable<int> indices)
        {
            SerializedProperty rows = Rows(table);
            foreach (int index in indices.OrderByDescending(i => i))
            {
                if (index >= 0 && index < rows.arraySize)
                    rows.DeleteArrayElementAtIndex(index);
            }

            table.ApplyModifiedProperties();
        }

        // The enum's position in its declaration, which is what enumValueIndex counts, not its value.
        public static void SetEnum<T>(SerializedProperty property, T value)
            where T : Enum
        {
            property.enumValueIndex = Array.IndexOf(Enum.GetValues(typeof(T)), value);
        }
    }
}
