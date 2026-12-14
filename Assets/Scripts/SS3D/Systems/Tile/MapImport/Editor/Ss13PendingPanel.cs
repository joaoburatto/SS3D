using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The converter's Pending tab: what <see cref="Ss13MatchRun"/> proposes for the map's unmapped types, each beside
    /// the SS3D object it would become. Approve adds the table row; the target, status, phase and kind can be changed
    /// first; Dismiss keeps the proposal from coming back.
    /// </summary>
    internal sealed class Ss13PendingPanel
    {
        private const float RowHeight = 26f;
        private const float LikelyScore = 0.65f;

        private readonly Dictionary<string, Ss13TypeCount> _types = new(StringComparer.Ordinal);
        private readonly List<Ss13PendingConversion> _shown = new();
        private Ss13PendingConversion _picked;
        private Confidence? _filter;
        private Vector2 _listScroll;
        private Vector2 _detailScroll;
        private float _viewHeight = 400f;

        private enum Confidence
        {
            Sure = 0,
            Likely = 1,
            Unsure = 2,
        }

        /// <summary>Everything the panel needs from the window for one draw.</summary>
        public readonly struct Context
        {
            public Context(Ss13MapConversionSo conversion, Ss13TypeCensus census, Ss13ConversionTableSo table, SerializedObject tableObject,
                Ss13SpritePreview preview, string sourceRoot, Action rematch)
            {
                Conversion = conversion;
                Census = census;
                Table = table;
                TableObject = tableObject;
                Preview = preview;
                SourceRoot = sourceRoot;
                Rematch = rematch;
            }

            public Ss13MapConversionSo Conversion { get; }

            public Ss13TypeCensus Census { get; }

            public Ss13ConversionTableSo Table { get; }

            public SerializedObject TableObject { get; }

            public Ss13SpritePreview Preview { get; }

            public string SourceRoot { get; }

            public Action Rematch { get; }
        }

        /// <summary>Finds matches when the map has none yet: the first look at the tab.</summary>
        public static void FindIfNew(Context context)
        {
            if (context.Conversion != null && context.Table != null && !context.Conversion.Matched)
                Find(context);
        }

        /// <param name="detailWidth">The inspector's width, which the splitter changes.</param>
        public void Draw(Context context, ref float detailWidth)
        {
            if (context.Conversion == null || context.Table == null)
            {
                Ss13ConverterTheme.Notice("Pick a conversion table: approved matches become its rows.", Ss13ConverterTheme.Warn);
                return;
            }

            List<Ss13PendingConversion> pending = context.Conversion.Pending;
            Filter(pending);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical();
            HandleKeys();
            DrawHeader(context, pending);
            DrawList(context);
            EditorGUILayout.EndVertical();
            detailWidth = Ss13Splitter.Draw(detailWidth);
            _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll, Ss13ConverterTheme.PadBox, GUILayout.Width(detailWidth));
            if (_picked != null && pending.Contains(_picked))
                DrawDetail(context, _picked, detailWidth - 32f);
            else
                DrawHelp(context.Conversion);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndHorizontal();
        }

        private static Confidence ConfidenceOf(Ss13PendingConversion pending)
        {
            if (pending.Sure)
                return Confidence.Sure;
            return pending.score >= LikelyScore ? Confidence.Likely : Confidence.Unsure;
        }

        private static Color ColorOf(Confidence confidence) => confidence switch
        {
            Confidence.Sure => Ss13ConverterTheme.Ok,
            Confidence.Likely => Ss13ConverterTheme.Warn,
            _ => Ss13ConverterTheme.TextDim,
        };

        private static void Find(Context context)
        {
            int found = Ss13MatchRun.Run(context.Conversion, context.Census, context.Table, context.SourceRoot);
            AssetDatabase.SaveAssetIfDirty(context.Conversion);
            Debug.Log($"[SS13 Map Converter] {found} matches pending for {context.Conversion.name}");
        }

        private void Filter(List<Ss13PendingConversion> pending)
        {
            _shown.Clear();
            foreach (Ss13PendingConversion entry in pending)
            {
                if (!_filter.HasValue || ConfidenceOf(entry) == _filter.Value)
                    _shown.Add(entry);
            }
        }

        private void DrawHeader(Context context, List<Ss13PendingConversion> pending)
        {
            EditorGUILayout.BeginHorizontal(Ss13ConverterTheme.BarBox);
            Ss13ConverterTheme.LayoutIcon("Sparkles", Ss13ConverterTheme.TextDim);
            GUILayout.Label($"{pending.Count} pending · {pending.Sum(p => p.count):N0} atoms", Ss13ConverterTheme.Dim, GUILayout.ExpandWidth(false));
            GUILayout.Space(6);
            foreach (Confidence confidence in (Confidence[])Enum.GetValues(typeof(Confidence)))
            {
                int count = pending.Count(p => ConfidenceOf(p) == confidence);
                Rect chip = Ss13ConverterTheme.Chip($"{confidence} {count}", ColorOf(confidence));
                if (_filter == confidence)
                    Ss13ConverterTheme.Outline(chip, Ss13ConverterTheme.Active);
                if (GUI.Button(chip, new GUIContent(string.Empty, "Show only these; click again for all"), GUIStyle.none))
                    _filter = _filter == confidence ? null : confidence;
                GUILayout.Space(3);
            }

            GUILayout.FlexibleSpace();
            if (Ss13ConverterTheme.QuietButton("Refresh", "Find again", "Look for matches again, without the dismissed ones",
                    Ss13ConverterTheme.Text, GUILayout.Width(110)))
            {
                Find(context);
                GUIUtility.ExitGUI();
            }

            int sure = pending.Count(p => p.Sure && p.target != null);
            using (new EditorGUI.DisabledScope(sure == 0))
            {
                if (Ss13ConverterTheme.MainButton("CheckCircle", $"Approve {sure} sure", "Add a row for every sure match", GUILayout.Width(150)) &&
                    EditorUtility.DisplayDialog("SS13 Map Converter", $"Add {sure} rows to {context.Table.name}?", "Add", "Cancel"))
                {
                    foreach (Ss13PendingConversion entry in pending.Where(p => p.Sure && p.target != null).ToList())
                        Ss13MatchRun.Approve(context.Conversion, context.TableObject, entry);
                    context.Rematch();
                    GUIUtility.ExitGUI();
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawList(Context context)
        {
            _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
            Rect all = GUILayoutUtility.GetRect(10f, _shown.Count * RowHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Layout)
            {
                int first = Mathf.Max(0, Mathf.FloorToInt(_listScroll.y / RowHeight) - 1);
                int last = Mathf.Min(_shown.Count, first + Mathf.CeilToInt(_viewHeight / RowHeight) + 2);
                for (int i = first; i < last; i++)
                    DrawRow(context, new Rect(all.x, all.y + (i * RowHeight), all.width, RowHeight), _shown[i], i);
            }

            EditorGUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
                _viewHeight = GUILayoutUtility.GetLastRect().height;
        }

        // Its confidence on the edge, the SS13 sprite and path, then the SS3D model and name in its category's colour.
        private void DrawRow(Context context, Rect rect, Ss13PendingConversion entry, int index)
        {
            Event current = Event.current;
            if (current.type == EventType.MouseDown && rect.Contains(current.mousePosition))
            {
                _picked = entry;
                GUI.FocusControl(null);
                current.Use();
                return;
            }

            if (current.type != EventType.Repaint)
                return;

            bool picked = entry == _picked;
            if (picked)
                Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Picked);
            else if (rect.Contains(current.mousePosition))
                Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Hover);
            else if (index % 2 == 1)
                Ss13ConverterTheme.Fill(rect, Ss13ConverterTheme.Odd);

            Color confidence = ColorOf(ConfidenceOf(entry));
            Ss13ConverterTheme.Fill(new Rect(rect.x, rect.y + 2f, 3f, rect.height - 4f), confidence);
            Ss13TypeCount type = TypeOf(entry.path);
            context.Preview.DrawThumb(new Rect(rect.x + 7f, rect.y + 2f, 22f, 22f), context.SourceRoot, type, false);

            float right = Mathf.Min(260f, rect.width * 0.4f);
            float pathWidth = rect.width - right - 100f;
            Ss13PathLabel.Draw(new Rect(rect.x + 35f, rect.y, pathWidth, rect.height), entry.path, 1, type.Layer, picked);

            float x = rect.xMax - right - 60f;
            Ss13ConverterTheme.DrawIcon(new Rect(x, rect.y + 6f, 14f, 14f), "ArrowNarrowRight",
                picked ? Ss13ConverterTheme.TextOnLight : Ss13ConverterTheme.TextFaint);
            x += 18f;
            if (entry.target != null)
            {
                context.Preview.DrawAsset(new Rect(x, rect.y + 2f, 22f, 22f), entry.target);
                Color old = GUI.contentColor;
                GUI.contentColor = picked ? Ss13ConverterTheme.TextOnLight : Ss13ConverterTheme.ColorOf(entry.target.layer);
                GUI.Label(new Rect(x + 26f, rect.y, right - 30f, rect.height), entry.target.name + Extra(entry), Ss13ConverterTheme.Piece);
                GUI.contentColor = old;
            }

            GUIStyle dim = picked ? Ss13ConverterTheme.OnLightDim : Ss13ConverterTheme.DimRight;
            GUI.Label(new Rect(rect.xMax - 56f, rect.y, 40f, rect.height), entry.count.ToString("N0"), dim);
            Ss13ConverterTheme.Fill(new Rect(rect.xMax - 12f, rect.y + 4f, 3f, (rect.height - 8f) * Mathf.Clamp01(entry.score)), confidence);
        }

        private static string Extra(Ss13PendingConversion entry)
        {
            if (entry.replaces.Length > 0)
                return "  ⟵ " + entry.replaces;
            return entry.merged > 0 ? $"  +{entry.merged}" : string.Empty;
        }

        private void DrawDetail(Context context, Ss13PendingConversion entry, float width)
        {
            Ss13TypeCount type = TypeOf(entry.path);
            GUILayout.Label(entry.original, Ss13ConverterTheme.Title);
            Ss13PathLabel.Draw(GUILayoutUtility.GetRect(10f, 18f, GUILayout.ExpandWidth(true)), entry.path, 1, type.Layer, false);
            EditorGUILayout.BeginHorizontal();
            Confidence confidence = ConfidenceOf(entry);
            Ss13ConverterTheme.Chip($"{confidence} {entry.score:0.00}", ColorOf(confidence), "How well the words match");
            Ss13ConverterTheme.Chip($"×{entry.count:N0}", Ss13ConverterTheme.Text, "Atoms in the map");
            if (entry.merged > 0)
                Ss13ConverterTheme.Chip($"+{entry.merged} subtypes", Ss13ConverterTheme.Info, "Subtypes that matched the same and folded into this path");
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(6);

            context.Preview.Draw(context.SourceRoot, type, entry.target, null, target => Ss13MatchRun.Retarget(entry, target), width);
            DrawWhy(entry);

            EditorGUILayout.BeginVertical(Ss13ConverterTheme.SectionBox);
            bool dualGrid = Ss13MatchRun.DualGrid(context.Table);
            if (Ss13TileObjectPicker.Field("pending:" + entry.path, "SS3D", "The tile object it places", entry.target, context.Preview, dualGrid,
                    out TileObjectSo picked))
                Ss13MatchRun.Retarget(entry, picked);
            GUILayout.Space(4);
            entry.status = Ss13RowForm.StatusSwitch(entry.status);
            GUILayout.Space(4);
            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 54f;
            entry.original = EditorGUILayout.TextField(new GUIContent("Name", "The row's readable name"), entry.original);
            entry.phase = (ConversionPhase)EditorGUILayout.EnumPopup("Phase", entry.phase);
            entry.kind = (MapImportKind)EditorGUILayout.EnumPopup("Kind", entry.kind);
            EditorGUIUtility.labelWidth = labelWidth;
            EditorGUILayout.EndVertical();

            GUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(entry.target == null))
            {
                if (Ss13ConverterTheme.MainButton("Check", "Approve", "Add the row to " + context.Table.name))
                {
                    Next(entry);
                    Ss13MatchRun.Approve(context.Conversion, context.TableObject, entry);
                    context.Rematch();
                    GUIUtility.ExitGUI();
                }
            }

            if (Ss13ConverterTheme.QuietButton("X", "Dismiss", "Drop it; Find again won't propose it", Ss13ConverterTheme.Danger,
                    GUILayout.Width(100)))
            {
                Next(entry);
                Ss13MatchRun.Dismiss(context.Conversion, entry);
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.EndHorizontal();
            if (GUI.changed)
                EditorUtility.SetDirty(context.Conversion);
        }

        // What the match rests on, in a few words.
        private static void DrawWhy(Ss13PendingConversion entry)
        {
            Ss13ConverterTheme.Header("Why");
            if (entry.matched.Length > 0)
                GUILayout.Label("Words: " + entry.matched, Ss13ConverterTheme.Wrap);
            if (entry.replaces.Length > 0)
                GUILayout.Label($"Replaces {entry.replaces} from {entry.replacesRow}", Ss13ConverterTheme.Wrap);
            if (entry.tie.Length > 0)
                GUILayout.Label("Close: " + entry.tie, Ss13ConverterTheme.Wrap);
        }

        private static void DrawHelp(Ss13MapConversionSo conversion)
        {
            Ss13ConverterTheme.Header("Pending conversions");
            string text = conversion.Pending.Count == 0
                ? "Nothing pending. Find again looks for SS3D tile objects whose names match the map's types."
                : "Pick a match to check it. Approve adds its row to the table; change the tile object first if it's wrong.";
            GUILayout.Label(text, Ss13ConverterTheme.Wrap);
            if (conversion.Dismissed.Count > 0)
                GUILayout.Label($"{conversion.Dismissed.Count} dismissed", Ss13ConverterTheme.Dim);
        }

        private void HandleKeys()
        {
            Event current = Event.current;
            if (current.type != EventType.KeyDown || GUIUtility.keyboardControl != 0 || _shown.Count == 0)
                return;

            int at = _shown.IndexOf(_picked);
            int to = Ss13PagedList.Target(current.keyCode, at, _shown.Count, Mathf.Max(1, Mathf.FloorToInt(_viewHeight / RowHeight) - 1));
            if (to == int.MinValue)
                return;

            to = Mathf.Clamp(to, 0, _shown.Count - 1);
            _picked = _shown[to];
            float top = to * RowHeight;
            if (top < _listScroll.y)
                _listScroll.y = top;
            else if (top + RowHeight > _listScroll.y + _viewHeight)
                _listScroll.y = top + RowHeight - _viewHeight;
            current.Use();
        }

        // After an approve or a dismiss the pick moves on to the next match.
        private void Next(Ss13PendingConversion entry)
        {
            int at = _shown.IndexOf(entry);
            _picked = at >= 0 && at + 1 < _shown.Count ? _shown[at + 1] : null;
        }

        private Ss13TypeCount TypeOf(string path)
        {
            if (!_types.TryGetValue(path, out Ss13TypeCount type))
            {
                type = new Ss13TypeCount(path, string.Empty);
                _types[path] = type;
            }

            return type;
        }
    }
}
