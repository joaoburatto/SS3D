using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Area;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// Server: a piece of the station lifted off its map onto a <see cref="ShuttleGrid"/> over the same spot, so it can sway,
    /// and what it takes to set it down again. Clients are told of a part's parent only as it spawns, so its parts are taken
    /// away and built again, with their setup, as when the map editor moves a region. Its painted rooms go with it. Items and
    /// people stay as they are and stand on what is under them. Floor paint and decals are only drawn on the station: they
    /// are kept here until it lands.
    /// </summary>
    internal sealed class FloatingRoom
    {
        private static readonly Direction[] Sides = { Direction.North, Direction.East, Direction.South, Direction.West };

        private readonly ShuttleGrid _grid;
        private readonly Vector2Int _middle;
        private readonly Dictionary<Vector2Int, ushort> _rooms;
        private readonly Dictionary<Vector2Int, CellState> _decor = new();
        private readonly List<AreaRecord> _records = new();

        private FloatingRoom(ShuttleGrid grid, Vector2Int middle, Dictionary<Vector2Int, ushort> rooms)
        {
            _grid = grid;
            _middle = middle;
            _rooms = rooms;
        }

        /// <summary>Lifts <paramref name="cells"/> off the station; null, with the station as it was, when no shuttle could be made.</summary>
        public static FloatingRoom Lift(TileSubSystem tiles, AreaSubSystem areas, HashSet<Vector2Int> cells)
        {
            Vector2Int low = cells.Aggregate(Vector2Int.Min);
            Vector2Int middle = low + ((cells.Aggregate(Vector2Int.Max) - low) / 2);
            if (!ShuttleBuilder.TrySpawn(CellContents.WorldOf(middle), out ShuttleGrid grid, out TileMap hull))
            {
                return null;
            }

            MapEditorCommandContext station = ContextOf(tiles.CurrentMap, tiles);
            GridTurn aboard = GridTurn.By(-middle);
            List<LandingTile> parts = CellContents.OccupantsOf(station, cells).ConvertAll(placed => LandingTile.Of(placed).Turned(aboard));

            FloatingRoom room = new(grid, middle, areas.Painting.TakeRooms(cells));
            foreach (ushort id in room._rooms.Values.Distinct())
            {
                if (areas.TryGetArea(new AreaId(id), out AreaRecord record))
                {
                    room._records.Add(record);
                }
            }

            // Paint and decals need a floor under them, so they come off before the floor does.
            CellContents.ResetDecor(station, cells, room._decor);
            CellContents.ClearOccupants(station, cells);

            // Before its APCs are there: one on a hull that isn't painted would start a room of its own.
            areas.Painting.PaintedHulls.Add(hull.MapId);
            ShuttleBuilder.Place(hull, parts);
            areas.Painting.PutRooms(hull, room._rooms, -middle);
            JoinToStation(tiles, hull, cells, middle);
            return room;
        }

        /// <summary>Whether the map it was lifted from is still the one in play: a map cleared or loaded has other rooms.</summary>
        public bool IsOf(AreaSubSystem areas)
        {
            for (int i = 0; i < _records.Count; i++)
            {
                if (!areas.TryGetArea(_records[i].Id, out AreaRecord now) || !ReferenceEquals(now, _records[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Takes it away for good.</summary>
        public void Discard()
        {
            if (_grid != null)
            {
                _grid.ServerDespawn();
            }
        }

        /// <summary>Sets it down where it was lifted off, as it is now, over whatever was built there meanwhile.</summary>
        public void Land(TileSubSystem tiles, AreaSubSystem areas)
        {
            // Someone took the shuttle out of the game: there is nothing to set down.
            if (_grid == null || !tiles.TryGetMap(_grid.Id, out TileMap hull))
            {
                return;
            }

            GridTurn home = GridTurn.By(_middle);
            List<LandingTile> parts = CellContents.OccupantsOf(ContextOf(hull, tiles), ShuttleHullCells.CellsOf(hull))
                .ConvertAll(placed => LandingTile.Of(placed).Turned(home));
            List<(Item Item, Vector3 At, Quaternion Turned)> items = ItemsAboard(home);

            // An item built aboard is on the hull's list, and would go with the hull.
            foreach (PlacedItemObject item in hull.PlacedItems.ToArray())
            {
                hull.RemovePlacedItemFromTracking(item);
            }

            _grid.ServerDespawn();

            MapEditorCommandContext station = ContextOf(tiles.CurrentMap, tiles);
            CellContents.ClearOccupants(station, parts.SelectMany(part => part.Tile.GetGridOffsetList(part.Direction).Select(offset => part.Cell + offset)).ToHashSet());
            ShuttleBuilder.Place(tiles.CurrentMap, parts);
            areas.Painting.PutRooms(tiles.CurrentMap, _rooms, Vector2Int.zero);
            foreach (KeyValuePair<Vector2Int, CellState> decor in _decor)
            {
                if (!decor.Value.IsEmpty)
                {
                    CellContents.SetDecor(station, decor.Key, decor.Value);
                }
            }

            // It had swayed off its spot a little, and its items with it.
            foreach ((Item item, Vector3 at, Quaternion turned) in items)
            {
                ItemUtility.SetWorldPose(item.transform, at, turned);
            }
        }

        /// <summary>
        /// Joins the hull to the station's floor beside it, as a dock does, so a door between them leads from one to the other
        /// and not into the open space the station now has there.
        /// </summary>
        private static void JoinToStation(TileSubSystem tiles, TileMap hull, HashSet<Vector2Int> cells, Vector2Int middle)
        {
            foreach (Vector2Int cell in cells)
            {
                foreach (Direction side in Sides)
                {
                    TileEdge ours = new(new TileCoord(hull.MapId, cell - middle), side);
                    TileEdge theirs = new(new TileEdge(new TileCoord(tiles.CurrentMap.MapId, cell), side).Beyond, TileHelper.GetOpposite(side));
                    if (!cells.Contains(theirs.Tile.Grid) && HasFloor(hull, ours) && HasFloor(tiles.CurrentMap, theirs))
                    {
                        tiles.Maps.Seams.Join(new TileSeam(ours, theirs));
                    }
                }
            }
        }

        private static bool HasFloor(TileMap map, TileEdge edge) => TileMapRegistry.HasFloor(map, CellContents.WorldOf(edge.Tile.Grid));

        private static MapEditorCommandContext ContextOf(TileMap map, TileSubSystem tiles) =>
            new(map, tiles.Loader, new ConstructionService(map, tiles.QueryService));

        /// <summary>The loose items on its deck, each with where it lies once the shuttle is back in its place.</summary>
        private List<(Item Item, Vector3 At, Quaternion Turned)> ItemsAboard(GridTurn home)
        {
            List<(Item, Vector3, Quaternion)> items = new();
            foreach (Transform child in _grid.transform)
            {
                if (child.TryGetComponent(out Item item))
                {
                    items.Add((item, home.Position(_grid.transform.InverseTransformPoint(child.position)), Quaternion.Inverse(_grid.transform.rotation) * child.rotation));
                }
            }

            return items;
        }
    }
}
