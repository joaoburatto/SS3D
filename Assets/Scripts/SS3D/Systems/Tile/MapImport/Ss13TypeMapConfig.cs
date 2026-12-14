using System;
using System.Collections.Generic;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// The importer's type table, read from <c>ss13_type_map.yaml</c> (<see cref="Ss13TypeMapYaml"/>) or from a
    /// conversion table asset (<see cref="Ss13ConversionTableSo.ToConfig"/>).
    /// </summary>
    public sealed class Ss13TypeMapConfig
    {
        public string DefaultFloor { get; set; } = "TileGrey";

        public string DefaultWall { get; set; } = "SteelWall";

        public string DefaultWindow { get; set; } = "SteelWindow";

        public string DefaultDoor { get; set; } = "CivillianAirlock";

        /// <summary>
        /// Whether a path no entry matches falls back to the built-in /tg/ guesses (a floor for any
        /// <c>/turf/open/floor</c>, a window for any path containing <c>/window</c>). On for the YAML table; off for a
        /// conversion table, where they would turn Paradise's <c>/obj/machinery/button/windowtint</c> into a window.
        /// </summary>
        public bool HeuristicFallbacks { get; set; } = true;

        /// <summary>Built from a conversion table: its entries carry real phases and statuses for the report.</summary>
        public bool FromConversionTable { get; set; }

        /// <summary>Tags the import puts on the map (<see cref="TileMap.Tags"/>).</summary>
        public List<string> MapTags { get; } = new List<string>();

        /// <summary>Kept in match order by <see cref="SortPrefixes"/>.</summary>
        public List<Ss13TypeMapEntry> Prefixes { get; } = new List<Ss13TypeMapEntry>();

        /// <summary>Longest path first; at equal length an entry with an icon state goes before one without.</summary>
        public void SortPrefixes() => Prefixes.Sort(CompareMatchOrder);

        private static int CompareMatchOrder(Ss13TypeMapEntry a, Ss13TypeMapEntry b)
        {
            int byLength = b.Match.Length.CompareTo(a.Match.Length);
            if (byLength != 0)
                return byLength;

            bool aHasIcon = !string.IsNullOrEmpty(a.IconState);
            bool bHasIcon = !string.IsNullOrEmpty(b.IconState);
            if (aHasIcon != bHasIcon)
                return aHasIcon ? -1 : 1;

            return string.CompareOrdinal(a.Match, b.Match);
        }
    }

    public sealed class Ss13TypeMapEntry
    {
        public string Match { get; set; } = string.Empty;

        /// <summary>When set, the entry matches only atoms whose <c>icon_state</c> var equals it.</summary>
        public string IconState { get; set; } = string.Empty;

        public MapImportKind Kind { get; set; }

        public string So { get; set; } = string.Empty;

        /// <summary>A second asset placed with it on the furniture base (the grille under a grilled window).</summary>
        public string ExtraSo { get; set; } = string.Empty;

        /// <summary>The original SS13 asset, in words, for the report.</summary>
        public string Original { get; set; } = string.Empty;

        public ConversionPhase Phase { get; set; } = ConversionPhase.Turf;

        public ConversionStatus Status { get; set; } = ConversionStatus.Converted;

        public string Note { get; set; } = string.Empty;

        /// <summary>Its phase isn't being imported: it matches, so it isn't unmapped, but places nothing.</summary>
        public bool Later { get; set; }

        /// <summary>Its row in the conversion table it came from; -1 for a YAML entry.</summary>
        public int RowIndex { get; set; } = -1;

        /// <summary>
        /// Match ends at a path segment: a table row for <c>/obj/structure/table</c> doesn't take <c>table_frame</c>. Off for a
        /// YAML entry, whose <c>airlock/maintenance</c> is meant to take <c>airlock/maintenance_hatch</c> too.
        /// </summary>
        public bool WholeSegments { get; set; }

        /// <summary>Whether <paramref name="path"/> starts with this entry's path (<see cref="WholeSegments"/>).</summary>
        public bool MatchesPath(string path) =>
            WholeSegments ? IsPathOrSubtype(path, Match) : path.StartsWith(Match, StringComparison.Ordinal);

        /// <summary>Whether <paramref name="path"/> is <paramref name="prefix"/> or one of its subtypes, by whole path segments.</summary>
        public static bool IsPathOrSubtype(string path, string prefix)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(prefix))
                return false;
            if (!path.StartsWith(prefix, StringComparison.Ordinal))
                return false;
            return path.Length == prefix.Length || prefix[^1] == '/' || path[prefix.Length] == '/';
        }
    }
}
