using System.Collections.Generic;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The converter's atom and type counts per DMM layer, phase, status and table row. They are taken once per
    /// re-match, not on each GUI event: BoxStation has 2,400 types.
    /// </summary>
    internal sealed class Ss13CensusTally
    {
        private readonly Dictionary<DmmLayer, Ss13GroupCount> _byLayer = new();
        private readonly Dictionary<ConversionPhase, Ss13GroupCount> _byPhase = new();
        private readonly Dictionary<CensusStatus, Ss13GroupCount> _byStatus = new();
        private readonly Dictionary<Ss13TypeMapEntry, List<Ss13TypeCount>> _byEntry = new();

        public Ss13GroupCount All { get; private set; } = new();

        /// <summary>Each table row that converts a type, with the types it converts.</summary>
        public IReadOnlyDictionary<Ss13TypeMapEntry, List<Ss13TypeCount>> ByEntry => _byEntry;

        public Ss13GroupCount Layer(DmmLayer layer) => CountOf(_byLayer, layer);

        public Ss13GroupCount Phase(ConversionPhase phase) => CountOf(_byPhase, phase);

        public Ss13GroupCount Status(CensusStatus status) => CountOf(_byStatus, status);

        /// <summary>Counts the types again, after a (re-)match.</summary>
        public void Count(IEnumerable<Ss13TypeCount> types)
        {
            _byLayer.Clear();
            _byPhase.Clear();
            _byStatus.Clear();
            _byEntry.Clear();
            All = new Ss13GroupCount();
            foreach (Ss13TypeCount type in types)
            {
                All.Add(type);
                Group(_byLayer, type.Layer).Add(type);
                Group(_byPhase, type.Phase).Add(type);
                Group(_byStatus, type.Status).Add(type);
                if (type.Entry == null)
                    continue;
                if (!_byEntry.TryGetValue(type.Entry, out List<Ss13TypeCount> covered))
                {
                    covered = new List<Ss13TypeCount>();
                    _byEntry[type.Entry] = covered;
                }

                covered.Add(type);
            }
        }

        private static Ss13GroupCount Group<TKey>(Dictionary<TKey, Ss13GroupCount> groups, TKey key)
        {
            if (!groups.TryGetValue(key, out Ss13GroupCount group))
            {
                group = new Ss13GroupCount();
                groups[key] = group;
            }

            return group;
        }

        private static Ss13GroupCount CountOf<TKey>(Dictionary<TKey, Ss13GroupCount> groups, TKey key) =>
            groups.TryGetValue(key, out Ss13GroupCount group) ? group : Ss13GroupCount.Empty;
    }
}
