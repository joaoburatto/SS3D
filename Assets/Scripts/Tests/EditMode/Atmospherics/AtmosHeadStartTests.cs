using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Collections;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    /// <summary>A gas step begun ahead of its tick (<see cref="AtmosSimulation.BeginTick"/>).</summary>
    public class AtmosHeadStartTests
    {
        private const int Big = 40;

        // What may answer while worker threads still write the buffers, because it touches none of them.
        private static readonly string[] NeverWaits =
        {
            nameof(AtmosSimulation.CellCount), nameof(AtmosSimulation.GasTypeCount), nameof(AtmosSimulation.MapId),
            nameof(AtmosSimulation.Chunks), nameof(AtmosSimulation.TryGetCellIndex), nameof(AtmosSimulation.TryGetChunkIndex),
            nameof(AtmosSimulation.GetMolarMass), nameof(AtmosSimulation.QueueCellRefresh), nameof(AtmosSimulation.TakeReshapedCells),
            nameof(AtmosSimulation.ForEachCoord), nameof(AtmosSimulation.ForEachCell), nameof(AtmosSimulation.BeginTick),
        };

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
                UnityEngine.Object.DestroyImmediate(go);
            _objects.Clear();
        }

        // Guards: a tick that got a head start ends exactly like one that didn't, on worker threads and off them, whatever reads
        // the cells in between · Not cheaper because: only the real grid schedules the whole step
        [Test]
        public void AHeadStart_EndsLikeAWholeTick([Values(6, Big)] int size)
        {
            using AtmosSimulation early = Leaking(size, out int earlyMap);
            using AtmosSimulation whole = Leaking(size, out _);
            for (int tick = 0; tick < 40; tick++)
            {
                early.BeginTick(AtmosConstants.TickInterval);
                if (tick % 3 == 0)
                    early.GetCellPressure(new TileCoord(earlyMap, 2, 2));

                early.BeginTick(AtmosConstants.TickInterval);
                early.Tick(AtmosConstants.TickInterval);
                whole.Tick(AtmosConstants.TickInterval);
            }

            Assert.That(early.MolesRead.ToArray(), Is.EqualTo(whole.MolesRead.ToArray()));
            Assert.That(early.CellMeta.Select(cell => cell.Temperature), Is.EqualTo(whole.CellMeta.Select(cell => cell.Temperature)));
        }

        // Guards: gas added while a step runs is neither lost nor doubled when the step ends · Not cheaper because: the loss would
        // come from the job's commit, not from the writer
        [Test]
        public void GasAddedDuringAStep_IsKept()
        {
            using AtmosSimulation sim = Leaking(Big, out int map);
            float moles = sim.GetTotalMoles();
            for (int tick = 0; tick < 20; tick++)
            {
                sim.BeginTick(AtmosConstants.TickInterval);
                sim.DebugAddMoles(new TileCoord(map, 3, 3), AtmosConstants.Nitrogen, 50f);
                sim.Tick(AtmosConstants.TickInterval);
            }

            Assert.That(sim.GetTotalMoles(), Is.EqualTo(moles + 1000f).Within(0.1f).Percent);
        }

        // Guards: no member reads or writes a buffer the workers are writing, which a player build would do without an error. A new
        // member fails here until it calls Finish or joins NeverWaits · Not cheaper because: nothing else knows every member
        [Test]
        public void EveryMember_WaitsForARunningStep()
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;
            FieldInfo running = typeof(AtmosSimulation).GetField("_stepRunning", BindingFlags.Instance | BindingFlags.NonPublic);
            using AtmosSimulation sim = Leaking(Big, out int map);
            using var list = new NativeList<int>(Allocator.Persistent);
            var wrong = new List<string>();
            foreach (MethodInfo method in typeof(AtmosSimulation).GetMethods(members))
            {
                string name = method.IsSpecialName ? method.Name.Substring("get_".Length) : method.Name;
                if (name == nameof(AtmosSimulation.Dispose))
                    continue;

                sim.BeginTick(AtmosConstants.TickInterval);
                Assert.That(running.GetValue(sim), Is.True, "no step was left running, so this checks nothing");
                method.Invoke(sim, method.GetParameters().Select(parameter => Argument(parameter, map, list)).ToArray());
                if ((bool)running.GetValue(sim) != NeverWaits.Contains(name))
                    wrong.Add(name);

                sim.Tick(AtmosConstants.TickInterval);
            }

            Assert.That(wrong, Is.Empty, "these read the cells while a step may be writing them, or wait for nothing");
        }

        private static object Argument(ParameterInfo parameter, int map, NativeList<int> list)
        {
            if (parameter.IsOut)
                return null;

            // A chunk the room doesn't have, so creating it does the work.
            var chunk = new TileChunkRef { MapId = map, ChunkKey = new Vector2Int(9, 9), Origin = new Vector3(144f, 0f, 144f) };
            Type type = parameter.ParameterType;
            return type == typeof(TileCoord) ? new TileCoord(map, 5, 5)
                : type == typeof(Vector2Int) ? Vector2Int.zero
                : type == typeof(int) ? 0
                : type == typeof(float) ? 1f
                : type == typeof(GasId) ? AtmosConstants.Oxygen
                : type == typeof(float[]) ? new float[AtmosConstants.MaxGasTypes]
                : type == typeof(TileChunkRef) ? chunk
                : type == typeof(IEnumerable<TileChunkRef>) ? new[] { chunk }
                : type == typeof(NativeList<int>) ? list
                : type == typeof(Action<TileCoord>) ? new Action<TileCoord>(_ => { })
                : type == typeof(Action<TileCoord, int>) ? new Action<TileCoord, int>((_, _) => { })
                : throw new NotSupportedException($"give {type.Name} a value here");
        }

        // A sealed room with a hot corner, half of it nearly empty: every cell is awake.
        private AtmosSimulation Leaking(int size, out int map)
        {
            AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(TileMapTestUtilities.CreateContext(_objects), size, size, out map);
            for (int x = 1; x <= size / 2; x++)
            {
                for (int z = 1; z <= size; z++)
                    sim.TryRemoveMoles(new TileCoord(map, x, z), AtmosConstants.Nitrogen, float.MaxValue, out _, out _);
            }

            sim.SetTemperature(new TileCoord(map, size, 1), 900f);
            return sim;
        }
    }
}
