using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapImport;
using SS3D.Systems.Tile.MapImport.Dmm;
using UnityEngine;

namespace SS3D.Tests.EditMode.MapImport
{
    /// <summary>
    /// The converter's output: a plan written as a station template (<see cref="MapImportTemplateWriter"/>), and the
    /// type census its window lists (<see cref="Ss13TypeCensus"/>).
    /// </summary>
    public class MapImportTemplateWriterTests
    {
        private readonly List<Object> _created = new();
        private readonly Dictionary<string, TileObjectSo> _assets = new();

        private static string ParadiseFixturePath =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "Scripts/Tests/EditMode/MapImport/Fixtures/tiny_paradise.dmm"));

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created)
                Object.DestroyImmediate(created);
            _created.Clear();
            _assets.Clear();
        }

        [Test]
        public void Build_SplitsCellsIntoChunks_IncludingNegativeOnes()
        {
            Asset("Floor", TileLayer.Turf);
            int size = TileChunk.ChunkSize;
            MapImportPlan plan = new();
            AddCell(plan, 0, 0, "Floor");
            AddCell(plan, size - 1, 0, "Floor");
            AddCell(plan, size, 3, "Floor");
            AddCell(plan, -1, -1, "Floor");

            MapImportWriteResult result = new();
            SavedTileMap map = MapImportTemplateWriter.Build(plan, "test", Resolve, result);

            Assert.AreEqual(3, result.Chunks);
            Assert.AreEqual(4, result.Written);
            CollectionAssert.AreEqual(
                new Vector2Int[] { new(-1, -1), new(0, 0), new(1, 0) },
                map.savedChunkList.Select(c => c.chunkKey).ToArray());

            SavedTileChunk negative = map.savedChunkList[0];
            Assert.AreEqual(new Vector3(-size, 0f, -size), negative.originPosition);
            Assert.AreEqual(new Vector2Int(size - 1, size - 1), negative.savedTiles.Single().Location);
            Assert.AreEqual(new Vector2Int(0, 3), map.savedChunkList[2].savedTiles.Single().Location);
            Assert.AreEqual(2, map.savedChunkList[1].savedTiles.Length);
        }

        [Test]
        public void Build_LaterPlacementInASlotWins()
        {
            Asset("Plenum", TileLayer.Plenum);
            Asset("Lattice", TileLayer.Plenum);
            MapImportPlan plan = new();
            AddCell(plan, 2, 2, "Plenum", "Lattice");

            MapImportWriteResult result = new();
            SavedTileMap map = MapImportTemplateWriter.Build(plan, "test", Resolve, result);

            Assert.AreEqual(1, result.Replaced);
            SavedPlacedTileObject saved = map.savedChunkList.Single().savedTiles.Single().GetPlacedObjects().Single();
            Assert.AreEqual("Lattice", saved.tileObjectSOName);
        }

        [Test]
        public void Build_WallMountsKeepOneObjectPerSide()
        {
            Asset("Light", TileLayer.WallMountHigh);
            MapImportPlan plan = new();
            MapImportCellPlan cell = AddCell(plan, 1, 1);
            cell.Placements.Add(new MapImportPlacement { SoName = "Light", Direction = Direction.North });
            cell.Placements.Add(new MapImportPlacement { SoName = "Light", Direction = Direction.East });

            MapImportWriteResult result = new();
            SavedTileMap map = MapImportTemplateWriter.Build(plan, "test", Resolve, result);

            ISavedTileLocation location = map.savedChunkList.Single().savedTiles.Single();
            Assert.IsInstanceOf<SavedTileCardinalLocation>(location);
            Assert.AreEqual(2, location.GetPlacedObjects().Count);
            Assert.AreEqual(0, result.Replaced);
        }

        [Test]
        public void Build_KeepsAPiecesSetup()
        {
            Asset("Pipe", TileLayer.Disposal);
            MapImportPlan plan = new();
            MapImportCellPlan cell = AddCell(plan, 1, 1);
            SavedSetupEntry setup = new("disposal.pipe", "{\"ends\":3}");
            cell.Placements.Add(new MapImportPlacement { SoName = "Pipe", Setup = new SavedSetupEntry[] { setup } });

            SavedTileMap map = MapImportTemplateWriter.Build(plan, "test", Resolve, new MapImportWriteResult());

            SavedPlacedTileObject saved = map.savedChunkList.Single().savedTiles.Single().GetPlacedObjects().Single();
            CollectionAssert.AreEqual(new SavedSetupEntry[] { setup }, saved.setup);
        }

        [Test]
        public void Build_CountsAssetsItCannotFind()
        {
            MapImportPlan plan = new();
            AddCell(plan, 0, 0, "Gone", "Gone");

            MapImportWriteResult result = new();
            SavedTileMap map = MapImportTemplateWriter.Build(plan, "test", Resolve, result);

            Assert.AreEqual(0, result.Written);
            Assert.AreEqual(2, result.MissingAssets["Gone"]);
            Assert.IsEmpty(map.savedChunkList);
        }

        [Test]
        public void Envelope_KeepsTileTypesAndMapTagsThroughJson()
        {
            Asset("Floor", TileLayer.Turf);
            Asset("Light", TileLayer.WallMountHigh);
            MapImportPlan plan = new();
            MapImportCellPlan cell = AddCell(plan, 3, 4, "Floor");
            cell.Placements.Add(new MapImportPlacement { SoName = "Light", Direction = Direction.West });
            SavedTileMap map = MapImportTemplateWriter.Build(plan, "test", Resolve, new MapImportWriteResult());

            string json = JsonUtility.ToJson(MapImportTemplateWriter.ToEnvelope(map, new string[] { ExperimentalWallRules.MapTag }));
            PersistenceEnvelope envelope = JsonUtility.FromJson<PersistenceEnvelope>(json);

            Assert.AreEqual(PersistenceEnvelope.StationTemplateType, envelope.envelopeType);
            Assert.AreEqual(PersistenceEnvelope.CurrentSchemaVersion, envelope.schemaVersion);
            SavedTileMap loaded = JsonUtility.FromJson<SavedTileMap>(
                envelope.chunks.Single(c => c.contributorId == TileMapPersistenceContributor.ContributorIdValue).payloadJson);
            ISavedTileLocation[] tiles = loaded.savedChunkList.Single().savedTiles;
            Assert.IsTrue(tiles.Any(t => t is SavedTileSingleLocation), "the floor stays a single location");
            Assert.IsTrue(tiles.Any(t => t is SavedTileCardinalLocation), "the light stays a cardinal location");
            Assert.AreEqual("Floor", tiles.OfType<SavedTileSingleLocation>().Single().GetPlacedObjects().Single().tileObjectSOName);

            SavedMapInfoPayload info = JsonUtility.FromJson<SavedMapInfoPayload>(
                envelope.chunks.Single(c => c.contributorId == MapInfoPersistenceContributor.ContributorIdValue).payloadJson);
            CollectionAssert.AreEqual(new string[] { ExperimentalWallRules.MapTag }, info.tags);
        }

        [Test]
        public void Census_CountsEachTypeAndIconStateOnce()
        {
            Ss13TypeCensus census = Ss13TypeCensus.Count(DmmParser.ParseFile(ParadiseFixturePath));

            Assert.AreEqual(3, census.Width);
            Assert.AreEqual(4, census.Height);
            Assert.AreEqual(12, census.CellCount);
            Ss13TypeCount plain = Type(census, "/turf/simulated/floor/plasteel", string.Empty);
            Ss13TypeCount freezer = Type(census, "/turf/simulated/floor/plasteel", "freezerfloor");
            Assert.AreEqual(5, plain.Count);
            Assert.AreEqual(1, freezer.Count);
            Assert.AreEqual(DmmLayer.Turf, plain.Layer);
            Assert.AreEqual(DmmLayer.Area, Type(census, "/area/station/hallway", string.Empty).Layer);
            Assert.AreEqual(DmmLayer.Object, Type(census, "/obj/structure/table", string.Empty).Layer);
        }

        [Test]
        public void Census_MatchGivesEachTypeItsStatus()
        {
            Ss13TypeCensus census = Ss13TypeCensus.Count(DmmParser.ParseFile(ParadiseFixturePath));
            Ss13TypeMapConfig config = new() { HeuristicFallbacks = false, FromConversionTable = true };
            config.Prefixes.Add(Entry("/turf/simulated/floor/plasteel", string.Empty, ConversionStatus.Converted));
            config.Prefixes.Add(Entry("/turf/simulated/floor/plasteel", "freezerfloor", ConversionStatus.Placeholder));
            Ss13TypeMapEntry cable = Entry("/obj/structure/cable", string.Empty, ConversionStatus.Converted);
            cable.Later = true;
            config.Prefixes.Add(cable);
            config.SortPrefixes();

            census.Match(new Ss13TypeMapper(config));

            Assert.AreEqual(CensusStatus.Converted, Type(census, "/turf/simulated/floor/plasteel", string.Empty).Status);
            Assert.AreEqual(CensusStatus.Placeholder, Type(census, "/turf/simulated/floor/plasteel", "freezerfloor").Status);
            Assert.AreEqual(CensusStatus.Later, Type(census, "/obj/structure/cable", "1-2").Status);
            Assert.AreEqual(CensusStatus.Ignored, Type(census, "/area/station/hallway", string.Empty).Status);
            Ss13TypeCount button = Type(census, "/obj/machinery/button/windowtint", string.Empty);
            Assert.AreEqual(CensusStatus.Unmapped, button.Status);
            Assert.AreEqual(ConversionPhase.WallMounts, button.Phase, "an unmapped type is filed under its guessed phase");
            Assert.AreEqual(ConversionPhase.Doors, ConversionGuess.PhaseFor("/obj/machinery/door/airlock"));
            Assert.AreEqual(ConversionPhase.Items, ConversionGuess.PhaseFor("/obj/item/crowbar"));
        }

        private static Ss13TypeMapEntry Entry(string path, string iconState, ConversionStatus status) => new()
        {
            Match = path,
            IconState = iconState,
            Kind = MapImportKind.Floor,
            So = "TileGrey",
            Status = status,
        };

        private static Ss13TypeCount Type(Ss13TypeCensus census, string path, string iconState)
        {
            Ss13TypeCount type = census.Types.FirstOrDefault(t => t.Path == path && t.IconState == iconState);
            Assert.IsNotNull(type, $"no {path} {{{iconState}}} in the census");
            return type;
        }

        [Test]
        public void Build_AddsTheOffsetToEveryPlacement()
        {
            Asset("Floor", TileLayer.Turf);
            MapImportPlan plan = new();
            AddCell(plan, 100, 120, "Floor");
            MapImportCellPlan shifted = AddCell(plan, 0, 0);
            shifted.Placements.Add(new MapImportPlacement { SoName = "Floor", HasWorldOverride = true, WorldX = 101, WorldZ = 120 });

            SavedTileMap map = MapImportTemplateWriter.Build(plan, "test", Resolve, new MapImportWriteResult(), new Vector2Int(-100, -120));

            SavedTileChunk chunk = map.savedChunkList.Single();
            Assert.AreEqual(Vector2Int.zero, chunk.chunkKey);
            CollectionAssert.AreEquivalent(new Vector2Int[] { new(0, 0), new(1, 0) }, chunk.savedTiles.Select(t => t.Location).ToArray());
        }

        [Test]
        public void Centring_PutsTheStationsMiddleOnTheOrigin_IgnoringSpaceAroundIt()
        {
            // A 10 x 8 grid of space with station from (3, 2) to (7, 4), in world tiles from the grid's corner (1, 1).
            DmmMap map = new();
            for (int x = 1; x <= 10; x++)
            {
                for (int y = 1; y <= 8; y++)
                {
                    DmmCell cell = new() { X = x, Y = y, Z = 1 };
                    cell.Atoms.Add(new DmmAtom { Path = "/area/space" });
                    bool station = x >= 4 && x <= 8 && y >= 3 && y <= 5;
                    cell.Atoms.Add(new DmmAtom { Path = station ? "/turf/simulated/floor/plasteel" : "/turf/space" });
                    map.Cells.Add(cell);
                }
            }

            // A lattice out in space counts as station.
            map.Cells.Single(c => c.X == 10 && c.Y == 4).Atoms.Add(new DmmAtom { Path = "/obj/structure/lattice" });

            Assert.AreEqual(new Vector2Int(-6, -3), MapImportCentring.OffsetFor(map, 1));
        }

        [Test]
        public void Centring_LeavesAnEmptyMapWhereItIs() =>
            Assert.AreEqual(Vector2Int.zero, MapImportCentring.OffsetFor(new DmmMap()));

        private static MapImportCellPlan AddCell(MapImportPlan plan, int x, int z, params string[] assets)
        {
            MapImportCellPlan cell = new() { WorldX = x, WorldZ = z };
            foreach (string asset in assets)
                cell.Placements.Add(new MapImportPlacement { SoName = asset });
            plan.Cells.Add(cell);
            return cell;
        }

        private void Asset(string name, TileLayer layer)
        {
            TileObjectSo asset = ScriptableObject.CreateInstance<TileObjectSo>();
            asset.name = name;
            asset.layer = layer;
            _created.Add(asset);
            _assets[name] = asset;
        }

        private TileObjectSo Resolve(string name) => _assets.TryGetValue(name, out TileObjectSo asset) ? asset : null;
    }
}
