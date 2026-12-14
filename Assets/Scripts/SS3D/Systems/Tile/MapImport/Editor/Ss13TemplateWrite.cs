using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.Tile.MapImport.Dmm;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The SS13 Map Converter's Write: the read map, converted with a table's ticked phases, saved as a station template,
    /// plus the conversion CSV beside the .dmm.
    /// </summary>
    internal static class Ss13TemplateWrite
    {
        /// <returns>What it wrote and where, or why it failed, for the window to show.</returns>
        public static string Write(DmmMap dmm, string dmmPath, Ss13TypeMapConfig config, string templateName, int z, bool centre)
        {
            string file = MapImportTemplateWriter.PathOf(templateName);
            try
            {
                EditorUtility.DisplayProgressBar("SS13 Map Converter", "Converting", 0.4f);
                MapImportPlan plan = MapImportPlanner.Build(dmm, new Ss13TypeMapper(config), MapImportBBox.None, z);
                Dictionary<string, TileObjectSo> assets = TileAssetsByName();
                MapImportWriteResult result = new();
                Vector2Int offset = centre ? MapImportCentring.OffsetFor(dmm, z) : Vector2Int.zero;
                SavedTileMap saved = MapImportTemplateWriter.Build(plan, templateName,
                    name => assets.TryGetValue(name, out TileObjectSo asset) ? asset : null, result, offset);

                EditorUtility.DisplayProgressBar("SS13 Map Converter", "Writing " + Path.GetFileName(file), 0.8f);
                if (!MapImportTemplateWriter.TryWrite(templateName, MapImportTemplateWriter.ToEnvelope(saved, plan.MapTags)))
                    return "Could not write " + file;

                string report = Path.Combine(Path.GetDirectoryName(dmmPath) ?? string.Empty,
                    Path.GetFileNameWithoutExtension(dmmPath) + ".conversion.csv");
                MapImportReport.WriteConversionCsv(report, plan);
                return Describe(file, report, result, plan, offset);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return "Write failed: " + exception.Message;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static string Describe(string file, string report, MapImportWriteResult result, MapImportPlan plan, Vector2Int offset)
        {
            string missing = result.MissingAssets.Count == 0
                ? string.Empty
                : "\nMissing SS3D assets: " + string.Join(", ", result.MissingAssets.Select(p => p.Key + " ×" + p.Value));
            string notWritten = plan.Items.Count + plan.Spawns.Count == 0
                ? string.Empty
                : $"\nNot written: {plan.Items.Count:N0} loose items and {plan.Spawns.Count:N0} spawn points. Only the Play Mode import places them.";
            string moved = offset == Vector2Int.zero ? string.Empty : $", moved by ({offset.x}, {offset.y}) to centre it";
            return $"Wrote {result.Written:N0} tile objects in {result.Chunks} chunks to {file}{moved}" +
                   $"\nPlaceholders placed: {plan.PlaceholderMatches:N0}. Report: {report}" + missing + notWritten +
                   "\nLoad it in game: Map Editor → Load → " + Path.GetFileNameWithoutExtension(file) + ".";
        }

        private static Dictionary<string, TileObjectSo> TileAssetsByName()
        {
            Dictionary<string, TileObjectSo> byName = new(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(TileObjectSo)))
            {
                TileObjectSo asset = AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null)
                    byName.TryAdd(Ss13ConversionTableSo.AssetName(asset), asset);
            }

            return byName;
        }
    }
}
