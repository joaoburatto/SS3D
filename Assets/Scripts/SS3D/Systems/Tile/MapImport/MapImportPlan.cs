using SS3D.Data.Persistence;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Tile.MapImport
{
    public sealed class MapImportPlacement
    {
        public string SoName { get; set; } = string.Empty;

        public Direction Direction { get; set; } = Direction.North;

        /// <summary>
        /// When true, place at <see cref="WorldX"/>/<see cref="WorldZ"/> instead of the cell origin
        /// (SS13 wall mounts sit on the floor tile but SS3D mounts live on the wall tile).
        /// </summary>
        public bool HasWorldOverride { get; set; }

        public int WorldX { get; set; }

        public int WorldZ { get; set; }

        /// <summary>
        /// Place it after the station's shell and only where the build rules take it. Off for the shell and its pipes and
        /// cables, which the plan already lays out. A written template (<see cref="MapImportTemplateWriter"/>) checks nothing.
        /// </summary>
        public bool CheckBuild { get; set; }

        /// <summary>Per-object setup to place it with; null for the prefab's own.</summary>
        public IReadOnlyList<SavedSetupEntry> Setup { get; set; }
    }

    /// <summary>A loose item at its own spot on the tile, as if nothing stood there.</summary>
    public sealed class MapImportItem
    {
        public string SoName { get; set; } = string.Empty;

        public UnityEngine.Vector3 Position { get; set; }

        public float Yaw { get; set; }
    }

    /// <summary>A job's spawn marker.</summary>
    public readonly struct MapImportSpawn
    {
        public string JobName { get; }

        public UnityEngine.Vector3 Position { get; }

        public MapImportSpawn(string jobName, UnityEngine.Vector3 position)
        {
            JobName = jobName;
            Position = position;
        }
    }

    /// <summary>
    /// Planned placements for one BYOND cell (world tile after origin remap).
    /// </summary>
    public sealed class MapImportCellPlan
    {
        public int SourceX { get; set; }

        public int SourceY { get; set; }

        public int WorldX { get; set; }

        public int WorldZ { get; set; }

        public List<MapImportPlacement> Placements { get; } = new List<MapImportPlacement>();
    }

    public sealed class MapImportPlan
    {
        public List<MapImportCellPlan> Cells { get; } = new List<MapImportCellPlan>();

        public int FloorCells { get; set; }

        public int WallCells { get; set; }

        public int WindowCells { get; set; }

        public int DoorCells { get; set; }

        public int CablePlacements { get; set; }

        public int PipePlacements { get; set; }

        public int DisposalPlacements { get; set; }

        public int DisposalTerminalPlacements { get; set; }

        public int VentPlacements { get; set; }

        public int ScrubberPlacements { get; set; }

        public int ApcPlacements { get; set; }

        public int LightPlacements { get; set; }

        public int LatticePlacements { get; set; }

        public int TablePlacements { get; set; }

        public int SmesPlacements { get; set; }

        public int FurniturePlacements { get; set; }

        public int OverlayPlacements { get; set; }

        public int WallMountPlacements { get; set; }

        public List<MapImportItem> Items { get; } = new List<MapImportItem>();

        public List<MapImportSpawn> Spawns { get; } = new List<MapImportSpawn>();

        public int SkippedCells { get; set; }

        public Dictionary<string, int> UnmappedCounts { get; set; } =
            new Dictionary<string, int>();

        /// <summary>The type table was a conversion table, so its entries' phases and statuses mean something.</summary>
        public bool FromConversionTable { get; set; }

        /// <summary>Tags the import puts on the map (<see cref="TileMap.Tags"/>), from the conversion table.</summary>
        public List<string> MapTags { get; } = new List<string>();

        /// <summary>Every entry of the type table, in match order, for the report (unmatched ones included).</summary>
        public List<Ss13TypeMapEntry> Entries { get; } = new List<Ss13TypeMapEntry>();

        /// <summary>How many atoms in the imported cells each entry matched.</summary>
        public Dictionary<Ss13TypeMapEntry, int> EntryCounts { get; } = new Dictionary<Ss13TypeMapEntry, int>();

        /// <summary>Atoms matched by Placeholder entries of the phases being imported: what is still temporary.</summary>
        public int PlaceholderMatches => EntryCounts
            .Where(p => !p.Key.Later && p.Key.Status == ConversionStatus.Placeholder)
            .Sum(p => p.Value);

        /// <summary>Atoms matched by entries whose phase isn't being imported.</summary>
        public int LaterMatches => EntryCounts.Where(p => p.Key.Later).Sum(p => p.Value);
    }

    public readonly struct MapImportBBox
    {
        public int MinX { get; }

        public int MinY { get; }

        public int MaxX { get; }

        public int MaxY { get; }

        public bool Enabled { get; }

        public MapImportBBox(int minX, int minY, int maxX, int maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
            Enabled = true;
        }

        public static MapImportBBox None => default;

        public bool Contains(int x, int y) =>
            !Enabled || (x >= MinX && x <= MaxX && y >= MinY && y <= MaxY);
    }
}
