using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SS3D.Systems.Atmospherics.Jobs
{
    /// <summary>Drops from the active list what is no longer simulated or is in it twice, and clears the burn of the rest.</summary>
    [BurstCompile]
    public struct ListActiveCellsJob : IJob
    {
        [ReadOnly] public NativeArray<AtmosCellMeta> CellMeta;
        public NativeArray<float> BurnIntensity;
        public int CellCount;

        /// <summary>In: the last tick's cells, then those woken since. Out: the ones to simulate, in the same order.</summary>
        public NativeList<int> ActiveCells;

        public void Execute()
        {
            var listed = new NativeArray<bool>(CellCount, Allocator.Temp);
            int kept = 0;
            for (int i = 0; i < ActiveCells.Length; i++)
            {
                int cell = ActiveCells[i];
                if (cell < 0 || cell >= CellCount || listed[cell] || !CellMeta[cell].IsSimulated)
                    continue;

                listed[cell] = true;
                BurnIntensity[cell] = 0f;
                ActiveCells[kept++] = cell;
            }

            ActiveCells.Resize(kept, NativeArrayOptions.UninitializedMemory);
        }
    }

    /// <summary>After a tick: the working set's cells still simulated are the next active list, and the rest stop burning.</summary>
    [BurstCompile]
    public struct KeepActiveCellsJob : IJob
    {
        [ReadOnly] public NativeArray<int> WorkingSet;
        [ReadOnly] public NativeArray<AtmosCellMeta> CellMeta;
        public NativeArray<float> BurnIntensity;
        public NativeList<int> ActiveCells;

        public void Execute()
        {
            ActiveCells.Clear();
            for (int i = 0; i < WorkingSet.Length; i++)
            {
                int cell = WorkingSet[i];
                if (CellMeta[cell].IsSimulated)
                    ActiveCells.Add(cell);
                else
                    BurnIntensity[cell] = 0f;
            }
        }
    }

    /// <summary>
    /// Lists each active cell and every cell it links to, once each, in the order it meets them, and marks the edges that can
    /// carry flow this tick: linked both ways, with an active cell on one side and none blocked.
    /// </summary>
    [BurstCompile]
    public struct WorkingSetJob : IJob
    {
        [ReadOnly] public NativeArray<int> ActiveCells;
        [ReadOnly] public NativeArray<AtmosNeighbours> Neighbours;
        [ReadOnly] public NativeArray<AtmosCellMeta> CellMeta;
        public int CellCount;
        public NativeList<int> WorkingSet;
        public NativeArray<AtmosEdgeFlow> EdgeFlow;

        /// <summary>A bit per direction of each cell, zero for every cell outside the working set.</summary>
        public NativeArray<byte> LiveEdges;

        public void Execute()
        {
            WorkingSet.Clear();
            for (int cell = 0; cell < LiveEdges.Length; cell++)
                LiveEdges[cell] = 0;

            var listed = new NativeArray<bool>(CellCount, Allocator.Temp);
            for (int i = 0; i < ActiveCells.Length; i++)
            {
                int cell = ActiveCells[i];
                Add(cell, listed);
                for (int direction = 0; direction < 4; direction++)
                {
                    int neighbour = Neighbours[cell].Get(direction);
                    if (neighbour < 0 || neighbour >= CellCount)
                        continue;

                    Add(neighbour, listed);
                    MarkEdge(cell, direction, neighbour);
                }
            }
        }

        private void MarkEdge(int cell, int direction, int neighbour)
        {
            int back = (direction + 2) % 4;
            if (Neighbours[neighbour].Get(back) != cell)
                return;

            if (CellMeta[cell].State != AtmosCellState.Blocked && CellMeta[neighbour].State != AtmosCellState.Blocked)
            {
                LiveEdges[cell] |= (byte)(1 << direction);
                LiveEdges[neighbour] |= (byte)(1 << back);
                return;
            }

            // A wall or closed door has no flow to keep. A cell holds its north and east edges, the neighbour the others.
            int owner = direction <= AtmosEdgeFlow.EastAxis ? cell : neighbour;
            AtmosEdgeFlow edges = EdgeFlow[owner];
            edges.Set(direction <= AtmosEdgeFlow.EastAxis ? direction : back, 0f);
            EdgeFlow[owner] = edges;
        }

        private void Add(int cell, NativeArray<bool> listed)
        {
            if (listed[cell])
                return;

            listed[cell] = true;
            WorkingSet.Add(cell);
        }
    }
}
