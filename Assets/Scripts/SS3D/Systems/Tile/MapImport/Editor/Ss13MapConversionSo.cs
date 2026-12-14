using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Tile.MapImport.Sources;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// One SS13 map being converted: where its .dmm and its codebase sit on this machine, the table that converts it and
    /// the converter's settings for it, so picking it in the SS13 Map Converter brings all of that back. Saved in a
    /// git-ignored folder (<see cref="Ss13MapConversions.Folder"/>): the paths are this machine's, and the map is SS13's.
    /// </summary>
    public sealed class Ss13MapConversionSo : ScriptableObject
    {
        [Tooltip("The SS13 .dmm, as a full path on this machine.")]
        [SerializeField]
        private string _dmmPath = string.Empty;

        [Tooltip("The SS13 codebase the map belongs to (the folder with code/ and icons/), for its sprites. Found above " +
                 "the map when the entry is made; set it by hand when the map sits elsewhere.")]
        [SerializeField]
        private string _sourceRoot = string.Empty;

        [SerializeField]
        private Ss13ConversionTableSo _table;

        [Tooltip("The station template it is written as (Builds/Game/Data/UserMaps/<name>.json).")]
        [SerializeField]
        private string _mapName = string.Empty;

        [SerializeField]
        private int _z = 1;

        [SerializeField]
        private bool _centre = true;

        [SerializeField]
        private List<ConversionPhase> _writePhases = new() { ConversionPhase.Turf };

        [SerializeField]
        private List<Ss13PendingConversion> _pending = new();

        [SerializeField]
        private List<string> _dismissed = new();

        [SerializeField]
        private bool _matched;

        public string DmmPath => _dmmPath;

        public string SourceRoot => _sourceRoot;

        public Ss13ConversionTableSo Table => _table;

        public string MapName => _mapName;

        public int Z => _z;

        public bool Centre => _centre;

        public IReadOnlyList<ConversionPhase> WritePhases => _writePhases;

        /// <summary>Conversions the match finder proposed, waiting for the owner to approve, change or dismiss them.</summary>
        public List<Ss13PendingConversion> Pending => _pending;

        /// <summary>Dismissed proposals as "path → target", so a new search doesn't bring them back.</summary>
        public List<string> Dismissed => _dismissed;

        /// <summary>True once the finder ran for this map; it runs again only when asked.</summary>
        public bool Matched
        {
            get => _matched;
            set => _matched = value;
        }

        /// <summary>Takes the converter's settings; finds the codebase again when the map moved.</summary>
        /// <returns>True when anything changed, so the caller marks the asset dirty.</returns>
        public bool Set(string dmmPath, Ss13ConversionTableSo table, string mapName, int z, bool centre,
            IReadOnlyCollection<ConversionPhase> writePhases)
        {
            bool changed = _dmmPath != dmmPath || _table != table || _mapName != mapName || _z != z || _centre != centre
                           || !_writePhases.SequenceEqual(writePhases);
            if (_dmmPath != dmmPath || string.IsNullOrEmpty(_sourceRoot))
            {
                string root = DmTypeIcons.FindSourceRoot(dmmPath) ?? string.Empty;
                changed |= root != _sourceRoot;
                _sourceRoot = root;
            }

            _dmmPath = dmmPath;
            _table = table;
            _mapName = mapName;
            _z = z;
            _centre = centre;
            _writePhases = new List<ConversionPhase>(writePhases);
            return changed;
        }
    }
}
