using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The view tools' "Teleport player here" button, in its own strip under the systems views: puts the builder's body
    /// on the tile in the middle of the view; T does the same for the tile under the cursor (<see cref="MapEditorTeleport"/>).
    /// Its own class because <see cref="MapEditorView"/> is over the size cap.
    /// </summary>
    internal static class MapEditorTeleportButton
    {
        public const string Name = "teleport-player";

        /// <summary>Adds the systems views' <paramref name="views"/> strip, then a strip holding the wired button.</summary>
        public static void AddAfter(VisualElement region, VisualElement views, VisualElement strip, Button button)
        {
            region.Add(views);
            button.name = Name;
            button.clicked += MapEditorTeleport.RequestAtViewCentre;
            strip.Add(MapEditorChrome.WithHint(button, "Teleport player here", MapEditorPopoverSide.Right, "T"));
            region.Add(strip);
        }
    }
}
