using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>What <see cref="MapImportTemplateWriter.Build"/> wrote, and what it couldn't.</summary>
    public sealed class MapImportWriteResult
    {
        /// <summary>Tile objects in the written map.</summary>
        public int Written { get; set; }

        public int Chunks { get; set; }

        /// <summary>Placements that took a slot an earlier placement of the same cell held; the later one wins.</summary>
        public int Replaced { get; set; }

        /// <summary>SS3D asset names the resolver didn't know, with how many placements asked for each.</summary>
        public Dictionary<string, int> MissingAssets { get; } = new();
    }

    /// <summary>
    /// Turns a <see cref="MapImportPlan"/> into a station template, the same file a saved map is. The conversion runs in
    /// the Editor, and the game loads the result with its normal map loader, instead of a tool placing thousands of
    /// networked objects into a running round.
    /// </summary>
    public static class MapImportTemplateWriter
    {
        private static bool[] CardinalLayers;

        /// <param name="resolve">SS3D asset by the name the plan uses (<see cref="Ss13ConversionTableSo.AssetName"/>); null when unknown.</param>
        /// <param name="offset">Added to every placement's world tile (<see cref="MapImportCentring.OffsetFor"/>).</param>
        public static SavedTileMap Build(MapImportPlan plan, string mapName, Func<string, TileObjectSo> resolve,
            MapImportWriteResult result, Vector2Int offset = default)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            if (resolve == null)
                throw new ArgumentNullException(nameof(resolve));

            result ??= new MapImportWriteResult();
            Dictionary<Vector2Int, ChunkTiles> chunks = new();
            foreach (MapImportCellPlan cell in plan.Cells)
            {
                foreach (MapImportPlacement placement in cell.Placements)
                {
                    TileObjectSo asset = resolve(placement.SoName);
                    if (asset == null)
                    {
                        result.MissingAssets.TryGetValue(placement.SoName, out int missing);
                        result.MissingAssets[placement.SoName] = missing + 1;
                        continue;
                    }

                    int worldX = (placement.HasWorldOverride ? placement.WorldX : cell.WorldX) + offset.x;
                    int worldZ = (placement.HasWorldOverride ? placement.WorldZ : cell.WorldZ) + offset.y;
                    Vector2Int key = new(FloorDiv(worldX), FloorDiv(worldZ));
                    Vector2Int local = new(worldX - (key.x * TileChunk.ChunkSize), worldZ - (key.y * TileChunk.ChunkSize));
                    if (!chunks.TryGetValue(key, out ChunkTiles tiles))
                    {
                        tiles = new ChunkTiles();
                        chunks[key] = tiles;
                    }

                    SavedPlacedTileObject saved = new()
                    {
                        id = SavedAssetLookup.IdOf(asset),
                        tileObjectSOName = Ss13ConversionTableSo.AssetName(asset),
                        origin = local,
                        dir = placement.Direction,
                        setup = placement.Setup?.ToArray(),
                    };
                    if (tiles.Put(asset.layer, local, saved, IsCardinal(asset.layer)))
                        result.Replaced++;
                }
            }

            List<SavedTileChunk> savedChunks = new(chunks.Count);
            foreach (KeyValuePair<Vector2Int, ChunkTiles> pair in chunks.OrderBy(p => p.Key.x).ThenBy(p => p.Key.y))
            {
                ISavedTileLocation[] savedTiles = pair.Value.ToSaved();
                result.Written += savedTiles.Sum(tile => tile.GetPlacedObjects().Count);
                savedChunks.Add(new SavedTileChunk
                {
                    chunkKey = pair.Key,
                    originPosition = new Vector3(pair.Key.x * TileChunk.ChunkSize, 0f, pair.Key.y * TileChunk.ChunkSize),
                    savedTiles = savedTiles,
                });
            }

            result.Chunks = savedChunks.Count;
            return new SavedTileMap
            {
                mapName = mapName,
                savedChunkList = savedChunks.ToArray(),
                savedItemList = Array.Empty<SavedPlacedItemObject>(),
                savedAreas = Array.Empty<SavedAreaRecord>(),
            };
        }

        /// <summary>The station template file: the tile map plus the map's tags (the wall set).</summary>
        public static PersistenceEnvelope ToEnvelope(SavedTileMap map, IEnumerable<string> tags)
        {
            PersistenceEnvelope envelope = new()
            {
                schemaVersion = PersistenceEnvelope.CurrentSchemaVersion,
                envelopeType = PersistenceEnvelope.StationTemplateType,
                createdAt = DateTime.UtcNow.ToString("o"),
                gameVersion = UnityEngine.Application.version,
            };
            envelope.chunks.Add(new PersistenceChunk
            {
                contributorId = TileMapPersistenceContributor.ContributorIdValue,
                payloadJson = JsonUtility.ToJson(map),
            });
            envelope.chunks.Add(new PersistenceChunk
            {
                contributorId = MapInfoPersistenceContributor.ContributorIdValue,
                payloadJson = JsonUtility.ToJson(new SavedMapInfoPayload { tags = (tags ?? Array.Empty<string>()).ToArray() }),
            });
            return envelope;
        }

        /// <summary>Writes a user map (<see cref="PersistencePaths.UserMaps"/>), replacing an earlier write but never an official map.</summary>
        public static bool TryWrite(string templateName, PersistenceEnvelope envelope) =>
            new EnvelopePersistenceStore().TrySave(PersistencePaths.UserMaps + "/" + templateName, envelope, overwrite: true);

        /// <summary>The file <see cref="TryWrite"/> writes, as a full path.</summary>
        public static string PathOf(string templateName) =>
            System.IO.Path.Combine(MapFileSharing.UserMapsFolder, templateName + ".json");

        private static int FloorDiv(int world) => Mathf.FloorToInt(world / (float)TileChunk.ChunkSize);

        // Wall mounts hold one object per side; every other layer one per cell (TileHelper.CreateTileLocation).
        private static bool IsCardinal(TileLayer layer)
        {
            if (CardinalLayers == null)
            {
                TileLayer[] layers = TileHelper.GetTileLayers();
                bool[] cardinal = new bool[layers.Max(l => (int)l) + 1];
                foreach (TileLayer each in layers)
                    cardinal[(int)each] = TileHelper.CreateTileLocation(each, 0, 0) is CardinalTileLocation;
                CardinalLayers = cardinal;
            }

            return CardinalLayers[(int)layer];
        }

        private sealed class ChunkTiles
        {
            private readonly Dictionary<(TileLayer Layer, int X, int Y), SavedPlacedTileObject> _single = new();

            private readonly Dictionary<(TileLayer Layer, int X, int Y), SortedDictionary<Direction, SavedPlacedTileObject>>
                _cardinal = new();

            /// <returns>True when the placement took a slot something else already held.</returns>
            public bool Put(TileLayer layer, Vector2Int local, SavedPlacedTileObject saved, bool cardinal)
            {
                (TileLayer, int, int) slot = (layer, local.x, local.y);
                if (!cardinal)
                {
                    bool taken = _single.ContainsKey(slot);
                    _single[slot] = saved;
                    return taken;
                }

                if (!_cardinal.TryGetValue(slot, out SortedDictionary<Direction, SavedPlacedTileObject> sides))
                {
                    sides = new SortedDictionary<Direction, SavedPlacedTileObject>();
                    _cardinal[slot] = sides;
                }

                bool sideTaken = sides.ContainsKey(saved.dir);
                sides[saved.dir] = saved;
                return sideTaken;
            }

            // Layer by layer, then x and y, like TileChunk.Save.
            public ISavedTileLocation[] ToSaved()
            {
                IEnumerable<((TileLayer Layer, int X, int Y) Slot, ISavedTileLocation Tile)> single = _single.Select(p =>
                    (p.Key, (ISavedTileLocation)new SavedTileSingleLocation(p.Value, new Vector2Int(p.Key.X, p.Key.Y), p.Key.Layer)));
                IEnumerable<((TileLayer Layer, int X, int Y) Slot, ISavedTileLocation Tile)> cardinal = _cardinal.Select(p =>
                    (p.Key, (ISavedTileLocation)new SavedTileCardinalLocation(p.Value.Values.ToList(),
                        new Vector2Int(p.Key.X, p.Key.Y), p.Key.Layer)));
                return single.Concat(cardinal)
                    .OrderBy(e => e.Slot.Layer).ThenBy(e => e.Slot.X).ThenBy(e => e.Slot.Y)
                    .Select(e => e.Tile)
                    .ToArray();
            }
        }
    }
}
