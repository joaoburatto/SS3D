using System;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// A conversion the match finder proposed (<see cref="Ss13MatchFinder"/>), kept in the map's entry until the owner
    /// approves it into a table row, changes it first, or dismisses it.
    /// </summary>
    [Serializable]
    public sealed class Ss13PendingConversion
    {
        public string path = string.Empty;

        /// <summary>The row's readable name: the SS13 type's in-game name.</summary>
        public string original = string.Empty;

        public TileObjectSo target;

        /// <summary>The tile object the finder picked, which a dismissal remembers even after the target changed.</summary>
        public string suggested = string.Empty;

        public ConversionPhase phase;

        public MapImportKind kind;

        public ConversionStatus status;

        public float score;

        public int count;

        public string matched = string.Empty;

        public string tie = string.Empty;

        public string replaces = string.Empty;

        public string replacesRow = string.Empty;

        public int merged;

        public string DismissKey => path + " → " + suggested;

        public bool Sure => score >= Ss13MatchFinder.SureScore;
    }
}
