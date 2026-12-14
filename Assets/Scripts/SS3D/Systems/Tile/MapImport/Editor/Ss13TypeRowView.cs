using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// One type in the converter's list: its status as an edge, its SS13 sprite, its path, how many atoms and what it
    /// becomes. The picked type sits on the white plate.
    /// </summary>
    internal static class Ss13TypeRowView
    {
        private const float Sprite = 18f;
        private const float CountWidth = 58f;

        /// <param name="showTarget">False leaves out what it becomes, for a list of types that all become the same.</param>
        public static void Draw(Rect rect, Ss13TypeCount type, string label, bool picked, int index, Ss13SpritePreview preview,
            string sourceRoot, bool showTarget = true)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            if (picked)
                Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Picked);
            else if (rect.Contains(Event.current.mousePosition))
                Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Hover);
            else if (index % 2 == 1)
                Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Odd);

            Color status = Ss13ConverterTheme.ColorOf(type.Status);
            Ss13ConverterTheme.Fill(new Rect(rect.x, rect.y + 2f, 3f, rect.height - 4f), status);
            preview.DrawThumb(new Rect(rect.x + 7f, rect.y + 1f, Sprite, Sprite), sourceRoot, type, false);

            float targetWidth = TargetWidth(rect, showTarget);
            string shown = label ?? type.Label;
            Ss13PathLabel.Draw(LabelRect(rect, showTarget), shown, FirstDepth(type, shown), type.Layer, picked);

            Rect count = new(rect.xMax - targetWidth - CountWidth - 4f, rect.y, CountWidth, rect.height);
            GUIStyle right = Ss13ConverterTheme.DimRight;
            Color old = GUI.contentColor;
            if (picked)
                GUI.contentColor = Ss13ConverterTheme.TextOnLight;
            GUI.Label(count, type.Count.ToString("N0"), right);
            GUI.contentColor = old;
            if (!showTarget)
                return;

            Rect target = new(rect.xMax - targetWidth + 4f, rect.y, targetWidth - 4f, rect.height);
            if (picked)
            {
                GUI.Label(target, TargetText(type), Ss13ConverterTheme.OnLightDim);
                return;
            }

            // What it becomes, in its map editor category's colour; unmapped in the danger colour.
            Color tint = Ss13ConverterTheme.TextDim;
            if (type.Status == CensusStatus.Unmapped)
                tint = Ss13ConverterTheme.Danger;
            else if (type.Status != CensusStatus.Ignored && Ss13MatchRun.TryLayerOf(type.Entry?.So, out TileLayer layer))
                tint = Ss13ConverterTheme.Alpha(Ss13ConverterTheme.ColorOf(layer), 0.85f);
            GUI.contentColor = tint;
            GUI.Label(target, TargetText(type), Ss13ConverterTheme.Body);
            GUI.contentColor = old;
        }

        /// <summary>Where the path is drawn, for a shift-click to find the segment under the mouse.</summary>
        public static Rect LabelRect(Rect rect, bool showTarget = true)
        {
            float x = rect.x + 7f + Sprite + 6f;
            return new Rect(x, rect.y, rect.xMax - TargetWidth(rect, showTarget) - CountWidth - 8f - x, rect.height);
        }

        /// <summary>The depth of the label's first segment: the label is the type's path or its end.</summary>
        public static int FirstDepth(Ss13TypeCount type, string label)
        {
            if (label.StartsWith("/", System.StringComparison.Ordinal))
                return 1;
            int brace = label.IndexOf(" {", System.StringComparison.Ordinal);
            string path = brace >= 0 ? label.Substring(0, brace) : label;
            int shown = path.Split('/').Count(s => s.Length > 0 && s != "…");
            return type.Path.Count(c => c == '/') - shown + 1;
        }

        private static float TargetWidth(Rect rect, bool showTarget) => showTarget ? Mathf.Min(220f, rect.width * 0.32f) : 0f;

        public static string TargetText(Ss13TypeCount type)
        {
            switch (type.Status)
            {
                case CensusStatus.Unmapped:
                    return "unmapped";
                case CensusStatus.Ignored:
                    return "ignored";
            }

            string target = string.IsNullOrEmpty(type.Entry?.So) ? "nothing" : type.Entry.So;
            if (!string.IsNullOrEmpty(type.Entry?.ExtraSo))
                target += " + " + type.Entry.ExtraSo;
            return "→ " + target;
        }
    }
}
