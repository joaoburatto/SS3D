using SS3D.Systems.Atmospherics.Jobs;
using Unity.Collections;
using Unity.Jobs;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// The jobs of one gas tick, in order: what moves and in how many substeps, the sharing (<see cref="ShareGas"/>), the
    /// reactions, the heat, and who stays awake.
    /// </summary>
    internal static class AtmosStep
    {
        // Fewer active cells than this and the main thread is done sooner than it would hand the jobs out.
        private const int ThreadedFrom = 256;

        /// <summary>
        /// Begins a tick over <paramref name="active"/>. A big one is all on worker threads when this returns; a small one has
        /// nearly run. Nothing may touch the buffers or the lists until the handle is complete.
        /// </summary>
        public static JobHandle Schedule(ShareGasCells cells, int cellCount, NativeList<int> active, NativeList<int> workingSet,
            AtmosGasReactions reactions, AtmosSeamFlow seams)
        {
            bool threaded = active.Length >= ThreadedFrom;
            NativeArray<int> activeCells = active.AsArray();
            var list = new WorkingSetJob
            {
                ActiveCells = activeCells,
                Neighbours = cells.Neighbours,
                CellMeta = cells.CellMeta,
                CellCount = cellCount,
                WorkingSet = workingSet,
                EdgeFlow = cells.EdgeFlow,
                LiveEdges = cells.LiveEdges,
            };
            var substeps = new EdgeFlowSubstepsJob
            {
                ActiveCells = activeCells,
                CellMeta = cells.CellMeta,
                Neighbours = cells.Neighbours,
                EdgeFlow = cells.EdgeFlow,
                Moles = cells.MolesRead,
                MaxGasTypes = cells.MaxGasTypes,
                GasTypeCount = cells.GasTypeCount,
                Substeps = cells.Substeps,
            };

            JobHandle done = default;
            if (threaded)
            {
                done = substeps.Schedule(list.Schedule());
            }
            else
            {
                list.Run();
                substeps.Run();
            }

            done = ShareGas.Run(cells, workingSet, activeCells, seams, threaded, done);
            done = reactions.Schedule(cells, activeCells, done);
            NativeArray<int> listed = threaded ? workingSet.AsDeferredJobArray() : workingSet.AsArray();
            done = new ConductHeatJob
            {
                ActiveCells = activeCells,
                WorkingSet = listed,
                Moles = cells.MolesRead,
                CellMeta = cells.CellMeta,
                Neighbours = cells.Neighbours,
                SpecificHeat = cells.SpecificHeat,
                CellMetaWrite = cells.CellMetaWrite,
                EnergyScratch = cells.EnergyScratch,
                MaxGasTypes = cells.MaxGasTypes,
                GasTypeCount = cells.GasTypeCount,
                DeltaTime = cells.DeltaTime,
                SpaceTemperature = cells.SpaceTemperature,
            }.Schedule(done);
            done = new KeepActiveCellsJob
            {
                WorkingSet = listed,
                CellMeta = cells.CellMeta,
                BurnIntensity = cells.BurnIntensity,
                ActiveCells = active,
            }.Schedule(done);

            // Without this the workers may only start once something waits for them.
            JobHandle.ScheduleBatchedJobs();
            return done;
        }
    }
}
