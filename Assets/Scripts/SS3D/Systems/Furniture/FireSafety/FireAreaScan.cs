using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;
using Unity.Collections;
using Unity.Jobs;

namespace SS3D.Systems.Furniture.FireSafety
{
    /// <summary>
    /// Server: which areas are on fire this atmos tick, found once for every <see cref="FireAlarmController"/>. Only a
    /// burning cell or one hotter than the alarm's limit can be on fire, so one pass over the cells' own values finds the
    /// few tiles worth a full look, settled hot rooms included (<see cref="HotCellsJob"/>). Each of BoxStation's 200 alarms
    /// used to read every tile of its area instead: 95,000 lookups a check and 29 ms an atmos tick (2026-12-15).
    /// </summary>
    public static class FireAreaScan
    {
        [RoundScoped]
        private static readonly HashSet<AreaId> Burning = new();

        [RoundScoped]
        private static AtmosSimulation ScannedSimulation;

        [RoundScoped]
        private static long ScannedTick = -1;

        /// <summary>Whether <paramref name="area"/> has a tile on fire; the station is scanned once per <paramref name="tick"/>.</summary>
        public static bool IsBurning(AtmosSimulation simulation, ITileQueryService tiles, long tick, AreaId area)
        {
            if (simulation != ScannedSimulation || tick != ScannedTick)
            {
                Scan(simulation, tiles);
                ScannedSimulation = simulation;
                ScannedTick = tick;
            }

            return Burning.Contains(area);
        }

        /// <summary>The last scan, so what it holds is no leak: dropped here, or it keeps a round's air alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Burning.Clear();
            ScannedSimulation = null;
            ScannedTick = -1;
            return 0;
        }

        /// <summary>A tile with room air that burns, or is as hot as a fire.</summary>
        public static bool IsOnFire(AtmosCellDebugInfo info) =>
            AirHazard.HasRoomAir(info.Occupancy) && FireAlarmController.IsFire(info.BurnIntensity, info.Pressure > 1f ? info.Temperature : 0f);

        private static void Scan(AtmosSimulation simulation, ITileQueryService tiles)
        {
            Burning.Clear();
            NativeArray<AtmosCellMeta>.ReadOnly meta = simulation.CellMeta;
            NativeArray<float>.ReadOnly burn = simulation.BurnIntensity;
            if (!meta.IsCreated || !burn.IsCreated)
                return;

            // A cell neither burning nor past the alarm's temperature can't pass IsFire, whatever its tile holds.
            NativeList<int> hot = new(64, Allocator.TempJob);
            try
            {
                new HotCellsJob
                {
                    CellMeta = meta,
                    BurnIntensity = burn,
                    MinTemperature = AirAlarmConstants.HighTemperatureKelvin,
                    CellCount = Math.Min(simulation.CellCount, Math.Min(meta.Length, burn.Length)),
                    Hot = hot,
                }.Run();

                for (int i = 0; i < hot.Length; i++)
                {
                    TileCoord coord = AtmosCellLayout.CoordOf(simulation, hot[i]);
                    if (simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info) && IsOnFire(info)
                        && tiles.TryGetAreaId(coord, out AreaId area) && !area.IsNone)
                    {
                        Burning.Add(area);
                    }
                }
            }
            finally
            {
                hot.Dispose();
            }
        }
    }
}
