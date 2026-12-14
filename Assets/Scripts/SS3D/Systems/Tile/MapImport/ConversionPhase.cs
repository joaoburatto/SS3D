namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// The step of an SS13 map conversion a row of a <see cref="Ss13ConversionTableSo"/> belongs to. A DMM's object layer
    /// holds cables, pipes, furniture and items all together; the importer brings in only the phases ticked, so each
    /// layer can be checked on its own. Saved in the table assets: append only, never renumber.
    /// </summary>
    public enum ConversionPhase
    {
        /// <summary>Floors, walls, windows and grilles, lattices and catwalks, girders, tables.</summary>
        Turf = 1,
        Doors = 2,
        Cables = 3,
        Pipes = 4,
        Disposals = 5,
        WallMounts = 6,
        Furniture = 7,
        Machines = 8,
        Items = 9,
        Decals = 10,
        Areas = 11,

        /// <summary>Spawn points, creatures, starting air and other map markers.</summary>
        Markers = 12,
    }
}
