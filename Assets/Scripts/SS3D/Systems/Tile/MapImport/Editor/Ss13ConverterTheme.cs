using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The SS13 Map Converter's look, from the UI bible (<c>Documents/plans/assets/ui-bible/tokens.css</c>): a near-black
    /// plate with lighter sections, state colours for statuses and category colours for DMM layers, white Heroicons,
    /// Disket Mono for headings and Kode Mono for text. A white line marks what is active; the white plate marks what is
    /// picked and the main action.
    /// </summary>
    internal static class Ss13ConverterTheme
    {
        public const float RowHeight = 20f;

        public static readonly CensusStatus[] AllStatuses = (CensusStatus[])Enum.GetValues(typeof(CensusStatus));

        // --ui-editor-panel over the Editor's grey; --ui-editor-tab for bars.
        public static readonly Color Plate = new(0.075f, 0.075f, 0.075f);
        public static readonly Color Bar = new(0.035f, 0.035f, 0.035f);
        public static readonly Color Section = new(1f, 1f, 1f, 0.06f);
        public static readonly Color Hover = new(1f, 1f, 1f, 0.07f);
        public static readonly Color Pressed = new(1f, 1f, 1f, 0.14f);
        public static readonly Color Odd = new(1f, 1f, 1f, 0.025f);
        public static readonly Color Line = new(1f, 1f, 1f, 0.3f);
        public static readonly Color Active = new(0.949f, 0.949f, 0.941f);
        public static readonly Color Picked = new(0.93f, 0.93f, 0.92f);
        public static readonly Color Text = new(0.949f, 0.949f, 0.941f);
        public static readonly Color TextDim = new(1f, 1f, 1f, 0.55f);
        public static readonly Color TextFaint = new(1f, 1f, 1f, 0.3f);
        public static readonly Color TextOnLight = new(0.05f, 0.05f, 0.05f);
        public static readonly Color Ok = new(0.361f, 0.839f, 0.478f);
        public static readonly Color Warn = new(1f, 0.737f, 0.251f);
        public static readonly Color Danger = new(0.949f, 0.345f, 0.290f);
        public static readonly Color Info = new(0.337f, 0.698f, 1f);

        private const string IconFolder = "Assets/Art/Icons/Heroicons/Solid/";
        private const string FontFolder = "Assets/Art/Font/Fonts/";

        // Converted, placeholder, later (matched, its phase not written yet), unmapped, ignored.
        private static readonly Color[] StatusColors = { Ok, Warn, Info, Danger, new(0.42f, 0.42f, 0.42f) };

        // The map editor's layer categories (--ui-cat-upper, lower, items, scripts).
        public static readonly Color Upper = new(0.471f, 0.769f, 0.925f);
        public static readonly Color Lower = new(0.925f, 0.557f, 0.329f);
        public static readonly Color Items = new(0.690f, 0.839f, 0.408f);
        public static readonly Color Scripts = new(0.737f, 0.549f, 0.941f);

        // Area, turf, object, mob, other.
        private static readonly Color[] LayerColors = { Scripts, Lower, Upper, Items, new(0.6f, 0.6f, 0.6f) };

        // A path's second and third segments (/turf/simulated/floor); deeper ones are white.
        private static readonly Color[] DepthColors = { new(0.51f, 0.82f, 0.86f), new(0.9f, 0.78f, 0.47f) };

        private static readonly Dictionary<string, Texture2D> Icons = new(StringComparer.Ordinal);
        private static readonly Dictionary<Color, Texture2D> Fills = new();
        private static Styles Built;

        public static GUIStyle Heading => Get().Heading;

        public static GUIStyle Title => Get().Title;

        public static GUIStyle Body => Get().Body;

        public static GUIStyle Dim => Get().Dim;

        public static GUIStyle DimRight => Get().DimRight;

        public static GUIStyle OnLight => Get().OnLight;

        public static GUIStyle BodyOnLight => Get().BodyOnLight;

        public static GUIStyle OnLightDim => Get().OnLightDim;

        public static GUIStyle Wrap => Get().Wrap;

        public static GUIStyle SectionBox => Get().SectionBox;

        public static GUIStyle BarBox => Get().BarBox;

        public static GUIStyle PadBox => Get().PadBox;

        /// <summary>Kode Mono with no padding, white, to draw a path piece by piece in a tint.</summary>
        public static GUIStyle Piece => Get().Piece;

        public static Color ColorOf(CensusStatus status) => StatusColors[(int)status];

        public static Color ColorOf(DmmLayer layer) => LayerColors[Mathf.Clamp((int)layer, 0, LayerColors.Length - 1)];

        public static Color Alpha(Color color, float alpha) => new(color.r, color.g, color.b, alpha);

        /// <summary>The map editor's category for a tile layer: what stands on the floor (upper) or makes it (lower).</summary>
        public static Color ColorOf(TileLayer layer) =>
            layer is TileLayer.FurnitureBase or TileLayer.FurnitureTop or TileLayer.WallMountHigh or TileLayer.WallMountLow or TileLayer.Firelock
                ? Upper
                : Lower;

        /// <summary>A phase's colour: the map editor category of what it places.</summary>
        public static Color ColorOf(ConversionPhase phase)
        {
            switch (phase)
            {
                case ConversionPhase.Doors:
                case ConversionPhase.WallMounts:
                case ConversionPhase.Furniture:
                case ConversionPhase.Machines:
                    return Upper;
                case ConversionPhase.Items:
                    return Items;
                case ConversionPhase.Areas:
                case ConversionPhase.Markers:
                    return Scripts;
                default:
                    return Lower;
            }
        }

        /// <summary>A path segment's colour by its depth: the atom's category, then cyan and gold, then white.</summary>
        public static Color DepthColor(int depth, DmmLayer layer)
        {
            if (depth <= 1)
                return ColorOf(layer);
            return depth - 2 < DepthColors.Length ? DepthColors[depth - 2] : Text;
        }

        /// <summary>A tab: its icon and name, the white line under the open one.</summary>
        /// <returns>True when a closed tab was clicked.</returns>
        public static bool Tab(string icon, string text, bool on, string tooltip = null)
        {
            GUIContent content = new(text.ToUpperInvariant(), tooltip);
            float width = Heading.CalcSize(content).x + 34f;
            Rect rect = GUILayoutUtility.GetRect(width, 26f, GUILayout.Width(width), GUILayout.Height(26f));
            if (!on && rect.Contains(Event.current.mousePosition))
                Fill(rect, Hover);
            if (on)
                Fill(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), Active);
            DrawIcon(new Rect(rect.x + 8f, rect.y + 5f, 15f, 15f), icon, on ? Text : TextDim);
            Color old = GUI.contentColor;
            GUI.contentColor = on ? Text : TextDim;
            GUI.Label(new Rect(rect.x + 28f, rect.y, rect.width - 28f, rect.height), content.text, Heading);
            GUI.contentColor = old;
            return GUI.Button(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none) && !on;
        }

        public static Texture2D Icon(string name)
        {
            if (!Icons.TryGetValue(name, out Texture2D icon) || icon == null)
            {
                icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconFolder + name + ".png");
                Icons[name] = icon;
            }

            return icon;
        }

        public static void Fill(Rect rect, Color color)
        {
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(rect, color);
        }

        public static void Outline(Rect rect, Color color, float width = 1f)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, width), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, width, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - width, rect.y, width, rect.height), color);
        }

        public static void DrawIcon(Rect rect, string name, Color color)
        {
            Texture2D icon = Icon(name);
            if (Event.current.type != EventType.Repaint || icon == null)
                return;
            Color old = GUI.color;
            GUI.color = GUI.enabled ? color : Alpha(color, color.a * 0.4f);
            GUI.DrawTexture(rect, icon, ScaleMode.ScaleToFit);
            GUI.color = old;
        }

        /// <summary>An icon in the layout's flow, such as before a field.</summary>
        public static void LayoutIcon(string icon, Color tint, float size = 16f)
        {
            Rect rect = GUILayoutUtility.GetRect(size + 4f, 20f, GUILayout.Width(size + 4f), GUILayout.Height(20f));
            DrawIcon(new Rect(rect.x + 2f, rect.center.y - (size / 2f), size, size), icon, tint);
        }

        /// <summary>A thin bar split by how many of <paramref name="atoms"/> are in each status, on a faint track.</summary>
        public static void Meter(Rect rect, int atoms, Func<CensusStatus, int> atomsIn)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            EditorGUI.DrawRect(rect, Section);
            if (atoms == 0)
                return;
            float x = rect.x;
            foreach (CensusStatus status in AllStatuses)
            {
                float width = rect.width * atomsIn(status) / atoms;
                EditorGUI.DrawRect(new Rect(x, rect.y, width, rect.height), ColorOf(status));
                x += width;
            }
        }

        /// <summary>A small heading in Disket Mono, with the space above it that starts a group.</summary>
        public static void Header(string text, string tooltip = null)
        {
            GUILayout.Space(6);
            GUILayout.Label(new GUIContent(text.ToUpperInvariant(), tooltip), Heading);
        }

        /// <summary>A word in a soft fill of its colour; <paramref name="width"/> 0 sizes it to the text.</summary>
        public static Rect Chip(string text, Color color, string tooltip = null, float width = 0f)
        {
            GUIContent content = new(text, tooltip);
            float chipWidth = width > 0f ? width : Body.CalcSize(content).x + 12f;
            Rect rect = GUILayoutUtility.GetRect(chipWidth, 18f, GUILayout.Width(chipWidth), GUILayout.Height(18f));
            ChipAt(rect, content, color);
            return rect;
        }

        public static void ChipAt(Rect rect, GUIContent content, Color color)
        {
            Fill(rect, Alpha(color, 0.16f));
            Color old = GUI.contentColor;
            GUI.contentColor = color;
            GUI.Label(new Rect(rect.x + 6f, rect.y, rect.width - 8f, rect.height), content, Body);
            GUI.contentColor = old;
        }

        /// <summary>A block of text on a soft fill of its colour, edged with the colour: a write's result.</summary>
        public static void Notice(string text, Color color)
        {
            Rect notice = EditorGUILayout.BeginVertical(PadBox);
            Fill(notice, Alpha(color, 0.14f));
            Fill(new Rect(notice.x, notice.y, 3f, notice.height), color);
            GUILayout.Label(text, Wrap);
            EditorGUILayout.EndVertical();
        }

        /// <summary>
        /// A filter: a colour dot or a write tick, its name, how many types, their status. The active one has the white line.
        /// </summary>
        /// <param name="write">Null for a dot; else whether its tick is set.</param>
        /// <param name="tick">True when the tick was clicked, not the filter.</param>
        /// <returns>True when the filter was clicked.</returns>
        public static bool FilterRow(bool on, string label, int types, int atoms, Func<CensusStatus, int> atomsIn, Color dot, bool? write,
            out bool tick)
        {
            tick = false;
            Rect rect = GUILayoutUtility.GetRect(10f, 22f, GUILayout.ExpandWidth(true), GUILayout.Height(22f));
            Rect lead = new(rect.x + 4f, rect.y + 3f, 16f, 16f);
            if (rect.Contains(Event.current.mousePosition))
                Fill(rect, Hover);
            if (on)
                Outline(rect, Active);

            if (write.HasValue)
            {
                Outline(lead, write.Value ? Active : Line);
                if (write.Value)
                    DrawIcon(new Rect(lead.x + 2f, lead.y + 2f, 12f, 12f), "Check", Text);
                string tip = write.Value ? "Written. Click to leave it out." : "Not written. Click to write it.";
                if (GUI.Button(lead, new GUIContent(string.Empty, tip), GUIStyle.none))
                {
                    tick = true;
                    return false;
                }
            }
            else
            {
                Fill(new Rect(lead.x + 4f, lead.y + 4f, 8f, 8f), dot);
            }

            GUI.Label(new Rect(rect.x + 26f, rect.y, rect.width - 128f, rect.height), label, types == 0 ? Dim : Body);
            GUI.Label(new Rect(rect.xMax - 104f, rect.y, 48f, rect.height), types.ToString("N0"), DimRight);
            Meter(new Rect(rect.xMax - 50f, rect.y + 9f, 44f, 4f), atoms, atomsIn);
            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        /// <summary>A square button showing one white icon; <paramref name="on"/> draws the white line of what is active.</summary>
        public static bool IconButton(string icon, string tooltip, Color tint, bool on = false, float size = 22f)
        {
            Rect rect = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
            return IconButtonAt(rect, icon, tooltip, tint, on);
        }

        public static bool IconButtonAt(Rect rect, string icon, string tooltip, Color tint, bool on = false)
        {
            bool over = GUI.enabled && rect.Contains(Event.current.mousePosition);
            Fill(rect, over ? Pressed : Hover);
            if (on)
                Outline(rect, Active);
            float inset = Mathf.Round(rect.height * 0.2f);
            DrawIcon(new Rect(rect.x + inset, rect.y + inset, rect.width - (2f * inset), rect.height - (2f * inset)), icon, tint);
            return GUI.Button(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none);
        }

        /// <summary>The main action: a white plate with dark text.</summary>
        public static bool MainButton(string icon, string text, string tooltip = null, params GUILayoutOption[] options)
        {
            GUIContent content = new(text, tooltip);
            Rect rect = GUILayoutUtility.GetRect(content, OnLight, Merge(options, GUILayout.Height(26f)));
            bool over = GUI.enabled && rect.Contains(Event.current.mousePosition);
            Color plate = over ? Color.white : Picked;
            Fill(rect, GUI.enabled ? plate : Alpha(Picked, 0.3f));
            DrawLabel(rect, icon, content, OnLight, TextOnLight);
            return GUI.Button(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none);
        }

        /// <summary>A secondary button: a light tint on the plate, its icon in <paramref name="tint"/>.</summary>
        public static bool QuietButton(string icon, string text, string tooltip, Color tint, params GUILayoutOption[] options)
        {
            GUIContent content = new(text, tooltip);
            Rect rect = GUILayoutUtility.GetRect(content, Body, Merge(options, GUILayout.Height(22f)));
            bool over = GUI.enabled && rect.Contains(Event.current.mousePosition);
            Fill(rect, over ? Pressed : Hover);
            DrawLabel(rect, icon, content, Body, tint);
            return GUI.Button(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none);
        }

        public static Texture2D Solid(Color color)
        {
            if (!Fills.TryGetValue(color, out Texture2D texture) || texture == null)
            {
                texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                texture.SetPixel(0, 0, color);
                texture.Apply();
                Fills[color] = texture;
            }

            return texture;
        }

        // Icon at the left, then the text, centred together.
        private static void DrawLabel(Rect rect, string icon, GUIContent content, GUIStyle style, Color iconTint)
        {
            float iconSize = icon == null ? 0f : rect.height - 10f;
            float textWidth = string.IsNullOrEmpty(content.text) ? 0f : style.CalcSize(new GUIContent(content.text)).x;
            float gap = iconSize > 0f && textWidth > 0f ? 5f : 0f;
            float x = rect.center.x - ((iconSize + gap + textWidth) / 2f);
            if (icon != null)
                DrawIcon(new Rect(x, rect.y + 5f, iconSize, iconSize), icon, iconTint);
            if (textWidth > 0f)
                GUI.Label(new Rect(x + iconSize + gap, rect.y, textWidth + 2f, rect.height), content.text, style);
        }

        private static GUILayoutOption[] Merge(GUILayoutOption[] options, GUILayoutOption extra)
        {
            GUILayoutOption[] merged = new GUILayoutOption[options.Length + 1];
            options.CopyTo(merged, 0);
            merged[options.Length] = extra;
            return merged;
        }

        private static Styles Get()
        {
            // Fonts and textures are gone after a domain reload or a scene change cleared them.
            if (Built == null || !Built.Valid)
                Built = new Styles();
            return Built;
        }

        private sealed class Styles
        {
            private readonly Texture2D _check;

            public Styles()
            {
                Font disket = AssetDatabase.LoadAssetAtPath<Font>(FontFolder + "DisketMono-Bold.ttf");
                Font kode = AssetDatabase.LoadAssetAtPath<Font>(FontFolder + "KodeMono.ttf");
                _check = Solid(Section);
                Heading = Make(disket, 10, TextDim);
                Title = Make(disket, 13, Text);
                Body = Make(kode, 11, Text);
                Dim = Make(kode, 11, TextDim);
                DimRight = Make(kode, 11, TextDim);
                DimRight.alignment = TextAnchor.MiddleRight;
                OnLight = Make(disket, 11, TextOnLight);
                BodyOnLight = Make(kode, 11, TextOnLight);
                OnLightDim = Make(kode, 11, new Color(0.05f, 0.05f, 0.05f, 0.6f));
                Wrap = Make(kode, 11, TextDim);
                Wrap.wordWrap = true;
                SectionBox = new GUIStyle { padding = new RectOffset(8, 8, 6, 8), margin = new RectOffset(0, 0, 4, 4) };
                SectionBox.normal.background = _check;
                BarBox = new GUIStyle { padding = new RectOffset(6, 6, 4, 4) };
                BarBox.normal.background = Solid(Bar);
                PadBox = new GUIStyle { padding = new RectOffset(8, 8, 6, 8) };
                Piece = Make(kode, 11, Color.white);
                Piece.padding = new RectOffset(0, 0, 0, 0);
                Piece.margin = new RectOffset(0, 0, 0, 0);
            }

            public bool Valid => _check != null && SectionBox.normal.background != null && BarBox.normal.background != null;

            public GUIStyle Heading { get; }

            public GUIStyle Title { get; }

            public GUIStyle Body { get; }

            public GUIStyle Dim { get; }

            public GUIStyle DimRight { get; }

            public GUIStyle OnLight { get; }

            public GUIStyle BodyOnLight { get; }

            public GUIStyle OnLightDim { get; }

            public GUIStyle Wrap { get; }

            public GUIStyle SectionBox { get; }

            public GUIStyle BarBox { get; }

            public GUIStyle PadBox { get; }

            public GUIStyle Piece { get; }

            private static GUIStyle Make(Font font, int size, Color color)
            {
                GUIStyle style = new(EditorStyles.label) { font = font, fontSize = size, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
                style.normal.textColor = color;
                style.hover.textColor = color;
                style.focused.textColor = color;
                style.active.textColor = color;
                return style;
            }
        }
    }
}
