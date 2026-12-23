using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.Tile.MapImport.Sources;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The saved <see cref="Ss13MapConversionSo"/> entries: one per SS13 map, made the first time the converter reads it,
    /// kept in a git-ignored folder beside the committed conversion tables.
    /// </summary>
    internal static class Ss13MapConversions
    {
        public const string Folder = "Assets/Content/Systems/Tile/MapImport/Local";

        private static List<Ss13MapConversionSo> Cached;

        [InitializeOnLoadMethod]
        private static void ForgetOnProjectChange() => EditorApplication.projectChanged += () => Cached = null;

        /// <summary>A toolbar popup of the saved maps.</summary>
        /// <returns>The map picked, or <paramref name="current"/> when none was.</returns>
        public static Ss13MapConversionSo DrawPicker(Ss13MapConversionSo current)
        {
            List<Ss13MapConversionSo> all = All();
            int index = current != null ? all.IndexOf(current) : -1;
            string[] names = all.Select(entry => entry.name).ToArray();
            int picked = EditorGUILayout.Popup(index, names, GUILayout.Width(130), GUILayout.Height(20));
            return picked != index && picked >= 0 ? all[picked] : current;
        }

        /// <summary>The saved maps as buttons, for the empty window.</summary>
        /// <returns>The one clicked; null when none was.</returns>
        public static Ss13MapConversionSo DrawList()
        {
            List<Ss13MapConversionSo> all = All();
            if (all.Count == 0)
                return null;

            Ss13ConverterTheme.Header("Saved maps");
            Ss13MapConversionSo clicked = null;
            foreach (Ss13MapConversionSo entry in all)
            {
                if (DrawRow("Map", entry.name, entry.DmmPath))
                    clicked = entry;
            }

            return clicked;
        }

        /// <summary>The maps read on this machine that have no saved entry, as buttons, for the empty window.</summary>
        /// <returns>The path clicked; null when none was.</returns>
        public static string DrawRecent()
        {
            List<string> recent = Ss13MapHistory.Paths().Where(path => !All().Exists(entry => SamePath(entry.DmmPath, path))).ToList();
            if (recent.Count == 0)
                return null;

            Ss13ConverterTheme.Header("Recent files");
            string clicked = null;
            foreach (string path in recent)
            {
                if (DrawRow("Clock", Path.GetFileNameWithoutExtension(path), path))
                    clicked = path;
            }

            return clicked;
        }

        /// <summary>The codebase to read sprites from: the entry's, else the folder found above the map.</summary>
        public static string SourceRootOf(Ss13MapConversionSo entry, string dmmPath) =>
            entry != null && !string.IsNullOrEmpty(entry.SourceRoot) && entry.DmmPath == dmmPath
                ? entry.SourceRoot
                : DmTypeIcons.FindSourceRoot(dmmPath);

        /// <summary>The entry for <paramref name="dmmPath"/>: <paramref name="current"/> when it is that map's, else a saved
        /// one, else a new one named after the file.</summary>
        public static Ss13MapConversionSo ForMap(string dmmPath, Ss13MapConversionSo current)
        {
            if (current != null && SamePath(current.DmmPath, dmmPath))
                return current;

            Ss13MapConversionSo saved = All().Find(entry => SamePath(entry.DmmPath, dmmPath));
            if (saved != null)
                return saved;

            EnsureFolder();
            Ss13MapConversionSo created = ScriptableObject.CreateInstance<Ss13MapConversionSo>();
            string path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{Path.GetFileNameWithoutExtension(dmmPath)}.asset");
            AssetDatabase.CreateAsset(created, path);
            Cached = null;
            return created;
        }

        private static bool DrawRow(string icon, string name, string path)
        {
            bool there = File.Exists(path);
            Rect rect = GUILayoutUtility.GetRect(10f, 36f, GUILayout.ExpandWidth(true), GUILayout.Height(36f));
            Ss13ConverterTheme.Fill(rect, rect.Contains(Event.current.mousePosition) ? Ss13ConverterTheme.Pressed : Ss13ConverterTheme.Hover);
            Ss13ConverterTheme.DrawIcon(new Rect(rect.x + 8f, rect.y + 9f, 18f, 18f), icon, there ? Ss13ConverterTheme.Text : Ss13ConverterTheme.Danger);
            GUI.Label(new Rect(rect.x + 34f, rect.y + 1f, rect.width - 40f, 18f), name, Ss13ConverterTheme.Body);
            Color old = GUI.contentColor;
            GUI.contentColor = there ? Color.white : Ss13ConverterTheme.Danger;
            GUI.Label(new Rect(rect.x + 34f, rect.y + 17f, rect.width - 40f, 18f), there ? path : "Missing: " + path, Ss13ConverterTheme.Dim);
            GUI.contentColor = old;
            bool clicked = GUI.Button(rect, new GUIContent(string.Empty, path), GUIStyle.none);
            GUILayout.Space(2);
            return clicked;
        }

        private static List<Ss13MapConversionSo> All()
        {
            if (Cached != null && Cached.All(entry => entry != null))
                return Cached;

            Cached = AssetDatabase.FindAssets("t:" + nameof(Ss13MapConversionSo))
                .Select(guid => AssetDatabase.LoadAssetAtPath<Ss13MapConversionSo>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(entry => entry != null)
                .OrderBy(entry => entry.name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return Cached;
        }

        private static bool SamePath(string a, string b) =>
            !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
            string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

        private static void EnsureFolder()
        {
            if (AssetDatabase.IsValidFolder(Folder))
                return;
            int slash = Folder.LastIndexOf('/');
            AssetDatabase.CreateFolder(Folder.Substring(0, slash), Folder.Substring(slash + 1));
        }
    }
}
