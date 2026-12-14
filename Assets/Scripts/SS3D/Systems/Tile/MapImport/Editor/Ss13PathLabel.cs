using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// An SS13 type path drawn segment by segment, each in its depth's colour (/turf in the atom's category, /simulated
    /// cyan, /floor gold, deeper white), so the inheritance reads at a glance. A shift-click on a segment opens that folder.
    /// </summary>
    internal static class Ss13PathLabel
    {
        /// <param name="label">What the row reads: the whole path, or its last segment in the folder tree; may end in {icon_state}.</param>
        /// <param name="firstDepth">The depth of the label's first segment: 1 when it starts at /turf or /obj.</param>
        public static void Draw(Rect rect, string label, int firstDepth, DmmLayer layer, bool picked)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            Color old = GUI.contentColor;
            GUIStyle style = Ss13ConverterTheme.Piece;
            float x = rect.x;
            int depth = firstDepth;
            foreach ((string text, bool segment) in Pieces(label))
            {
                if (x >= rect.xMax)
                    break;

                float width = style.CalcSize(new GUIContent(text)).x;
                GUI.contentColor = ColorOfPiece(text, segment, depth, layer, picked);
                GUI.Label(new Rect(x, rect.y, Mathf.Min(width, rect.xMax - x), rect.height), text, style);
                x += width;
                if (segment)
                    depth++;
            }

            GUI.contentColor = old;
        }

        /// <summary>The depth of the segment under <paramref name="mouseX"/>; 0 when the mouse is on none.</summary>
        public static int SegmentAt(Rect rect, string label, int firstDepth, float mouseX)
        {
            GUIStyle style = Ss13ConverterTheme.Piece;
            float x = rect.x;
            int depth = firstDepth;
            foreach ((string text, bool segment) in Pieces(label))
            {
                float width = style.CalcSize(new GUIContent(text)).x;
                if (segment && mouseX >= x && mouseX < x + width)
                    return depth;
                x += width;
                if (segment)
                    depth++;
            }

            return 0;
        }

        /// <summary>The path down to the segment at <paramref name="depth"/>: /turf/simulated for 2.</summary>
        public static string PathTo(string path, int depth)
        {
            int at = 0;
            for (int found = 1; found <= depth; found++)
            {
                at = path.IndexOf('/', at + 1);
                if (at < 0)
                    return path;
            }

            return path.Substring(0, at);
        }

        private static Color ColorOfPiece(string text, bool segment, int depth, DmmLayer layer, bool picked)
        {
            if (picked)
                return segment ? Ss13ConverterTheme.TextOnLight : new Color(0.05f, 0.05f, 0.05f, 0.45f);
            if (segment)
                return Ss13ConverterTheme.DepthColor(depth, layer);
            return text.TrimStart().StartsWith("{", System.StringComparison.Ordinal) ? Ss13ConverterTheme.TextDim : Ss13ConverterTheme.TextFaint;
        }

        // Segments and the slashes between them; an " {icon_state}" at the end is one more piece.
        private static System.Collections.Generic.IEnumerable<(string Text, bool Segment)> Pieces(string label)
        {
            string state = string.Empty;
            int brace = label.IndexOf(" {", System.StringComparison.Ordinal);
            if (brace >= 0)
            {
                state = label.Substring(brace);
                label = label.Substring(0, brace);
            }

            int start = 0;
            while (start < label.Length)
            {
                if (label[start] == '/')
                {
                    yield return ("/", false);
                    start++;
                    continue;
                }

                int end = label.IndexOf('/', start);
                if (end < 0)
                    end = label.Length;
                string text = label.Substring(start, end - start);
                yield return (text, text != "…");
                start = end;
            }

            if (state.Length > 0)
                yield return (state, false);
        }
    }
}
