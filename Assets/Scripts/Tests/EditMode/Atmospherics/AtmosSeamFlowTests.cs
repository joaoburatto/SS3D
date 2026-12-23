using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    /// <summary>Air through a dock while the gas step runs as jobs (<see cref="SS3D.Systems.Atmospherics.Jobs.AtmosSeamFlow"/>).</summary>
    public class AtmosSeamFlowTests
    {
        private const int ShuttleId = 4;
        private const int Small = 6;
        private const int Big = 30;

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
                Object.DestroyImmediate(go);
            _objects.Clear();
        }

        // Guards: a dock joined at a quarter turn passes gas and heat both ways of the threaded limit, loses none, and a head start
        // changes nothing · Not cheaper because: only the real grid puts the dock between the step's substeps
        [Test]
        public void ADock_PassesGasAndLosesNone([Values(Small, Big)] int size)
        {
            var stationDoor = new TileCoord(TileMapRegistry.StationId, size, 2);
            var shuttleDoor = new TileCoord(ShuttleId, 2, size);
            using AtmosSimulation early = Docked(size, stationDoor, shuttleDoor);
            using AtmosSimulation whole = Docked(size, stationDoor, shuttleDoor);
            float moles = whole.GetTotalMoles();
            float before = Nitrogen(whole, size);
            for (int tick = 0; tick < 60; tick++)
            {
                early.BeginTick(AtmosConstants.TickInterval);
                early.Tick(AtmosConstants.TickInterval);
                whole.Tick(AtmosConstants.TickInterval);
            }

            Assert.That(early.MolesRead.ToArray(), Is.EqualTo(whole.MolesRead.ToArray()));
            Assert.That(whole.GetTotalMoles(), Is.EqualTo(moles).Within(0.01f).Percent);
            Assert.That(before, Is.Zero, "the shuttle starts without nitrogen");
            Assert.That(Nitrogen(whole, size), Is.GreaterThan(100f), "none came through the dock");
            Assert.That(whole.GetCellPressure(shuttleDoor), Is.EqualTo(whole.GetCellPressure(stationDoor)).Within(2f).Percent);
        }

        private static float Nitrogen(AtmosSimulation sim, int size)
        {
            float total = 0f;
            for (int x = 1; x <= size; x++)
            {
                for (int z = 1; z <= size; z++)
                {
                    Assert.IsTrue(sim.TryGetCellIndex(new TileCoord(ShuttleId, x, z), out int cell));
                    total += sim.MolesRead[(cell * AtmosConstants.MaxGasTypes) + AtmosConstants.Nitrogen.Value];
                }
            }

            return total;
        }

        // A full station room and a shuttle room without nitrogen, joined east side to north side.
        private AtmosSimulation Docked(int size, TileCoord stationDoor, TileCoord shuttleDoor)
        {
            Transform root = new GameObject("ShuttleRoot").transform;
            TileMap station = TileMap.Create("station");
            TileMap shuttle = TileMap.Create("shuttle", ShuttleId, new MapFrame(root));
            _objects.Add(root.gameObject);
            _objects.Add(station.gameObject);
            _objects.Add(shuttle.gameObject);
            var maps = new TileMapRegistry();
            var query = new TileQueryService(station, maps);
            maps.Add(station);
            maps.Add(shuttle);
            foreach (TileMap map in maps.All)
                TileMapTestUtilities.BuildWalledRoom(new TileMapTestUtilities.MapContext(map, query, new ConstructionService(map, query)), 0, 0, size);
            maps.Seams.Join(new TileSeam(new TileEdge(stationDoor, Direction.East), new TileEdge(shuttleDoor, Direction.North)));

            var sim = new AtmosSimulation(query, station.MapId, AtmosConstants.DefaultGasCount, seams: maps.Seams);
            foreach (TileMap map in maps.All)
            {
                sim.CreateChunks(map.GetChunkRefs());
                for (int x = 0; x < size + 2; x++)
                {
                    for (int z = 0; z < size + 2; z++)
                    {
                        var coord = new TileCoord(map.MapId, x, z);
                        sim.UpdateCell(coord);
                        if (map == shuttle)
                            sim.TryRemoveMoles(coord, AtmosConstants.Nitrogen, float.MaxValue, out _, out _);
                    }
                }
            }

            return sim;
        }
    }
}
