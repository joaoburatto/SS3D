using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapImport;

namespace SS3D.Tests.EditMode.MapImport
{
    /// <summary>
    /// The match finder that proposes SS3D tile objects for an SS13 map's unmapped types (<see cref="Ss13MatchFinder"/>):
    /// path and in-game name words, word pairs, rows it may replace, and how subtypes collapse onto one row.
    /// </summary>
    public class Ss13MatchFinderTests
    {
        [Test]
        public void Suggest_DepartmentAirlock_ReplacesTheGenericRow()
        {
            Ss13MatchFinder finder = Finder(("Airlock", TileLayer.Turf), ("AirlockMedical", TileLayer.Turf), ("AirlockSecurity", TileLayer.Turf));

            List<Ss13MatchSuggestion> found = finder.Suggest(Types(("/obj/machinery/door/airlock/medical", 5)), NoName,
                path => ("/obj/machinery/door/airlock", "Airlock"));

            Ss13MatchSuggestion medical = found.Single();
            Assert.AreEqual("AirlockMedical", medical.Target);
            Assert.AreEqual("Airlock", medical.Replaces);
            Assert.AreEqual("/obj/machinery/door/airlock", medical.ReplacesRow);
        }

        [Test]
        public void Suggest_RowAlreadyRight_ProposesNothing()
        {
            Ss13MatchFinder finder = Finder(("Airlock", TileLayer.Turf), ("AirlockMedical", TileLayer.Turf));

            List<Ss13MatchSuggestion> found = finder.Suggest(Types(("/obj/machinery/door/airlock", 5)), NoName,
                path => ("/obj/machinery/door/airlock", "Airlock"));

            Assert.IsEmpty(found);
        }

        [Test]
        public void Suggest_ClosetIsALocker()
        {
            Ss13MatchFinder finder = Finder(("Locker", TileLayer.FurnitureBase), ("TableSteel", TileLayer.FurnitureBase),
                ("PortableScrubber", TileLayer.FurnitureBase));

            List<Ss13MatchSuggestion> found = finder.Suggest(Types(("/obj/structure/closet", 3)), NoName, NoRow);

            Assert.AreEqual("Locker", found.Single().Target);
        }

        [Test]
        public void Suggest_DirectionalSubtypes_OneRowAboveThem()
        {
            Ss13MatchFinder finder = Finder(("FireAlarm", TileLayer.WallMountHigh), ("AirAlarm", TileLayer.WallMountHigh));

            List<Ss13MatchSuggestion> found = finder.Suggest(
                Types(("/obj/machinery/firealarm/directional/north", 3), ("/obj/machinery/firealarm/directional/south", 2)), NoName, NoRow);

            Ss13MatchSuggestion alarm = found.Single();
            Assert.AreEqual("/obj/machinery/firealarm", alarm.Path);
            Assert.AreEqual("FireAlarm", alarm.Target);
            Assert.AreEqual(5, alarm.Count);
        }

        [Test]
        public void Suggest_SiblingsThatAgree_MergeOnTheirParent()
        {
            Ss13MatchFinder finder = Finder(("SecureLocker", TileLayer.FurnitureBase), ("Locker", TileLayer.FurnitureBase));

            // A subtype's last segment (brig) says nothing about what it is: its in-game name does.
            List<Ss13MatchSuggestion> found = finder.Suggest(Types(
                ("/obj/structure/closet/secure_closet/brig", 4), ("/obj/structure/closet/secure_closet/freezer", 3),
                ("/obj/structure/closet/secure_closet/personal", 2)), path => path.Contains("secure_closet/") ? "secure locker" : string.Empty, NoRow);

            Ss13MatchSuggestion merged = found.Single();
            Assert.AreEqual("/obj/structure/closet/secure_closet", merged.Path);
            Assert.AreEqual("SecureLocker", merged.Target);
            Assert.AreEqual(3, merged.Merged);
            Assert.AreEqual(9, merged.Count);
        }

        [Test]
        public void Suggest_ItemsAndEffects_AreLeftAlone()
        {
            Ss13MatchFinder finder = Finder(("Crowbar", TileLayer.FurnitureBase), ("Sparks", TileLayer.FurnitureBase));

            List<Ss13MatchSuggestion> found = finder.Suggest(Types(("/obj/item/crowbar", 4), ("/obj/effect/sparks", 2)), NoName, NoRow);

            Assert.IsEmpty(found);
        }

        [Test]
        public void Suggest_EmptyRow_StaysEmpty()
        {
            Ss13MatchFinder finder = Finder(("WindowPane", TileLayer.FurnitureBase));

            List<Ss13MatchSuggestion> found = finder.Suggest(Types(("/obj/structure/window/reinforced", 4)), NoName,
                path => ("/obj/structure/window", string.Empty));

            Assert.IsEmpty(found);
        }

        [Test]
        public void Learn_TakesTheOneWordPair()
        {
            Ss13MatchFinder finder = Finder(("Sink", TileLayer.FurnitureBase), ("SinkCooking", TileLayer.FurnitureBase));
            float before = finder.Score("/obj/structure/sink/kitchen", string.Empty, "SinkCooking");

            finder.Learn("/obj/structure/sink/kitchen", "SinkCooking");

            CollectionAssert.Contains(finder.Learned, ("kitchen", "cooking", "/obj/structure/sink/kitchen"));
            Assert.AreEqual(0f, before);
            Assert.Greater(finder.Score("/obj/structure/sink/kitchen", string.Empty, "SinkCooking"), 0f);
        }

        [Test]
        public void KindAndPhase_FollowTheTileLayer()
        {
            Assert.AreEqual(MapImportKind.Light, Ss13MatchFinder.KindFor("/obj/machinery/firealarm", "FireAlarm", TileLayer.WallMountHigh));
            Assert.AreEqual(ConversionPhase.WallMounts, Ss13MatchFinder.PhaseFor("/obj/machinery/firealarm", TileLayer.WallMountHigh));
            Assert.AreEqual(MapImportKind.Furniture, Ss13MatchFinder.KindFor("/obj/structure/chair", "PlasticChair", TileLayer.FurnitureBase));
            Assert.AreEqual(MapImportKind.Overlay, Ss13MatchFinder.KindFor("/obj/machinery/microwave", "Microwave", TileLayer.FurnitureTop));
            Assert.AreEqual(MapImportKind.Vent, Ss13MatchFinder.KindFor("/obj/machinery/atmospherics/unary/vent_pump", "Vent", TileLayer.PipeSurface));
            Assert.AreEqual(MapImportKind.Pipe,
                Ss13MatchFinder.KindFor("/obj/machinery/atmospherics/pipe", "AtmosphericsPipesSupply", TileLayer.PipeMiddle));
        }

        [Test]
        public void RowPath_CutsAboveDirectionalAndAtTheNetworkFamily()
        {
            Assert.AreEqual("/obj/machinery/light", Ss13MatchFinder.RowPath("/obj/machinery/light/directional/west"));
            Assert.AreEqual("/obj/structure/cable", Ss13MatchFinder.RowPath("/obj/structure/cable/yellow"));
            Assert.AreEqual("/obj/structure/sink/kitchen", Ss13MatchFinder.RowPath("/obj/structure/sink/kitchen"));
        }

        private static string NoName(string path) => string.Empty;

        private static (string Path, string Target)? NoRow(string path) => null;

        private static Ss13MatchFinder Finder(params (string Name, TileLayer Layer)[] candidates) =>
            new(candidates.Select(c => new Ss13MatchCandidate(c.Name, c.Layer, "Test")));

        private static IEnumerable<(string Path, int Count)> Types(params (string Path, int Count)[] types) => types;
    }
}
