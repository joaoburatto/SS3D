using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// One line of a <see cref="Ss13ConversionTableSo"/>: an SS13 asset and the SS3D tile asset that replaces it.
    /// </summary>
    [Serializable]
    public sealed class Ss13ConversionRow
    {
        [Tooltip("The original SS13 asset, in words (\"Red carpet\"). Unity names the list entry after it.")]
        public string original = string.Empty;

        [Tooltip("SS13 type path. Matches this path and its subtypes, whole segments only; the longest path wins.")]
        public string path = string.Empty;

        [Tooltip("Optional: match only when the map sets icon_state to this (Paradise's freezer floor is a plasteel " +
                 "floor with icon_state \"freezerfloor\"). At equal path length, a row with an icon state wins.")]
        public string iconState = string.Empty;

        [Tooltip("The conversion step that brings this in.")]
        public ConversionPhase phase = ConversionPhase.Turf;

        [Tooltip("How the importer places it: Floor, Wall, Window and Door share the cell's turf (wall wins, then " +
                 "window, door, floor); Lattice replaces the plenum; Furniture and Table share the furniture base; " +
                 "Overlay goes on its asset's own layer.")]
        public MapImportKind kind = MapImportKind.Floor;

        [Tooltip("The SS3D tile asset placed for it. Empty places nothing.")]
        public TileObjectSo target;

        [Tooltip("A second asset placed with it on the furniture base, such as the grille under a grilled window.")]
        public TileObjectSo extra;

        [Tooltip("Converted: the real counterpart. Placeholder: temporary until the right asset exists.")]
        public ConversionStatus status = ConversionStatus.Converted;

        [TextArea]
        public string note = string.Empty;
    }
}
