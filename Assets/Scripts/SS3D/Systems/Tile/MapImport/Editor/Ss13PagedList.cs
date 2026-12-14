using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The converter's flat type list: a page of 50, 100 or 250 types, of which only the rows in view are drawn, and the
    /// arrow keys that move the pick through it, turning the page when they run off one.
    /// </summary>
    internal sealed class Ss13PagedList
    {
        private const float RowHeight = Ss13ConverterTheme.RowHeight;

        private static readonly int[] PageSizes = { 50, 100, 250 };
        private static readonly string[] PageSizeLabels = { "50", "100", "250" };

        private int _page;
        private int _pageSizeIndex = 1;
        private Vector2 _scroll;
        private float _viewHeight = 400f;

        private int PageSize => PageSizes[_pageSizeIndex];

        /// <summary>Back to the first page: the filters changed.</summary>
        public void Reset()
        {
            _page = 0;
            _scroll = Vector2.zero;
        }

        /// <param name="drawType">Draws one type's row: its rect, the type, the row's index and its label (null: the type's own).</param>
        public void Draw(IReadOnlyList<Ss13TypeCount> visible, Action<Rect, Ss13TypeCount, int, string> drawType)
        {
            int pages = PageCount(visible.Count);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            int first = _page * PageSize;
            int last = Mathf.Min(visible.Count, first + PageSize);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            Rect all = GUILayoutUtility.GetRect(10f, (last - first) * RowHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Layout)
            {
                int from = first + Mathf.Max(0, Mathf.FloorToInt(_scroll.y / RowHeight) - 1);
                int to = Mathf.Min(last, from + Mathf.CeilToInt(_viewHeight / RowHeight) + 2);
                for (int i = from; i < to; i++)
                    drawType(new Rect(all.x, all.y + ((i - first) * RowHeight), all.width, RowHeight), visible[i], i, null);
            }

            EditorGUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
                _viewHeight = GUILayoutUtility.GetLastRect().height;

            if (pages > 1 || visible.Count > PageSizes[0])
                DrawPager(pages);
        }

        /// <summary>Moves the pick for a navigation key: arrows, page up and down, home and end.</summary>
        /// <returns>The type to pick; <paramref name="selected"/> when the key isn't one of them.</returns>
        public Ss13TypeCount Move(KeyCode key, IReadOnlyList<Ss13TypeCount> visible, Ss13TypeCount selected, out bool handled)
        {
            int at = -1;
            for (int i = 0; i < visible.Count && selected != null; i++)
            {
                if (visible[i] == selected)
                {
                    at = i;
                    break;
                }
            }

            int step = Mathf.Max(1, Mathf.FloorToInt(_viewHeight / RowHeight) - 1);
            int to = Target(key, at, visible.Count, step);
            if (to == int.MinValue)
            {
                handled = false;
                return selected;
            }

            handled = true;
            if (visible.Count == 0)
                return selected;

            to = Mathf.Clamp(to, 0, visible.Count - 1);
            _page = to / PageSize;
            Reveal(to - (_page * PageSize));
            return visible[to];
        }

        /// <summary>Where a navigation key takes the pick from <paramref name="at"/>; int.MinValue for any other key.</summary>
        public static int Target(KeyCode key, int at, int count, int step) =>
            key switch
            {
                KeyCode.UpArrow => Mathf.Max(0, at - 1),
                KeyCode.DownArrow => at + 1,
                KeyCode.PageUp => at - step,
                KeyCode.PageDown => Mathf.Max(0, at) + step,
                KeyCode.Home => 0,
                KeyCode.End => count - 1,
                _ => int.MinValue,
            };

        private void Reveal(int row)
        {
            float top = row * RowHeight;
            if (top < _scroll.y)
                _scroll.y = top;
            else if (top + RowHeight > _scroll.y + _viewHeight)
                _scroll.y = top + RowHeight - _viewHeight;
        }

        private int PageCount(int count) => Mathf.Max(1, (count + PageSize - 1) / PageSize);

        private void DrawPager(int pages)
        {
            EditorGUILayout.BeginHorizontal(Ss13ConverterTheme.BarBox);
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(_page == 0))
            {
                if (Ss13ConverterTheme.IconButton("ChevronDoubleLeft", "First page", Ss13ConverterTheme.Text, false, 20f))
                    SetPage(0);
                if (Ss13ConverterTheme.IconButton("ChevronLeft", "Previous page", Ss13ConverterTheme.Text, false, 20f))
                    SetPage(_page - 1);
            }

            GUILayout.Label($"{_page + 1} / {pages}", Ss13ConverterTheme.Dim, GUILayout.Width(64));
            using (new EditorGUI.DisabledScope(_page >= pages - 1))
            {
                if (Ss13ConverterTheme.IconButton("ChevronRight", "Next page", Ss13ConverterTheme.Text, false, 20f))
                    SetPage(_page + 1);
                if (Ss13ConverterTheme.IconButton("ChevronDoubleRight", "Last page", Ss13ConverterTheme.Text, false, 20f))
                    SetPage(pages - 1);
            }

            GUILayout.Space(8);
            int sizeIndex = EditorGUILayout.Popup(_pageSizeIndex, PageSizeLabels, GUILayout.Width(52));
            if (sizeIndex != _pageSizeIndex)
            {
                _pageSizeIndex = sizeIndex;
                SetPage(0);
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private void SetPage(int page)
        {
            _page = Mathf.Max(0, page);
            _scroll = Vector2.zero;
        }
    }
}
