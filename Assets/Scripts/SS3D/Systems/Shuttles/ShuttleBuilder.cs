using System.Collections.Generic;
using FishNet;
using FishNet.Managing.Object;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// Server: builds shuttles, each a grid of its own, which moves, instead of tiles on the station: from a saved template
    /// (<see cref="Build"/>), or from cells lifted off the station (<see cref="FloatingRoom"/>).
    /// </summary>
    internal static class ShuttleBuilder
    {
        /// <summary>
        /// The template as a shuttle with its middle cell at <paramref name="middle"/>; null when it can't be made. Only its
        /// tile objects come along: loose items, floor paint and painted rooms don't (its rooms come from the APCs aboard).
        /// </summary>
        /// <param name="missing">How many of its objects the game no longer has.</param>
        public static ShuttleGrid Build(TileGroup template, Vector3 middle, out int missing)
        {
            missing = 0;
            if (!TrySpawn(middle, out ShuttleGrid grid, out TileMap hull))
            {
                return null;
            }

            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            GridTurn turn = TileGroup.TurnAt(template.size, Vector2Int.zero, 0);
            List<LandingTile> parts = new();
            foreach (SavedPlacedTileObject saved in template.tiles)
            {
                if (tiles.GetSavedAsset(saved.id, saved.tileObjectSOName) is TileObjectSo tile)
                {
                    parts.Add(new LandingTile(tile, saved.origin, saved.dir, saved.setup, saved.yaw).Turned(turn));
                }
                else
                {
                    missing++;
                }
            }

            Place(hull, parts);
            return grid;
        }

        /// <summary>A shuttle with nothing on it yet, its cell (0, 0) at <paramref name="middle"/>.</summary>
        public static bool TrySpawn(Vector3 middle, out ShuttleGrid grid, out TileMap hull)
        {
            grid = null;
            hull = null;
            NetworkObject prefab = EmptyShuttle();
            if (prefab == null)
            {
                return false;
            }

            NetworkObject root = Object.Instantiate(prefab, middle, Quaternion.identity);
            InstanceFinder.ServerManager.Spawn(root);
            grid = root.GetComponent<ShuttleGrid>();
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (tiles.TryGetMap(grid.Id, out hull))
            {
                // Which walls may be built on it, so its own can be repaired.
                hull.Tags.Set(tiles.CurrentMap.Tags.All);
                return true;
            }

            root.Despawn();
            grid = null;
            return false;
        }

        /// <summary>Puts parts that stood together before on <paramref name="map"/>, without the build check: it would refuse a wall whose floor is still on its way.</summary>
        public static void Place(TileMap map, List<LandingTile> parts)
        {
            // Bottom layer first: a plenum before its turf, a wall before its mounts.
            parts.Sort((a, b) => a.Tile.layer.CompareTo(b.Tile.layer));
            foreach (LandingTile part in parts)
            {
                map.PlaceTileObject(part.Tile, part.Origin, part.Direction, true, false, false, part.Setup, null, part.Yaw, out _);
            }

            Physics.SyncTransforms();
        }

        /// <summary>A root to build any shuttle under. The test platform has a deck of its own, and the evacuation's flies by itself.</summary>
        public static bool IsEmptyShuttle(NetworkObject prefab) =>
            prefab.TryGetComponent(out ShuttleGrid grid) && !grid.HasSolidDeck && !prefab.TryGetComponent(out ShuttleDrive _);

        private static NetworkObject EmptyShuttle()
        {
            PrefabObjects prefabs = InstanceFinder.NetworkManager.SpawnablePrefabs;
            for (int i = 0; i < prefabs.GetObjectCount(); i++)
            {
                NetworkObject prefab = prefabs.GetObject(true, i);
                if (prefab != null && IsEmptyShuttle(prefab))
                {
                    return prefab;
                }
            }

            return null;
        }
    }
}
