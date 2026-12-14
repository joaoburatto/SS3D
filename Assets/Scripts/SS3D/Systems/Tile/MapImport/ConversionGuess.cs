namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// First guesses for a new conversion table row, from the SS13 path alone: which phase it belongs to and how it is
    /// placed. /tg/ and Paradise share these roots. The owner corrects the row afterwards.
    /// </summary>
    public static class ConversionGuess
    {
        // Most specific first: the first prefix that covers the path wins.
        private static readonly (string Prefix, ConversionPhase Phase, MapImportKind Kind)[] Guesses =
        {
            ("/area", ConversionPhase.Areas, MapImportKind.Skip),
            ("/turf/simulated/wall", ConversionPhase.Turf, MapImportKind.Wall),
            ("/turf/closed", ConversionPhase.Turf, MapImportKind.Wall),
            ("/turf", ConversionPhase.Turf, MapImportKind.Floor),
            ("/obj/structure/lattice", ConversionPhase.Turf, MapImportKind.Lattice),
            ("/obj/structure/grille", ConversionPhase.Turf, MapImportKind.Furniture),
            ("/obj/structure/table", ConversionPhase.Turf, MapImportKind.Table),
            ("/obj/structure/girder", ConversionPhase.Turf, MapImportKind.Wall),
            ("/obj/structure/falsewall", ConversionPhase.Turf, MapImportKind.Wall),
            ("/obj/effect/spawner/window", ConversionPhase.Turf, MapImportKind.Window),
            ("/obj/effect/spawner/structure/window", ConversionPhase.Turf, MapImportKind.Window),
            ("/obj/structure/window", ConversionPhase.Doors, MapImportKind.Window),
            ("/obj/machinery/door", ConversionPhase.Doors, MapImportKind.Door),
            ("/obj/structure/cable", ConversionPhase.Cables, MapImportKind.Cable),
            ("/obj/machinery/atmospherics", ConversionPhase.Pipes, MapImportKind.Pipe),
            ("/obj/structure/disposalpipe", ConversionPhase.Disposals, MapImportKind.Disposal),
            ("/obj/structure/disposaloutlet", ConversionPhase.Disposals, MapImportKind.DisposalTerminal),
            ("/obj/machinery/disposal", ConversionPhase.Disposals, MapImportKind.DisposalTerminal),
            ("/obj/machinery/conveyor", ConversionPhase.Disposals, MapImportKind.Disposal),
            ("/obj/machinery/power/apc", ConversionPhase.WallMounts, MapImportKind.Apc),
            ("/obj/machinery/light", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/machinery/alarm", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/machinery/firealarm", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/machinery/camera", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/machinery/button", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/machinery/light_switch", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/machinery/status_display", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/machinery/newscaster", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/machinery/requests_console", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/structure/sign", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/structure/extinguisher_cabinet", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/structure/mirror", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/item/radio/intercom", ConversionPhase.WallMounts, MapImportKind.Light),
            ("/obj/machinery/power/smes", ConversionPhase.Machines, MapImportKind.Smes),
            ("/obj/machinery", ConversionPhase.Machines, MapImportKind.Furniture),
            ("/obj/structure", ConversionPhase.Furniture, MapImportKind.Furniture),
            ("/obj/item", ConversionPhase.Items, MapImportKind.Skip),
            ("/obj/effect/decal", ConversionPhase.Decals, MapImportKind.Skip),
            ("/obj/effect/turf_decal", ConversionPhase.Decals, MapImportKind.Skip),
            ("/obj/effect/landmark", ConversionPhase.Markers, MapImportKind.Skip),
            ("/mob", ConversionPhase.Markers, MapImportKind.Skip),
            ("/obj/effect", ConversionPhase.Markers, MapImportKind.Skip),
        };

        public static ConversionPhase PhaseFor(string path) => Find(path).Phase;

        /// <summary>How the row places its target; <see cref="MapImportKind.Skip"/> when nothing fits yet.</summary>
        public static MapImportKind KindFor(string path) => Find(path).Kind;

        /// <summary>A readable name from the path's last segment: <c>/obj/structure/table_frame</c> → "Table frame".</summary>
        public static string OriginalFor(string path, string iconState)
        {
            if (string.IsNullOrEmpty(path))
                return string.Empty;
            string last = path.TrimEnd('/');
            last = last.Substring(last.LastIndexOf('/') + 1).Replace('_', ' ');
            string name = last.Length == 0 ? path : char.ToUpperInvariant(last[0]) + last.Substring(1);
            return string.IsNullOrEmpty(iconState) ? name : name + " (" + iconState + ")";
        }

        private static (string Prefix, ConversionPhase Phase, MapImportKind Kind) Find(string path)
        {
            foreach ((string Prefix, ConversionPhase Phase, MapImportKind Kind) guess in Guesses)
            {
                if (path != null && Ss13TypeMapEntry.IsPathOrSubtype(path, guess.Prefix))
                    return guess;
            }

            return ("/", ConversionPhase.Items, MapImportKind.Skip);
        }
    }
}
