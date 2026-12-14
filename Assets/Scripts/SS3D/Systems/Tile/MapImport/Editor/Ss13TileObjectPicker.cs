using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The converter's own tile object picker, in place of Unity's object dialog: a field showing the model and name,
    /// and a dropdown of every tile object the map's wall set allows, rendered, grouped by folder, with a search. The
    /// arrow keys move through it and Return picks.
    /// </summary>
    internal sealed class Ss13TileObjectPicker : PopupWindowContent
    {
        private const float Cell = 78f;
        private const float Thumb = 56f;
        private const string SearchControl = "ss13-picker-search";

        // Picks that arrived from a dropdown, by field key, for the field to hand back on its next draw.
        private static readonly Dictionary<string, TileObjectSo> Arrived = new(StringComparer.Ordinal);

        private readonly string _key;
        private readonly TileObjectSo _current;
        private readonly Ss13SpritePreview _preview;
        private readonly bool _dualGrid;
        private readonly EditorWindow _host;
        private readonly List<(TileObjectSo Asset, string Folder)> _shown = new();
        private string _search = string.Empty;
        private Vector2 _scroll;
        private int _cursor = -1;
        private bool _focused;
        private bool _revealCursor;
        private GUIStyle _nameStyle;

        private Ss13TileObjectPicker(string key, TileObjectSo current, Ss13SpritePreview preview, bool dualGrid, EditorWindow host)
        {
            _key = key;
            _current = current;
            _preview = preview;
            _dualGrid = dualGrid;
            _host = host;
            Filter();
        }

        /// <summary>A field for a tile object: its model and name; a click opens the picker, the cross empties it.</summary>
        /// <param name="key">Tells this field's pick from another's: unique among the fields drawn.</param>
        /// <param name="picked">The tile object picked since the last draw; null for "nothing".</param>
        /// <returns>True when a pick arrived.</returns>
        public static bool Field(string key, string label, string tooltip, TileObjectSo current, Ss13SpritePreview preview, bool dualGrid,
            out TileObjectSo picked)
        {
            bool arrived = Arrived.Remove(key, out picked);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(new GUIContent(label, tooltip), Ss13ConverterTheme.Dim, GUILayout.Width(50f));
            Rect rect = GUILayoutUtility.GetRect(10f, 30f, GUILayout.ExpandWidth(true), GUILayout.Height(30f));
            bool over = rect.Contains(Event.current.mousePosition);
            Ss13ConverterTheme.Fill(rect, over ? Ss13ConverterTheme.Pressed : Ss13ConverterTheme.Hover);
            if (current != null)
            {
                Ss13ConverterTheme.Fill(new Rect(rect.x, rect.y, 3f, rect.height), Ss13ConverterTheme.ColorOf(current.layer));
                if (Event.current.type == EventType.Repaint)
                    preview.DrawAsset(new Rect(rect.x + 6f, rect.y + 2f, 26f, 26f), current);
                GUI.Label(new Rect(rect.x + 38f, rect.y, rect.width - 60f, rect.height), current.name, Ss13ConverterTheme.Body);
            }
            else
            {
                GUI.Label(new Rect(rect.x + 8f, rect.y, rect.width - 30f, rect.height), "nothing", Ss13ConverterTheme.Dim);
            }

            Ss13ConverterTheme.DrawIcon(new Rect(rect.xMax - 20f, rect.center.y - 7f, 14f, 14f), "Selector", Ss13ConverterTheme.TextDim);
            if (GUI.Button(rect, new GUIContent(string.Empty, "Pick a tile object"), GUIStyle.none))
                PopupWindow.Show(rect, new Ss13TileObjectPicker(key, current, preview, dualGrid, EditorWindow.focusedWindow));

            using (new EditorGUI.DisabledScope(current == null))
            {
                if (Ss13ConverterTheme.IconButton("X", "Place nothing", Ss13ConverterTheme.TextDim, false, 30f))
                {
                    picked = null;
                    arrived = true;
                }
            }

            EditorGUILayout.EndHorizontal();
            return arrived;
        }

        public override Vector2 GetWindowSize() => new(5 * Cell + 26f, 520f);

        public override void OnOpen() => editorWindow.wantsMouseMove = true;

        public override void OnGUI(Rect rect)
        {
            Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Plate);
            if (Event.current.type == EventType.MouseMove)
                editorWindow.Repaint();
            HandleKeys();

            EditorGUILayout.BeginHorizontal(Ss13ConverterTheme.BarBox);
            Ss13ConverterTheme.LayoutIcon("Search", Ss13ConverterTheme.TextDim);
            GUI.SetNextControlName(SearchControl);
            string search = EditorGUILayout.TextField(_search, GUILayout.Height(20));
            if (!_focused)
            {
                EditorGUI.FocusTextInControl(SearchControl);
                _focused = true;
            }

            if (search != _search)
            {
                _search = search;
                Filter();
            }

            GUILayout.Label($"{_shown.Count}", Ss13ConverterTheme.DimRight, GUILayout.Width(34));
            EditorGUILayout.EndHorizontal();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawGrid(rect.height);
            EditorGUILayout.EndScrollView();
        }

        private void DrawGrid(float viewHeight)
        {
            string folder = null;
            int column = 0;
            Rect row = default;
            const int columns = 5;
            for (int i = 0; i < _shown.Count; i++)
            {
                (TileObjectSo asset, string here) = _shown[i];
                if (here != folder)
                {
                    folder = here;
                    column = 0;
                    Ss13ConverterTheme.Header(folder.Length == 0 ? "Tile objects" : folder.Replace("/", " / "));
                }

                if (column == 0)
                    row = GUILayoutUtility.GetRect(columns * Cell, Cell + 14f, GUILayout.ExpandWidth(true));
                DrawCell(new Rect(row.x + (column * Cell), row.y, Cell - 4f, Cell + 12f), asset, i, viewHeight);
                column = (column + 1) % columns;
            }
        }

        private void DrawCell(Rect cell, TileObjectSo asset, int index, float viewHeight)
        {
            bool over = cell.Contains(Event.current.mousePosition);
            if (asset == _current)
                Ss13ConverterTheme.Fill(cell, Ss13ConverterTheme.Alpha(Ss13ConverterTheme.Active, 0.12f));
            else if (over)
                Ss13ConverterTheme.Fill(cell, Ss13ConverterTheme.Hover);
            if (index == _cursor || asset == _current)
                Ss13ConverterTheme.Outline(cell, Ss13ConverterTheme.Active);
            if (index == _cursor && _revealCursor && Event.current.type == EventType.Repaint)
                Reveal(cell, viewHeight - 30f);

            Ss13ConverterTheme.Fill(new Rect(cell.x, cell.y, cell.width, 2f), Ss13ConverterTheme.Alpha(Ss13ConverterTheme.ColorOf(asset.layer), 0.8f));

            // Render only what the scroll view shows: the first render of a model costs a few milliseconds.
            bool inView = cell.yMax >= _scroll.y && cell.y <= _scroll.y + viewHeight;
            if (inView && Event.current.type == EventType.Repaint)
                _preview.DrawAsset(new Rect(cell.center.x - (Thumb / 2f), cell.y + 4f, Thumb, Thumb), asset);
            _nameStyle ??= new GUIStyle(Ss13ConverterTheme.Dim) { alignment = TextAnchor.UpperCenter, fontSize = 9, wordWrap = true };
            GUI.Label(new Rect(cell.x + 2f, cell.y + Thumb + 6f, cell.width - 4f, 28f), asset.name, _nameStyle);
            if (GUI.Button(cell, new GUIContent(string.Empty, asset.name), GUIStyle.none))
                Pick(asset);
        }

        private void HandleKeys()
        {
            Event current = Event.current;
            if (current.type != EventType.KeyDown || _shown.Count == 0)
                return;

            int next = current.keyCode switch
            {
                KeyCode.RightArrow => _cursor + 1,
                KeyCode.LeftArrow => _cursor - 1,
                KeyCode.DownArrow => _cursor < 0 ? 0 : _cursor + 5,
                KeyCode.UpArrow => _cursor - 5,
                _ => int.MinValue,
            };
            if (current.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
            {
                Pick(_shown[Mathf.Clamp(_cursor, 0, _shown.Count - 1)].Asset);
                current.Use();
                return;
            }

            if (next == int.MinValue)
                return;
            _cursor = Mathf.Clamp(next, 0, _shown.Count - 1);
            _revealCursor = true;
            current.Use();
            editorWindow.Repaint();
        }

        // Scrolls the cell the arrow keys moved to into view.
        private void Reveal(Rect cell, float visible)
        {
            _revealCursor = false;
            if (cell.y < _scroll.y)
                _scroll.y = cell.y - 20f;
            else if (cell.yMax > _scroll.y + visible)
                _scroll.y = cell.yMax - visible + 4f;
            else
                return;
            editorWindow.Repaint();
        }

        private void Pick(TileObjectSo asset)
        {
            Arrived[_key] = asset;
            if (_host != null)
                _host.Repaint();
            editorWindow.Close();
        }

        private void Filter()
        {
            _shown.Clear();
            string[] words = _search.Trim().ToLowerInvariant().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach ((TileObjectSo asset, string folder) in Ss13MatchRun.TileObjects())
            {
                if (!Ss13MatchRun.Allowed(asset, _dualGrid))
                    continue;
                string text = (folder + " " + asset.name).ToLowerInvariant();
                if (words.All(w => text.Contains(w)))
                    _shown.Add((asset, folder));
            }

            _cursor = _shown.Count > 0 && words.Length > 0 ? 0 : -1;
        }
    }
}
