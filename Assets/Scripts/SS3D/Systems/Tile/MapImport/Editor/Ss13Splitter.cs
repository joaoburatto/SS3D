using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The handles that size the converter's panes: between the list and the inspector (dragging it left widens the
    /// inspector), and across the inspector above the asset grid (dragging it up makes the grid taller).
    /// </summary>
    internal static class Ss13Splitter
    {
        public const float MinWidth = 260f;
        public const float MaxWidth = 720f;

        private static readonly int Hint = "Ss13Splitter".GetHashCode();

        /// <returns>The inspector's new width.</returns>
        public static float Draw(float width)
        {
            Rect handle = GUILayoutUtility.GetRect(6f, 6f, GUILayout.Width(6f), GUILayout.ExpandHeight(true));
            width -= Drag(handle, false);
            return Mathf.Clamp(width, MinWidth, MaxWidth);
        }

        /// <param name="max">The tallest the grid may get, leaving the inspector room.</param>
        /// <returns>The asset grid's new height.</returns>
        public static float DrawAcross(float height, float max)
        {
            Rect handle = GUILayoutUtility.GetRect(6f, 6f, GUILayout.Height(6f), GUILayout.ExpandWidth(true));
            height -= Drag(handle, true);
            return Mathf.Clamp(height, Ss13AssetGrid.MinHeight, Mathf.Max(Ss13AssetGrid.MinHeight, max));
        }

        // How far the handle moved this event, along the axis it moves on.
        private static float Drag(Rect handle, bool across)
        {
            int id = GUIUtility.GetControlID(Hint, FocusType.Passive, handle);
            EditorGUIUtility.AddCursorRect(handle, across ? MouseCursor.ResizeVertical : MouseCursor.ResizeHorizontal);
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
                    float moved = across ? current.delta.y : current.delta.x;
                    GUI.changed = true;
                    current.Use();
                    return moved;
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
                    Rect line = across
                        ? new Rect(handle.x, handle.center.y - 0.5f, handle.width, 1f)
                        : new Rect(handle.center.x - 0.5f, handle.y, 1f, handle.height);
                    Ss13ConverterTheme.Fill(line, live ? Ss13ConverterTheme.Active : Ss13ConverterTheme.Section);
                    break;
                }
            }

            return 0f;
        }
    }
}
