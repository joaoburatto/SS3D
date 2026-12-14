using System;
using System.Collections.Generic;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// A map's types as a tree of their path folders: /obj → machinery → door → airlock. A folder counts every type
    /// and atom inside it, so a converter can show what a folder holds and convert it all with one row for its path.
    /// </summary>
    public sealed class Ss13TypeFolder
    {
        private static readonly int StatusCount = Enum.GetValues(typeof(CensusStatus)).Length;

        private readonly Dictionary<string, Ss13TypeFolder> _byName = new(StringComparer.Ordinal);
        private readonly List<Ss13TypeFolder> _children = new();
        private readonly List<Ss13TypeCount> _types = new();
        private readonly int[] _atomsByStatus = new int[StatusCount];

        private Ss13TypeFolder(string path, string name, int depth)
        {
            Path = path;
            Name = name;
            Depth = depth;
        }

        /// <summary>The folder's type path, such as /obj/machinery/door; empty for the root.</summary>
        public string Path { get; }

        /// <summary>The last segment: door.</summary>
        public string Name { get; }

        /// <summary>0 for the roots (area, obj, turf, mob), counting down from there.</summary>
        public int Depth { get; }

        /// <summary>Sub-folders, by name.</summary>
        public IReadOnlyList<Ss13TypeFolder> Children => _children;

        /// <summary>The types whose path is this folder's own path, one per icon_state the map sets.</summary>
        public IReadOnlyList<Ss13TypeCount> Types => _types;

        /// <summary>Types inside, this folder's own included.</summary>
        public int TypeCount { get; private set; }

        /// <summary>Atoms inside, this folder's own included.</summary>
        public int AtomCount { get; private set; }

        /// <summary>True when it holds just its own type: a converter shows it as that type, not as a folder.</summary>
        public bool IsLeaf => _children.Count == 0 && _types.Count == 1;

        public int AtomsIn(CensusStatus status) => _atomsByStatus[(int)status];

        /// <summary>The tree of <paramref name="types"/>; its root holds the top folders.</summary>
        public static Ss13TypeFolder Build(IEnumerable<Ss13TypeCount> types)
        {
            Ss13TypeFolder root = new(string.Empty, string.Empty, -1);
            foreach (Ss13TypeCount type in types)
            {
                Ss13TypeFolder folder = root;
                folder.Count(type);
                foreach (string segment in type.Path.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    folder = folder.Child(segment);
                    folder.Count(type);
                }

                folder._types.Add(type);
            }

            root.Sort();
            return root;
        }

        /// <summary>Every type inside, this folder's own first, then each sub-folder's in name order.</summary>
        public IEnumerable<Ss13TypeCount> AllTypes()
        {
            foreach (Ss13TypeCount type in _types)
                yield return type;

            foreach (Ss13TypeFolder child in _children)
            {
                foreach (Ss13TypeCount type in child.AllTypes())
                    yield return type;
            }
        }

        private Ss13TypeFolder Child(string name)
        {
            if (_byName.TryGetValue(name, out Ss13TypeFolder child))
                return child;

            child = new Ss13TypeFolder(Path + "/" + name, name, Depth + 1);
            _byName[name] = child;
            _children.Add(child);
            return child;
        }

        private void Count(Ss13TypeCount type)
        {
            TypeCount++;
            AtomCount += type.Count;
            _atomsByStatus[(int)type.Status] += type.Count;
        }

        private void Sort()
        {
            _children.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach (Ss13TypeFolder child in _children)
                child.Sort();
        }
    }
}
