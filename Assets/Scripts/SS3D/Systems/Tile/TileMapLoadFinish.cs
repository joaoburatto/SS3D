using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using SS3D.Attributes;
using SS3D.Systems.Tile.Connections;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The last step of <see cref="TileMap.LoadRoutine"/>, spread over frames by time: the host's visibility pass, 1-2 s in one
    /// frame on BoxStation. Without frames (an EditMode load) it runs to the end in one go, like
    /// <see cref="TileMap.RefreshAllHostVisibility"/>. Opening and closing the map editor runs the same pass over frames
    /// (<see cref="RefreshHostVisibilityOverFrames"/>): the sims then no longer catch up on every tick that frame missed.
    /// </summary>
    internal static class TileMapLoadFinish
    {
        // The pass running over frames; a newer one (the editor closed again before it finished) stops it.
        [RoundScoped]
        private static int HostVisibilityRun;

        /// <summary>
        /// The host visibility pass spread over frames, its first share now. Objects far from the camera show or hide a
        /// few frames later.
        /// </summary>
        public static void RefreshHostVisibilityOverFrames(TileMap map) => RunHostVisibility(map, ++HostVisibilityRun).Forget();

        public static IEnumerable<object> HostVisibility(TileMap map, BulkLoadPacer pacer, bool yieldFrames)
        {
            foreach (PlacedTileObject placed in Snapshot(map))
            {
                // A step's object may be gone by the next frame; Unity's null says so.
                if (placed == null)
                    continue;

                placed.RefreshHostVisibility();
                if (pacer.Placed() && yieldFrames)
                    yield return null;
            }
        }

        private static async UniTaskVoid RunHostVisibility(TileMap map, int run)
        {
            foreach (object _ in HostVisibility(map, new BulkLoadPacer(), yieldFrames: true))
            {
                await UniTask.Yield();
                if (run != HostVisibilityRun || map == null)
                    return;
            }
        }

        /// <summary>Stops a pass still running over the last round's map.</summary>
        [SessionReset(StateScope.Round)]
        private static int StopRoundPass()
        {
            HostVisibilityRun++;
            return 0;
        }

        // The map can change between frames, so walk a copy.
        private static List<PlacedTileObject> Snapshot(TileMap map)
        {
            List<PlacedTileObject> all = new();
            foreach (TileChunk chunk in map.GetAllChunks())
                all.AddRange(chunk.GetAllTilePlacedObjects());
            return all;
        }
    }
}
