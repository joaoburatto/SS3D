using System.Collections.Generic;
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Core.WorldReadiness;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Systems.Area;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.WorldReadiness;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// Server: floats the station's shuttles, the rooms the map editor marks as such (<see cref="AreaRecord.IsShuttle"/>).
    /// While the world is ready and nobody has the editor open, each is lifted off the map onto a grid of its own
    /// (<see cref="FloatingRoom"/>). Opening the editor sets them down again, and so does a save, so the editor and the map
    /// files only ever see the station's own tiles.
    /// </summary>
    [ProcessScoped("holds the shuttles lifted off the running map; dropped when the server stops or the map goes")]
    public sealed class ShuttleRoomSubSystem : SubSystem
    {
        private readonly List<FloatingRoom> _afloat = new();
        private PersistenceSubSystem _saves;
        private bool _lifted;

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        protected override void OnDestroyed()
        {
            WatchSaves(null);
            base.OnDestroyed();
        }

        private static bool IsAnyoneEditing() => SubSystems.TryGet(out MapEditorSubSystem editor) && editor.SetupTracker is { AnyEditing: true };

        private static bool IsWorldReady() => SubSystems.TryGet(out WorldReadinessSubSystem world) && world.IsReady(WorldReadyPhase.WorldReady);

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            if (!InstanceFinder.IsServerStarted || !SubSystems.TryGet(out AreaSubSystem areas) || !SubSystems.TryGet(out TileSubSystem tiles)
                || areas.Painting == null || tiles.CurrentMap == null)
            {
                // The shuttles went with the server.
                _afloat.Clear();
                _lifted = false;
                return;
            }

            WatchSaves(SubSystems.TryGet(out PersistenceSubSystem saves) ? saves : null);
            if (IsMapGone(areas))
            {
                _afloat.ForEach(room => room.Discard());
                _afloat.Clear();
                _lifted = false;
            }

            if (WorldSimSuspension.IsSuspended)
            {
                return;
            }

            bool afloat = IsWorldReady() && !IsAnyoneEditing();
            if (afloat && !_lifted)
            {
                Lift(tiles, areas);
            }
            else if (!afloat && _lifted)
            {
                Land(tiles, areas);
            }
        }

        /// <summary>The shuttles were lifted off a map that has been cleared or replaced since. Asked every frame, so it allocates nothing.</summary>
        private bool IsMapGone(AreaSubSystem areas)
        {
            for (int i = 0; i < _afloat.Count; i++)
            {
                if (!_afloat[i].IsOf(areas))
                {
                    return true;
                }
            }

            return false;
        }

        private void Lift(TileSubSystem tiles, AreaSubSystem areas)
        {
            _lifted = true;

            // Rooms that aren't painted follow the station's walls and APCs, and would be gone with them.
            if (!areas.HasAuthoredAreas || !HasShuttle(areas))
            {
                return;
            }

            List<HashSet<Vector2Int>> shuttles = ShuttleHullCells.Find(tiles.CurrentMap,
                room => areas.TryGetArea(new AreaId(room), out AreaRecord record) && record.IsShuttle);
            foreach (HashSet<Vector2Int> cells in shuttles)
            {
                FloatingRoom room = FloatingRoom.Lift(tiles, areas, cells);
                if (room == null)
                {
                    Log.Error(this, "No shuttle prefab to float a room of {cells} tiles on; it stays on the station", Logs.ServerOnly, cells.Count);
                    continue;
                }

                _afloat.Add(room);
            }

            Log.Information(this, "{count} shuttles float", Logs.ServerOnly, _afloat.Count);
            tiles.RequestFloorVisualsSync();
        }

        private void Land(TileSubSystem tiles, AreaSubSystem areas)
        {
            _lifted = false;
            if (_afloat.Count == 0)
            {
                return;
            }

            _afloat.ForEach(room => room.Land(tiles, areas));
            _afloat.Clear();
            tiles.RequestFloorVisualsSync();
        }

        private static bool HasShuttle(AreaSubSystem areas)
        {
            foreach (AreaRecord room in areas.GetAllAreas())
            {
                if (room.IsShuttle)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The save system comes and goes with each session's scene.</summary>
        private void WatchSaves(PersistenceSubSystem saves)
        {
            if (ReferenceEquals(saves, _saves))
            {
                return;
            }

            if (_saves != null)
            {
                _saves.OnBeforeCapture -= HandleBeforeCapture;
            }

            _saves = saves;
            if (_saves != null)
            {
                _saves.OnBeforeCapture += HandleBeforeCapture;
            }
        }

        /// <summary>The map is about to be written. The next frame lifts them off again.</summary>
        private void HandleBeforeCapture(PersistenceLayer layer)
        {
            if (layer == PersistenceLayer.StationTemplate && _lifted && SubSystems.TryGet(out AreaSubSystem areas) && SubSystems.TryGet(out TileSubSystem tiles))
            {
                Land(tiles, areas);
            }
        }
    }
}
