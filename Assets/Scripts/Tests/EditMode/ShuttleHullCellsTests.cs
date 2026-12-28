using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>What floats with a room marked as a shuttle: its hull, and nothing of the station it stands against.</summary>
    public sealed class ShuttleHullCellsTests
    {
        private const ushort Shuttle = 7;
        private const ushort Lobby = 8;

        private readonly List<GameObject> _objects = new();
        private TileMapTestUtilities.MapContext _map;

        [SetUp]
        public void SetUp()
        {
            TileMapTestUtilities.EnsureTestAssetsRegistered();
            _map = TileMapTestUtilities.CreateContext(_objects);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _objects.Where(made => made != null))
                Object.DestroyImmediate(made);
            _objects.Clear();
        }

        /// <summary>The evacuation's root has no deck either, and took this one's place (2026-12-28).</summary>
        [Test]
        public void ARoomFloats_OnTheEmptyShuttle_NotTheEvacuations()
        {
            string[] roots = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/World/Shuttles" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<NetworkObject>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(ShuttleBuilder.IsEmptyShuttle).Select(root => root.name).ToArray();
            CollectionAssert.AreEqual(new[] { "Shuttle" }, roots);
        }

        [Test]
        public void AShuttle_IsItsRoom_ItsHull_AndTheEngineOnIt_NotTheStationBesideIt()
        {
            // A 3 by 3 hull round one tile of floor, an engine hung on its west side, the station's floor along its east side.
            for (int i = 0; i < 9; i++)
            {
                Vector2Int cell = new(10 + (i % 3), 10 + (i / 3));
                Build(TileLayer.Plenum, ShuttleHullRules.Base, cell);
                if (cell != new Vector2Int(11, 11))
                    Build(TileLayer.Turf, ShuttleHullRules.Wall, cell, TileObjectGenericType.Wall);
            }

            Build(TileLayer.FurnitureBase, "ShuttleEngine", new Vector2Int(9, 11));
            for (int z = 9; z <= 13; z++)
                Build(TileLayer.Plenum, "Plenum", new Vector2Int(13, z));
            Room(Shuttle, new Vector2Int(11, 11));

            HashSet<Vector2Int> hull = Find().Single();

            Assert.AreEqual(10, hull.Count);
            Assert.IsTrue(hull.Contains(new Vector2Int(9, 11)), "the engine");
            Assert.IsTrue(hull.Contains(new Vector2Int(12, 12)), "a corner of the hull");
            Assert.IsFalse(hull.Any(cell => cell.x == 13), "the station's floor");
        }

        [Test]
        public void ARoomOfStationParts_TakesItsOwnWalls_AndLeavesTheOneItShares()
        {
            TileMapTestUtilities.BuildWalledRoom(_map, 10, 10, 2);
            for (int z = 10; z <= 13; z++)
                Build(TileLayer.Plenum, "Plenum", new Vector2Int(14, z));
            for (int i = 0; i < 4; i++)
                Room(Shuttle, new Vector2Int(11 + (i % 2), 11 + (i / 2)));

            HashSet<Vector2Int> hull = Find().Single();

            Assert.IsTrue(hull.Contains(new Vector2Int(10, 10)), "its corner");
            Assert.IsTrue(hull.Contains(new Vector2Int(10, 12)), "its wall to space");
            Assert.IsFalse(hull.Any(cell => cell.x >= 13), "the wall it shares with the station");
        }

        [Test]
        public void OtherRoomsStay_AndTwoShuttlesApart_AreTwo()
        {
            Build(TileLayer.Plenum, "Plenum", new Vector2Int(10, 10));
            Build(TileLayer.Plenum, "Plenum", new Vector2Int(11, 10));
            Build(TileLayer.Plenum, "Plenum", new Vector2Int(20, 10));
            Room(Shuttle, new Vector2Int(10, 10));
            Room(Lobby, new Vector2Int(11, 10));
            Room(Shuttle, new Vector2Int(20, 10));

            List<HashSet<Vector2Int>> hulls = Find();

            Assert.AreEqual(2, hulls.Count);
            Assert.IsTrue(hulls.All(hull => hull.Count == 1));
        }

        private List<HashSet<Vector2Int>> Find() => ShuttleHullCells.Find(_map.Map, room => room == Shuttle);

        private void Room(ushort room, Vector2Int cell) => _map.Map.TrySetAreaId(new TileCoord(_map.Map.MapId, cell), room);

        private void Build(TileLayer layer, string name, Vector2Int cell, TileObjectGenericType kind = TileObjectGenericType.Floor)
        {
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(layer, name);
            so.genericType = kind;
            Assert.IsTrue(_map.Map.PlaceTileObject(so, new Vector3(cell.x, 0f, cell.y), Direction.North, true, false, true, out _));
        }
    }
}
