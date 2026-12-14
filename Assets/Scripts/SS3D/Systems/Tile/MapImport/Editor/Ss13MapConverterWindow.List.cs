using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The summary bar (its status chips filter), the filter column (DMM layers, conversion phases and which phases are
    /// written) and the type list, paged (<see cref="Ss13PagedList"/>) or as a folder tree (<see cref="Ss13FolderList"/>).
    /// The arrow keys move the pick through the list. Every count is taken once per re-match (<see cref="CountGroups"/>),
    /// not on each GUI event: BoxStation has 2,400 types.
    /// </summary>
    public sealed partial class Ss13MapConverterWindow
    {
        private const float FilterWidth = 230f;
        private const string SearchControl = "ss13-converter-search";

        private static readonly DmmLayer[] AllLayers = (DmmLayer[])Enum.GetValues(typeof(DmmLayer));

        private readonly List<Ss13TypeCount> _visible = new();
        private readonly Dictionary<DmmLayer, Ss13GroupCount> _byLayer = new();
        private readonly Dictionary<ConversionPhase, Ss13GroupCount> _byPhase = new();
        private readonly Dictionary<CensusStatus, Ss13GroupCount> _byStatus = new();
        private readonly Dictionary<Ss13TypeMapEntry, List<Ss13TypeCount>> _byEntry = new();
        private readonly Ss13PagedList _pages = new();
        private Ss13GroupCount _all = new();
        private Ss13GroupCount _visibleCount = new();
        private bool _visibleDirty = true;
        private string _search = string.Empty;
        private DmmLayer? _layerFilter;
        private ConversionPhase? _phaseFilter;
        private CensusStatus? _statusFilter;
        private Vector2 _filterScroll;

        private bool Filtered => _layerFilter.HasValue || _phaseFilter.HasValue || _statusFilter.HasValue || _search.Length > 0;

        private void InvalidateList()
        {
            _visibleDirty = true;
            _pages.Reset();
        }

        /// <summary>Atom and type counts per DMM layer, phase, status and table entry, after a (re-)match.</summary>
        private void CountGroups()
        {
            _byLayer.Clear();
            _byPhase.Clear();
            _byStatus.Clear();
            _byEntry.Clear();
            _all = new Ss13GroupCount();
            foreach (Ss13TypeCount type in _census.Types)
            {
                _all.Add(type);
                Group(_byLayer, type.Layer).Add(type);
                Group(_byPhase, type.Phase).Add(type);
                Group(_byStatus, type.Status).Add(type);
                if (type.Entry == null)
                    continue;
                if (!_byEntry.TryGetValue(type.Entry, out List<Ss13TypeCount> covered))
                {
                    covered = new List<Ss13TypeCount>();
                    _byEntry[type.Entry] = covered;
                }

                covered.Add(type);
            }
        }

        private static Ss13GroupCount Group<TKey>(Dictionary<TKey, Ss13GroupCount> groups, TKey key)
        {
            if (!groups.TryGetValue(key, out Ss13GroupCount group))
            {
                group = new Ss13GroupCount();
                groups[key] = group;
            }

            return group;
        }

        private static Ss13GroupCount CountOf<TKey>(Dictionary<TKey, Ss13GroupCount> groups, TKey key) =>
            groups.TryGetValue(key, out Ss13GroupCount group) ? group : Ss13GroupCount.Empty;

        private void DrawSummary()
        {
            EditorGUILayout.BeginVertical(Ss13ConverterTheme.BarBox);
            EditorGUILayout.BeginHorizontal();
            if (Ss13ConverterTheme.Tab("ViewList", "Types", !_pendingTab))
                _pendingTab = false;
            int pending = _conversion == null ? 0 : _conversion.Pending.Count;
            if (Ss13ConverterTheme.Tab("Sparkles", pending > 0 ? $"Pending {pending}" : "Pending", _pendingTab, "SS3D matches to approve"))
            {
                _pendingTab = true;
                Ss13PendingPanel.FindIfNew(PendingContext);
            }

            GUILayout.Space(10);
            GUILayout.Label(Path.GetFileNameWithoutExtension(_readPath), Ss13ConverterTheme.Title, GUILayout.ExpandWidth(false));
            GUILayout.Label($"{_census.Width}×{_census.Height} · {_census.AtomCount:N0} atoms · {_census.Types.Count:N0} types",
                Ss13ConverterTheme.Dim);
            GUILayout.FlexibleSpace();
            foreach (CensusStatus status in Ss13ConverterTheme.AllStatuses)
            {
                int atoms = _all.AtomsIn(status);
                Rect chip = Ss13ConverterTheme.Chip($"{status} {atoms:N0}", Ss13ConverterTheme.ColorOf(status));
                if (_statusFilter == status)
                    Ss13ConverterTheme.Outline(chip, Ss13ConverterTheme.Active);
                string tip = $"{CountOf(_byStatus, status).Types:N0} types. Click to show only these.";
                if (GUI.Button(chip, new GUIContent(string.Empty, tip), GUIStyle.none))
                {
                    _statusFilter = _statusFilter == status ? null : status;
                    InvalidateList();
                }

                GUILayout.Space(3);
            }

            EditorGUILayout.EndHorizontal();
            GUILayout.Space(3);
            Rect meter = GUILayoutUtility.GetRect(10f, 6f, GUILayout.ExpandWidth(true), GUILayout.Height(6f));
            Ss13ConverterTheme.Meter(meter, _all.Atoms, _all.AtomsIn);
            EditorGUILayout.EndVertical();
        }

        private void DrawFilters()
        {
            _filterScroll = EditorGUILayout.BeginScrollView(_filterScroll, Ss13ConverterTheme.PadBox, GUILayout.Width(FilterWidth));
            EditorGUILayout.BeginHorizontal();
            Ss13ConverterTheme.Header("Layer");
            GUILayout.FlexibleSpace();
            if (Filtered && Ss13ConverterTheme.IconButton("X", "Clear the filters and the search", Ss13ConverterTheme.Text, false, 18f))
            {
                _layerFilter = null;
                _phaseFilter = null;
                _statusFilter = null;
                _search = string.Empty;
                GUI.FocusControl(null);
                InvalidateList();
            }

            EditorGUILayout.EndHorizontal();
            foreach (DmmLayer layer in AllLayers)
            {
                Ss13GroupCount group = CountOf(_byLayer, layer);
                if (group.Types > 0 && FilterRow(_layerFilter == layer, layer.ToString(), group, Ss13ConverterTheme.ColorOf(layer), null, out _))
                    _layerFilter = _layerFilter == layer ? null : layer;
            }

            Ss13ConverterTheme.Header("Phase", "Tick the phases to write; click a name to show only its types");
            foreach (ConversionPhase phase in AllPhases)
            {
                bool write = _writePhases.Contains(phase);
                if (FilterRow(_phaseFilter == phase, $"{(int)phase} {phase}", CountOf(_byPhase, phase), Ss13ConverterTheme.ColorOf(phase), write,
                        out bool tick))
                    _phaseFilter = _phaseFilter == phase ? null : phase;
                if (!tick)
                    continue;
                if (write)
                    _writePhases.Remove(phase);
                else
                    _writePhases.Add(phase);
                Rematch();
            }

            EditorGUILayout.EndScrollView();
        }

        private bool FilterRow(bool on, string label, Ss13GroupCount group, Color dot, bool? write, out bool tick)
        {
            bool clicked = Ss13ConverterTheme.FilterRow(on, label, group.Types, group.Atoms, group.AtomsIn, dot, write, out tick);
            if (clicked)
                InvalidateList();
            return clicked;
        }

        private void DrawTypeList()
        {
            EditorGUILayout.BeginVertical();
            HandleListKeys();
            EditorGUILayout.BeginHorizontal(Ss13ConverterTheme.BarBox);
            Ss13ConverterTheme.LayoutIcon("Search", Ss13ConverterTheme.TextDim);
            GUI.SetNextControlName(SearchControl);
            string search = EditorGUILayout.TextField(_search, GUILayout.Height(20));
            if (search != _search)
            {
                _search = search;
                InvalidateList();
            }

            RebuildVisible();
            GUILayout.Label(new GUIContent($"{_visible.Count:N0}", $"{_visible.Count:N0} types, {_visibleCount.Atoms:N0} atoms shown"),
                Ss13ConverterTheme.DimRight, GUILayout.Width(52));
            if (Ss13ConverterTheme.IconButton("ViewList", "A flat list", Ss13ConverterTheme.Text, !_folderMode))
                _folderMode = false;
            if (!_folderMode && Ss13ConverterTheme.IconButton(_byHierarchy ? "SortAscending" : "SortDescending",
                    _byHierarchy ? "In hierarchy order, by path; click for most atoms first" : "Most atoms first; click for hierarchy order",
                    Ss13ConverterTheme.Text, _byHierarchy))
            {
                _byHierarchy = !_byHierarchy;
                InvalidateList();
            }

            if (Ss13ConverterTheme.IconButton("Folder", "Path folders", Ss13ConverterTheme.Text, _folderMode))
                _folderMode = true;
            if (_folderMode)
                _folders.DrawTreeButtons();
            EditorGUILayout.EndHorizontal();

            if (!_folderMode)
                _pages.Draw(_visible, DrawTypeRow);
            else if (_folders.Draw(_visible, _search.Trim().Length > 0, DrawTypeRow))
                _selected = null;
            if (Event.current.type == EventType.Used)
                Repaint();
            EditorGUILayout.EndVertical();
        }

        // Up and down (and page up, page down, home, end; left and right in the tree) move the pick, also while typing
        // in the search, but not while another field is being edited.
        private void HandleListKeys()
        {
            Event current = Event.current;
            if (current.type != EventType.KeyDown || current.keyCode == KeyCode.None)
                return;
            bool inSearch = GUI.GetNameOfFocusedControl() == SearchControl;
            if (GUIUtility.keyboardControl != 0 && !inSearch)
                return;
            if (inSearch && current.keyCode is not (KeyCode.UpArrow or KeyCode.DownArrow or KeyCode.PageUp or KeyCode.PageDown))
                return;

            Ss13TypeCount next = _folderMode
                ? _folders.Move(current.keyCode, _selected, out bool handled)
                : _pages.Move(current.keyCode, _visible, _selected, out handled);
            if (!handled)
                return;

            _selected = next;
            if (!_folderMode)
                _folders.Selected = null;
            current.Use();
            Repaint();
        }

        /// <param name="label">What the row reads; the type's full label when null.</param>
        private void DrawTypeRow(Rect rect, Ss13TypeCount type, int index, string label = null)
        {
            if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition) &&
                !ShiftClickPath(Ss13TypeRowView.LabelRect(rect), type, label ?? type.Label))
            {
                _selected = type;
                _folders.Selected = null;
                GUI.FocusControl(null);
                Event.current.Use();
                Repaint();
                return;
            }

            Ss13TypeRowView.Draw(rect, type, label, type == _selected, index, _preview, _sourceRoot);
        }

        // A shift-click on a path segment opens that folder of the tree: /turf/simulated shows every simulated turf.
        private bool ShiftClickPath(Rect labelRect, Ss13TypeCount type, string label)
        {
            Event current = Event.current;
            if (current.type != EventType.MouseDown || !current.shift || !labelRect.Contains(current.mousePosition))
                return false;
            int depth = Ss13PathLabel.SegmentAt(labelRect, label, Ss13TypeRowView.FirstDepth(type, label), current.mousePosition.x);
            if (depth == 0)
                return false;

            _folderMode = true;
            _selected = null;
            _folders.Show(Ss13PathLabel.PathTo(type.Path, depth));
            GUI.FocusControl(null);
            current.Use();
            Repaint();
            return true;
        }

        private void RebuildVisible()
        {
            if (!_visibleDirty)
                return;
            _visibleDirty = false;
            _folders.Invalidate();
            _visible.Clear();
            _visibleCount = new Ss13GroupCount();
            string search = _search.Trim();
            foreach (Ss13TypeCount type in _census.Types)
            {
                if (_layerFilter.HasValue && type.Layer != _layerFilter.Value)
                    continue;
                if (_phaseFilter.HasValue && type.Phase != _phaseFilter.Value)
                    continue;
                if (_statusFilter.HasValue && type.Status != _statusFilter.Value)
                    continue;
                if (search.Length > 0 && !Matches(type, search))
                    continue;
                _visible.Add(type);
                _visibleCount.Add(type);
            }

            // The census is most atoms first; the hierarchy order puts each type under its parents.
            if (_byHierarchy)
                _visible.Sort((a, b) => a.Path == b.Path ? string.CompareOrdinal(a.IconState, b.IconState) : string.CompareOrdinal(a.Path, b.Path));
        }

        private static bool Matches(Ss13TypeCount type, string search) =>
            type.Label.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
            (type.Entry != null && (type.Entry.Original.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    type.Entry.So.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0));

    }
}
