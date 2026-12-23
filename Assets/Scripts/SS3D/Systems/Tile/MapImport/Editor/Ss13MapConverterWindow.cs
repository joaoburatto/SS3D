using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.Tile.MapImport.Dmm;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// Reads an SS13 map, shows every type in it by DMM layer, conversion phase and status, edits the conversion table
    /// rows in place, and writes the converted map as a station template, with no Play Mode. The game then loads that
    /// file like any saved map (Map Editor → Load), through its normal time-sliced loader.
    /// </summary>
    public sealed partial class Ss13MapConverterWindow : EditorWindow
    {
        private const string MenuPath = "SS3D/Map Import/SS13 Map Converter…";
        private const string DefaultYaml = "../Tools/map_import/ss13_type_map.yaml";

        private static readonly ConversionPhase[] AllPhases = (ConversionPhase[])Enum.GetValues(typeof(ConversionPhase));

        [SerializeField]
        private string _dmmPath = string.Empty;

        [SerializeField]
        private Ss13ConversionTableSo _table;

        [SerializeField]
        private string _mapName = string.Empty;

        [SerializeField]
        private int _z = 1;

        [SerializeField]
        private bool _centre = true;

        [SerializeField]
        private List<ConversionPhase> _writePhases = new() { ConversionPhase.Turf };

        [SerializeField]
        private Ss13MapConversionSo _conversion;

        [SerializeField]
        private bool _folderMode;

        [SerializeField]
        private bool _byHierarchy;

        [SerializeField]
        private bool _pendingTab;

        [SerializeField]
        private float _detailWidth = 340f;

        private readonly Ss13SpritePreview _preview = new();
        private readonly Ss13FolderList _folders = new();
        private readonly Ss13PendingPanel _pending = new();
        private DmmMap _dmm;
        private Ss13TypeCensus _census;
        private Ss13TypeMapConfig _config;
        private SerializedObject _tableObject;
        private string _readPath = string.Empty;
        private string _lastWrite = string.Empty;

        [MenuItem(MenuPath)]
        public static void Open()
        {
            Ss13MapConverterWindow window = GetWindow<Ss13MapConverterWindow>("SS13 Map Converter");
            window.minSize = new Vector2(960, 480);
            if (window._table == null)
                window._table = FindFirstTable();
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += Rematch;
            wantsMouseMove = true;
            if (_table == null)
                _table = FindFirstTable();
            if (_conversion == null && string.IsNullOrEmpty(_dmmPath))
                _dmmPath = Ss13MapHistory.Last;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Rematch;
            SaveTable();
            _preview.Dispose();
        }

        private void OnLostFocus() => SaveTable();

        private void OnGUI()
        {
            if (Event.current.type == EventType.MouseMove)
                Repaint();
            _grid.BeginEvent();
            Ss13ConverterTheme.Fill(new Rect(0, 0, position.width, position.height), Ss13ConverterTheme.Plate);
            _sourceRoot = _census == null ? null : Ss13MapConversions.SourceRootOf(_conversion, _readPath);
            DrawToolbar();
            if (_census == null)
            {
                Ss13StartPage.Draw(PickDmm, OpenConversion, ReadPath);
            }
            else
            {
                DrawSummary();
                if (_pendingTab)
                {
                    _pending.Draw(PendingContext, ref _detailWidth);
                }
                else
                {
                    EditorGUILayout.BeginHorizontal();
                    DrawFilters();
                    DrawTypeList();
                    _detailWidth = Ss13Splitter.Draw(_detailWidth);
                    DrawSelected();
                    EditorGUILayout.EndHorizontal();
                }

                DrawOutput();
            }

            if (GUI.changed)
                StoreConversion();
        }

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(Ss13ConverterTheme.BarBox);
            Ss13ConverterTheme.LayoutIcon("Map", Ss13ConverterTheme.TextDim);
            Ss13MapConversionSo pickedMap = Ss13MapConversions.DrawPicker(_conversion);
            if (pickedMap != _conversion)
                OpenConversion(pickedMap);
            GUILayout.Space(6);
            _dmmPath = EditorGUILayout.TextField(_dmmPath, GUILayout.MinWidth(200), GUILayout.Height(20));
            using (new EditorGUI.DisabledScope(Ss13MapHistory.Last.Length == 0))
            {
                if (Ss13ConverterTheme.IconButton("Clock", "Maps read before on this machine", Ss13ConverterTheme.Text))
                    Ss13MapHistory.ShowMenu(GUILayoutUtility.GetLastRect(), _dmmPath, ReadAfterMenu);
            }

            if (Ss13ConverterTheme.IconButton("FolderOpen", "Pick an SS13 .dmm", Ss13ConverterTheme.Text))
                PickDmm();

            GUILayout.Space(6);
            Ss13ConverterTheme.LayoutIcon("Table", Ss13ConverterTheme.TextDim);
            Ss13ConversionTableSo table = (Ss13ConversionTableSo)EditorGUILayout.ObjectField(
                _table, typeof(Ss13ConversionTableSo), false, GUILayout.Width(200), GUILayout.Height(20));
            if (table != _table)
            {
                SaveTable();
                _table = table;
                _tableObject = null;
                Rematch();
            }

            GUILayout.Label(new GUIContent("Z", "The map's z-level"), Ss13ConverterTheme.Dim, GUILayout.Width(12));
            _z = Mathf.Max(1, EditorGUILayout.IntField(_z, GUILayout.Width(28), GUILayout.Height(20)));
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_dmmPath)))
            {
                bool fresh = _census == null || _readPath != _dmmPath;
                if (Ss13ConverterTheme.QuietButton("Refresh", fresh ? "Read" : "Re-read", "Read the map", Ss13ConverterTheme.Text,
                        GUILayout.Width(88)))
                {
                    ReadMap();
                    GUIUtility.ExitGUI();
                }
            }

            EditorGUILayout.EndHorizontal();
            if (_table == null)
            {
                Color old = GUI.contentColor;
                GUI.contentColor = Ss13ConverterTheme.Warn;
                GUILayout.Label("No table: the /tg/ YAML (" + DefaultYaml + ") maps the types, and rows can't be edited.",
                    Ss13ConverterTheme.Wrap);
                GUI.contentColor = old;
            }
        }

        private void PickDmm()
        {
            string picked = EditorUtility.OpenFilePanel("SS13 map", Ss13MapHistory.FolderFor(_dmmPath), "dmm");
            if (!string.IsNullOrEmpty(picked))
                ReadPath(picked);
        }

        // Ends the GUI event: the window is a new one.
        private void ReadPath(string path)
        {
            _dmmPath = path;
            ReadMap();
            GUIUtility.ExitGUI();
        }

        // The menu answers inside a GUI event; reading there would change the layout halfway through it.
        private void ReadAfterMenu(string path) => EditorApplication.delayCall += () =>
        {
            if (this == null)
                return;
            _dmmPath = path;
            ReadMap();
        };

        private void DrawOutput()
        {
            EditorGUILayout.BeginHorizontal(Ss13ConverterTheme.BarBox);
            Ss13ConverterTheme.LayoutIcon("Document", Ss13ConverterTheme.TextDim);
            _mapName = EditorGUILayout.TextField(_mapName, GUILayout.Width(160), GUILayout.Height(20));
            GUILayout.Label(".json", Ss13ConverterTheme.Dim, GUILayout.Width(40));
            foreach (ConversionPhase phase in AllPhases.Where(p => _writePhases.Contains(p)))
            {
                Ss13ConverterTheme.Chip($"{(int)phase} {phase}", Ss13ConverterTheme.ColorOf(phase), "Written");
                GUILayout.Space(3);
            }

            if (_writePhases.Count == 0)
                Ss13ConverterTheme.Chip("No phase ticked", Ss13ConverterTheme.Warn);
            GUILayout.FlexibleSpace();
            Color centre = _centre ? Ss13ConverterTheme.Ok : Ss13ConverterTheme.TextFaint;
            if (Ss13ConverterTheme.QuietButton("LocationMarker", "Centre", "Put the station's middle on the world origin", centre,
                    GUILayout.Width(90)))
            {
                _centre = !_centre;
                StoreConversion();
            }

            if (_centre)
                Ss13ConverterTheme.Outline(GUILayoutUtility.GetLastRect(), Ss13ConverterTheme.Active);
            GUILayout.Space(6);
            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(_mapName) || _writePhases.Count == 0))
            {
                if (Ss13ConverterTheme.MainButton("Download", "Write map", "Builds/Game/Data/UserMaps/" + _mapName.Trim() + ".json",
                        GUILayout.Width(130)))
                    WriteMap();
            }

            EditorGUILayout.EndHorizontal();
            if (_lastWrite.Length == 0)
                return;

            bool failed = _lastWrite.StartsWith("Could not", StringComparison.Ordinal) || _lastWrite.StartsWith("Write failed", StringComparison.Ordinal);
            Ss13ConverterTheme.Notice(_lastWrite, failed ? Ss13ConverterTheme.Danger : Ss13ConverterTheme.Ok);
        }

        private void ReadMap()
        {
            if (!File.Exists(_dmmPath))
            {
                EditorUtility.DisplayDialog("SS13 Map Converter", "DMM file not found:\n" + _dmmPath, "OK");
                return;
            }

            // A map read before brings back its own settings; a new one gets an entry named after the file.
            Ss13MapConversionSo entry = Ss13MapConversions.ForMap(_dmmPath, _conversion);
            if (entry != _conversion && entry.DmmPath.Length > 0)
                TakeSettings(entry);
            else if (entry != _conversion || string.IsNullOrWhiteSpace(_mapName))
                _mapName = Path.GetFileNameWithoutExtension(_dmmPath);
            _conversion = entry;

            try
            {
                EditorUtility.DisplayProgressBar("SS13 Map Converter", "Reading " + Path.GetFileName(_dmmPath), 0.3f);
                _dmm = DmmParser.ParseFile(_dmmPath);
                _census = Ss13TypeCensus.Count(_dmm, _z);
                _readPath = _dmmPath;
                Ss13MapHistory.Add(_dmmPath);
                _selected = null;
                InvalidateList();
                Rematch();
                StoreConversion();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>Re-matches every type after a table edit, an undo or a phase toggle.</summary>
        private void Rematch()
        {
            if (_census == null)
                return;
            _config = BuildConfig();
            _census.Match(new Ss13TypeMapper(_config));
            _tally.Count(_census.Types);
            _tableObject?.Update();
            StoreConversion();

            // Keep the page: an edit to a row on page 5 shouldn't jump back to page 1.
            _visibleDirty = true;
            Repaint();
        }

        private void WriteMap()
        {
            SaveTable();
            _lastWrite = Ss13TemplateWrite.Write(_dmm, _readPath, BuildConfig(), _mapName.Trim(), _z, _centre);
        }

        private Ss13PendingPanel.Context PendingContext =>
            new(_conversion, _census, _table, TableObject, _preview, _sourceRoot, Rematch);

        private Ss13TypeMapConfig BuildConfig() =>
            _table != null
                ? _table.ToConfig(_writePhases)
                : Ss13TypeMapYaml.ParseFile(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, DefaultYaml)));

        private void SaveTable()
        {
            if (_table != null)
                AssetDatabase.SaveAssetIfDirty(_table);
            if (_conversion != null)
                AssetDatabase.SaveAssetIfDirty(_conversion);
        }

        /// <summary>Brings back a saved map's settings, then reads it. Ends the GUI event: the window is a new one.</summary>
        private void OpenConversion(Ss13MapConversionSo conversion)
        {
            if (conversion == null || (conversion == _conversion && _census != null))
                return;

            SaveTable();
            TakeSettings(conversion);
            _conversion = conversion;
            if (File.Exists(_dmmPath))
                ReadMap();
            GUIUtility.ExitGUI();
        }

        private void TakeSettings(Ss13MapConversionSo conversion)
        {
            _dmmPath = conversion.DmmPath;
            if (conversion.Table != null)
                _table = conversion.Table;
            _mapName = conversion.MapName;
            _z = Mathf.Max(1, conversion.Z);
            _centre = conversion.Centre;
            _writePhases = new List<ConversionPhase>(conversion.WritePhases);
            _tableObject = null;
            _census = null;
        }

        private void StoreConversion()
        {
            if (_conversion == null)
                return;

            // A cleared or half-typed field must not wipe the entry's path: the map would get a second entry on the next read.
            string path = File.Exists(_dmmPath) ? _dmmPath : _conversion.DmmPath;
            if (_conversion.Set(path, _table, _mapName, _z, _centre, _writePhases))
                EditorUtility.SetDirty(_conversion);
        }

        private static Ss13ConversionTableSo FindFirstTable()
        {
            string guid = AssetDatabase.FindAssets("t:" + nameof(Ss13ConversionTableSo)).FirstOrDefault();
            return guid == null
                ? null
                : AssetDatabase.LoadAssetAtPath<Ss13ConversionTableSo>(AssetDatabase.GUIDToAssetPath(guid));
        }
    }
}
