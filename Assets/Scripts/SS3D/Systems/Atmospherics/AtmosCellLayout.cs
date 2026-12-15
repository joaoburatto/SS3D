using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Where a simulation cell sits. Cells are laid out chunk by chunk, row by row, as <see cref="AtmosSimulation.CreateChunk"/>
    /// adds them, so a cell's tile comes from its index without a lookup.
    /// </summary>
    public static class AtmosCellLayout
    {
        public static TileCoord CoordOf(AtmosSimulation simulation, int cellIndex)
        {
            int chunkIndex = cellIndex / AtmosConstants.CellsPerChunk;
            int local = cellIndex - chunkIndex * AtmosConstants.CellsPerChunk;
            TileChunkRef chunk = simulation.Chunks[chunkIndex];
            return new TileCoord(
                chunk.MapId,
                chunk.ChunkKey.x * AtmosConstants.ChunkSize + local % AtmosConstants.ChunkSize,
                chunk.ChunkKey.y * AtmosConstants.ChunkSize + local / AtmosConstants.ChunkSize);
        }
    }
}
