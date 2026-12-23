using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The SS13 maps the converter read on this machine, newest first. They live in the Editor's preferences, not in the
    /// project: they are this machine's paths, and cleaning or switching the checkout must not lose them.
    /// </summary>
    internal static class Ss13MapHistory
    {
        private const string PrefsKey = "SS3D.MapImport.RecentMaps";
        private const int MaxPaths = 10;

        /// <summary>The map read last; empty before the first.</summary>
        public static string Last => Paths().FirstOrDefault() ?? string.Empty;

        public static List<string> Paths() =>
            EditorPrefs.GetString(PrefsKey, string.Empty).Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        /// <summary>Puts <paramref name="path"/> first, once.</summary>
        public static void Add(string path) => EditorPrefs.SetString(PrefsKey, string.Join("\n", WithNewest(Paths(), path)));

        public static IEnumerable<string> WithNewest(IEnumerable<string> paths, string path) =>
            paths.Where(old => !string.Equals(Plain(old), Plain(path), StringComparison.OrdinalIgnoreCase))
                .Prepend(path)
                .Take(MaxPaths);

        /// <summary>Where the file dialog opens: the folder of <paramref name="path"/>, else of the newest map whose folder
        /// is still there, else empty (the dialog's own choice).</summary>
        public static string FolderFor(string path) =>
            Paths().Prepend(path).Select(FolderOf).FirstOrDefault(Directory.Exists) ?? string.Empty;

        /// <summary>A menu of the maps under <paramref name="button"/>; those no longer on disk are greyed out.</summary>
        public static void ShowMenu(Rect button, string current, Action<string> pick)
        {
            GenericMenu menu = new();
            foreach (string path in Paths())
            {
                // A '/' would open a submenu per folder.
                GUIContent label = new(path.Replace('/', '\\'));
                if (File.Exists(path))
                    menu.AddItem(label, path == current, () => pick(path));
                else
                    menu.AddDisabledItem(new GUIContent(label.text + " (missing)"));
            }

            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Clear history"), false, () => EditorPrefs.DeleteKey(PrefsKey));
            menu.DropDown(button);
        }

        // Path.GetDirectoryName throws on an empty path and on characters no path can hold.
        private static string FolderOf(string path) =>
            string.IsNullOrWhiteSpace(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ? null : Path.GetDirectoryName(path);

        private static string Plain(string path) => path.Replace('\\', '/');
    }
}
