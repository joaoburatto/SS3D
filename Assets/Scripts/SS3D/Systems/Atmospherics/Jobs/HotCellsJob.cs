using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SS3D.Systems.Atmospherics.Jobs
{
    /// <summary>
    /// Lists the cells that burn or are hotter than <see cref="MinTemperature"/>: the few a whole-station fire check has
    /// to look at closer. In Burst because it reads every cell; the managed loop it replaced spent 2 ms an atmos tick
    /// on BoxStation's 30,000 cells in the Editor, most of it in the arrays' safety checks (2026-12-15).
    /// </summary>
    [BurstCompile]
    public struct HotCellsJob : IJob
    {
        public NativeArray<AtmosCellMeta>.ReadOnly CellMeta;
        public NativeArray<float>.ReadOnly BurnIntensity;
        public float MinTemperature;
        public int CellCount;
        public NativeList<int> Hot;

        public void Execute()
        {
            for (int cell = 0; cell < CellCount; cell++)
            {
                if (BurnIntensity[cell] > 0f || CellMeta[cell].Temperature > MinTemperature)
                    Hot.Add(cell);
            }
        }
    }
}
