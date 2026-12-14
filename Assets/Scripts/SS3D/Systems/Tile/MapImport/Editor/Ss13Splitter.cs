using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>The handle between the converter's list and its inspector: dragging it left widens the inspector.</summary>
    internal static class Ss13Splitter
    {
        public const float MinWidth = 260f;
        public const float MaxWidth = 720f;

        private static readonly int Hint = "Ss13Splitter".GetHashCode();

        /// <returns>The inspector's new width.</returns>
        public static float Draw(float width)
        {
            Rect handle = GUILayoutUtility.GetRect(6f, 6f, GUILayout.Width(6f), GUILayout.ExpandHeight(true));
            int id = GUIUtility.GetControlID(Hint, FocusType.Passive, handle);
            EditorGUIUtility.AddCursorRect(handle, MouseCursor.ResizeHorizontal);
            Event current = Event.current;
            switch (current.GetTypeForControl(id))
            {
                case EventType.MouseDown when current.button == 0 && handle.Contains(current.mousePosition):
                {
                    GUIUtility.hotControl = id;
                    current.Use();
                    break;
                }

                case EventType.MouseDrag when GUIUtility.hotControl == id:
                {
                    width = Mathf.Clamp(width - current.delta.x, MinWidth, MaxWidth);
                    GUI.changed = true;
                    current.Use();
                    break;
                }

                case EventType.MouseUp when GUIUtility.hotControl == id:
                {
                    GUIUtility.hotControl = 0;
                    current.Use();
                    break;
                }

                case EventType.Repaint:
                {
                    bool live = GUIUtility.hotControl == id || handle.Contains(current.mousePosition);
                    Ss13ConverterTheme.Fill(new Rect(handle.center.x - 0.5f, handle.y, 1f, handle.height),
                        live ? Ss13ConverterTheme.Active : Ss13ConverterTheme.Section);
                    break;
                }
            }

            return Mathf.Clamp(width, MinWidth, MaxWidth);
        }
    }
}
