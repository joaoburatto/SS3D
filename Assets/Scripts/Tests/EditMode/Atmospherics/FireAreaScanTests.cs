using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    // FireAreaScan finds the burning areas in one pass for every fire alarm; it must agree with the per-tile check each
    // alarm used to run over its own area's tiles.
    public class FireAreaScanTests
    {
        private const int Size = 6;
        private static readonly AreaId Left = new(1);
        private static readonly AreaId Right = new(2);

        private readonly List<GameObject> _instantiated = new();
        private long _tick;

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void BurningTile_MarksItsOwnArea_AsThePerTileCheckDoes()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, Size, out int mapId);
            PaintHalves(context, mapId);

            AtmosTestFixtures.IgnitePlasmaFire(simulation, new TileCoord(mapId, 2, 3), plasmaMoles: 10f, oxygenMoles: 40f);
            simulation.Tick(AtmosConstants.TickInterval);

            AssertMatchesPerTileCheck(simulation, context, mapId);
            Assert.That(IsBurning(simulation, context, Left), Is.True, "The fire's own area");
        }

        [Test]
        public void SettledHotRoom_StillCounts_UntilItCools()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, Size, out int mapId);
            PaintHalves(context, mapId);

            SetRoomTemperature(simulation, mapId, AirAlarmConstants.HighTemperatureKelvin + 60f);
            for (int i = 0; i < 300 && simulation.ActiveCells.Length > 0; i++)
                simulation.Tick(AtmosConstants.TickInterval);

            Assert.That(simulation.ActiveCells.Length, Is.Zero, "The hot room has settled and gone to sleep");
            AssertMatchesPerTileCheck(simulation, context, mapId);
            Assert.That(IsBurning(simulation, context, Left) && IsBurning(simulation, context, Right), Is.True, "A settled hot room is as hot as a fire");

            SetRoomTemperature(simulation, mapId, 293.15f);
            simulation.Tick(AtmosConstants.TickInterval);
            _tick++;

            AssertMatchesPerTileCheck(simulation, context, mapId);
            Assert.That(IsBurning(simulation, context, Left) || IsBurning(simulation, context, Right), Is.False, "Cooled again");
        }

        private bool IsBurning(AtmosSimulation simulation, TileMapTestUtilities.MapContext context, AreaId area) =>
            FireAreaScan.IsBurning(simulation, context.Query, _tick, area);

        // The check each alarm ran before, over the tiles painted with its area.
        private void AssertMatchesPerTileCheck(AtmosSimulation simulation, TileMapTestUtilities.MapContext context, int mapId)
        {
            foreach (AreaId area in new[] { Left, Right })
            {
                bool expected = false;
                for (int x = 0; x < Size + 2; x++)
                {
                    for (int z = 0; z < Size + 2; z++)
                    {
                        TileCoord coord = new(mapId, x, z);
                        if (context.Query.TryGetAreaId(coord, out AreaId tileArea) && tileArea == area
                            && simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info) && AirHazard.HasRoomAir(info.Occupancy)
                            && FireAlarmController.IsFire(info.BurnIntensity, info.Pressure > 1f ? info.Temperature : 0f))
                        {
                            expected = true;
                        }
                    }
                }

                Assert.That(IsBurning(simulation, context, area), Is.EqualTo(expected), $"Area {area.Value}");
            }
        }

        private static void PaintHalves(TileMapTestUtilities.MapContext context, int mapId)
        {
            for (int x = 1; x <= Size; x++)
            {
                for (int z = 1; z <= Size; z++)
                    context.Map.TrySetAreaId(new TileCoord(mapId, x, z), x <= Size / 2 ? Left.Value : Right.Value);
            }
        }

        private static void SetRoomTemperature(AtmosSimulation simulation, int mapId, float kelvin)
        {
            for (int x = 1; x <= Size; x++)
            {
                for (int z = 1; z <= Size; z++)
                    simulation.SetTemperature(new TileCoord(mapId, x, z), kelvin);
            }
        }
    }
}
