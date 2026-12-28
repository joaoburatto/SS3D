using System;
using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// Which of a map's cells are shuttles, from the rooms marked as such: the room, and the hull it stands in. The hull is
    /// every shuttle part joined to it (<see cref="ShuttleHullRules"/>) and, round a room built of the station's own parts,
    /// the walls and doors that close it off from space. A wall shared with the station stays there; a door the shuttle
    /// should take along has to be painted into its room.
    /// </summary>
    internal static class ShuttleHullCells
    {
        /// <summary>Each shuttle's cells. Marked rooms that touch are one shuttle.</summary>
        /// <param name="isShuttle">Whether the room of this id is marked.</param>
        public static List<HashSet<Vector2Int>> Find(TileMap map, Func<ushort, bool> isShuttle)
        {
            List<HashSet<Vector2Int>> found = new();
            HashSet<Vector2Int> taken = new();
            foreach (Vector2Int cell in CellsOf(map))
            {
                if (taken.Contains(cell) || !IsAboard(map, cell, isShuttle))
                {
                    continue;
                }

                HashSet<Vector2Int> hull = Grow(map, cell, isShuttle);
                taken.UnionWith(hull);
                found.Add(hull);
            }

            return found;
        }

        /// <summary>Every cell of the map's chunks, built on or not.</summary>
        public static IEnumerable<Vector2Int> CellsOf(TileMap map)
        {
            foreach (TileChunk chunk in map.GetAllChunks())
            {
                for (int i = 0; i < TileConstants.ChunkSize * TileConstants.ChunkSize; i++)
                {
                    yield return TileCoord.At(chunk.GetWorldPosition(i % TileConstants.ChunkSize, i / TileConstants.ChunkSize), map.MapId).Grid;
                }
            }
        }

        private static HashSet<Vector2Int> Grow(TileMap map, Vector2Int start, Func<ushort, bool> isShuttle)
        {
            HashSet<Vector2Int> hull = new() { start };
            Queue<Vector2Int> open = new();
            open.Enqueue(start);
            while (open.Count > 0)
            {
                Vector2Int cell = open.Dequeue();
                bool inside = IsAboard(map, cell, isShuttle);
                for (int i = 0; i < 9; i++)
                {
                    Vector2Int step = new((i % 3) - 1, (i / 3) - 1);
                    Vector2Int next = cell + step;
                    if (!hull.Contains(next) && Belongs(map, next, inside, step.x == 0 || step.y == 0, isShuttle))
                    {
                        hull.Add(next);
                        open.Enqueue(next);
                    }
                }
            }

            return hull;
        }

        /// <param name="besideRoom">The cell it is next to is in the shuttle's room, not in its hull.</param>
        /// <param name="sideBySide">The two share a side, not only a corner.</param>
        private static bool Belongs(TileMap map, Vector2Int cell, bool besideRoom, bool sideBySide, Func<ushort, bool> isShuttle)
        {
            if (RoomAt(map, cell) != 0)
            {
                return IsAboard(map, cell, isShuttle);
            }

            return (sideBySide && IsShuttlePart(map, cell)) || (besideRoom && IsSolid(map, cell) && !TouchesStation(map, cell, isShuttle));
        }

        private static bool IsAboard(TileMap map, Vector2Int cell, Func<ushort, bool> isShuttle)
        {
            ushort room = RoomAt(map, cell);
            return room != 0 && isShuttle(room) && TryGetTiles(map, cell, out ITileLocation[] tiles) && Array.Exists(tiles, tile => tile != null && !tile.IsFullyEmpty());
        }

        /// <summary>It stands on the shuttle's own base or is hull; over open space any part of a shuttle will do (an engine).</summary>
        private static bool IsShuttlePart(TileMap map, Vector2Int cell)
        {
            if (!TryGetTiles(map, cell, out ITileLocation[] tiles))
            {
                return false;
            }

            string below = NameOn(tiles, TileLayer.Plenum);
            if (below != null)
            {
                return below == ShuttleHullRules.Base || ShuttleHullRules.IsPart(NameOn(tiles, TileLayer.Turf));
            }

            foreach (ITileLocation tile in tiles)
            {
                if (tile != null && tile.GetAllPlacedObject().Exists(placed => placed != null && ShuttleHullRules.IsPart(placed.NameString)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether a wall or door has the station on another side: floor that is not aboard.</summary>
        private static bool TouchesStation(TileMap map, Vector2Int cell, Func<ushort, bool> isShuttle)
        {
            foreach (Vector2Int step in new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left })
            {
                Vector2Int next = cell + step;
                if (HasFloor(map, next) && !IsSolid(map, next) && !IsAboard(map, next, isShuttle))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasFloor(TileMap map, Vector2Int cell) => TileMapRegistry.HasFloor(map, new Vector3(cell.x, 0f, cell.y));

        private static bool IsSolid(TileMap map, Vector2Int cell) =>
            TryGetTiles(map, cell, out ITileLocation[] tiles) && tiles[(int)TileLayer.Turf] is { } turf
            && turf.TryGetPlacedObject(out PlacedTileObject placed) && placed != null && BuildChecker.IsSolidTurf(placed.tileObjectSO);

        private static string NameOn(ITileLocation[] tiles, TileLayer layer) =>
            tiles[(int)layer] is { } tile && tile.TryGetPlacedObject(out PlacedTileObject placed) && placed != null ? placed.NameString : null;

        private static bool TryGetTiles(TileMap map, Vector2Int cell, out ITileLocation[] tiles) =>
            map.TryGetTileLocations(new Vector3(cell.x, 0f, cell.y), out tiles);

        private static ushort RoomAt(TileMap map, Vector2Int cell) =>
            map.TryGetAreaId(new TileCoord(map.MapId, cell), out ushort room) ? room : (ushort)0;
    }
}
