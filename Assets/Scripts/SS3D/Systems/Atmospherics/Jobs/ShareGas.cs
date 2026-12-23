using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SS3D.Systems.Atmospherics.Jobs
{
    /// <summary>
    /// Bulk transport along per-edge flow with momentum, plus equal-pressure composition diffusion over the active cell
    /// list. Only the working set (actives + their neighbours) is copied, seeded and temperature-resolved: passive cells
    /// stay untouched. Results go back into the read buffers for the working set (no full-grid swap). Docks are levelled
    /// after each substep (<see cref="AtmosSeamFlow"/>).
    /// <para>
    /// Every pass but the settling one writes only the cell it stands on, and reads what no other cell writes in that
    /// pass. So a big working set spreads over threads, and the gas ends up the same whatever the thread count.
    /// </para>
    /// </summary>
    public static class ShareGas
    {
        private const int CellsPerBatch = 256;

        /// <summary>
        /// One tick, after <paramref name="after"/>. Only edge flow has a wave to keep stable, so it alone runs on substeps:
        /// diffusion, settling and sleep run once, on the last, over the whole tick. With <paramref name="threaded"/> the
        /// working set and the substep count may still be unknown here, as long as <paramref name="after"/> works them out;
        /// without it every pass has run when this returns.
        /// </summary>
        public static JobHandle Run(ShareGasCells cells, NativeList<int> workingSet, NativeArray<int> activeCells, AtmosSeamFlow seams,
            bool threaded, JobHandle after)
        {
            NativeArray<int> cellsToRun = threaded ? workingSet.AsDeferredJobArray() : workingSet.AsArray();
            JobHandle done = after;
            int substeps = threaded ? AtmosFluxConstants.MaxBreachSubsteps : cells.Substeps[0];
            for (int substep = 0; substep < substeps; substep++)
            {
                done = Each(new SeedPass { Cells = cells, WorkingSet = cellsToRun, Substep = substep }, workingSet, threaded, done);
                done = Each(new FlowPass { Cells = cells, WorkingSet = cellsToRun, Substep = substep }, workingSet, threaded, done);
                done = Each(new LimitPass { Cells = cells, WorkingSet = cellsToRun, Substep = substep }, workingSet, threaded, done);
                done = Each(new ApplyLimitPass { Cells = cells, WorkingSet = cellsToRun, Substep = substep }, workingSet, threaded, done);
                done = Each(new MovePass { Cells = cells, WorkingSet = cellsToRun, Substep = substep }, workingSet, threaded, done);

                var serial = new SettlePass { Cells = cells, WorkingSet = cellsToRun, ActiveCells = activeCells, Substep = substep };
                if (threaded)
                    done = serial.Schedule(done);
                else
                    serial.Run();

                done = Each(new ResolvePass { Cells = cells, WorkingSet = cellsToRun, Substep = substep }, workingSet, threaded, done);
                if (seams.Open.Length == 0)
                    continue;

                seams.Substep = substep;
                if (threaded)
                    done = seams.Schedule(done);
                else
                    seams.Run();
            }

            return done;
        }

        private static JobHandle Each<T>(T pass, NativeList<int> workingSet, bool threaded, JobHandle after)
            where T : struct, IJobParallelFor, IJobParallelForDefer
        {
            if (threaded)
                return pass.Schedule(workingSet, CellsPerBatch, after);

            pass.Run(workingSet.Length);
            return after;
        }

        [BurstCompile]
        private struct SeedPass : IJobParallelFor, IJobParallelForDefer
        {
            public ShareGasCells Cells;
            [ReadOnly] public NativeArray<int> WorkingSet;
            public int Substep;

            public void Execute(int index)
            {
                if (Cells.IsOver(Substep))
                    return;

                int c = WorkingSet[index];
                AtmosCellMeta meta = Cells.CellMeta[c];

                // Only registered gases: nothing writes the other slots of the 64, and copying all of them, here and
                // in the commit, was most of this job's cost on a leaking BoxStation (2026-12-14).
                int baseIndex = c * Cells.MaxGasTypes;
                float heatCapacity = 0f;
                float totalMoles = 0f;
                for (int gasId = 0; gasId < Cells.GasTypeCount; gasId++)
                {
                    float moles = Cells.MolesRead[baseIndex + gasId];
                    Cells.MolesWrite[baseIndex + gasId] = moles;
                    heatCapacity += moles * Cells.SpecificHeat[gasId];
                    totalMoles += moles;
                }

                Cells.CellMetaWrite[c] = meta;
                Cells.EnergyScratch[c] = heatCapacity * meta.Temperature;
                Cells.EdgeScratch[c] = new AtmosEdgeCellScratch
                {
                    Pressure = AtmosFluxConstants.PressureKpa(totalMoles, meta.Temperature, meta.Volume),
                    TotalMoles = totalMoles,
                    OutflowScale = 1f,
                };
            }
        }

        /// <summary>Advances the flow of the two edges a cell owns. Pressures come from the seed, so cell order never matters.</summary>
        [BurstCompile]
        private struct FlowPass : IJobParallelFor, IJobParallelForDefer
        {
            public ShareGasCells Cells;
            [ReadOnly] public NativeArray<int> WorkingSet;
            public int Substep;

            public void Execute(int index)
            {
                if (Cells.IsOver(Substep))
                    return;

                int c = WorkingSet[index];
                int live = Cells.LiveEdges[c];
                AtmosEdgeFlow edges = Cells.EdgeFlow[c];
                for (int axis = 0; axis < 2; axis++)
                {
                    if ((live & (1 << axis)) != 0)
                        edges.Set(axis, Advance(edges.Get(axis), c, Cells.Neighbours[c].Get(axis)));
                }

                Cells.EdgeFlow[c] = edges;
            }

            private float Advance(float flow, int c, int neighbourIndex)
            {
                AtmosEdgeCellScratch scratchA = Cells.EdgeScratch[c];
                AtmosEdgeCellScratch scratchB = Cells.EdgeScratch[neighbourIndex];
                float pressureDiff = scratchA.Pressure - scratchB.Pressure;
                float step = Cells.StepTime;
                if (math.abs(pressureDiff) <= AtmosFluxConstants.EdgeFlowSettledPressure &&
                    math.abs(flow) < AtmosFluxConstants.EdgeFlowSettledFlow)
                    return 0f;

                AtmosCellMeta metaA = Cells.CellMeta[c];
                AtmosCellMeta metaB = Cells.CellMeta[neighbourIndex];

                // Local wave speed follows temperature, so a fire cannot outrun the time step.
                float maxWaveSpeedSquared = AtmosFluxConstants.EdgeFlowStabilityLimit / (step * step);
                float waveSpeedSquared = AtmosFluxConstants.EdgeFlowWaveSpeed * AtmosFluxConstants.EdgeFlowWaveSpeed;
                float heat = math.max(metaA.Temperature, metaB.Temperature) / AtmosFluxConstants.EdgeFlowReferenceTemperature;
                float localSpeedSquared = math.max(waveSpeedSquared * heat, waveSpeedSquared);
                float stiffness = math.min(1f, maxWaveSpeedSquared / localSpeedSquared);
                float molesPerKilopascal = 1000f * metaA.Volume /
                    (AtmosFluxConstants.GasConstant * AtmosFluxConstants.EdgeFlowReferenceTemperature);

                flow += step * stiffness * waveSpeedSquared * molesPerKilopascal * pressureDiff;
                flow *= 1f / (1f + (AtmosFluxConstants.EdgeFlowFriction * step));

                bool vacuumEdge = metaA.State == AtmosCellState.Vacuum || metaB.State == AtmosCellState.Vacuum;
                float maxSpeed = vacuumEdge ? AtmosFluxConstants.EdgeFlowVacuumMaxSpeed : AtmosFluxConstants.EdgeFlowMaxSpeed;
                float maxFlow = maxSpeed * (flow > 0f ? scratchA.TotalMoles : scratchB.TotalMoles);
                return math.clamp(flow, -maxFlow, maxFlow);
            }
        }

        /// <summary>How far a cell's outflows are cut, so no more than a set share of its gas leaves in one substep.</summary>
        [BurstCompile]
        private struct LimitPass : IJobParallelFor, IJobParallelForDefer
        {
            public ShareGasCells Cells;
            [ReadOnly] public NativeArray<int> WorkingSet;
            public int Substep;

            public void Execute(int index)
            {
                if (Cells.IsOver(Substep))
                    return;

                int c = WorkingSet[index];
                float outflow = 0f;
                for (int direction = 0; direction < 4; direction++)
                    outflow += math.max(0f, Cells.FlowOut(c, direction));

                AtmosEdgeCellScratch scratch = Cells.EdgeScratch[c];
                float leaving = outflow * Cells.StepTime;
                float allowed = scratch.TotalMoles * AtmosFluxConstants.EdgeFlowMaxOutflowFraction;
                if (leaving <= allowed)
                    return;

                scratch.OutflowScale = allowed / leaving;
                Cells.EdgeScratch[c] = scratch;
            }
        }

        [BurstCompile]
        private struct ApplyLimitPass : IJobParallelFor, IJobParallelForDefer
        {
            public ShareGasCells Cells;
            [ReadOnly] public NativeArray<int> WorkingSet;
            public int Substep;

            public void Execute(int index)
            {
                if (Cells.IsOver(Substep))
                    return;

                int c = WorkingSet[index];
                int live = Cells.LiveEdges[c];
                AtmosEdgeFlow edges = Cells.EdgeFlow[c];
                for (int axis = 0; axis < 2; axis++)
                {
                    if ((live & (1 << axis)) == 0)
                        continue;

                    float flow = edges.Get(axis);
                    int upwind = flow > 0f ? c : Cells.Neighbours[c].Get(axis);
                    edges.Set(axis, flow * Cells.EdgeScratch[upwind].OutflowScale);
                }

                Cells.EdgeFlow[c] = edges;
            }
        }

        /// <summary>
        /// Moves gas over a cell's four edges, for this cell's side alone. Both sides work the amount out from the same
        /// read buffers, so what one loses the other gains exactly. The mixture moves as a whole at the upwind temperature,
        /// so bulk flow never separates gases. Vacuum keeps none of what it is given; <see cref="SettlePass"/> books that.
        /// </summary>
        [BurstCompile]
        private struct MovePass : IJobParallelFor, IJobParallelForDefer
        {
            public ShareGasCells Cells;
            [ReadOnly] public NativeArray<int> WorkingSet;
            public int Substep;

            public void Execute(int index)
            {
                if (Cells.IsOver(Substep))
                    return;

                int c = WorkingSet[index];
                AtmosCellMeta meta = Cells.CellMetaWrite[c];
                if (Cells.LiveEdges[c] == 0 || meta.State == AtmosCellState.Vacuum)
                    return;

                int baseIndex = c * Cells.MaxGasTypes;
                float energy = Cells.EnergyScratch[c];
                bool moved = false;
                for (int direction = 0; direction < 4; direction++)
                {
                    float share = Cells.ShareMoved(c, direction, Cells.StepTime, out int upwind);
                    if (share <= 0f)
                        continue;

                    moved = true;
                    float sign = upwind == c ? -1f : 1f;
                    float temperature = Cells.CellMeta[upwind].Temperature;
                    int upwindBase = upwind * Cells.MaxGasTypes;
                    for (int gasId = 0; gasId < Cells.GasTypeCount; gasId++)
                    {
                        float moles = Cells.MolesRead[upwindBase + gasId] * share;
                        Cells.MolesWrite[baseIndex + gasId] += sign * moles;
                        energy += sign * moles * Cells.SpecificHeat[gasId] * temperature;
                    }
                }

                if (!moved)
                    return;

                Cells.EnergyScratch[c] = energy;
                meta.State = AtmosCellState.Active;
                Cells.CellMetaWrite[c] = meta;
            }
        }

        /// <summary>
        /// What crosses cells, so it runs on one thread: the gas lost to space, then on the tick's last substep the
        /// diffusion, settling and sleep of the active cells.
        /// </summary>
        [BurstCompile]
        private struct SettlePass : IJob
        {
            public ShareGasCells Cells;
            [ReadOnly] public NativeArray<int> WorkingSet;
            [ReadOnly] public NativeArray<int> ActiveCells;
            public int Substep;

            public void Execute()
            {
                if (Cells.IsOver(Substep))
                    return;

                for (int w = 0; w < WorkingSet.Length; w++)
                {
                    int c = WorkingSet[w];
                    if (Cells.LiveEdges[c] != 0 && Cells.CellMeta[c].State == AtmosCellState.Vacuum)
                        BookVented(c);
                }

                if (!Cells.IsOver(Substep + 1))
                    return;

                for (int activeIndex = 0; activeIndex < ActiveCells.Length; activeIndex++)
                    Settle(ActiveCells[activeIndex]);
            }

            private void BookVented(int vacuum)
            {
                for (int direction = 0; direction < 4; direction++)
                {
                    float share = Cells.ShareMoved(vacuum, direction, Cells.StepTime, out int upwind);
                    if (share <= 0f || upwind == vacuum)
                        continue;

                    float temperature = Cells.CellMeta[upwind].Temperature;
                    for (int gasId = 0; gasId < Cells.GasTypeCount; gasId++)
                    {
                        float moles = Cells.MolesRead[MoleIndex(upwind, gasId)] * share;
                        Cells.Vented[gasId] += moles;
                        Cells.Vented[Cells.MaxGasTypes] += moles * Cells.SpecificHeat[gasId] * temperature;
                    }
                }
            }

            private void Settle(int cellIndex)
            {
                AtmosCellMeta self = Cells.CellMeta[cellIndex];
                if (!self.IsSimulated)
                    return;

                float selfPressure = Cells.EdgeScratch[cellIndex].Pressure;
                AtmosNeighbours neighbours = Cells.Neighbours[cellIndex];
                bool transferred = false;

                for (int direction = 0; direction < 4; direction++)
                {
                    int neighbourIndex = neighbours.Get(direction);
                    if (!Cells.IsCell(neighbourIndex))
                        continue;

                    AtmosCellMeta neighbour = Cells.CellMeta[neighbourIndex];
                    if (neighbour.State == AtmosCellState.Blocked)
                        continue;

                    float pressureDiff = selfPressure - Cells.EdgeScratch[neighbourIndex].Pressure;

                    if (IsEdgeUnsettled(cellIndex, direction, neighbourIndex, pressureDiff))
                        transferred = true;

                    // Equal-pressure composition diffusion: total P matched, but mole fractions may
                    // still differ (breath O₂→CO₂ pockets). Thin gas stops diffusing: nobody breathes
                    // it, and it would otherwise creep toward a breach for minutes, holding cells
                    // awake and dirty.
                    if (neighbour.State != AtmosCellState.Vacuum &&
                        selfPressure >= AtmosFluxConstants.MinSimulationPressure &&
                        math.abs(pressureDiff) <= AtmosFluxConstants.PressureEpsilon &&
                        DiffuseAlongPartialPressures(cellIndex, neighbourIndex, self, neighbour))
                    {
                        transferred = true;
                    }
                }

                // Low-pressure settle: once a cell is nearly evacuated and still has somewhere to
                // drain (vacuum, or a neighbour that is itself this empty), dump its last traces and
                // sleep. Venting is proportional to the pressure gap, so without this a breached room
                // never actually reaches zero — it creeps down an ever-slower exponential while the
                // cells stay awake. The lost gas has effectively already vented to space.
                if (selfPressure < AtmosFluxConstants.MinSimulationPressure && HasDrainSink(neighbours))
                {
                    for (int gasId = 0; gasId < Cells.GasTypeCount; gasId++)
                    {
                        Cells.Vented[gasId] += Cells.MolesWrite[MoleIndex(cellIndex, gasId)];
                        Cells.MolesWrite[MoleIndex(cellIndex, gasId)] = 0f;
                    }

                    Cells.Vented[Cells.MaxGasTypes] += Cells.EnergyScratch[cellIndex];
                    Cells.EnergyScratch[cellIndex] = 0f;
                    ClearEdges(cellIndex, neighbours);

                    AtmosCellMeta settled = Cells.CellMetaWrite[cellIndex];
                    settled.State = AtmosCellState.Inactive;
                    Cells.CellMetaWrite[cellIndex] = settled;
                    Cells.BurnIntensity[cellIndex] = 0f;
                    return;
                }

                // If we moved gas this tick our pressure changed, so every dormant neighbour
                // should re-check next tick. This lets the active front advance one tile per
                // tick instead of waiting for the pressure gap to slowly build past epsilon.
                if (transferred)
                {
                    for (int direction = 0; direction < 4; direction++)
                    {
                        int neighbourIndex = neighbours.Get(direction);
                        if (Cells.IsCell(neighbourIndex))
                            SetActive(neighbourIndex);
                    }
                }

                AtmosCellMeta selfWrite = Cells.CellMetaWrite[cellIndex];

                // A neighbour that pushed gas into us this tick already flipped our write state to Active.
                bool reactivatedByInflow = selfWrite.State == AtmosCellState.Active
                    && self.State != AtmosCellState.Active;

                if (transferred || reactivatedByInflow)
                {
                    // Gas moved in or out: keep the cell fully awake.
                    selfWrite.State = AtmosCellState.Active;
                }
                else if (self.State == AtmosCellState.Active)
                {
                    // Was active but nothing moved: cool down to the grace state.
                    selfWrite.State = AtmosCellState.Semiactive;
                }
                else if (self.State == AtmosCellState.Semiactive)
                {
                    // Still nothing moved after the grace tick: settle and drop out of the sim.
                    selfWrite.State = AtmosCellState.Inactive;
                    Cells.BurnIntensity[cellIndex] = 0f;
                }

                // Any other state (Inactive / Vacuum / Blocked) is left untouched.
                Cells.CellMetaWrite[cellIndex] = selfWrite;
            }

            // A cell stays awake until its pressure is settled and every edge has stopped flowing.
            private bool IsEdgeUnsettled(int cellIndex, int direction, int neighbourIndex, float pressureDiff)
            {
                float flow = direction <= AtmosEdgeFlow.EastAxis
                    ? Cells.EdgeFlow[cellIndex].Get(direction)
                    : Cells.EdgeFlow[neighbourIndex].Get(direction - 2);

                return math.abs(pressureDiff) > AtmosFluxConstants.EdgeFlowSettledPressure ||
                    math.abs(flow) >= AtmosFluxConstants.EdgeFlowSettledFlow;
            }

            private void ClearEdges(int cellIndex, AtmosNeighbours neighbours)
            {
                Cells.EdgeFlow[cellIndex] = default;

                for (int direction = 2; direction < 4; direction++)
                {
                    int neighbourIndex = neighbours.Get(direction);
                    if (!Cells.IsCell(neighbourIndex))
                        continue;

                    AtmosEdgeFlow edges = Cells.EdgeFlow[neighbourIndex];
                    edges.Set(direction - 2, 0f);
                    Cells.EdgeFlow[neighbourIndex] = edges;
                }
            }

            private bool DiffuseAlongPartialPressures(int cellIndex, int neighbourIndex, AtmosCellMeta self, AtmosCellMeta neighbour)
            {
                bool transferred = false;

                for (int gasId = 0; gasId < Cells.GasTypeCount; gasId++)
                {
                    int selfMoleIndex = MoleIndex(cellIndex, gasId);
                    int neighbourMoleIndex = MoleIndex(neighbourIndex, gasId);

                    float selfPartial = AtmosFluxConstants.PressureKpa(Cells.MolesRead[selfMoleIndex], self.Temperature, self.Volume);
                    float neighbourPartial = AtmosFluxConstants.PressureKpa(Cells.MolesRead[neighbourMoleIndex], neighbour.Temperature, neighbour.Volume);
                    float partialDiff = selfPartial - neighbourPartial;
                    if (partialDiff <= AtmosFluxConstants.PartialPressureEpsilon)
                        continue;

                    float molesToTransfer = partialDiff * 1000f * self.Volume /
                        (self.Temperature * AtmosFluxConstants.GasConstant);
                    molesToTransfer *= AtmosFluxConstants.DiffusionSpeed * Cells.DeltaTime;
                    molesToTransfer = math.min(molesToTransfer, Cells.MolesWrite[selfMoleIndex]);
                    if (molesToTransfer <= 0f)
                        continue;

                    // Moles leave the source carrying their enthalpy at the source temperature.
                    float energyMoved = molesToTransfer * Cells.SpecificHeat[gasId] * self.Temperature;

                    Cells.MolesWrite[selfMoleIndex] -= molesToTransfer;
                    Cells.EnergyScratch[cellIndex] -= energyMoved;
                    Cells.MolesWrite[neighbourMoleIndex] += molesToTransfer;
                    Cells.EnergyScratch[neighbourIndex] += energyMoved;

                    transferred = true;
                    SetActive(neighbourIndex);
                }

                return transferred;
            }

            // True if the cell borders open space where remaining gas can vent.
            private bool HasDrainSink(AtmosNeighbours neighbours)
            {
                for (int direction = 0; direction < 4; direction++)
                {
                    int neighbourIndex = neighbours.Get(direction);
                    if (Cells.IsCell(neighbourIndex) && Cells.CellMeta[neighbourIndex].State == AtmosCellState.Vacuum)
                        return true;
                }

                return false;
            }

            private void SetActive(int cellIndex)
            {
                AtmosCellMeta write = Cells.CellMetaWrite[cellIndex];
                if (write.State is AtmosCellState.Active or AtmosCellState.Vacuum or AtmosCellState.Blocked)
                    return;

                write.State = AtmosCellState.Active;
                Cells.CellMetaWrite[cellIndex] = write;
            }

            private int MoleIndex(int cellIndex, int gasId) => (cellIndex * Cells.MaxGasTypes) + gasId;
        }

        /// <summary>Works the temperature out from the energy, then commits the cell into the authoritative read buffers.</summary>
        [BurstCompile]
        private struct ResolvePass : IJobParallelFor, IJobParallelForDefer
        {
            public ShareGasCells Cells;
            [ReadOnly] public NativeArray<int> WorkingSet;
            public int Substep;

            public void Execute(int index)
            {
                if (Cells.IsOver(Substep))
                    return;

                int c = WorkingSet[index];
                int baseIndex = c * Cells.MaxGasTypes;
                float heatCapacity = 0f;
                float totalMoles = 0f;
                for (int gasId = 0; gasId < Cells.GasTypeCount; gasId++)
                {
                    float moles = Cells.MolesWrite[baseIndex + gasId];
                    Cells.MolesRead[baseIndex + gasId] = moles;
                    heatCapacity += moles * Cells.SpecificHeat[gasId];
                    totalMoles += moles;
                }

                AtmosCellMeta meta = Cells.CellMetaWrite[c];
                if (meta.State is not (AtmosCellState.Blocked or AtmosCellState.Vacuum))
                    meta.Temperature = AtmosThermo.ResolveTemperature(Cells.EnergyScratch[c], heatCapacity, totalMoles, Cells.SpaceTemperature);

                Cells.CellMeta[c] = meta;
            }
        }
    }

    /// <summary>
    /// The gas grid's buffers, as every <see cref="ShareGas"/> pass gets them. A pass writes them by cell index out of the
    /// working set, which lists each cell once, so two threads never write the same entry.
    /// </summary>
    public struct ShareGasCells
    {
        [ReadOnly] public NativeArray<AtmosNeighbours> Neighbours;
        [ReadOnly] public NativeArray<float> SpecificHeat;

        /// <summary>A bit per direction whose edge can carry flow this tick (<see cref="WorkingSetJob"/>).</summary>
        [ReadOnly] public NativeArray<byte> LiveEdges;

        [NativeDisableParallelForRestriction] public NativeArray<float> MolesRead;
        [NativeDisableParallelForRestriction] public NativeArray<float> MolesWrite;
        [NativeDisableParallelForRestriction] public NativeArray<AtmosCellMeta> CellMeta;
        [NativeDisableParallelForRestriction] public NativeArray<AtmosCellMeta> CellMetaWrite;

        /// <summary>Per-cell thermal energy scratch (heatCapacity·T), seeded each substep.</summary>
        [NativeDisableParallelForRestriction] public NativeArray<float> EnergyScratch;

        [NativeDisableParallelForRestriction] public NativeArray<float> BurnIntensity;

        /// <summary>Stored east and north flow per cell; see <see cref="AtmosEdgeFlow"/>.</summary>
        [NativeDisableParallelForRestriction] public NativeArray<AtmosEdgeFlow> EdgeFlow;

        [NativeDisableParallelForRestriction] public NativeArray<AtmosEdgeCellScratch> EdgeScratch;

        /// <summary>
        /// Adds what leaves for space, so the ledger can book it: moles by gas slot, then the joules they carried in the last
        /// element (<see cref="MaxGasTypes"/> + 1 long).
        /// </summary>
        [NativeDisableParallelForRestriction] public NativeArray<double> Vented;

        /// <summary>One element: the substeps this tick takes (<see cref="EdgeFlowSubstepsJob"/>).</summary>
        [ReadOnly] public NativeArray<int> Substeps;

        public int MaxGasTypes;
        public int GasTypeCount;
        public float SpaceTemperature;

        /// <summary>Seconds of the whole tick.</summary>
        public float DeltaTime;

        /// <summary>Seconds of one substep.</summary>
        public float StepTime => DeltaTime / Substeps[0];

        /// <summary>Whether the tick takes fewer substeps than this one, counted from zero.</summary>
        public bool IsOver(int substep) => substep >= Substeps[0];

        public bool IsCell(int index) => index >= 0 && index < CellMeta.Length;

        /// <summary>The flow out of a cell across one edge, negative when it comes in and zero on an edge that isn't live.</summary>
        public float FlowOut(int cell, int direction)
        {
            if ((LiveEdges[cell] & (1 << direction)) == 0)
                return 0f;

            // A cell holds its north and east edges; its south and west ones are its neighbours'.
            return direction <= AtmosEdgeFlow.EastAxis
                ? EdgeFlow[cell].Get(direction)
                : -EdgeFlow[Neighbours[cell].Get(direction)].Get(direction - 2);
        }

        /// <summary>The part of the upwind cell's gas that crosses an edge in <paramref name="time"/>; the same seen from either side.</summary>
        public float ShareMoved(int cell, int direction, float time, out int upwind)
        {
            float flow = FlowOut(cell, direction);
            upwind = flow > 0f ? cell : Neighbours[cell].Get(direction);
            if (flow == 0f)
                return 0f;

            float total = EdgeScratch[upwind].TotalMoles;
            return total > 0f ? math.abs(flow) * time / total : 0f;
        }
    }
}
