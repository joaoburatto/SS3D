namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>How many types and atoms a group of the converter's list holds, in all and per status.</summary>
    internal sealed class Ss13GroupCount
    {
        public static readonly Ss13GroupCount Empty = new();

        private readonly int[] _atomsByStatus = new int[Ss13ConverterTheme.AllStatuses.Length];

        public int Types { get; private set; }

        public int Atoms { get; private set; }

        public int AtomsIn(CensusStatus status) => _atomsByStatus[(int)status];

        public void Add(Ss13TypeCount type)
        {
            Types++;
            Atoms += type.Count;
            _atomsByStatus[(int)type.Status] += type.Count;
        }
    }
}
