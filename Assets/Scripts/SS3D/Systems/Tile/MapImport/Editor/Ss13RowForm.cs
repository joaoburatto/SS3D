using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// A conversion table row as the converter edits it: Converted or Placeholder as a coloured switch, what it places,
    /// its phase and kind on one line, and what it matches folded away under them.
    /// </summary>
    internal static class Ss13RowForm
    {
        private static bool MatchOpen;

        /// <param name="preview">Renders the tile objects in the pickers.</param>
        /// <returns>True when the row changed; the change is already applied.</returns>
        public static bool Draw(SerializedObject table, SerializedProperty row, Ss13SpritePreview preview)
        {
            SerializedProperty status = row.FindPropertyRelative("status");
            ConversionStatus now = (ConversionStatus)status.enumValueIndex;
            ConversionStatus picked = StatusSwitch(now);
            bool changed = picked != now;
            if (changed)
            {
                status.enumValueIndex = (int)picked;
                table.ApplyModifiedProperties();
            }

            GUILayout.Space(4);
            bool dualGrid = Ss13MatchRun.DualGrid(table.targetObject as Ss13ConversionTableSo);
            string key = table.targetObject.GetInstanceID() + ":" + row.propertyPath;
            changed |= PickInto(row.FindPropertyRelative("target"), key + ":target", "SS3D", "The tile object it places", preview, dualGrid);
            changed |= PickInto(row.FindPropertyRelative("extra"), key + ":extra", "Extra", "Placed with it, such as the grille under a window",
                preview, dualGrid);
            if (changed)
                table.ApplyModifiedProperties();

            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 54f;
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(row.FindPropertyRelative("phase"), new GUIContent("Phase"));
            EditorGUIUtility.labelWidth = 34f;
            EditorGUILayout.PropertyField(row.FindPropertyRelative("kind"), new GUIContent("Kind", "How the importer places it"));
            EditorGUILayout.EndHorizontal();

            EditorGUIUtility.labelWidth = 72f;
            MatchOpen = EditorGUILayout.Foldout(MatchOpen, new GUIContent("Match and note", "The SS13 path and icon_state it matches"), true);
            if (MatchOpen)
            {
                EditorGUILayout.PropertyField(row.FindPropertyRelative("original"), new GUIContent("Name", "The SS13 thing, in words"));
                EditorGUILayout.PropertyField(row.FindPropertyRelative("path"), new GUIContent("Path", "Matches it and every subtype"));
                EditorGUILayout.PropertyField(row.FindPropertyRelative("iconState"), new GUIContent("icon_state", "Only atoms with this icon_state"));
                EditorGUILayout.PropertyField(row.FindPropertyRelative("note"));
            }

            EditorGUIUtility.labelWidth = labelWidth;
            if (!EditorGUI.EndChangeCheck())
                return changed;

            table.ApplyModifiedProperties();
            return true;
        }

        /// <summary>Converted or Placeholder, as two segments: the status's colour fills its own.</summary>
        /// <returns>The status picked; <paramref name="current"/> when none was.</returns>
        public static ConversionStatus StatusSwitch(ConversionStatus current)
        {
            EditorGUILayout.BeginHorizontal();
            ConversionStatus picked = current;
            if (Segment(current, ConversionStatus.Converted, "CheckCircle", "The real SS3D counterpart", Ss13ConverterTheme.Ok))
                picked = ConversionStatus.Converted;
            if (Segment(current, ConversionStatus.Placeholder, "Clock", "Stands in until the right asset exists", Ss13ConverterTheme.Warn))
                picked = ConversionStatus.Placeholder;
            EditorGUILayout.EndHorizontal();
            return picked;
        }

        private static bool PickInto(SerializedProperty field, string key, string label, string tooltip, Ss13SpritePreview preview, bool dualGrid)
        {
            TileObjectSo current = field.objectReferenceValue as TileObjectSo;
            if (!Ss13TileObjectPicker.Field(key, label, tooltip, current, preview, dualGrid, out TileObjectSo picked) || picked == current)
                return false;
            field.objectReferenceValue = picked;
            return true;
        }

        // The status's segment: its colour fills it when it is the row's.
        private static bool Segment(ConversionStatus current, ConversionStatus value, string icon, string tooltip, Color color)
        {
            bool on = current == value;
            GUIContent content = new(value.ToString(), tooltip);
            Rect rect = GUILayoutUtility.GetRect(content, Ss13ConverterTheme.Body, GUILayout.Height(24f), GUILayout.ExpandWidth(true));
            bool over = rect.Contains(Event.current.mousePosition);
            Color fill = over ? Ss13ConverterTheme.Pressed : Ss13ConverterTheme.Hover;
            Ss13ConverterTheme.Fill(rect, on ? Ss13ConverterTheme.Alpha(color, 0.22f) : fill);
            if (on)
                Ss13ConverterTheme.Fill(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), color);
            Color tint = on ? color : Ss13ConverterTheme.TextFaint;
            Ss13ConverterTheme.DrawIcon(new Rect(rect.x + 8f, rect.y + 5f, 14f, 14f), icon, tint);
            Color old = GUI.contentColor;
            GUI.contentColor = on ? color : Ss13ConverterTheme.TextDim;
            GUI.Label(new Rect(rect.x + 28f, rect.y, rect.width - 30f, rect.height), content.text, Ss13ConverterTheme.Body);
            GUI.contentColor = old;
            return GUI.Button(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none) && !on;
        }
    }
}
