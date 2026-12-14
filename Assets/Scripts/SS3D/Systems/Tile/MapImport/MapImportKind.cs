namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>How an import places a matched SS13 type. Saved in conversion table assets: append only.</summary>
    public enum MapImportKind
    {
        Skip = 0,
        Floor = 1,
        Wall = 2,
        Window = 3,
        Door = 4,
        Cable = 5,
        Pipe = 6,
        Disposal = 7,
        DisposalTerminal = 8,
        Vent = 9,
        Scrubber = 10,
        Apc = 11,
        Light = 12,
        Lattice = 13,
        Table = 14,
        Smes = 15,
        /// <summary>Stands on the furniture base (the dual-grid grille); below SMES, vents, scrubbers and disposals, above tables.</summary>
        Grille = 16,

        /// <summary>
        /// Placed on its tile object's own layer, facing the atom's dir: furniture, machines, lockers. A second object on a
        /// layer the cell already filled is dropped.
        /// </summary>
        Object = 17,
    }
}
