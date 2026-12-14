using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapImport;
using SS3D.Systems.Tile.MapImport.Dmm;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.MapImport
{
    /// <summary>
    /// The conversion table (<see cref="Ss13ConversionTableSo"/>) and the phase-by-phase import it drives, on a tiny
    /// Paradise-style map: icon-state rows, whole-segment paths, later phases, placeholders, the grille under a window.
    /// </summary>
    public class ConversionTableTests
    {
        private const string BoxStationTablePath = "Assets/Content/Systems/Tile/MapImport/BoxStationConversion.asset";

        private readonly List<Object> _created = new();

        private static string ParadiseFixturePath =>
            Path.GetFullPath(Path.Combine(Application.dataPath,
                "Scripts/Tests/EditMode/MapImport/Fixtures/tiny_paradise.dmm"));

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created)
                Object.DestroyImmediate(created);
            _created.Clear();
        }

        [Test]
        public void Mapper_IconStateRowBeatsPlainRow()
        {
            Ss13TypeMapper mapper = new(Table().ToConfig(new[] { ConversionPhase.Turf }));

            DmmAtom freezer = new() { Path = "/turf/simulated/floor/plasteel" };
            freezer.Vars["icon_state"] = "freezerfloor";
            Assert.IsTrue(mapper.TryMatch(freezer, out Ss13TypeMatch freezerMatch));
            Assert.AreEqual("TileKitchen", freezerMatch.SoName);

            DmmAtom plain = new() { Path = "/turf/simulated/floor/plasteel" };
            Assert.IsTrue(mapper.TryMatch(plain, out Ss13TypeMatch plainMatch));
            Assert.AreEqual("TileGrey", plainMatch.SoName);

            DmmAtom otherState = new() { Path = "/turf/simulated/floor/plasteel" };
            otherState.Vars["icon_state"] = "showroomfloor";
            Assert.IsTrue(mapper.TryMatch(otherState, out Ss13TypeMatch otherMatch));
            Assert.AreEqual("TileGrey", otherMatch.SoName, "an icon state no row names falls back to the plain row");
        }

        [Test]
        public void Mapper_PathsMatchWholeSegments()
        {
            Ss13TypeMapper mapper = new(Table(includeFrame: false).ToConfig(new[] { ConversionPhase.Turf }));

            Assert.IsTrue(mapper.TryMatch("/obj/structure/table/reinforced", out Ss13TypeMatch subtype));
            Assert.AreEqual("TableSteel", subtype.SoName);
            Assert.IsFalse(mapper.TryMatch("/obj/structure/table_frame", out _),
                "table_frame is not a subtype of table");
            Assert.IsTrue(mapper.UnmappedCounts.ContainsKey("/obj/structure/table_frame"));
        }

        [Test]
        public void Mapper_TableHasNoTgFallbacks()
        {
            Ss13TypeMapper mapper = new(Table().ToConfig(new[] { ConversionPhase.Turf }));

            Assert.IsFalse(mapper.TryMatch("/obj/machinery/button/windowtint", out _),
                "the /tg/ '/window' guess must not turn a tint button into a window");
            Assert.IsFalse(mapper.TryMatch("/turf/open/floor/iron", out _));
        }

        [Test]
        public void Mapper_LaterPhaseMatchesButPlacesNothing()
        {
            Ss13TypeMapper mapper = new(Table().ToConfig(new[] { ConversionPhase.Turf }));

            Assert.IsTrue(mapper.TryMatch("/obj/structure/cable", out Ss13TypeMatch cable));
            Assert.IsTrue(cable.Later);
            Assert.AreEqual(MapImportKind.Skip, cable.Kind);
            Assert.IsFalse(mapper.UnmappedCounts.ContainsKey("/obj/structure/cable"));
        }

        [Test]
        public void Planner_TurfPhase_PlacesShellAndDefersTheRest()
        {
            MapImportPlan plan = PlanFixture(ConversionPhase.Turf);

            Assert.AreEqual(11, plan.Cells.Count, "every cell but the bare space");
            CollectionAssert.Contains(plan.MapTags, ExperimentalWallRules.MapTag);

            MapImportCellPlan window = CellWith(plan, "DualGridGlassPanelWindow");
            CollectionAssert.AreEqual(new[] { "Plenum", "DualGridGlassPanelWindow", "DualGridGrille" }, Names(window));
            Assert.AreEqual(1, plan.WindowCells);
            Assert.AreEqual(1, plan.FurniturePlacements);

            CollectionAssert.AreEqual(new[] { "Plenum", "TileKitchen" }, Names(CellWith(plan, "TileKitchen")));
            CollectionAssert.AreEqual(new[] { "Plenum", "TileGrey", "TableSteel" }, Names(CellWith(plan, "TableSteel")));
            CollectionAssert.AreEqual(new[] { "Plenum", "TileGrey", "TableFrameSteel" },
                Names(CellWith(plan, "TableFrameSteel")));
            CollectionAssert.AreEqual(new[] { "Catwalk" }, Names(CellWith(plan, "Catwalk")), "catwalk turf replaces the plenum");
            CollectionAssert.AreEqual(new[] { "Lattice" }, Names(CellWith(plan, "Lattice")));
            Assert.AreEqual(2, plan.WallCells);

            // The cable and the airlock are later phases: their cells get the floor only.
            Assert.IsFalse(plan.Cells.SelectMany(c => c.Placements).Any(p => p.SoName == "Cables" || p.SoName == "Airlock"));
            Assert.AreEqual(2, plan.LaterMatches);
            Assert.IsFalse(plan.UnmappedCounts.ContainsKey("/obj/structure/cable"));

            Assert.IsTrue(plan.UnmappedCounts.ContainsKey("/obj/machinery/button/windowtint"));
            Assert.IsFalse(plan.UnmappedCounts.ContainsKey("/turf/space"), "space has its own row");
            Assert.AreEqual(1, plan.PlaceholderMatches, "the freezer floor");
        }

        [Test]
        public void Planner_LaterPhaseAlone_LaysItOnTheCellsBase()
        {
            MapImportPlan plan = PlanFixture(ConversionPhase.Cables);

            MapImportCellPlan cable = plan.Cells.Single();
            CollectionAssert.AreEqual(new[] { "Plenum", "Cables" }, Names(cable),
                "the floor's phase isn't imported, but the cable still gets its plenum");
        }

        [Test]
        public void Planner_DoorsPhaseAlone_FacesTheDoorFromLaterWalls()
        {
            MapImportPlan plan = PlanFixture(ConversionPhase.Doors);

            // The walls north and south of the airlock belong to the Turf phase, which isn't being imported.
            MapImportCellPlan door = plan.Cells.Single();
            CollectionAssert.AreEqual(new[] { "Plenum", "Airlock" }, Names(door));
            Assert.AreEqual(Direction.East, door.Placements[1].Direction);
        }

        [Test]
        public void Planner_AirlockDir_LosesToTheWalls()
        {
            // Paradise puts dir = 4 on an airlock in an east-west wall run. Read as a facing, it turned the door across
            // its passage; the walls east and west face it South.
            const string dmm = "\"a\" = (\n/turf/simulated/wall/r_wall,\n/area/station/hallway)\n" +
                               "\"b\" = (\n/turf/simulated/floor/plasteel,\n/area/station/hallway)\n" +
                               "\"c\" = (\n/obj/machinery/door/airlock{\n\tdir = 4\n\t},\n/turf/simulated/floor/plasteel,\n/area/station/hallway)\n" +
                               "\n(1,1,1) = {\"\nbbb\naca\nbbb\n\"}\n";
            Ss13TypeMapper mapper = new(Table().ToConfig(new[] { ConversionPhase.Turf, ConversionPhase.Doors }));
            MapImportPlan plan = MapImportPlanner.Build(DmmParser.Parse(dmm), mapper);

            MapImportCellPlan door = plan.Cells.Single(c => c.Placements.Any(p => p.SoName == "Airlock"));
            Assert.AreEqual(Direction.South, door.Placements.Single(p => p.SoName == "Airlock").Direction);
        }

        [Test]
        public void Planner_ObjectsAndSeveralMounts_ArePlaced()
        {
            // A chair on the floor, a fire alarm and a light switch on the wall above it: one cell, three placements.
            const string dmm = "\"a\" = (\n/turf/simulated/wall/r_wall,\n/area/station/hallway)\n" +
                               "\"b\" = (\n/turf/simulated/floor/plasteel,\n/area/station/hallway)\n" +
                               "\"c\" = (\n/obj/structure/chair,\n/obj/machinery/firealarm{\n\tdir = 1\n\t},\n" +
                               "/obj/machinery/light_switch{\n\tdir = 1\n\t},\n/turf/simulated/floor/plasteel,\n/area/station/hallway)\n" +
                               "\n(1,1,1) = {\"\nbbb\nbcb\naaa\n\"}\n";
            Ss13ConversionTableSo table = Table();
            Add(table, "Chair", "/obj/structure/chair", "", MapImportKind.Furniture, "PlasticChair", ConversionPhase.Furniture);
            Add(table, "Fire alarm", "/obj/machinery/firealarm", "", MapImportKind.Light, "FireAlarm", ConversionPhase.WallMounts);
            Add(table, "Light switch", "/obj/machinery/light_switch", "", MapImportKind.Light, "LightSwitch", ConversionPhase.WallMounts);
            Ss13TypeMapper mapper = new(table.ToConfig(new[] { ConversionPhase.Turf, ConversionPhase.WallMounts, ConversionPhase.Furniture }));

            MapImportPlan plan = MapImportPlanner.Build(DmmParser.Parse(dmm), mapper);

            MapImportCellPlan cell = plan.Cells.Single(c => c.Placements.Any(p => p.SoName == "PlasticChair"));
            CollectionAssert.IsSupersetOf(cell.Placements.Select(p => p.SoName).ToList(), new[] { "FireAlarm", "LightSwitch", "TileGrey" });
            Assert.AreEqual(1, plan.FurniturePlacements);
        }

        [Test]
        public void Report_ListsEveryStatus()
        {
            string csv = MapImportReport.BuildConversionCsv(PlanFixture(ConversionPhase.Turf));

            StringAssert.StartsWith(MapImportReport.Header, csv);
            StringAssert.Contains("Turf,placeholder,Freezer floor,/turf/simulated/floor/plasteel,freezerfloor,1,TileKitchen", csv);
            StringAssert.Contains("Turf,converted,Space,/turf/space,,2,nothing", csv);
            StringAssert.Contains("Cables,later,Cable,/obj/structure/cable,,1,Cables", csv);
            StringAssert.Contains(",unmapped,,/obj/machinery/button/windowtint,,1", csv);
        }

        [Test]
        public void BoxStationTable_RowsAreCompleteAndFitTheWallSet()
        {
            Ss13ConversionTableSo table = AssetDatabase.LoadAssetAtPath<Ss13ConversionTableSo>(BoxStationTablePath);
            Assert.IsNotNull(table, BoxStationTablePath);
            Assert.IsNotEmpty(table.Rows);

            bool dualGrid = table.MapTags.Contains(ExperimentalWallRules.MapTag);
            HashSet<(string, string)> seen = new();
            foreach (Ss13ConversionRow row in table.Rows)
            {
                string label = row.original + " (" + row.path + ")";
                Assert.IsFalse(string.IsNullOrWhiteSpace(row.original), "a row without its original name: " + row.path);
                Assert.IsFalse(string.IsNullOrWhiteSpace(row.path), "a row without a path: " + row.original);
                Assert.IsTrue(seen.Add((row.path.Trim(), row.iconState?.Trim() ?? string.Empty)), "duplicate row " + label);
                Assert.AreNotEqual(MapImportKind.Skip, row.kind, label);

                foreach (TileObjectSo asset in new[] { row.target, row.extra })
                {
                    if (asset == null)
                        continue;
                    string name = Ss13ConversionTableSo.AssetName(asset);
                    Assert.IsTrue(ExperimentalWallRules.AllowedOn(name, dualGrid),
                        $"{name} in {label} is not in the map's wall set");
                }

                if (row.extra != null)
                    Assert.IsNotNull(row.target, "an extra without a target: " + label);
            }
        }

        private MapImportPlan PlanFixture(params ConversionPhase[] phases)
        {
            DmmMap map = DmmParser.ParseFile(ParadiseFixturePath);
            Ss13TypeMapper mapper = new(Table().ToConfig(phases));
            return MapImportPlanner.Build(map, mapper);
        }

        private Ss13ConversionTableSo Table(bool includeFrame = true)
        {
            Ss13ConversionTableSo table = Track(ScriptableObject.CreateInstance<Ss13ConversionTableSo>());
            table.MapTags.Add(ExperimentalWallRules.MapTag);
            Add(table, "Space", "/turf/space", "", MapImportKind.Floor, null);
            Add(table, "Steel floor", "/turf/simulated/floor/plasteel", "", MapImportKind.Floor, "TileGrey");
            Add(table, "Freezer floor", "/turf/simulated/floor/plasteel", "freezerfloor", MapImportKind.Floor, "TileKitchen",
                status: ConversionStatus.Placeholder);
            Add(table, "Plating", "/turf/simulated/floor/plating", "", MapImportKind.Floor, "TilePlating");
            Add(table, "Catwalk (turf)", "/turf/simulated/floor/catwalk", "", MapImportKind.Lattice, "Catwalk");
            Add(table, "Reinforced wall", "/turf/simulated/wall/r_wall", "", MapImportKind.Wall, "DualGridSteelWallReinforced");
            Add(table, "Lattice", "/obj/structure/lattice", "", MapImportKind.Lattice, "Lattice");
            Add(table, "Grilled reinforced window", "/obj/effect/spawner/window/reinforced/grilled", "", MapImportKind.Window,
                "DualGridGlassPanelWindow", extra: "DualGridGrille");
            Add(table, "Table", "/obj/structure/table", "", MapImportKind.Table, "TableSteel");
            if (includeFrame)
                Add(table, "Table frame", "/obj/structure/table_frame", "", MapImportKind.Table, "TableFrameSteel");
            Add(table, "Cable", "/obj/structure/cable", "", MapImportKind.Cable, "Cables", ConversionPhase.Cables);
            Add(table, "Airlock", "/obj/machinery/door/airlock", "", MapImportKind.Door, "Airlock", ConversionPhase.Doors);
            return table;
        }

        private void Add(Ss13ConversionTableSo table, string original, string path, string iconState, MapImportKind kind,
            string target, ConversionPhase phase = ConversionPhase.Turf, string extra = null,
            ConversionStatus status = ConversionStatus.Converted)
        {
            table.Rows.Add(new Ss13ConversionRow
            {
                original = original,
                path = path,
                iconState = iconState,
                phase = phase,
                kind = kind,
                target = Asset(target),
                extra = Asset(extra),
                status = status,
            });
        }

        private TileObjectSo Asset(string name)
        {
            if (name == null)
                return null;
            TileObjectSo asset = Track(ScriptableObject.CreateInstance<TileObjectSo>());
            asset.name = name;
            return asset;
        }

        private T Track<T>(T created)
            where T : Object
        {
            _created.Add(created);
            return created;
        }

        private static MapImportCellPlan CellWith(MapImportPlan plan, string soName)
        {
            MapImportCellPlan cell = plan.Cells.Find(c => c.Placements.Any(p => p.SoName == soName));
            Assert.IsNotNull(cell, "no cell places " + soName);
            return cell;
        }

        private static string[] Names(MapImportCellPlan cell) => cell.Placements.Select(p => p.SoName).ToArray();
    }
}
