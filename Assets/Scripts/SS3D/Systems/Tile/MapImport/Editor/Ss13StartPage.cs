using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>What the converter shows before a map is read: open a file, a saved map or a recent one.</summary>
    internal static class Ss13StartPage
    {
        public static void Draw(Action pickFile, Action<Ss13MapConversionSo> openSaved, Action<string> readFile)
        {
            GUILayout.Space(40);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.BeginVertical(Ss13ConverterTheme.SectionBox, GUILayout.Width(460));
            GUILayout.Label("SS13 MAP CONVERTER", Ss13ConverterTheme.Title);
            GUILayout.Label("Reads an SS13 map and writes it as a station template the game loads. No Play Mode.",
                Ss13ConverterTheme.Wrap);
            GUILayout.Space(6);
            if (Ss13ConverterTheme.MainButton("FolderOpen", "Open a .dmm"))
                pickFile();
            GUILayout.Space(4);
            Ss13MapConversionSo saved = Ss13MapConversions.DrawList();
            string recent = Ss13MapConversions.DrawRecent();
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (saved != null)
                openSaved(saved);
            else if (recent != null)
                readFile(recent);
        }
    }
}
