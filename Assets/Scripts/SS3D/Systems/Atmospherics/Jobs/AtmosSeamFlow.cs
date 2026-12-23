using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Jobs
{
    /// <summary>
    /// Air through a dock (<c>TileSeams</c>). A cell keeps the flow of its north and east edges, and two maps
    /// joined at any quarter turn don't agree which way those are, so a seam keeps no flow: its two cells are one volume,
    /// evened out before the tick and after every substep (<see cref="ShareGas"/>).
    /// </summary>
    [BurstCompile]
    public struct AtmosSeamFlow : IJob
    {
        /// <summary>Closer than this the two are level (kelvin), so a calm dock lets its cells fall asleep.</summary>
        private const float LevelKelvin = 0.5f;

        /// <summary>The two cells of every seam that air passes (<c>AtmosNeighbourBuilder.FindOpenSeams</c>).</summary>
        [ReadOnly] public NativeArray<int2> Open;

        /// <summary>Gets the cells that weren't level, to be awake next tick.</summary>
        public NativeList<int> Mixed;

        public NativeArray<float> Moles;
        public NativeArray<float> MolesWrite;
        public NativeArray<AtmosCellMeta> Cells;
        public NativeArray<AtmosCellMeta> CellsWrite;
        [ReadOnly] public NativeArray<float> SpecificHeats;

        /// <summary>What goes to a side that is space, as <see cref="ShareGasCells.Vented"/>.</summary>
        public NativeArray<double> Vented;
        public int MaxGasTypes;
        public int GasTypeCount;
        public float SpaceTemperature;

        /// <summary>One element: the substeps this tick takes, as <see cref="ShareGasCells.Substeps"/>.</summary>
        [ReadOnly] public NativeArray<int> Substeps;

        /// <summary>The substep this job comes after, counted from zero; it does nothing when the tick takes fewer.</summary>
        public int Substep;

        public void Execute()
        {
            if (Substep < Substeps[0])
                MixAll();
        }

        /// <summary>Evens out the two cells of every open seam; those that weren't level go into <see cref="Mixed"/>.</summary>
        public void MixAll()
        {
            for (int i = 0; i < Open.Length; i++)
            {
                int2 seam = Open[i];
                if (Mix(seam.x, seam.y))
                {
                    Mixed.Add(seam.x);
                    Mixed.Add(seam.y);
                }
            }
        }

        /// <summary>Evens out two cells; false when they were level, or one lets no air in.</summary>
        private bool Mix(int a, int b)
        {
            bool spaceA = Cells[a].State == AtmosCellState.Vacuum;
            bool spaceB = Cells[b].State == AtmosCellState.Vacuum;
            if (Cells[a].State == AtmosCellState.Blocked || Cells[b].State == AtmosCellState.Blocked || (spaceA && spaceB))
                return false;

            if (spaceA || spaceB)
                return Vent(spaceA ? b : a);

            if (IsLevel(a, b))
                return false;

            float energy = Energy(a) + Energy(b);
            for (int gas = 0; gas < GasTypeCount; gas++)
            {
                float half = (Moles[Slot(a, gas)] + Moles[Slot(b, gas)]) * 0.5f;
                SetMoles(a, gas, half);
                SetMoles(b, gas, half);
            }

            Settle(a, energy * 0.5f);
            Settle(b, energy * 0.5f);
            return true;
        }

        private bool Vent(int cell)
        {
            float energy = Energy(cell) * 0.5f;
            if (energy <= 0f)
                return false;

            for (int gas = 0; gas < GasTypeCount; gas++)
            {
                float half = Moles[Slot(cell, gas)] * 0.5f;
                Vented[gas] += half;
                SetMoles(cell, gas, half);
            }

            Vented[MaxGasTypes] += energy;
            Settle(cell, energy);
            return true;
        }

        private bool IsLevel(int a, int b)
        {
            if (Mathf.Abs(Cells[a].Temperature - Cells[b].Temperature) > LevelKelvin)
                return false;

            for (int gas = 0; gas < GasTypeCount; gas++)
            {
                float difference = AtmosFluxConstants.PressureKpa(Moles[Slot(a, gas)], Cells[a].Temperature, Cells[a].Volume)
                    - AtmosFluxConstants.PressureKpa(Moles[Slot(b, gas)], Cells[b].Temperature, Cells[b].Volume);
                if (Mathf.Abs(difference) > AtmosFluxConstants.PartialPressureEpsilon)
                    return false;
            }

            return true;
        }

        private float Energy(int cell) =>
            AtmosThermo.HeatCapacity(Moles, SpecificHeats, cell, MaxGasTypes, GasTypeCount) * Cells[cell].Temperature;

        private void Settle(int cell, float energy)
        {
            AtmosCellMeta meta = Cells[cell];
            meta.Temperature = AtmosThermo.ResolveTemperature(energy,
                AtmosThermo.HeatCapacity(Moles, SpecificHeats, cell, MaxGasTypes, GasTypeCount),
                AtmosThermo.TotalMoles(Moles, cell, MaxGasTypes, GasTypeCount), SpaceTemperature);
            meta.State = AtmosCellState.Active;
            Cells[cell] = meta;
            CellsWrite[cell] = meta;
        }

        private void SetMoles(int cell, int gas, float moles)
        {
            Moles[Slot(cell, gas)] = moles;
            MolesWrite[Slot(cell, gas)] = moles;
        }

        private int Slot(int cell, int gas) => (cell * MaxGasTypes) + gas;
    }
}
