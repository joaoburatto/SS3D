using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// Builds a saved <see cref="TileGroup"/> on the map, turned by quarter turns, over what is there
    /// (<see cref="CellLanding"/>, which joins a wall it lands on). Its empty cells clear their tiles too, unless
    /// <see cref="MapEditorCommandDto.KeepUnderEmpty"/>. It brings its rooms (<see cref="TileGroup.rooms"/>). One undo takes it off and puts back what it replaced.
    /// </summary>
    public sealed class PlaceTileGroupCommand : IMapEditorCommand, IReportsChange, IMayBeRefused, IToastsResult
    {
        private readonly string _name;
        private readonly TileGroup _group;
        private readonly Vector3 _at;
        private readonly int _quarters;
        private readonly bool _keepUnderEmpty;
        private readonly CellLanding _landing = new();
        private int _missing;

        /// <summary>The rooms it brought, kept through an undo: a redo puts the same ones back, as later steps hold on to them.</summary>
        private IRoomMembershipChange _rooms;

        /// <param name="group">What to build; null when the group is gone, which the builder hears.</param>
        /// <param name="at">Where the group's pivot cell (<see cref="TileGroup.PivotOf"/>) goes.</param>
        public PlaceTileGroupCommand(string name, TileGroup group, Vector3 at, int quarters, bool keepUnderEmpty)
        {
            _name = name;
            _group = group;
            _at = at;
            _quarters = quarters;
            _keepUnderEmpty = keepUnderEmpty;
        }

        public bool Changed { get; private set; }

        private bool IsShuttle => _group.use == TileGroupUse.Shuttle;

        public string Refusal { get; private set; }

        string IToastsResult.Toast => Refusal ?? _missing switch
        {
            0 => null,
            1 => "Built without 1 object this map can't take.",
            _ => $"Built without {_missing} objects this map can't take.",
        };

        public MapEditorCommandDto ToDto() => new()
        {
            Kind = MapEditorCommandKind.PlaceTileGroup,
            AssetName = _name,
            Position = _at,
            PreviousPosition = _at,
            Direction = GridTurn.DirectionOf(_quarters),
            KeepUnderEmpty = _keepUnderEmpty,
        };

        public void Apply(MapEditorCommandContext ctx)
        {
            Changed = false;
            Refusal = null;
            _missing = 0;
            if (ctx.Map == null || ctx.Construction == null)
                return;

            if (_group == null)
            {
                Refusal = "That template is gone.";
                return;
            }

            LandingPlan plan = new();
            GridTurn turn = TileGroup.TurnAt(_group.size, CellContents.CellOf(_at), _quarters);
            foreach (TileGroupCell cell in _group.cells)
            {
                if (cell.kind == TileGroupCellKind.Empty && _keepUnderEmpty)
                    continue;

                Vector2Int landing = turn.Cell(cell.cell);
                if (!RpcInput.IsInStation(CellContents.WorldOf(landing)))
                {
                    Refusal = "That is too far out to build.";
                    return;
                }

                plan.Destination.Add(landing);
                CellState decor = new(cell.decal, turn.Paint(cell.paint));
                if (!decor.IsEmpty)
                    plan.Decor[landing] = decor;
            }

            _missing = AddTiles(ctx, plan, turn) + AddItems(ctx, plan, turn);
            foreach (SpawnPointRecord record in _group.spawnPoints)
                plan.SpawnPoints.Add(CellMarkers.Turned(record, turn));
            foreach (GasMarkerRecord record in _group.gasMarkers.RecordsFor(GasMarkerPersistenceContributor.CurrentGasIds(), out _))
                plan.GasMarkers.Add(CellMarkers.Turned(record, turn));

            if (CellLanding.BodyInTheWay(ctx, plan))
            {
                Refusal = BuildFailMessages.Format(BuildFailReason.BodyInTheWay);
                return;
            }

            _landing.Run(ctx, plan);
            _landing.Notify(ctx);
            if (_rooms != null)
                _rooms.Redo();
            else if (ctx.Rooms != null && (IsShuttle || _group.rooms.Length > 0))
                _rooms = BringRooms(ctx.Rooms, turn);

            Changed = _landing.Changed || _rooms != null;
        }

        public void Revert(MapEditorCommandContext ctx)
        {
            if (!Changed || ctx.Map == null || ctx.Construction == null)
                return;

            _rooms?.Undo();
            _landing.Revert(ctx);
            _landing.Notify(ctx);
        }

        /// <summary>
        /// The group's rooms, on the cells they cover. A shuttle's floor in none of them (one saved where no room was painted
        /// has none at all) goes in one more, named after the shuttle, so everything aboard runs; all of them float. Any other
        /// group leaves such floor in the room it lands in, and a wall in none.
        /// </summary>
        private IRoomMembershipChange BringRooms(IMapEditorRooms rooms, GridTurn turn)
        {
            List<TileGroupRoom> brought = new(_group.rooms);
            ushort rest = (ushort)(brought.Count + 1);
            Dictionary<Vector2Int, ushort> cells = new();
            foreach (TileGroupCell cell in _group.cells)
            {
                // What it leaves standing under its empty cells keeps its room too.
                if (cell.kind == TileGroupCellKind.Empty && _keepUnderEmpty)
                    continue;

                bool walkable = cell.kind is not (TileGroupCellKind.Empty or TileGroupCellKind.Wall or TileGroupCellKind.Window);
                if (cell.room > 0 && cell.room < rest)
                    cells[turn.Cell(cell.cell)] = cell.room;
                else if (!walkable)
                    cells[turn.Cell(cell.cell)] = 0;
                else if (IsShuttle)
                    cells[turn.Cell(cell.cell)] = rest;
            }

            if (cells.ContainsValue(rest))
                brought.Add(new TileGroupRoom { name = _group.name });
            for (int i = 0; IsShuttle && i < brought.Count; i++)
            {
                TileGroupRoom room = brought[i];
                room.isShuttle = true;
                brought[i] = room;
            }

            return rooms.Bring(brought, cells);
        }

        /// <summary>Adds the group's tile objects; the count of those the game no longer has, or this map's wall set refuses.</summary>
        private int AddTiles(MapEditorCommandContext ctx, LandingPlan plan, GridTurn turn)
        {
            int missing = 0;
            bool dualGrid = ctx.Map.Tags.Has(ExperimentalWallRules.MapTag);
            foreach (SavedPlacedTileObject saved in _group.tiles)
            {
                TileObjectSo tile = Resolve(ctx, saved.id, saved.tileObjectSOName) as TileObjectSo;

                // A group is saved apart from any map, so it may come from one built with the other wall set.
                if (tile != null && !ExperimentalWallRules.AllowedOn(tile.NameString, dualGrid))
                {
                    string counterpart = dualGrid
                        ? ExperimentalWallRules.ForMap(tile.NameString, true)
                        : ExperimentalWallRules.ClassicFor(tile.NameString);
                    tile = ExperimentalWallRules.AllowedOn(counterpart, dualGrid) ? ctx.ResolveAsset(counterpart) as TileObjectSo : null;
                }

                if (tile == null)
                    missing++;
                else
                    plan.Tiles.Add(new LandingTile(tile, saved.origin, saved.dir, saved.setup, saved.yaw).Turned(turn));
            }

            return missing;
        }

        private int AddItems(MapEditorCommandContext ctx, LandingPlan plan, GridTurn turn)
        {
            int missing = 0;
            foreach (SavedPlacedItemObject saved in _group.items)
            {
                if (Resolve(ctx, saved.id, saved.itemName) is ItemObjectSo item)
                    plan.Items.Add(new ItemRecord(item, saved.worldPosition, saved.rotation, saved.setup).Turned(turn));
                else
                    missing++;
            }

            return missing;
        }

        private static GenericObjectSo Resolve(MapEditorCommandContext ctx, string id, string name) =>
            SavedAssetLookup.Resolve(id, name, key => ctx.Loader != null ? ctx.Loader.GetAssetById(key) : null, ctx.ResolveAsset);
    }
}
