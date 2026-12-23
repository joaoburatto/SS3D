using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SS3D.Systems.Atmospherics.Jobs
{
    /// <summary>
    /// One gas's moles over every cell, for the matter audit: read cell by cell in managed code, BoxStation's six gases
    /// twice over held the frame of every audited stage up by some 10 ms.
    /// </summary>
    [BurstCompile]
    public struct GasTotalJob : IJob
    {
        /// <summary>Cell by cell, <see cref="Slots"/> gases each.</summary>
        public NativeArray<float>.ReadOnly Moles;

        /// <summary>One entry, the sum.</summary>
        [WriteOnly] public NativeArray<double> Total;

        public int Gas;
        public int Slots;

        public static double Of(NativeArray<float>.ReadOnly moles, int gas, int slots)
        {
            using NativeArray<double> total = new(1, Allocator.TempJob);
            new GasTotalJob { Moles = moles, Total = total, Gas = gas, Slots = slots }.Run();
            return total[0];
        }

        public void Execute()
        {
            double total = 0d;
            for (int at = Gas; at < Moles.Length; at += Slots)
                total += Moles[at];

            Total[0] = total;
        }
    }
}
