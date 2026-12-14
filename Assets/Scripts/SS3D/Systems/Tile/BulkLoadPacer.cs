using System.Diagnostics;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Spreads a bulk map load over frames: a frame's share ends after <see cref="FrameBudgetMs"/> of work. A fixed count
    /// alone let a BoxStation-sized load run 60–500 ms frames, or wait on the server's frame rate cap.
    /// </summary>
    public sealed class BulkLoadPacer
    {
        /// <summary>Work per frame before the load yields.</summary>
        public const float FrameBudgetMs = 20f;

        private readonly Stopwatch _frameWatch = new();
        private int _frame = -1;

        /// <summary>Call after each step (a placement); true when the caller should yield before the next one.</summary>
        public bool Placed()
        {
            // The first step after a yield starts the next frame's share.
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                _frameWatch.Restart();
            }

            if (_frameWatch.Elapsed.TotalMilliseconds < FrameBudgetMs)
                return false;

            // A load pumped without frames (EditMode) never sees frameCount move, so restart the share here too.
            _frameWatch.Restart();
            return true;
        }
    }
}
