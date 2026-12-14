using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The converter's type list as a tree of path folders (/obj → machinery → door). A folder row counts what it holds;
    /// picking it lets the panel beside the list show and convert everything inside. The arrow keys walk the tree: up and
    /// down move, right opens, left closes or goes up a folder, Enter opens or closes. Only the rows in view are drawn.
    /// </summary>
    internal sealed class Ss13FolderList
    {
        private const float RowHeight = Ss13ConverterTheme.RowHeight;
        private const float Indent = 14f;

        private readonly HashSet<string> _open = new(StringComparer.Ordinal);
        private readonly List<Line> _lines = new();
        private bool _treeDirty = true;
        private bool _linesDirty = true;
        private bool _openAll;
        private Vector2 _scroll;
        private float _viewHeight = 400f;
        private string _show;

        /// <summary>The folder picked last; null once a type is picked instead.</summary>
        public Ss13TypeFolder Selected { get; set; }

        /// <summary>The tree as last built; null before the first draw.</summary>
        public Ss13TypeFolder Root { get; private set; }

        /// <summary>Rebuilds the tree on the next draw: the visible types or their statuses changed.</summary>
        public void Invalidate() => _treeDirty = true;

        /// <summary>Picks the folder at <paramref name="path"/> on the next draw, opening the folders above it.</summary>
        public void Show(string path) => _show = path;

        /// <param name="visible">The types the filters let through.</param>
        /// <param name="openAll">Opens every folder, so a search shows all it found.</param>
        /// <param name="drawType">Draws one type's row: its rect, the type, the row's index and its label.</param>
        /// <returns>True when a folder was clicked.</returns>
        public bool Draw(IReadOnlyList<Ss13TypeCount> visible, bool openAll, Action<Rect, Ss13TypeCount, int, string> drawType)
        {
            Prepare(visible, openAll);
            bool clicked = false;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            Rect all = GUILayoutUtility.GetRect(10f, _lines.Count * RowHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Layout)
            {
                int first = Mathf.Max(0, Mathf.FloorToInt(_scroll.y / RowHeight) - 1);
                int last = Mathf.Min(_lines.Count, first + Mathf.CeilToInt(_viewHeight / RowHeight) + 2);
                for (int i = first; i < last; i++)
                {
                    Line line = _lines[i];
                    float indent = line.Depth * Indent;
                    Rect rect = new(all.x + indent, all.y + (i * RowHeight), all.width - indent, RowHeight);
                    if (line.Type != null)
                        drawType(rect, line.Type, i, line.Label);
                    else
                        clicked |= DrawFolder(rect, line.Folder, i);
                }
            }

            EditorGUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
                _viewHeight = GUILayoutUtility.GetLastRect().height;
            return clicked;
        }

        /// <summary>Close-all and open-all, for the list's header.</summary>
        public void DrawTreeButtons()
        {
            using (new EditorGUI.DisabledScope(_openAll))
            {
                if (Ss13ConverterTheme.IconButton("ChevronDoubleUp", "Close every folder", Ss13ConverterTheme.Text))
                {
                    _open.Clear();
                    _linesDirty = true;
                }

                if (Root != null && Ss13ConverterTheme.IconButton("ChevronDoubleDown", "Open every folder", Ss13ConverterTheme.Text))
                {
                    OpenAll(Root);
                    _linesDirty = true;
                }
            }
        }

        /// <summary>Moves the pick for a navigation key.</summary>
        /// <returns>The type to pick: null when a folder is picked, <paramref name="selectedType"/> when nothing moved.</returns>
        public Ss13TypeCount Move(KeyCode key, Ss13TypeCount selectedType, out bool handled)
        {
            handled = false;
            if (Root == null)
                return selectedType;
            if (_linesDirty)
                Flatten();

            int at = IndexOfPick(selectedType);
            Ss13TypeFolder folder = at >= 0 ? _lines[at].Folder : null;
            int step = Mathf.Max(1, Mathf.FloorToInt(_viewHeight / RowHeight) - 1);
            bool toggle = folder != null && (key is KeyCode.Return or KeyCode.KeypadEnter
                                             || (key == KeyCode.RightArrow && !IsOpen(folder))
                                             || (key == KeyCode.LeftArrow && IsOpen(folder) && !_openAll));
            if (toggle)
            {
                Toggle(folder);
                handled = true;
                return selectedType;
            }

            int to = key switch
            {
                KeyCode.RightArrow => folder != null ? at + 1 : int.MinValue,
                KeyCode.LeftArrow => at >= 0 ? ParentLine(at) : int.MinValue,
                _ => Ss13PagedList.Target(key, at, _lines.Count, step),
            };
            if (to == int.MinValue)
                return selectedType;

            handled = true;
            if (_lines.Count == 0 || to < 0)
                return selectedType;

            to = Mathf.Clamp(to, 0, _lines.Count - 1);
            Reveal(to);
            Line line = _lines[to];
            Selected = line.Folder;
            return line.Type;
        }

        private void Prepare(IReadOnlyList<Ss13TypeCount> visible, bool openAll)
        {
            if (_treeDirty || openAll != _openAll)
                Rebuild(visible, openAll);
            if (_linesDirty)
                Flatten();
            if (_show != null && Root != null)
                PickShown();
        }

        // A shift-clicked path segment: its folder is picked, open and near the top of the list.
        private void PickShown()
        {
            Ss13TypeFolder folder = Find(Root, _show);
            _show = null;
            if (folder == null)
                return;

            Selected = folder;
            for (int cut = folder.Path.Length; cut > 0; cut = folder.Path.LastIndexOf('/', cut - 1))
                _open.Add(folder.Path.Substring(0, cut));
            Flatten();
            int line = IndexOfPick(null);
            if (line >= 0)
                _scroll.y = Mathf.Max(0f, (line - 2) * RowHeight);
        }

        private int IndexOfPick(Ss13TypeCount selectedType)
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                Line line = _lines[i];
                if (selectedType != null ? line.Type == selectedType : Selected != null && line.Folder != null && line.Folder.Path == Selected.Path)
                    return i;
            }

            // A type picked from a folder's sprites sits in a closed folder: start from that folder.
            for (int i = 0; i < _lines.Count && Selected != null; i++)
            {
                if (_lines[i].Folder != null && _lines[i].Folder.Path == Selected.Path)
                    return i;
            }

            return -1;
        }

        private int ParentLine(int at)
        {
            int depth = _lines[at].Depth;
            for (int i = at - 1; i >= 0; i--)
            {
                if (_lines[i].Folder != null && _lines[i].Depth < depth)
                    return i;
            }

            return -1;
        }

        private void Reveal(int line)
        {
            float top = line * RowHeight;
            if (top < _scroll.y)
                _scroll.y = top;
            else if (top + RowHeight > _scroll.y + _viewHeight)
                _scroll.y = top + RowHeight - _viewHeight;
        }

        private bool IsOpen(Ss13TypeFolder folder) => _openAll || _open.Contains(folder.Path);

        // A click picks the folder and opens it; the arrow opens or closes it.
        private bool DrawFolder(Rect rect, Ss13TypeFolder folder, int index)
        {
            Event current = Event.current;
            bool open = IsOpen(folder);
            Rect arrow = new(rect.x, rect.y, 16f, rect.height);
            if (current.type == EventType.MouseDown && rect.Contains(current.mousePosition))
            {
                bool onArrow = arrow.Contains(current.mousePosition);
                if (onArrow || !open)
                    Toggle(folder);
                if (!onArrow)
                    Selected = folder;
                GUI.FocusControl(null);
                current.Use();
                return !onArrow;
            }

            if (current.type != EventType.Repaint)
                return false;

            bool picked = Selected != null && folder.Path == Selected.Path;
            if (picked)
                Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Picked);
            else if (rect.Contains(current.mousePosition))
                Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Hover);
            else if (index % 2 == 1)
                Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Odd);

            Color ink = picked ? Ss13ConverterTheme.TextOnLight : Ss13ConverterTheme.TextDim;
            Ss13ConverterTheme.DrawIcon(new Rect(rect.x + 3f, rect.y + 5f, 10f, 10f), open ? "ChevronDown" : "ChevronRight", ink);
            Color layer = Ss13ConverterTheme.ColorOf(Ss13TypeCount.LayerOf(folder.Path));
            Ss13ConverterTheme.DrawIcon(new Rect(rect.x + 17f, rect.y + 2f, 16f, 16f), open ? "FolderOpen" : "Folder", layer);
            Color old = GUI.contentColor;
            GUI.contentColor = picked ? Ss13ConverterTheme.TextOnLight : Ss13ConverterTheme.DepthColor(folder.Depth + 1, Ss13TypeCount.LayerOf(folder.Path));
            GUI.Label(new Rect(rect.x + 38f, rect.y, rect.width - 220f, rect.height), folder.Name + "/", Ss13ConverterTheme.Piece);
            GUI.contentColor = old;
            if (picked)
                GUI.contentColor = Ss13ConverterTheme.TextOnLight;
            GUI.Label(new Rect(rect.xMax - 200f, rect.y, 118f, rect.height), $"{folder.TypeCount:N0} · {folder.AtomCount:N0}",
                Ss13ConverterTheme.DimRight);
            GUI.contentColor = old;
            Ss13ConverterTheme.Meter(new Rect(rect.xMax - 74f, rect.y + 8f, 70f, 4f), folder.AtomCount, folder.AtomsIn);
            return false;
        }

        private void Toggle(Ss13TypeFolder folder)
        {
            if (_openAll)
                return;
            if (!_open.Remove(folder.Path))
                _open.Add(folder.Path);
            _linesDirty = true;
        }

        private void OpenAll(Ss13TypeFolder folder)
        {
            foreach (Ss13TypeFolder child in folder.Children)
            {
                if (child.IsLeaf)
                    continue;
                _open.Add(child.Path);
                OpenAll(child);
            }
        }

        private void Rebuild(IReadOnlyList<Ss13TypeCount> visible, bool openAll)
        {
            _treeDirty = false;
            _linesDirty = true;
            _openAll = openAll;
            Root = Ss13TypeFolder.Build(visible);

            // The tree is new after a re-match: keep the pick on the same folder.
            if (Selected != null)
                Selected = Find(Root, Selected.Path);
        }

        private void Flatten()
        {
            _linesDirty = false;
            _lines.Clear();
            AddInside(Root);
        }

        private void AddInside(Ss13TypeFolder folder)
        {
            foreach (Ss13TypeCount type in folder.Types)
                _lines.Add(new Line(null, type, folder.Depth + 1, LabelOf(folder.Name, type)));

            foreach (Ss13TypeFolder child in folder.Children)
            {
                if (child.IsLeaf)
                {
                    _lines.Add(new Line(null, child.Types[0], child.Depth, LabelOf(child.Name, child.Types[0])));
                    continue;
                }

                _lines.Add(new Line(child, null, child.Depth, child.Name));
                if (IsOpen(child))
                    AddInside(child);
            }
        }

        private static string LabelOf(string name, Ss13TypeCount type) =>
            type.IconState.Length == 0 ? name : name + " {" + type.IconState + "}";

        private static Ss13TypeFolder Find(Ss13TypeFolder root, string path)
        {
            Ss13TypeFolder folder = root;
            foreach (string segment in path.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Ss13TypeFolder next = null;
                foreach (Ss13TypeFolder child in folder.Children)
                {
                    if (child.Name == segment)
                    {
                        next = child;
                        break;
                    }
                }

                if (next == null)
                    return null;
                folder = next;
            }

            return folder;
        }

        private readonly struct Line
        {
            public Line(Ss13TypeFolder folder, Ss13TypeCount type, int depth, string label)
            {
                Folder = folder;
                Type = type;
                Depth = depth;
                Label = label;
            }

            public Ss13TypeFolder Folder { get; }

            public Ss13TypeCount Type { get; }

            public int Depth { get; }

            public string Label { get; }
        }
    }
}
