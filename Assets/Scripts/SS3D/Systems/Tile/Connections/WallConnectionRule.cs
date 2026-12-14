using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// Walls connect to other walls and to doors on their left or right, with an edge-case guard
    /// when walls surround a door. The shuttle's hull and the station's walls stay apart (<see cref="ShuttleHullRules"/>).
    /// </summary>
    public sealed class WallConnectionRule : IConnectionRule
    {
        private readonly TileMap _map;

        public WallConnectionRule(TileMap map)
        {
            _map = map;
        }

        /// <summary>
        /// The rule for this map: the one a wall kept, or a new one once the map has changed. Every look at a wall's tile
        /// asks for it, so it isn't built each time.
        /// </summary>
        public static WallConnectionRule For(TileMap map, ref WallConnectionRule kept)
        {
            if (kept == null || !ReferenceEquals(kept._map, map))
            {
                kept = new WallConnectionRule(map);
            }

            return kept;
        }

        public bool IsConnected(PlacedTileObject self, PlacedTileObject neighbour)
        {
            if (neighbour == null || !neighbour.HasAdjacencyConnector || ShuttleHullRules.KeepsApart(self, neighbour))
                return false;

            bool isConnected = neighbour.GenericType == TileObjectGenericType.Wall
                || neighbour.GenericType == TileObjectGenericType.Door;

            if (neighbour.TryGetComponent(out DoorAdjacencyConnector _))
                isConnected &= IsOnLeftOrRightOf(self, neighbour);

            // The door search reads all 8 neighbours, and this runs once per neighbour: check the cheap part first.
            // A dual-grid wall is no WallAdjacencyConnector, so on a dual-grid map the search never runs (it made
            // each wall's occupancy query 64 lookups, ~47 µs against a floor's 2.6).
            if (neighbour.TryGetComponent(out WallAdjacencyConnector _)
                && TryGetOnLeftOrRightDoor(self, out PlacedTileObject door)
                && (neighbour.IsInFront(door) || neighbour.IsBehind(door)))
            {
                isConnected = false;
            }

            return isConnected;
        }

        private static bool IsOnLeftOrRightOf(PlacedTileObject self, PlacedTileObject door)
        {
            return self.IsOnLeft(door) || self.IsOnRight(door);
        }

        private bool TryGetOnLeftOrRightDoor(PlacedTileObject self, out PlacedTileObject door)
        {
            door = null;
            if (_map == null || self == null)
                return false;

            Vector3 position = TileFootprint.Position(_map, self);
            for (Direction direction = Direction.North; direction <= Direction.NorthWest; direction++)
            {
                PlacedTileObject neighbour = TileNeighbours.Of(_map, self.Layer, position, direction);
                if (neighbour == null || !neighbour.TryGetComponent(out DoorAdjacencyConnector _))
                    continue;

                if (self.IsOnLeft(neighbour) || self.IsOnRight(neighbour))
                {
                    door = neighbour;
                    return true;
                }
            }

            return false;
        }
    }
}
