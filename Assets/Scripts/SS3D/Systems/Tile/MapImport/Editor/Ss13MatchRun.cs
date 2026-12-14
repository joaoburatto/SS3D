using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.Tile.MapImport.Sources;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// Runs <see cref="Ss13MatchFinder"/> over a read map: every tile object the map's wall set allows, word pairs from
    /// the table's converted rows and the /tg/ YAML, the in-game names from the SS13 codebase. Its proposals wait in the
    /// map's entry (<see cref="Ss13MapConversionSo.Pending"/>) for the Pending tab; approving one adds its table row.
    /// </summary>
    internal static class Ss13MatchRun
    {
        private const string ResourcesFolder = "/TileMap/Resources/";
        private const string YamlPath = "../Tools/map_import/ss13_type_map.yaml";

        private static List<(TileObjectSo Asset, string Folder)> Cached;
        private static Dictionary<string, TileLayer> LayersByName;

        /// <summary>Every tile object, by folder and name, with its folder under the tile resources.</summary>
        public static List<(TileObjectSo Asset, string Folder)> TileObjects()
        {
            // A domain reload or a deleted asset leaves dead references: build the list again.
            if (Cached != null && (Cached.Count == 0 || Cached[0].Asset != null))
                return Cached;

            Cached = new List<(TileObjectSo, string)>();
            LayersByName = new Dictionary<string, TileLayer>(System.StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:TileObjectSo"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                int at = path.IndexOf(ResourcesFolder, System.StringComparison.Ordinal);
                TileObjectSo asset = AssetDatabase.LoadAssetAtPath<TileObjectSo>(path);
                if (at < 0 || asset == null)
                    continue;

                string folder = Path.GetDirectoryName(path.Substring(at + ResourcesFolder.Length))?.Replace('\\', '/') ?? string.Empty;
                Cached.Add((asset, folder));
                LayersByName[asset.name] = asset.layer;
                LayersByName[Ss13ConversionTableSo.AssetName(asset)] = asset.layer;
            }

            Cached = Cached.OrderBy(e => e.Folder, System.StringComparer.Ordinal).ThenBy(e => e.Asset.name, System.StringComparer.Ordinal).ToList();
            return Cached;
        }

        /// <summary>The layer of the tile object called <paramref name="name"/> (asset or placement name).</summary>
        public static bool TryLayerOf(string name, out TileLayer layer)
        {
            layer = TileLayer.Turf;
            if (string.IsNullOrEmpty(name))
                return false;
            TileObjects();
            return LayersByName.TryGetValue(name, out layer);
        }

        public static bool DualGrid(Ss13ConversionTableSo table) =>
            table != null && table.MapTags.Contains(ExperimentalWallRules.MapTag);

        /// <summary>Whether the map's wall set (classic or dual-grid) has <paramref name="asset"/>.</summary>
        public static bool Allowed(TileObjectSo asset, bool dualGrid) => ExperimentalWallRules.AllowedOn(asset.name, dualGrid);

        /// <summary>Finds matches for the map's unmapped and inherited types and keeps them as the entry's pending list.</summary>
        /// <returns>How many are pending.</returns>
        public static int Run(Ss13MapConversionSo conversion, Ss13TypeCensus census, Ss13ConversionTableSo table, string sourceRoot)
        {
            bool dualGrid = DualGrid(table);
            Dictionary<string, TileObjectSo> byName = new(System.StringComparer.Ordinal);
            List<Ss13MatchCandidate> candidates = new();
            foreach ((TileObjectSo asset, string folder) in TileObjects())
            {
                if (!Allowed(asset, dualGrid) || byName.ContainsKey(asset.name))
                    continue;
                byName[asset.name] = asset;
                candidates.Add(new Ss13MatchCandidate(asset.name, asset.layer, folder));
            }

            Ss13MatchFinder finder = new(candidates);
            if (table != null)
            {
                foreach (Ss13ConversionRow row in table.Rows)
                {
                    if (row.status == ConversionStatus.Converted && string.IsNullOrEmpty(row.iconState) && row.target != null)
                        finder.Learn(row.path.Trim(), row.target.name);
                }
            }

            string yaml = Path.GetFullPath(Path.Combine(Application.dataPath, YamlPath));
            if (File.Exists(yaml))
            {
                // Its items, spawn points, skipped types and picks of several (A|B|C) name no single tile object.
                foreach (Ss13TypeMapEntry entry in Ss13TypeMapYaml.ParseFile(yaml).Prefixes)
                {
                    if (TryLayerOf(entry.So, out _))
                        finder.Learn(entry.Match, entry.So);
                }
            }

            DmTypeIcons icons = Ss13SpritePreview.IconsIn(sourceRoot);
            List<(string Path, int Count)> types = census.Types
                .Where(t => t.Status != CensusStatus.Ignored)
                .GroupBy(t => t.Path)
                .Select(g => (g.Key, g.Sum(t => t.Count)))
                .ToList();
            List<Ss13MatchSuggestion> found = finder.Suggest(types, p => icons == null ? string.Empty : icons.NameOf(p), p => RowFor(table, p));

            HashSet<string> dismissed = new(conversion.Dismissed);
            conversion.Pending.Clear();
            foreach (Ss13MatchSuggestion suggestion in found)
            {
                if (!dismissed.Contains(suggestion.Path + " → " + suggestion.Target))
                    conversion.Pending.Add(ToPending(suggestion, byName[suggestion.Target]));
            }

            conversion.Matched = true;
            EditorUtility.SetDirty(conversion);
            return conversion.Pending.Count;
        }

        /// <summary>Adds the proposal's row to the table and drops the proposals that row now covers.</summary>
        public static void Approve(Ss13MapConversionSo conversion, SerializedObject table, Ss13PendingConversion pending)
        {
            // Approving every sure match: an earlier approval may have covered this one already.
            if (!conversion.Pending.Contains(pending))
                return;

            Ss13RowEditing.AddRow(table, pending.path, string.Empty, null, pending.target);
            SerializedProperty rows = Ss13RowEditing.Rows(table);
            SerializedProperty row = rows.GetArrayElementAtIndex(rows.arraySize - 1);
            row.FindPropertyRelative("original").stringValue = pending.original;
            Ss13RowEditing.SetEnum(row.FindPropertyRelative("phase"), pending.phase);
            Ss13RowEditing.SetEnum(row.FindPropertyRelative("kind"), pending.kind);
            Ss13RowEditing.SetEnum(row.FindPropertyRelative("status"), pending.status);
            table.ApplyModifiedProperties();

            conversion.Pending.Remove(pending);
            Ss13ConversionTableSo asset = (Ss13ConversionTableSo)table.targetObject;
            conversion.Pending.RemoveAll(p => RowFor(asset, p.path) is { } covering && covering.Target == NameOf(p.target));
            EditorUtility.SetDirty(conversion);
        }

        public static void Dismiss(Ss13MapConversionSo conversion, Ss13PendingConversion pending)
        {
            if (!conversion.Dismissed.Contains(pending.DismissKey))
                conversion.Dismissed.Add(pending.DismissKey);
            conversion.Pending.Remove(pending);
            EditorUtility.SetDirty(conversion);
        }

        /// <summary>A new target for a proposal: its kind and phase follow the tile object's layer.</summary>
        public static void Retarget(Ss13PendingConversion pending, TileObjectSo target)
        {
            pending.target = target;
            if (target == null)
                return;
            pending.kind = Ss13MatchFinder.KindFor(pending.path, target.name, target.layer);
            pending.phase = Ss13MatchFinder.PhaseFor(pending.path, target.layer);
        }

        // The longest table row (any icon_state) whose path covers the type: its path and its tile object.
        private static (string Path, string Target)? RowFor(Ss13ConversionTableSo table, string path)
        {
            if (table == null)
                return null;

            Ss13ConversionRow best = null;
            foreach (Ss13ConversionRow row in table.Rows)
            {
                string rowPath = row.path?.Trim() ?? string.Empty;
                if (rowPath.Length == 0 || !string.IsNullOrEmpty(row.iconState) || !Ss13TypeMapEntry.IsPathOrSubtype(path, rowPath))
                    continue;
                if (best == null || rowPath.Length > best.path.Trim().Length)
                    best = row;
            }

            return best == null ? null : (best.path.Trim(), NameOf(best.target));
        }

        private static string NameOf(TileObjectSo asset) => asset == null ? string.Empty : asset.name;

        private static Ss13PendingConversion ToPending(Ss13MatchSuggestion suggestion, TileObjectSo target)
        {
            string name = suggestion.Name.Trim();
            string original = name.Length == 0
                ? ConversionGuess.OriginalFor(suggestion.Path, string.Empty)
                : char.ToUpperInvariant(name[0]) + name.Substring(1);
            return new Ss13PendingConversion
            {
                path = suggestion.Path,
                original = original,
                target = target,
                suggested = suggestion.Target,
                phase = Ss13MatchFinder.PhaseFor(suggestion.Path, suggestion.Layer),
                kind = Ss13MatchFinder.KindFor(suggestion.Path, suggestion.Target, suggestion.Layer),
                status = suggestion.Score >= Ss13MatchFinder.SureScore ? ConversionStatus.Converted : ConversionStatus.Placeholder,
                score = suggestion.Score,
                count = suggestion.Count,
                matched = suggestion.Matched,
                tie = suggestion.Tie,
                replaces = suggestion.Replaces,
                replacesRow = suggestion.ReplacesRow,
                merged = suggestion.Merged,
            };
        }
    }
}
