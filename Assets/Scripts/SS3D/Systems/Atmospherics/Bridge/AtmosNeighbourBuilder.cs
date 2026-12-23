using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    internal static class AtmosNeighbourBuilder
    {
        public static readonly Direction[] CardinalDirections =
        {
            Direction.North, Direction.East, Direction.South, Direction.West,
        };

        /// <summary>What stands on a tile: <see cref="ITileQueryService.TryGetOccupancy"/>, or its answers remembered.</summary>
        public delegate bool OccupancyReader(TileCoord coord, out TileOccupancy occupancy);

        /// <summary>Asks about each tile once. Only while nothing on the map changes.</summary>
        public static OccupancyReader ReadOnce(OccupancyReader read)
        {
            Dictionary<TileCoord, (bool Found, TileOccupancy Occupancy)> known = new();
            return (TileCoord coord, out TileOccupancy occupancy) =>
            {
                if (!known.TryGetValue(coord, out (bool Found, TileOccupancy Occupancy) tile))
                {
                    tile.Found = read(coord, out tile.Occupancy);
                    known.Add(coord, tile);
                }

                occupancy = tile.Occupancy;
                return tile.Found;
            };
        }

        public static bool CanFlow(TileOccupancy from, TileOccupancy to, Direction direction)
        {
            int edgeIndex = DirectionToEdgeIndex(direction);
            int oppositeEdge = (edgeIndex + 2) % 4;

            if ((from.BlockedEdges & (1 << edgeIndex)) != 0)
                return false;

            if ((to.BlockedEdges & (1 << oppositeEdge)) != 0)
                return false;

            return true;
        }

        public static TileCoord GetNeighbourCoord(TileCoord coord, Direction direction)
        {
            System.Tuple<int, int> vector = TileHelper.ToCardinalVector(direction);
            return new TileCoord(coord.MapId, coord.Grid.x + vector.Item1, coord.Grid.y + vector.Item2);
        }

        public static int DirectionToEdgeIndex(Direction direction)
        {
            return direction switch
            {
                Direction.North => 0,
                Direction.East => 1,
                Direction.South => 2,
                Direction.West => 3,
                _ => -1,
            };
        }

        /// <summary>
        /// The two cells of every seam that air passes. A shut door's cell keeps its gas, so its state doesn't tell: its edges
        /// do, as between two tiles of one map.
        /// </summary>
        public static void FindOpenSeams(TileSeams seams, IReadOnlyDictionary<TileCoord, int> indices, ITileQueryService query,
            NativeList<int2> open)
        {
            open.Clear();
            for (int i = 0; seams != null && i < seams.All.Count; i++)
            {
                TileSeam seam = seams.All[i];
                if (indices.TryGetValue(seam.A.Tile, out int a) && indices.TryGetValue(seam.B.Tile, out int b)
                    && !IsShut(seam.A, query) && !IsShut(seam.B, query))
                {
                    open.Add(new int2(a, b));
                }
            }
        }

        private static bool IsShut(TileEdge edge, ITileQueryService query) =>
            query.TryGetOccupancy(edge.Tile, out TileOccupancy occupancy)
            && (occupancy.BlockedEdges & (1 << DirectionToEdgeIndex(edge.Outward))) != 0;

        public static void RebuildNeighbours(
            int cellIndex,
            TileCoord coord,
            IReadOnlyDictionary<TileCoord, int> coordToIndex,
            OccupancyReader occupancyOf,
            TileSeams seams,
            NativeArray<AtmosNeighbours> neighbours)
        {
            if (!occupancyOf(coord, out TileOccupancy selfOccupancy))
                return;

            AtmosNeighbours links = default;

            for (int directionIndex = 0; directionIndex < CardinalDirections.Length; directionIndex++)
            {
                Direction direction = CardinalDirections[directionIndex];
                TileCoord neighbourCoord = GetNeighbourCoord(coord, direction);

                if ((seams != null && seams.Cuts(coord, direction)) ||
                    !coordToIndex.TryGetValue(neighbourCoord, out int neighbourIndex) ||
                    !occupancyOf(neighbourCoord, out TileOccupancy neighbourOccupancy) ||
                    !CanFlow(selfOccupancy, neighbourOccupancy, direction))
                {
                    bool ownEdge = (selfOccupancy.BlockedEdges & (1 << DirectionToEdgeIndex(direction))) != 0;
                    links.Set(directionIndex, ownEdge ? AtmosNeighbours.SealedByCell : AtmosNeighbours.Unlinked);
                    continue;
                }

                links.Set(directionIndex, neighbourIndex);
            }

            neighbours[cellIndex] = links;
        }
    }
}
