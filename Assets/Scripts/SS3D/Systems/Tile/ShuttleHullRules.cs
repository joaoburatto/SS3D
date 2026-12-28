using System;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The shuttle hull's walls and windows join each other and doors, never a station wall, window or girder (owner,
    /// 2026-12-24: "the Shuttle walls don't connect to normal walls in SS13"), so a docked shuttle stays a shape of its own.
    /// Read by the wall and grille rules and the map editor's ghosts. By asset name, like <see cref="GlassPanelRules"/>.
    /// The hull and the shuttle's floors need no plenum: they bring a base of their own (<see cref="Base"/>, owner 2026-12-26).
    /// </summary>
    public static class ShuttleHullRules
    {
        public const string Wall = "DualGridShuttleWall";

        /// <summary>
        /// What a shuttle stands on instead of the station's plenum. On <see cref="TileLayer.Plenum"/> and with "Plenum" in its
        /// name, so air, rooms, wires and floors take it for one; only its look
        /// differs: a shell down its open sides (<c>ShuttleBottom.fbx</c>, <c>Tools/export_shuttle_bottom.py</c>).
        /// </summary>
        public const string Base = "ShuttlePlenum";

        /// <summary>Whether <paramref name="assetName"/> is a hull wall or window, or the window's set in the map editor.</summary>
        public static bool IsHull(string assetName) =>
            string.Equals(assetName, Wall, StringComparison.Ordinal)
            || string.Equals(assetName, GlassPanelRules.ShuttleWindow, StringComparison.Ordinal)
            || string.Equals(assetName, GlassPanelRules.ShuttleSet, StringComparison.Ordinal);

        /// <summary>Whether <paramref name="assetName"/> is made for a shuttle: its hull, floors, airlock, engines, seats or console.</summary>
        public static bool IsPart(string assetName) =>
            assetName != null && (IsHull(assetName)
                || assetName.StartsWith("TileShuttle", StringComparison.Ordinal)
                || assetName.StartsWith("Shuttle", StringComparison.Ordinal));

        /// <summary>Whether <paramref name="tile"/> always stands on <see cref="Base"/>: a hull wall or window, a shuttle floor or its airlock.</summary>
        public static bool BringsBase(TileObjectSo tile) => tile.layer == TileLayer.Turf && IsPart(tile.NameString);

        /// <summary>Whether two walls stay apart: one is hull and the other isn't. Anything but two walls doesn't.</summary>
        public static bool KeepsApart(PlacedTileObject a, PlacedTileObject b) =>
            a != null && b != null && a.GenericType == TileObjectGenericType.Wall && b.GenericType == TileObjectGenericType.Wall
            && IsHull(a) != IsHull(b);

        /// <summary>Whether <paramref name="placed"/> is a hull wall or window. Asked at every look at a wall, so it reads no name.</summary>
        public static bool IsHull(PlacedTileObject placed) => placed.tileObjectSO != null && placed.tileObjectSO.IsHull;
    }
}
