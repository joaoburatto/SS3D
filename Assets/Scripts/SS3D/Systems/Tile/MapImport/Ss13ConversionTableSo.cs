using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// What replaces what when an SS13 map is converted: SS13 type paths against SS3D tile assets, each row marked
    /// Converted or Placeholder and filed under a <see cref="ConversionPhase"/>, so the map comes in a layer at a time.
    /// Edited in the SS13 map converter (<c>SS3D/Map Import/SS13 Map Converter…</c>) or the Inspector; the converter
    /// reads it through <see cref="ToConfig"/>. Unlike <c>Tools/map_import/ss13_type_map.yaml</c>, it holds asset references, not names,
    /// and has no built-in /tg/ fallbacks: a path no row matches is reported as unmapped.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Map Import/SS13 Conversion Table", fileName = "Ss13ConversionTable")]
    public sealed class Ss13ConversionTableSo : ScriptableObject
    {
        [Tooltip("Tags the import puts on the map, such as experimental_walls for the dual-grid wall set.")]
        [SerializeField]
        private List<string> mapTags = new();

        [SerializeField]
        private List<Ss13ConversionRow> rows = new();

        public List<string> MapTags => mapTags;

        public List<Ss13ConversionRow> Rows => rows;

        /// <summary>
        /// The importer's config for the ticked <paramref name="phases"/>. Rows of other phases still match (they are
        /// reported as later, not unmapped) but place nothing; a row without a target matches and places nothing.
        /// </summary>
        public Ss13TypeMapConfig ToConfig(ICollection<ConversionPhase> phases)
        {
            Ss13TypeMapConfig config = new() { HeuristicFallbacks = false, FromConversionTable = true };
            foreach (string tag in mapTags)
            {
                if (!string.IsNullOrWhiteSpace(tag))
                    config.MapTags.Add(tag.Trim());
            }

            for (int i = 0; i < rows.Count; i++)
            {
                Ss13ConversionRow row = rows[i];
                if (row == null || string.IsNullOrWhiteSpace(row.path))
                    continue;

                bool placesSomething = row.target != null;
                config.Prefixes.Add(new Ss13TypeMapEntry
                {
                    Match = row.path.Trim(),
                    WholeSegments = true,
                    IconState = row.iconState == null ? string.Empty : row.iconState.Trim(),
                    Kind = placesSomething ? row.kind : MapImportKind.Skip,
                    So = placesSomething ? AssetName(row.target) : string.Empty,
                    ExtraSo = placesSomething && row.extra != null ? AssetName(row.extra) : string.Empty,
                    Original = row.original ?? string.Empty,
                    Phase = row.phase,
                    Status = row.status,
                    Note = row.note ?? string.Empty,
                    Later = phases == null || !phases.Contains(row.phase),
                    RowIndex = i,
                });
            }

            config.SortPrefixes();
            return config;
        }

        /// <summary>The name the tile system finds an asset by: its prefab's (<see cref="GenericObjectSo.NameString"/>).</summary>
        public static string AssetName(TileObjectSo asset)
        {
            if (asset == null)
                return string.Empty;
            return asset.PrefabAsset != null ? asset.PrefabAsset.name : asset.name;
        }
    }
}
