using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The SS3D tile objects under the converter's inspector: a search over folder and name ("airlock" finds every
    /// airlock), and a grid of their models. A cell dragged onto a type in the list, or onto the inspector's SS3D box,
    /// makes it that type's target; a type sharing its row with others gets a row of its own.
    /// </summary>
    internal sealed class Ss13AssetGrid
    {
        public const float MinHeight = 150f;

        private const float Cell = 84f;
        private const float Thumb = 64f;
        private const float BarHeight = 28f;
        private const float ScrollBar = 18f;
        private const string SearchControl = "ss13-asset-grid-search";

        private static readonly int DragHint = "Ss13AssetGrid".GetHashCode();

        private readonly List<(TileObjectSo Asset, string Folder)> _shown = new();
        private string _search = string.Empty;
        private string _filtered;
        private bool? _filteredDualGrid;
        private Vector2 _scroll;
        private GUIStyle _nameStyle;

        // The type a dragged tile object hovers over in the list, outlined; each drag event finds it again.
        private Ss13TypeCount _dropOver;

        /// <summary>The tile objects the map's wall set allows whose folder and name hold every word of the search.</summary>
        public static void Search(string search, bool dualGrid, List<(TileObjectSo Asset, string Folder)> into)
        {
            into.Clear();
            string[] words = search.Trim().ToLowerInvariant().Split(new char[] { ' ' },StringSplitOptions.RemoveEmptyEntries);
            foreach ((TileObjectSo asset, string folder) in Ss13MatchRun.TileObjects())
            {
                if (asset == null || !Ss13MatchRun.Allowed(asset, dualGrid))
                    continue;
                string text = (folder + " " + asset.name).ToLowerInvariant();
                if (words.All(w => text.Contains(w)))
                    into.Add((asset, folder));
            }
        }

        /// <summary>Call at the start of each of the window's events, so a drag event finds the hovered type again.</summary>
        public void BeginEvent()
        {
            if (Event.current.type is EventType.DragUpdated or EventType.DragPerform or EventType.DragExited)
                _dropOver = null;
        }

        /// <summary>
        /// A type's row in the list as a drop target: true while a tile object hovers over it, with
        /// <paramref name="dropped"/> set once it lands.
        /// </summary>
        public bool TakeDrop(Rect row, Ss13TypeCount type, out TileObjectSo dropped)
        {
            if (!Ss13SpritePreview.DragOver(row, out dropped))
                return false;
            _dropOver = type;
            return true;
        }

        /// <summary>Outlines the row a tile object hovers over.</summary>
        public void OutlineDrop(Rect row, Ss13TypeCount type)
        {
            if (type == _dropOver && Event.current.type == EventType.Repaint)
                Ss13ConverterTheme.Outline(row, Ss13ConverterTheme.Active, 2f);
        }

        /// <param name="current">The picked type's target, outlined in the grid.</param>
        public void Draw(Ss13SpritePreview preview, bool dualGrid, TileObjectSo current, float width, float height)
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(width), GUILayout.Height(height));
            EditorGUILayout.BeginHorizontal(Ss13ConverterTheme.BarBox);
            Ss13ConverterTheme.LayoutIcon("Search", Ss13ConverterTheme.TextDim);
            GUI.SetNextControlName(SearchControl);
            _search = EditorGUILayout.TextField(_search, GUILayout.Height(20));
            if (_search != _filtered || dualGrid != _filteredDualGrid)
            {
                _filtered = _search;
                _filteredDualGrid = dualGrid;
                Search(_search, dualGrid, _shown);
            }

            GUILayout.Label(new GUIContent(_shown.Count.ToString(), "Tile objects shown. Drag one onto a type."),
                Ss13ConverterTheme.DimRight, GUILayout.Width(34));
            EditorGUILayout.EndHorizontal();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawGrid(preview, current, width - ScrollBar, height - BarHeight);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawGrid(Ss13SpritePreview preview, TileObjectSo current, float width, float view)
        {
            int columns = Mathf.Max(1, Mathf.FloorToInt(width / Cell));
            string folder = null;
            int column = 0;
            Rect row = default;
            foreach ((TileObjectSo asset, string here) in _shown)
            {
                if (asset == null)
                    continue;
                if (here != folder)
                {
                    folder = here;
                    column = 0;
                    Ss13ConverterTheme.Header(folder.Length == 0 ? "Tile objects" : folder.Replace("/", " / "));
                }

                if (column == 0)
                    row = GUILayoutUtility.GetRect(columns * Cell, Cell + 16f, GUILayout.ExpandWidth(true));
                DrawCell(preview, new Rect(row.x + (column * Cell), row.y, Cell - 4f, Cell + 14f), asset, asset == current, view);
                column = (column + 1) % columns;
            }

            if (_shown.Count == 0)
                GUILayout.Label("Nothing matches.", Ss13ConverterTheme.Dim);
        }

        // A press and a move on a cell starts dragging its tile object, which the type list and the SS3D box take.
        private void DrawCell(Ss13SpritePreview preview, Rect cell, TileObjectSo asset, bool current, float view)
        {
            int id = GUIUtility.GetControlID(DragHint, FocusType.Passive, cell);
            Event e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && cell.Contains(e.mousePosition):
                {
                    GUIUtility.hotControl = id;
                    e.Use();
                    break;
                }

                case EventType.MouseDrag when GUIUtility.hotControl == id:
                {
                    GUIUtility.hotControl = 0;
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.objectReferences = new Object[] { asset };
                    DragAndDrop.StartDrag(asset.name);
                    e.Use();
                    break;
                }

                case EventType.MouseUp when GUIUtility.hotControl == id:
                {
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
                }

                case EventType.Repaint:
                {
                    Paint(preview, cell, asset, current, view);
                    break;
                }
            }

            GUI.Label(cell, new GUIContent(string.Empty, asset.name + ": drag onto a type"), GUIStyle.none);
        }

        private void Paint(Ss13SpritePreview preview, Rect cell, TileObjectSo asset, bool current, float view)
        {
            EditorGUIUtility.AddCursorRect(cell, MouseCursor.Pan);
            if (current)
                Ss13ConverterTheme.Fill(cell, Ss13ConverterTheme.Alpha(Ss13ConverterTheme.Active, 0.12f));
            else if (cell.Contains(Event.current.mousePosition))
                Ss13ConverterTheme.Fill(cell, Ss13ConverterTheme.Hover);
            if (current)
                Ss13ConverterTheme.Outline(cell, Ss13ConverterTheme.Active);
            Ss13ConverterTheme.Fill(new Rect(cell.x, cell.y, cell.width, 2f), Ss13ConverterTheme.Alpha(Ss13ConverterTheme.ColorOf(asset.layer), 0.8f));

            // Render only what the scroll view shows: the first render of a model costs a few milliseconds.
            if (cell.yMax >= _scroll.y && cell.y <= _scroll.y + view)
                preview.DrawAsset(new Rect(cell.center.x - (Thumb / 2f), cell.y + 4f, Thumb, Thumb), asset);
            _nameStyle ??= new GUIStyle(Ss13ConverterTheme.Dim) { alignment = TextAnchor.UpperCenter, fontSize = 9, wordWrap = true };
            GUI.Label(new Rect(cell.x + 2f, cell.y + Thumb + 6f, cell.width - 4f, 24f), asset.name, _nameStyle);
        }
    }
}
