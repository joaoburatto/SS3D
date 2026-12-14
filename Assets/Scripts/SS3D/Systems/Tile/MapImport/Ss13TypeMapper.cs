using System;
using System.Collections.Generic;
using SS3D.Systems.Tile.MapImport.Dmm;

namespace SS3D.Systems.Tile.MapImport
{
    public readonly struct Ss13TypeMatch
    {
        /// <summary>How it is placed; <see cref="MapImportKind.Skip"/> when it places nothing.</summary>
        public MapImportKind Kind { get; }

        public string SoName { get; }

        public string MatchedPrefix { get; }

        /// <summary>The table entry it matched; null for a built-in fallback.</summary>
        public Ss13TypeMapEntry Entry { get; }

        /// <summary>Its phase isn't being imported: known, but placed by a later run.</summary>
        public bool Later => Entry != null && Entry.Later;

        /// <summary>The asset placed with it on the furniture base, or empty.</summary>
        public string ExtraSo => Entry == null ? string.Empty : Entry.ExtraSo;

        public Ss13TypeMatch(MapImportKind kind, string soName, string matchedPrefix, Ss13TypeMapEntry entry = null)
        {
            Kind = kind;
            SoName = soName;
            MatchedPrefix = matchedPrefix;
            Entry = entry;
        }
    }

    /// <summary>
    /// Longest-prefix matcher over SS13 type paths; a conversion table's rows match whole path segments only
    /// (<see cref="Ss13TypeMapEntry.WholeSegments"/>). Unmapped paths, and how often each entry matched, are counted for the report.
    /// </summary>
    public sealed class Ss13TypeMapper
    {
        private const string IconStateVar = "icon_state";

        private readonly Ss13TypeMapConfig _config;
        private readonly Dictionary<string, int> _unmapped = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<Ss13TypeMapEntry, int> _matched = new Dictionary<Ss13TypeMapEntry, int>();

        public Ss13TypeMapper(Ss13TypeMapConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        public Ss13TypeMapConfig Config => _config;

        public IReadOnlyDictionary<string, int> UnmappedCounts => _unmapped;

        /// <summary>How many atoms each entry matched, counted when the match was recorded.</summary>
        public IReadOnlyDictionary<Ss13TypeMapEntry, int> MatchedCounts => _matched;

        /// <summary>Matches an atom by its path and, for entries that name one, its <c>icon_state</c>.</summary>
        public bool TryMatch(DmmAtom atom, out Ss13TypeMatch match, bool recordUnmapped = true)
        {
            if (atom == null)
            {
                match = default;
                return false;
            }

            atom.Vars.TryGetValue(IconStateVar, out string iconState);
            return TryMatchPath(atom.Path, iconState, out match, recordUnmapped);
        }

        public bool TryMatch(string path, out Ss13TypeMatch match, bool recordUnmapped = true) =>
            TryMatchPath(path, null, out match, recordUnmapped);

        /// <summary>Matches a path with the <c>icon_state</c> its atom sets (empty or null for none).</summary>
        public bool TryMatch(string path, string iconState, out Ss13TypeMatch match, bool recordUnmapped = true) =>
            TryMatchPath(path, string.IsNullOrEmpty(iconState) ? null : iconState, out match, recordUnmapped);

        private bool TryMatchPath(string path, string iconState, out Ss13TypeMatch match, bool record)
        {
            match = default;
            if (string.IsNullOrEmpty(path))
                return false;

            if (IsAlwaysIgnored(path))
                return false;

            // Floor lights are not wall mounts — leave for a later mapping pass.
            if (_config.HeuristicFallbacks &&
                path.StartsWith("/obj/machinery/light/floor", StringComparison.Ordinal))
            {
                if (record)
                    RecordUnmapped(path);
                return false;
            }

            foreach (Ss13TypeMapEntry entry in _config.Prefixes)
            {
                if (!entry.MatchesPath(path))
                    continue;
                if (!string.IsNullOrEmpty(entry.IconState) &&
                    !string.Equals(entry.IconState, iconState, StringComparison.Ordinal))
                    continue;

                MapImportKind kind = entry.Later ? MapImportKind.Skip : entry.Kind;
                string so = string.IsNullOrEmpty(entry.So) && kind != MapImportKind.Skip ? DefaultSo(kind) : entry.So;
                match = new Ss13TypeMatch(kind, so, entry.Match, entry);
                if (record)
                {
                    _matched.TryGetValue(entry, out int count);
                    _matched[entry] = count + 1;
                }

                return true;
            }

            if (!_config.HeuristicFallbacks)
            {
                if (record)
                    RecordUnmapped(path);
                return false;
            }

            // Heuristic fallbacks so a thin table still yields a shell + common infrastructure.
            if (path.StartsWith("/turf/closed/wall", StringComparison.Ordinal) ||
                path.StartsWith("/turf/closed/r_wall", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Wall, _config.DefaultWall, "(default wall)");
                return true;
            }

            if (path.StartsWith("/turf/open/floor", StringComparison.Ordinal) ||
                path.StartsWith("/turf/open/misc", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Floor, _config.DefaultFloor, "(default floor)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/door", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Door, _config.DefaultDoor, "(default door)");
                return true;
            }

            if (path.Contains("/window", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Window, _config.DefaultWindow, "(default window)");
                return true;
            }

            if (path.StartsWith("/obj/structure/cable", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Cable, "Cables", "(default cable)");
                return true;
            }

            // Debris that joins nothing (/tg/ disposalpipe/broken), so no working pipe stands in for it.
            if (path.StartsWith("/obj/structure/disposalpipe/broken", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Skip, null, "/obj/structure/disposalpipe/broken");
                return true;
            }

            if (path.StartsWith("/obj/structure/disposalpipe", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Disposal, "DisposalPipes", "(default disposal pipe)");
                return true;
            }

            if (path.StartsWith("/obj/structure/disposaloutlet", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.DisposalTerminal, "DisposalOutlet", "(default disposal outlet)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/disposal/delivery_chute", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.DisposalTerminal, "DeliveryChute", "(default delivery chute)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/disposal", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.DisposalTerminal, "DisposalBin", "(default disposal bin)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/atmospherics/components/unary/vent_scrubber", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Scrubber, "Scrubber", "(default scrubber)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/atmospherics/components/unary/vent_pump", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Vent, "Vent", "(default vent)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/atmospherics/pipe", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Pipe, MapImportPipeResolver.AtmosPipesWaste, "(default pipe)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/power/apc", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Apc, "APC", "(default apc)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/light/small", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Light, "LightBulbFixture", "(default light small)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/light", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Light, "LightTubeFixture", "(default light)");
                return true;
            }

            if (path.StartsWith("/obj/structure/lattice/catwalk", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Lattice, "Catwalk", "(default catwalk)");
                return true;
            }

            if (path.StartsWith("/obj/structure/lattice", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Lattice, "Lattice", "(default lattice)");
                return true;
            }

            if (path.StartsWith("/obj/structure/table/wood", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Table, "TableWood", "(default table wood)");
                return true;
            }

            if (path.StartsWith("/obj/structure/table", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Table, "TableSteel", "(default table)");
                return true;
            }

            if (path.StartsWith("/obj/machinery/power/smes", StringComparison.Ordinal))
            {
                match = new Ss13TypeMatch(MapImportKind.Smes, "SMES", "(default smes)");
                return true;
            }

            if (record)
                RecordUnmapped(path);
            return false;
        }

        /// <summary>Clears the unmapped and matched counts.</summary>
        public void ResetUnmapped()
        {
            _unmapped.Clear();
            _matched.Clear();
        }

        /// <summary>Puts a path in the gap report: nothing here stands for it, or it was left out.</summary>
        public void RecordUnmapped(string path)
        {
            _unmapped.TryGetValue(path, out int count);
            _unmapped[path] = count + 1;
        }

        private string DefaultSo(MapImportKind kind) => kind switch
        {
            MapImportKind.Floor => _config.DefaultFloor,
            MapImportKind.Wall => _config.DefaultWall,
            MapImportKind.Window => _config.DefaultWindow,
            MapImportKind.Door => _config.DefaultDoor,
            _ => string.Empty,
        };

        /// <summary>Paths no import converts: areas, and /tg/'s space and template turfs.</summary>
        public static bool IsAlwaysIgnored(string path)
        {
            return path.StartsWith("/area/", StringComparison.Ordinal) ||
                   path.StartsWith("/turf/open/space", StringComparison.Ordinal) ||
                   path.StartsWith("/turf/template_noop", StringComparison.Ordinal) ||
                   path.StartsWith("/turf/open/openspace", StringComparison.Ordinal);
        }
    }
}
