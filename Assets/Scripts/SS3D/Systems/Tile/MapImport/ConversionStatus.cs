namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// Whether a row of a <see cref="Ss13ConversionTableSo"/> is done. Saved in the table assets: never renumber.
    /// </summary>
    public enum ConversionStatus
    {
        /// <summary>The SS3D asset is the real counterpart of the SS13 one (or nothing is, as for space).</summary>
        Converted = 0,

        /// <summary>
        /// A stand-in until the right asset exists (a wood floor for a carpet SS3D doesn't have yet), or nothing yet.
        /// The import counts these, so what is still temporary stays listed.
        /// </summary>
        Placeholder = 1,
    }
}
