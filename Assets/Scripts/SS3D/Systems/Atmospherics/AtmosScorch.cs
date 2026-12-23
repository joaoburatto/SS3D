using System.Collections.Generic;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Server: how charred each cell is from fire, 0..1. It only grows: flame chars a cell quickly, and air left very hot
    /// after the burn keeps charring it slowly, so a long or hot fire blackens a room and a brief flash leaves soot.
    /// Cosmetic for now (owner, 2026-12-09): no floor state changes, and it lasts until the map resets or the cell
    /// goes away. /tg/ burns a floor tile outright where a hotspot fills it (<c>LINDA_fire.dm</c> <c>burn_tile</c>);
    /// SS3D builds the char with exposure instead.
    /// </summary>
    public sealed class AtmosScorch
    {
        /// <summary>
        /// Burn intensity that counts as full flame. The reaction's intensity peaks around 0.05 in a room of 2 mol plasma
        /// per cell, nowhere near its nominal 1, so char reads it against this instead.
        /// </summary>
        public const float FullFlameBurnIntensity = 0.1f;

        /// <summary>Seconds of full flame that char a cell completely.</summary>
        public const float SecondsToCharInFire = 4f;

        /// <summary>Air hotter than this keeps charring a cell after the flames are gone.</summary>
        public const float HeatCharStartKelvin = 600f;

        /// <summary>Air this hot chars at <see cref="SecondsToCharInHeat"/>.</summary>
        public const float HeatCharFullKelvin = 2000f;

        public const float SecondsToCharInHeat = 30f;

        /// <summary>Most charred cells kept; past it new cells don't char (one burnt-out wing of a station fits).</summary>
        public const int MaxCells = 8192;

        /// <summary>Levels are sent as bytes: a change smaller than one step isn't news.</summary>
        public const int LevelSteps = 255;

        private readonly Dictionary<TileCoord, float> _levels = new();
        private readonly List<TileCoord> _gone = new();

        /// <summary>A level crossed a byte step, or a cell went away, since <see cref="TakeSnapshot"/>.</summary>
        public bool Dirty { get; private set; }

        public int Count => _levels.Count;

        public float LevelAt(TileCoord coord) => _levels.TryGetValue(coord, out float level) ? level : 0f;

        public static byte ToByte(float level) => (byte)Mathf.Clamp(Mathf.RoundToInt(level * LevelSteps), 0, LevelSteps);

        /// <summary>Char per second for a cell burning at <paramref name="burnIntensity"/> in air at <paramref name="kelvin"/>.</summary>
        public static float CharRate(float burnIntensity, float kelvin)
        {
            float flame = Mathf.Clamp01(burnIntensity / FullFlameBurnIntensity) / SecondsToCharInFire;
            float heat = Mathf.Clamp01((kelvin - HeatCharStartKelvin) / (HeatCharFullKelvin - HeatCharStartKelvin))
                / SecondsToCharInHeat;
            return flame + heat;
        }

        /// <summary>
        /// Adds <paramref name="seconds"/> of exposure to every burning or hot cell, asleep ones too: a room that has evened out
        /// hot stops simulating, but its heat keeps charring it.
        /// </summary>
        public void Accumulate(AtmosSimulation simulation, float seconds)
        {
            NativeArray<float>.ReadOnly burn = simulation.BurnIntensity;
            NativeArray<AtmosCellMeta>.ReadOnly meta = simulation.CellMeta;
            if (!meta.IsCreated || !burn.IsCreated)
                return;

            using var hot = new NativeList<int>(64, Allocator.TempJob);
            new HotCellsJob
            {
                CellMeta = meta,
                BurnIntensity = burn,
                MinTemperature = HeatCharStartKelvin,
                CellCount = simulation.CellCount,
                Hot = hot,
            }.Run();

            foreach (int cell in hot)
                Char(AtmosCellLayout.CoordOf(simulation, cell), CharRate(burn[cell], meta[cell].Temperature) * seconds);
        }

        /// <summary>Drops cells the simulation no longer has (a cleared map, a removed floor).</summary>
        public void PruneMissing(AtmosSimulation simulation)
        {
            _gone.Clear();
            foreach (TileCoord coord in _levels.Keys)
            {
                if (!simulation.TryGetCellIndex(coord, out _))
                    _gone.Add(coord);
            }

            DropGone();
        }

        /// <summary>A map went out of play; the simulation keeps its cells, so <see cref="PruneMissing"/> wouldn't drop them.</summary>
        public void RemoveMap(int mapId)
        {
            _gone.Clear();
            foreach (TileCoord coord in _levels.Keys)
            {
                if (coord.MapId == mapId)
                    _gone.Add(coord);
            }

            DropGone();
        }

        private void DropGone()
        {
            foreach (TileCoord coord in _gone)
                _levels.Remove(coord);

            if (_gone.Count > 0)
                Dirty = true;
        }

        public void Clear()
        {
            Dirty |= _levels.Count > 0;
            _levels.Clear();
        }

        /// <summary>Every charred cell and its level.</summary>
        public IEnumerable<KeyValuePair<TileCoord, float>> Levels => _levels;

        /// <summary>
        /// Chars a cell further by <paramref name="amount"/>: this simulation's own fire, or a fire it doesn't run, such as burning
        /// liquid on the floor. Past <see cref="MaxCells"/> a cell that isn't charred yet stays clean.
        /// </summary>
        public void Char(TileCoord coord, float amount)
        {
            bool known = _levels.TryGetValue(coord, out float level);
            if (amount <= 0f || level >= 1f || (!known && _levels.Count >= MaxCells))
                return;

            float next = Mathf.Min(1f, level + amount);
            _levels[coord] = next;
            if (ToByte(next) != ToByte(level))
                Dirty = true;
        }

        /// <summary>Chars a cell to <paramref name="level"/> outright (automation and tests).</summary>
        public void Set(TileCoord coord, float level)
        {
            _levels[coord] = Mathf.Clamp01(level);
            Dirty = true;
        }

        /// <summary>The current levels have been sent.</summary>
        public void MarkSent() => Dirty = false;

        /// <summary>Every charred cell, packed for the wire: x in the high 16 bits of each int, z in the low 16.</summary>
        public void TakeSnapshot(out int[] packedCoords, out byte[] levels)
        {
            packedCoords = new int[_levels.Count];
            levels = new byte[_levels.Count];
            int i = 0;
            foreach (KeyValuePair<TileCoord, float> pair in _levels)
            {
                packedCoords[i] = Pack(pair.Key.Grid.x, pair.Key.Grid.y);
                levels[i] = ToByte(pair.Value);
                i++;
            }

            Dirty = false;
        }

        public static int Pack(int x, int z) => (x << 16) | (z & 0xFFFF);

        /// <summary>A cell's name on the wire: its map above its packed tile, so the station's are the packed tile alone.</summary>
        public static long KeyOf(TileCoord coord) => ((long)coord.MapId << 32) | (uint)Pack(coord.Grid.x, coord.Grid.y);

        public static TileCoord FromKey(long key) => new((int)(key >> 32), Unpack((int)key));

        public static Vector2Int Unpack(int packed) => new(packed >> 16, (short)(packed & 0xFFFF));
    }
}
