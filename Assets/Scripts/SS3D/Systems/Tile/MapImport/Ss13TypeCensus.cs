using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Tile.MapImport.Dmm;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>The DMM's own layers, by the root of the type path, as an SS13 map viewer shows them.</summary>
    public enum DmmLayer
    {
        Area = 0,
        Turf = 1,
        Object = 2,
        Mob = 3,
        Other = 4,
    }

    /// <summary>How a type in the map converts under the table as it stands.</summary>
    public enum CensusStatus
    {
        Converted = 0,
        Placeholder = 1,

        /// <summary>A row matches it, but its phase isn't ticked.</summary>
        Later = 2,
        Unmapped = 3,

        /// <summary>The importer never converts it (areas, /tg/ space).</summary>
        Ignored = 4,
    }

    /// <summary>One SS13 type in the map: a path, plus the <c>icon_state</c> an atom sets, with how many atoms use it.</summary>
    public sealed class Ss13TypeCount
    {
        public Ss13TypeCount(string path, string iconState)
        {
            Path = path;
            IconState = iconState ?? string.Empty;
            Layer = LayerOf(path);
        }

        public string Path { get; }

        /// <summary>The atoms' <c>icon_state</c> override; empty when they set none.</summary>
        public string IconState { get; }

        public DmmLayer Layer { get; }

        /// <summary>Atoms of this type in the map.</summary>
        public int Count { get; set; }

        /// <summary>The table entry it matches; null when unmapped or ignored.</summary>
        public Ss13TypeMapEntry Entry { get; set; }

        public CensusStatus Status { get; set; } = CensusStatus.Unmapped;

        /// <summary>Its row's phase, or the phase <see cref="ConversionGuess"/> files it under when no row matches.</summary>
        public ConversionPhase Phase => Entry != null ? Entry.Phase : ConversionGuess.PhaseFor(Path);

        public string Label => IconState.Length == 0 ? Path : Path + " {" + IconState + "}";

        public static DmmLayer LayerOf(string path)
        {
            if (Ss13TypeMapEntry.IsPathOrSubtype(path, "/area"))
                return DmmLayer.Area;
            if (Ss13TypeMapEntry.IsPathOrSubtype(path, "/turf"))
                return DmmLayer.Turf;
            if (Ss13TypeMapEntry.IsPathOrSubtype(path, "/obj"))
                return DmmLayer.Object;
            return Ss13TypeMapEntry.IsPathOrSubtype(path, "/mob") ? DmmLayer.Mob : DmmLayer.Other;
        }
    }

    /// <summary>
    /// Every type a DMM uses, counted once per atom, and how the conversion table converts each. Counting reads the
    /// map once; <see cref="Match"/> is cheap, so a viewer re-runs it after every table edit.
    /// </summary>
    public sealed class Ss13TypeCensus
    {
        private const string IconStateVar = "icon_state";

        private Ss13TypeCensus(List<Ss13TypeCount> types, int width, int height, int cells)
        {
            Types = types;
            AtomCount = types.Sum(t => t.Count);
            Width = width;
            Height = height;
            CellCount = cells;
        }

        /// <summary>Most used first.</summary>
        public IReadOnlyList<Ss13TypeCount> Types { get; }

        public int Width { get; }

        public int Height { get; }

        public int CellCount { get; }

        public int AtomCount { get; }

        /// <param name="z">The z-level to count; the others are left out.</param>
        public static Ss13TypeCensus Count(DmmMap map, int z = 1)
        {
            if (map == null)
                throw new ArgumentNullException(nameof(map));

            Dictionary<(string, string), Ss13TypeCount> types = new();
            int width = 0;
            int height = 0;
            int cells = 0;
            foreach (DmmCell cell in map.Cells)
            {
                if (cell.Z != z)
                    continue;
                cells++;
                width = Math.Max(width, cell.X);
                height = Math.Max(height, cell.Y);
                foreach (DmmAtom atom in cell.Atoms)
                {
                    atom.Vars.TryGetValue(IconStateVar, out string iconState);
                    (string, string) key = (atom.Path, iconState ?? string.Empty);
                    if (!types.TryGetValue(key, out Ss13TypeCount type))
                    {
                        type = new Ss13TypeCount(atom.Path, iconState);
                        types[key] = type;
                    }

                    type.Count++;
                }
            }

            List<Ss13TypeCount> sorted = types.Values
                .OrderByDescending(t => t.Count)
                .ThenBy(t => t.Path, StringComparer.Ordinal)
                .ThenBy(t => t.IconState, StringComparer.Ordinal)
                .ToList();
            return new Ss13TypeCensus(sorted, width, height, cells);
        }

        /// <summary>Matches every type against <paramref name="mapper"/>'s table, without touching its counts.</summary>
        public void Match(Ss13TypeMapper mapper)
        {
            if (mapper == null)
                throw new ArgumentNullException(nameof(mapper));

            foreach (Ss13TypeCount type in Types)
            {
                if (Ss13TypeMapper.IsAlwaysIgnored(type.Path))
                {
                    type.Entry = null;
                    type.Status = CensusStatus.Ignored;
                    continue;
                }

                if (!mapper.TryMatch(type.Path, type.IconState, out Ss13TypeMatch match, recordUnmapped: false))
                {
                    type.Entry = null;
                    type.Status = CensusStatus.Unmapped;
                    continue;
                }

                type.Entry = match.Entry;
                type.Status = StatusOf(match);
            }
        }

        private static CensusStatus StatusOf(Ss13TypeMatch match)
        {
            if (match.Entry == null)
                return CensusStatus.Converted; // a /tg/ built-in fallback
            if (match.Entry.Later)
                return CensusStatus.Later;
            return match.Entry.Status == ConversionStatus.Placeholder ? CensusStatus.Placeholder : CensusStatus.Converted;
        }
    }
}
