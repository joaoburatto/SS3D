using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>A tile object an SS13 type could become: its asset name, its layer and the folders it sits in.</summary>
    public readonly struct Ss13MatchCandidate
    {
        public Ss13MatchCandidate(string name, TileLayer layer, string folder)
        {
            Name = name;
            Layer = layer;
            Folder = folder ?? string.Empty;
        }

        public string Name { get; }

        public TileLayer Layer { get; }

        /// <summary>Folders under the tile resources, such as Furniture/Storage/Lockers.</summary>
        public string Folder { get; }
    }

    /// <summary>One conversion the finder proposes: a row at <see cref="Path"/> that becomes <see cref="Target"/>.</summary>
    public sealed class Ss13MatchSuggestion
    {
        public string Path { get; set; }

        public string Target { get; set; }

        public TileLayer Layer { get; set; }

        /// <summary>0 to about 1: how much of the tile object's name and of the SS13 type's last word and name match.</summary>
        public float Score { get; set; }

        /// <summary>Atoms in the map the row would convert.</summary>
        public int Count { get; set; }

        /// <summary>The SS13 type's in-game name, from its codebase.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The words of the tile object's name that matched.</summary>
        public string Matched { get; set; } = string.Empty;

        /// <summary>A tile object that scored the same; empty when none did.</summary>
        public string Tie { get; set; } = string.Empty;

        /// <summary>What the type becomes now through a shorter row's path, and that row's path; empty when unmapped.</summary>
        public string Replaces { get; set; } = string.Empty;

        public string ReplacesRow { get; set; } = string.Empty;

        /// <summary>Subtypes folded into this row because they all matched the same tile object.</summary>
        public int Merged { get; set; }
    }

    /// <summary>
    /// Finds the SS3D tile object an SS13 type most likely becomes, by the words of its path and in-game name against the
    /// words of each tile object's name (AirlockMedicalGlass: airlock, medical, glass). A path word may hold a name word
    /// (emcloset holds closet); an in-game name word must equal one (portable isn't table). Word pairs come from a short
    /// list (closet = locker) and from rows already made: a row that differs from its tile object by one word on each side
    /// teaches that pair (research = science). Wall mounts are proposed at the path above their /directional/ subtypes,
    /// pipes, disposal pipes and cables at their family's path, and siblings that mostly agree at their parent.
    /// </summary>
    public sealed class Ss13MatchFinder
    {
        public const float MinScore = 0.5f;

        /// <summary>How much better a match must be than what a shorter row (or a parent suggestion) already gives.</summary>
        public const float Margin = 0.15f;

        public const float SureScore = 0.9f;

        private static readonly Regex CamelWords = new(@"[A-Z]+(?=[A-Z][a-z])|[A-Z]?[a-z]+|[A-Z]+|\d+", RegexOptions.Compiled);
        private static readonly Regex Separators = new(@"[_\-\s,!:()\[\]]+", RegexOptions.Compiled);

        private static readonly HashSet<string> Noise = new(
            ("obj structure machinery turf simulated effect spawner item directional offset north south east west northeast " +
             "northwest southeast southwest preopen normal reversed autoname on off map hidden visible full the an of type unary " +
             "binary trinary economy random mapping helper alt and with for").Split(' '));

        // Words that say little on their own: a match needs one other word, and an unmatched one costs half.
        private static readonly HashSet<string> Weak = new(
            ("glass steel grey gray dark white black blue red green yellow orange purple cyan small large double fixture tile " +
             "generic basic standard plastic dual grid").Split(' '));

        // Words that name what a thing is: a tile object that doesn't match one the path holds is likely something else.
        private static readonly HashSet<string> KindWords = new(
            ("control console computer frame terminal sign button crate spawner display screen vending closet canister airlock " +
             "chair table bed construct").Split(' '));

        private static readonly (string A, string B)[] Pairs =
        {
            ("closet", "locker"), ("vending", "vendor"), ("vend", "vendor"), ("small", "bulb"), ("gen", "generator"),
            ("research", "science"), ("public", "civilian"), ("mining", "supply"), ("cargo", "supply"), ("qm", "supply"),
            ("toxin", "plasma"), ("n2", "nitrogen"), ("o2", "oxygen"), ("cryo", "cryotube"), ("chem", "chemical"),
            ("tracker", "tracking"), ("stool", "chair"), ("bench", "chair"), ("sofa", "booth"), ("flora", "plant"),
            ("kirbyplant", "plant"), ("firedoor", "firelock"), ("computer", "console"), ("sign", "poster"), ("multi", "double"),
            ("large", "double"),
        };

        // Words a path's own name doesn't carry: SS13's plain light is a tube.
        private static readonly Dictionary<string, string> Hints = new(StringComparer.Ordinal)
        {
            ["/obj/machinery/light"] = "tube",
        };

        private static readonly string[] Families = { "/obj/machinery/atmospherics/pipe", "/obj/structure/disposalpipe", "/obj/structure/cable" };

        private static readonly TileLayer[] Pipes =
            { TileLayer.PipeSurface, TileLayer.PipeMiddle, TileLayer.PipeLeft, TileLayer.PipeRight, TileLayer.PipeManifold };

        private static readonly TileLayer[] Mounted =
            { TileLayer.FurnitureBase, TileLayer.FurnitureTop, TileLayer.WallMountHigh, TileLayer.WallMountLow };

        private readonly List<Candidate> _candidates;
        private readonly Dictionary<string, HashSet<string>> _synonyms = new(StringComparer.Ordinal);
        private readonly List<(string Ss13, string Ss3d, string From)> _learned = new();

        public Ss13MatchFinder(IEnumerable<Ss13MatchCandidate> candidates)
        {
            _candidates = candidates.Select(c => new Candidate(c)).ToList();
            foreach ((string a, string b) in Pairs)
                AddPair(a, b);
        }

        /// <summary>Word pairs taken from rows: the SS13 word, the tile object word and the row's path.</summary>
        public IReadOnlyList<(string Ss13, string Ss3d, string From)> Learned => _learned;

        /// <summary>The path a suggestion's row goes on: above /directional/ and /offset/, or a network's family path.</summary>
        public static string RowPath(string path)
        {
            foreach (string family in Families)
            {
                if (Ss13TypeMapEntry.IsPathOrSubtype(path, family))
                    return family;
            }

            string[] segments = path.Split('/');
            for (int i = 3; i < segments.Length; i++)
            {
                if (segments[i] is "directional" or "offset")
                    return string.Join("/", segments, 0, i);
            }

            return path;
        }

        /// <summary>The tile layers a type's family can become; none for items, effects, mobs and areas.</summary>
        public static IReadOnlyCollection<TileLayer> LayersFor(string path)
        {
            if (Is(path, "/obj/item/kirbyplants"))
                return new[] { TileLayer.FurnitureBase, TileLayer.FurnitureTop };
            if (Is(path, "/obj/item") || Is(path, "/obj/effect") || Is(path, "/mob") || Is(path, "/area") || Is(path, "/turf/space"))
                return Array.Empty<TileLayer>();
            if (Is(path, "/turf"))
                return new[] { TileLayer.Plenum, TileLayer.Turf };
            if (Is(path, "/obj/machinery/door/firedoor"))
                return new[] { TileLayer.Firelock };
            if (Is(path, "/obj/machinery/door"))
                return new[] { TileLayer.Turf, TileLayer.Firelock };
            if (Is(path, "/obj/structure/cable"))
                return new[] { TileLayer.Wire };
            if (Is(path, "/obj/structure/disposalpipe"))
                return new[] { TileLayer.Disposal };
            if (Is(path, "/obj/machinery/atmospherics/pipe"))
                return Pipes;
            if (Is(path, "/obj/machinery/atmospherics"))
                return Pipes.Concat(new[] { TileLayer.FurnitureBase, TileLayer.FurnitureTop }).ToArray();
            return Mounted;
        }

        /// <summary>How the importer places a row that becomes <paramref name="target"/>.</summary>
        public static MapImportKind KindFor(string rowPath, string target, TileLayer layer)
        {
            MapImportKind guess = ConversionGuess.KindFor(rowPath);
            if (target is "Vent" or "Scrubber")
                return target == "Vent" ? MapImportKind.Vent : MapImportKind.Scrubber;

            switch (layer)
            {
                case TileLayer.Wire:
                    return MapImportKind.Cable;
                case TileLayer.Disposal:
                    return MapImportKind.Disposal;
                case TileLayer.Plenum:
                    return MapImportKind.Lattice;
                case TileLayer.PipeSurface:
                case TileLayer.PipeMiddle:
                case TileLayer.PipeLeft:
                case TileLayer.PipeRight:
                case TileLayer.PipeManifold:
                    return Is(rowPath, "/obj/machinery/atmospherics/pipe") ? MapImportKind.Pipe : MapImportKind.Overlay;
                case TileLayer.WallMountHigh:
                case TileLayer.WallMountLow:
                    return guess == MapImportKind.Apc ? MapImportKind.Apc : MapImportKind.Light;
                case TileLayer.Turf:
                    return guess is MapImportKind.Floor or MapImportKind.Wall or MapImportKind.Window or MapImportKind.Door
                        ? guess
                        : MapImportKind.Floor;
                case TileLayer.FurnitureTop:
                case TileLayer.Firelock:
                case TileLayer.GlassPane:
                    return MapImportKind.Overlay;
            }

            if (guess is MapImportKind.Table or MapImportKind.Smes or MapImportKind.DisposalTerminal)
                return guess;
            if (target is "DisposalBin" or "DisposalOutlet")
                return MapImportKind.DisposalTerminal;
            return target == "SMES" ? MapImportKind.Smes : MapImportKind.Furniture;
        }

        public static ConversionPhase PhaseFor(string rowPath, TileLayer layer) =>
            layer is TileLayer.WallMountHigh or TileLayer.WallMountLow ? ConversionPhase.WallMounts : ConversionGuess.PhaseFor(rowPath);

        /// <summary>Takes a word pair from a row whose path and tile object differ by one word each.</summary>
        public void Learn(string path, string target)
        {
            Candidate candidate = _candidates.Find(c => c.Name == target);
            if (candidate == null || string.IsNullOrEmpty(path))
                return;

            List<string> last = LastPieces(path);
            HashSet<string> all = new(Pieces(path));
            List<string> leftSs13 = last.Where(t => !Weak.Contains(t) && !candidate.Base.Any(b => Contains(t, b))).ToList();
            List<string> leftAsset = candidate.Base.Where(b => !Weak.Contains(b) && !all.Any(a => Contains(a, b))).ToList();
            bool anchored = candidate.Base.Any(b => !Weak.Contains(b) && all.Any(a => Contains(a, b)));
            if (leftSs13.Count != 1 || leftAsset.Count != 1 || !anchored || Synonyms(leftSs13[0]).Contains(leftAsset[0]))
                return;

            AddPair(leftSs13[0], leftAsset[0]);
            _learned.Add((leftSs13[0], leftAsset[0], path));
        }

        /// <summary>How well <paramref name="target"/> fits the type; 0 when it doesn't, or isn't a candidate.</summary>
        public float Score(string path, string name, string target)
        {
            Candidate candidate = _candidates.Find(c => c.Name == target);
            return candidate == null ? 0f : Score(new Words(path, name), candidate, out _);
        }

        /// <param name="types">Each SS13 type in the map and its atoms.</param>
        /// <param name="nameOf">The in-game name of a type path; empty when unknown.</param>
        /// <param name="rowFor">The longest row covering a path: its path and the tile object it gives; null when none.</param>
        public List<Ss13MatchSuggestion> Suggest(IEnumerable<(string Path, int Count)> types, Func<string, string> nameOf,
            Func<string, (string Path, string Target)?> rowFor)
        {
            Dictionary<string, Ss13MatchSuggestion> byRow = new(StringComparer.Ordinal);
            HashSet<string> decided = new(StringComparer.Ordinal);
            foreach ((string path, int count) in types)
            {
                string rowPath = RowPath(path);
                (string Path, string Target)? own = rowFor(path);
                if (own.HasValue && own.Value.Path.Length >= rowPath.Length)
                    continue;
                if (byRow.TryGetValue(rowPath, out Ss13MatchSuggestion known))
                {
                    known.Count += count;
                    continue;
                }

                if (!decided.Add(rowPath))
                    continue;

                Ss13MatchSuggestion suggestion = Best(rowPath, nameOf(rowPath) ?? string.Empty, rowFor(rowPath));
                if (suggestion == null)
                    continue;
                suggestion.Count = count;
                byRow[rowPath] = suggestion;
            }

            MergeSiblings(byRow, nameOf, rowFor);
            FoldIntoParents(byRow, nameOf);
            return byRow.Values.OrderByDescending(s => s.Count).ThenBy(s => s.Path, StringComparer.Ordinal).ToList();
        }

        private Ss13MatchSuggestion Best(string rowPath, string name, (string Path, string Target)? current)
        {
            IReadOnlyCollection<TileLayer> layers = LayersFor(rowPath);
            if (layers.Count == 0)
                return null;

            Words words = new(rowPath, name);
            Candidate best = null;
            Candidate second = null;
            float bestScore = 0f;
            float secondScore = 0f;
            string matched = string.Empty;
            foreach (Candidate candidate in _candidates)
            {
                if (!layers.Contains(candidate.Layer))
                    continue;
                float score = Score(words, candidate, out string hit);
                if (score > bestScore)
                {
                    second = best;
                    secondScore = bestScore;
                    best = candidate;
                    bestScore = score;
                    matched = hit;
                }
                else if (score > secondScore)
                {
                    second = candidate;
                    secondScore = score;
                }
            }

            if (best == null || bestScore < MinScore)
                return null;

            // A shorter row that places nothing was left empty on purpose (space, a missing asset).
            if (current.HasValue && string.IsNullOrEmpty(current.Value.Target))
                return null;
            if (current.HasValue &&
                (best.Name == current.Value.Target || bestScore < Score(rowPath, name, current.Value.Target) + Margin))
                return null;

            return new Ss13MatchSuggestion
            {
                Path = rowPath,
                Target = best.Name,
                Layer = best.Layer,
                Score = bestScore,
                Name = name,
                Matched = matched,
                Tie = second != null && bestScore - secondScore < 0.005f ? second.Name : string.Empty,
                Replaces = current?.Target ?? string.Empty,
                ReplacesRow = current?.Path ?? string.Empty,
            };
        }

        // Siblings that mostly agree become one row on their parent, which then covers the rest of its subtypes too.
        private void MergeSiblings(Dictionary<string, Ss13MatchSuggestion> byRow, Func<string, string> nameOf,
            Func<string, (string Path, string Target)?> rowFor)
        {
            foreach (string parent in byRow.Keys.Select(Parent).Distinct().OrderByDescending(Depth).ToList())
            {
                if (Depth(parent) < 4 || byRow.ContainsKey(parent) || rowFor(parent)?.Path == parent)
                    continue;

                List<Ss13MatchSuggestion> kids = byRow.Values.Where(s => Parent(s.Path) == parent).ToList();
                IGrouping<string, Ss13MatchSuggestion> top = kids.GroupBy(s => s.Target).OrderByDescending(g => g.Count()).First();
                int agree = top.Count();
                if (agree < 3 || agree < 0.6f * kids.Count)
                    continue;

                string name = nameOf(parent) ?? string.Empty;
                Ss13MatchSuggestion first = top.OrderByDescending(s => s.Count).First();
                Ss13MatchSuggestion merged = new()
                {
                    Path = parent,
                    Target = top.Key,
                    Layer = first.Layer,
                    Score = Score(parent, name, top.Key),
                    Name = name,
                    Matched = first.Matched,
                    Count = top.Sum(s => s.Count),
                    Merged = agree,
                };
                foreach (Ss13MatchSuggestion kid in top)
                    byRow.Remove(kid.Path);
                byRow[parent] = merged;
            }
        }

        // A subtype keeps its own row only when it fits clearly better than what its nearest suggested parent gives.
        private void FoldIntoParents(Dictionary<string, Ss13MatchSuggestion> byRow, Func<string, string> nameOf)
        {
            foreach (string path in byRow.Keys.OrderByDescending(p => p.Length).ToList())
            {
                Ss13MatchSuggestion child = byRow[path];
                Ss13MatchSuggestion parent = null;
                for (string up = Parent(path); Depth(up) >= 3 && parent == null; up = Parent(up))
                    byRow.TryGetValue(up, out parent);
                if (parent == null)
                    continue;

                if (parent.Target == child.Target || child.Score < Score(path, nameOf(path) ?? string.Empty, parent.Target) + Margin)
                {
                    parent.Count += child.Count;
                    byRow.Remove(path);
                }
            }
        }

        private float Score(Words words, Candidate candidate, out string matchedWords)
        {
            matchedWords = string.Empty;
            bool[] matched = new bool[candidate.Base.Count];
            foreach (KeyValuePair<string, (int From, int To)> joined in candidate.Joined)
            {
                if (!words.Compound.Concat(words.Name).Any(t => Synonyms(t).Contains(joined.Key)))
                    continue;
                for (int i = joined.Value.From; i < joined.Value.To; i++)
                    matched[i] = true;
            }

            for (int i = 0; i < candidate.Base.Count; i++)
            {
                string word = candidate.Base[i];
                matched[i] |= words.Compound.Any(t => Synonyms(t).Any(x => Contains(x, word))) ||
                              words.Name.Any(t => Synonyms(t).Contains(word));
            }

            if (!matched.Any(m => m))
                return 0f;

            float weight = candidate.Base.Sum(b => Weak.Contains(b) ? 0.5f : 1f);
            float hit = candidate.Base.Where((b, i) => matched[i]).Sum(b => Weak.Contains(b) ? 0.5f : 1f);
            List<string> coreHits = words.Core.Where(t => Hits(t, words.Compound.Contains(t), candidate)).ToList();
            if (coreHits.All(t => Weak.Contains(t)))
                return 0f;

            float score = hit / weight * (0.4f + (0.6f * coreHits.Count / words.Core.Count)) + (0.01f * matched.Count(m => m));
            if (words.All.Any(t => KindWords.Contains(t) && !Hits(t, true, candidate)))
                score *= 0.5f;

            matchedWords = string.Join(" · ", candidate.Base.Where((b, i) => matched[i]).Distinct());
            return score;
        }

        private bool Hits(string token, bool compound, Candidate candidate) =>
            Synonyms(token).Any(x => candidate.Targets.Any(y => compound ? Contains(x, y) : x == y));

        private HashSet<string> Synonyms(string token)
        {
            if (_synonyms.TryGetValue(token, out HashSet<string> known))
                return known;
            HashSet<string> alone = new(StringComparer.Ordinal) { token };
            _synonyms[token] = alone;
            return alone;
        }

        private void AddPair(string a, string b)
        {
            Synonyms(a).Add(b);
            Synonyms(b).Add(a);
        }

        // Equal, or one holds the other where the held word is long enough to mean something (emcloset holds closet).
        private static bool Contains(string a, string b) =>
            a == b || (b.Length >= 5 && a.Contains(b)) || (a.Length >= 5 && b.Contains(a));

        private static bool Is(string path, string prefix) => Ss13TypeMapEntry.IsPathOrSubtype(path, prefix);

        private static string Parent(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash <= 0 ? string.Empty : path.Substring(0, slash);
        }

        private static int Depth(string path) => path.Count(c => c == '/');

        private static string Stem(string word) =>
            word.Length > 4 && word.EndsWith("s", StringComparison.Ordinal) &&
            !word.EndsWith("ss", StringComparison.Ordinal) && !word.EndsWith("us", StringComparison.Ordinal) &&
            !word.EndsWith("os", StringComparison.Ordinal)
                ? word.Substring(0, word.Length - 1)
                : word;

        /// <summary>The words of a path segment or a name, lower case, without the ones every path has.</summary>
        private static List<string> WordsOf(string text) =>
            Separators.Split(text.ToLowerInvariant().Replace(".", string.Empty).Replace("'", string.Empty))
                .Where(w => w.Length > 1)
                .Select(Stem)
                .Where(w => !Noise.Contains(w))
                .ToList();

        // Every segment's words, and a segment with underscores also whole (vent_pump: vent, pump, ventpump).
        private static IEnumerable<string> Pieces(string path)
        {
            foreach (string segment in path.Split('/'))
            {
                foreach (string word in WordsOf(segment))
                    yield return word;
                if (segment.IndexOf('_') >= 0)
                    yield return segment.Replace("_", string.Empty).ToLowerInvariant();
            }
        }

        private static List<string> LastPieces(string path)
        {
            string[] segments = path.Split('/');
            for (int i = segments.Length - 1; i >= 0; i--)
            {
                List<string> words = WordsOf(segments[i]);
                if (words.Count > 0)
                    return words;
            }

            return new List<string>();
        }

        /// <summary>An SS13 type's words: those of its path, its last path segment and its in-game name.</summary>
        private readonly struct Words
        {
            public Words(string path, string name)
            {
                All = new HashSet<string>(Pieces(path), StringComparer.Ordinal);
                List<string> named = WordsOf(name ?? string.Empty);
                if (Hints.TryGetValue(path, out string hint))
                    named.AddRange(WordsOf(hint));
                Name = new HashSet<string>(named, StringComparer.Ordinal);
                Compound = new HashSet<string>(All.Where(w => !named.Contains(w)), StringComparer.Ordinal);
                Core = LastPieces(path).Concat(named).ToList();
                if (Core.Count == 0)
                    Core.Add(string.Empty);
            }

            public HashSet<string> All { get; }

            /// <summary>Path words that aren't also words of the name: they may hold a word (emcloset).</summary>
            public HashSet<string> Compound { get; }

            public HashSet<string> Name { get; }

            /// <summary>The last segment's words and the name's: what the type is, as opposed to where it sits.</summary>
            public List<string> Core { get; }
        }

        private sealed class Candidate
        {
            public Candidate(Ss13MatchCandidate source)
            {
                Name = source.Name;
                Layer = source.Layer;
                Base = CamelWords.Matches(source.Name).Select(m => Stem(m.Value.ToLowerInvariant())).ToList();
                for (int from = 0; from < Base.Count; from++)
                {
                    for (int to = from + 2; to <= Base.Count; to++)
                        Joined[string.Concat(Base.Skip(from).Take(to - from))] = (from, to);
                }

                IEnumerable<string> folder = source.Folder.Split('/')
                    .SelectMany(f => CamelWords.Matches(f).Select(m => Stem(m.Value.ToLowerInvariant())))
                    .Where(w => w is not ("variant" or "resource"));
                Targets = new HashSet<string>(Base.Concat(Joined.Keys).Concat(folder), StringComparer.Ordinal);
            }

            public string Name { get; }

            public TileLayer Layer { get; }

            public List<string> Base { get; }

            public Dictionary<string, (int From, int To)> Joined { get; } = new(StringComparer.Ordinal);

            public HashSet<string> Targets { get; }
        }
    }
}
