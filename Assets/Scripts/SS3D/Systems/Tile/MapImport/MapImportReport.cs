using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>
    /// The import's "what replaced what" CSV, written beside the DMM: one line per type table entry (with how many
    /// atoms it matched, unmatched entries included) and one per unmapped path. Status is converted, placeholder,
    /// later (its phase wasn't imported) or unmapped.
    /// </summary>
    public static class MapImportReport
    {
        public const string Header = "phase,status,original,path,icon_state,count,ss3d,extra,note";

        public static string WriteConversionCsv(string path, MapImportPlan plan)
        {
            File.WriteAllText(path, BuildConversionCsv(plan));
            return path;
        }

        public static string BuildConversionCsv(MapImportPlan plan)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(Header);

            IEnumerable<Ss13TypeMapEntry> entries = plan.FromConversionTable
                ? plan.Entries.OrderBy(e => (int)e.Phase).ThenByDescending(e => CountOf(plan, e))
                : plan.Entries.OrderByDescending(e => CountOf(plan, e));

            foreach (Ss13TypeMapEntry entry in entries)
            {
                AppendRow(sb,
                    plan.FromConversionTable ? entry.Phase.ToString() : string.Empty,
                    StatusOf(entry),
                    entry.Original,
                    entry.Match,
                    entry.IconState,
                    CountOf(plan, entry).ToString(),
                    string.IsNullOrEmpty(entry.So) ? "nothing" : entry.So,
                    entry.ExtraSo,
                    entry.Note);
            }

            foreach (KeyValuePair<string, int> pair in plan.UnmappedCounts.OrderByDescending(p => p.Value))
            {
                AppendRow(sb, string.Empty, "unmapped", string.Empty, pair.Key, string.Empty, pair.Value.ToString(),
                    string.Empty, string.Empty, string.Empty);
            }

            return sb.ToString();
        }

        public static string StatusOf(Ss13TypeMapEntry entry)
        {
            if (entry.Later)
                return "later";
            return entry.Status == ConversionStatus.Placeholder ? "placeholder" : "converted";
        }

        private static int CountOf(MapImportPlan plan, Ss13TypeMapEntry entry) =>
            plan.EntryCounts.TryGetValue(entry, out int count) ? count : 0;

        private static void AppendRow(StringBuilder sb, params string[] fields)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0)
                    sb.Append(',');
                sb.Append(Escape(fields[i]));
            }

            sb.AppendLine();
        }

        private static string Escape(string field)
        {
            if (string.IsNullOrEmpty(field))
                return string.Empty;
            if (field.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0)
                return field;
            return "\"" + field.Replace("\"", "\"\"") + "\"";
        }
    }
}
