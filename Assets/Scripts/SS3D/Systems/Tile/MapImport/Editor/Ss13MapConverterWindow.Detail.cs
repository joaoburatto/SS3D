using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The picked type's panel: what it is in the map, its SS13 sprite beside the SS3D object it becomes, and the table
    /// row that converts it (<see cref="Ss13RowForm"/>). A folder picked in the tree shows <see cref="Ss13FolderPanel"/>.
    /// Under it, <see cref="Ss13AssetGrid"/>: every tile object, searched and rendered, to drag onto a type.
    /// </summary>
    public sealed partial class Ss13MapConverterWindow
    {
        private const int CoveredShown = 12;

        private readonly Ss13AssetGrid _grid = new();

        [SerializeField]
        private float _gridHeight = 320f;

        private Ss13TypeCount _selected;
        private Vector2 _detailScroll;
        private string _sourceRoot;

        private SerializedObject TableObject => _table == null ? null : _tableObject ??= new SerializedObject(_table);

        // The inspector over the asset grid, whose cells drag onto the types in the list.
        private void DrawSelected()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(_detailWidth));
            _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll, Ss13ConverterTheme.PadBox);
            if (_selected != null)
                DrawType(_selected);
            else if (_folderMode && _folders.Selected != null)
                Ss13FolderPanel.Draw(_folders.Selected, _table, TableObject, _preview, _sourceRoot, Select, Rematch, InnerWidth);
            else
                Ss13TableOverview.Draw(_table, _conversion, _tally.ByEntry.Keys.Select(entry => entry.RowIndex));
            EditorGUILayout.EndScrollView();

            _gridHeight = Ss13Splitter.DrawAcross(_gridHeight, position.height - 260f);
            TileObjectSo current = _selected == null ? null : RowOf(_selected)?.target;
            _grid.Draw(_preview, Ss13MatchRun.DualGrid(_table), current, _detailWidth, _gridHeight);
            EditorGUILayout.EndVertical();
        }

        // The inspector's room inside its padding and scroll bar.
        private float InnerWidth => _detailWidth - 32f;

        private void Select(Ss13TypeCount type)
        {
            _selected = type;
            GUI.FocusControl(null);
        }

        private void DrawType(Ss13TypeCount type)
        {
            if (_folderMode && _folders.Selected != null && Ss13ConverterTheme.QuietButton("ArrowNarrowLeft",
                    _folders.Selected.Name + "/", "Back to the folder", Ss13ConverterTheme.TextDim, GUILayout.ExpandWidth(false)))
                _selected = null;

            EditorGUILayout.BeginHorizontal();
            Rect title = GUILayoutUtility.GetRect(10f, 20f, GUILayout.ExpandWidth(true), GUILayout.Height(20f));
            Ss13PathLabel.Draw(title, type.Label, 1, type.Layer, false);
            ShiftClickPath(title, type, type.Label);
            if (Ss13ConverterTheme.IconButton("ClipboardCopy", "Copy the path", Ss13ConverterTheme.TextDim, false, 20f))
                EditorGUIUtility.systemCopyBuffer = type.Path;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            string later = type.Status == CensusStatus.Later ? "Its phase isn't ticked" : null;
            Ss13ConverterTheme.Chip(type.Status.ToString(), Ss13ConverterTheme.ColorOf(type.Status), later);
            Ss13ConverterTheme.Chip(type.Layer.ToString(), Ss13ConverterTheme.ColorOf(type.Layer), "DMM layer");
            if (type.Status is not (CensusStatus.Ignored or CensusStatus.Unmapped))
                Ss13ConverterTheme.Chip(type.Phase.ToString(), Ss13ConverterTheme.ColorOf(type.Phase), "Conversion phase");
            Ss13ConverterTheme.Chip($"×{type.Count:N0}", Ss13ConverterTheme.Text, "Atoms in the map");
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(6);

            Ss13ConversionRow row = RowOf(type);
            _preview.Draw(_sourceRoot, type, row?.target, row?.extra, target => LinkTarget(type, target), InnerWidth);

            if (type.Status == CensusStatus.Ignored)
                GUILayout.Label("Skipped: areas become rooms in a later phase, and space stays empty.", Ss13ConverterTheme.Wrap);
            else if (row != null)
                DrawRow(type, type.Entry.RowIndex);
            else if (type.Status == CensusStatus.Unmapped)
                DrawUnmapped(type);
            else
                DrawReadOnlyEntry(type);
        }

        private Ss13ConversionRow RowOf(Ss13TypeCount type) =>
            _table != null && type.Entry != null && type.Entry.RowIndex >= 0 && type.Entry.RowIndex < _table.Rows.Count
                ? _table.Rows[type.Entry.RowIndex]
                : null;

        // A drop on the SS3D side. A row shared with other types stays as it is: the type gets a row of its own.
        private void LinkTarget(Ss13TypeCount type, TileObjectSo target)
        {
            if (_table == null || type.Status == CensusStatus.Ignored)
                return;

            if (RowOf(type) == null)
                Ss13RowEditing.AddRow(TableObject, type.Path, string.Empty, null, target);
            else if (IsExact(type))
                Ss13RowEditing.SetTarget(TableObject, type.Entry.RowIndex, target);
            else
                Ss13RowEditing.AddRow(TableObject, type.Path, type.IconState, RowProperty(type.Entry.RowIndex), target);
            Rematch();
        }

        private static bool IsExact(Ss13TypeCount type) => type.Entry.Match == type.Path && type.Entry.IconState == type.IconState;

        private SerializedProperty RowProperty(int rowIndex) => Ss13RowEditing.Rows(TableObject).GetArrayElementAtIndex(rowIndex);

        private void DrawUnmapped(Ss13TypeCount type)
        {
            EditorGUILayout.BeginVertical(Ss13ConverterTheme.SectionBox);
            Ss13ConverterTheme.Header("No row");
            EditorGUILayout.BeginHorizontal();
            Ss13ConverterTheme.Chip(ConversionGuess.PhaseFor(type.Path).ToString(), Ss13ConverterTheme.TextDim, "Guessed phase");
            Ss13ConverterTheme.Chip(ConversionGuess.KindFor(type.Path).ToString(), Ss13ConverterTheme.TextDim, "Guessed kind");
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(4);
            if (_table == null)
            {
                GUILayout.Label("Pick a conversion table to add one.", Ss13ConverterTheme.Wrap);
            }
            else
            {
                if (Ss13ConverterTheme.MainButton("Plus", "Add row", "A row for the path; it covers the subtypes too"))
                    AddRow(type.Path, string.Empty, null);
                if (type.IconState.Length > 0 && Ss13ConverterTheme.QuietButton("Plus", "Only {" + type.IconState + "}",
                        "A row for this icon_state only", Ss13ConverterTheme.TextDim))
                    AddRow(type.Path, type.IconState, null);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawReadOnlyEntry(Ss13TypeCount type)
        {
            EditorGUILayout.BeginVertical(Ss13ConverterTheme.SectionBox);
            Ss13TypeMapEntry entry = type.Entry;
            Ss13ConverterTheme.Header(entry == null ? "/tg/ fallback" : "YAML entry");
            if (entry != null)
            {
                GUILayout.Label(entry.Match, Ss13ConverterTheme.Body);
                GUILayout.Label("→ " + (string.IsNullOrEmpty(entry.So) ? "nothing" : entry.So) + " · " + entry.Kind, Ss13ConverterTheme.Dim);
            }

            GUILayout.Label("Edited in the YAML file.", Ss13ConverterTheme.Wrap);
            EditorGUILayout.EndVertical();
        }

        private void DrawRow(Ss13TypeCount type, int rowIndex)
        {
            SerializedProperty rows = Ss13RowEditing.Rows(TableObject);
            if (rowIndex >= rows.arraySize)
                return;

            SerializedProperty row = rows.GetArrayElementAtIndex(rowIndex);
            bool exact = IsExact(type);
            EditorGUILayout.BeginVertical(Ss13ConverterTheme.SectionBox);
            EditorGUILayout.BeginHorizontal();
            Ss13ConverterTheme.Header("Row " + (rowIndex + 1), $"Table row {rowIndex + 1} of {rows.arraySize}");
            GUILayout.FlexibleSpace();
            bool split;
            using (new EditorGUI.DisabledScope(exact))
                split = Ss13ConverterTheme.IconButton("Scissors", "Split off: a row for exactly this type, copying this one", Ss13ConverterTheme.Text);
            bool remove = Ss13ConverterTheme.IconButton("Trash", "Remove the row", Ss13ConverterTheme.Danger);
            EditorGUILayout.EndHorizontal();
            if (!exact)
            {
                string state = type.Entry.IconState.Length == 0 ? string.Empty : " {" + type.Entry.IconState + "}";
                GUILayout.Label(new GUIContent("Via " + type.Entry.Match + state, "The row matches this path and its subtypes"), Ss13ConverterTheme.Dim);
            }

            if (Ss13RowForm.Draw(TableObject, row, _preview))
                Rematch();
            EditorGUILayout.EndVertical();
            DrawCovered(type);

            if (split)
            {
                AddRow(type.Path, type.IconState, row);
            }
            else if (remove)
            {
                Ss13RowEditing.RemoveRows(TableObject, new int[] { rowIndex });
                Rematch();
            }
        }

        // The other types the picked type's row converts, so an edit to a prefix row shows what else it changes.
        private void DrawCovered(Ss13TypeCount type)
        {
            if (!_tally.ByEntry.TryGetValue(type.Entry, out List<Ss13TypeCount> covered) || covered.Count <= 1)
                return;

            Ss13ConverterTheme.Header($"Same row: {covered.Count} types", $"{covered.Sum(t => t.Count):N0} atoms in all");
            string match = type.Entry.Match;
            int shown = 0;
            foreach (Ss13TypeCount other in covered.Take(CoveredShown))
            {
                Rect rect = GUILayoutUtility.GetRect(10f, Ss13ConverterTheme.RowHeight, GUILayout.ExpandWidth(true));
                string label = other.Label.StartsWith(match, System.StringComparison.Ordinal) && other.Label.Length > match.Length
                    ? "…" + other.Label.Substring(match.Length)
                    : other.Label;
                if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition))
                {
                    Select(other);
                    Event.current.Use();
                }

                Ss13TypeRowView.Draw(rect, other, label, other == type, shown++, _preview, _sourceRoot, false);
            }

            if (covered.Count > CoveredShown)
                GUILayout.Label($"+{covered.Count - CoveredShown} more", Ss13ConverterTheme.Dim);
        }

        /// <param name="copyFrom">A row to copy the rest from; null fills in <see cref="ConversionGuess"/>'s guesses.</param>
        private void AddRow(string path, string iconState, SerializedProperty copyFrom)
        {
            Ss13RowEditing.AddRow(TableObject, path, iconState, copyFrom);
            Rematch();
        }
    }
}
