using System.Diagnostics;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Spreads a bulk map load over frames: a frame's share ends after <see cref="TileMap.BulkLoadYieldEveryPlacements"/>
    /// placements or <see cref="FrameBudgetMs"/> of placing, whichever comes first. A fixed count alone let a
    /// BoxStation-sized load run 60–500 ms frames, because a placement costs more as the map fills.
    /// </summary>
    public sealed class BulkLoadPacer
    {
        /// <summary>Placing time per frame before the load yields.</summary>
        public const double FrameBudgetMs = 20.0;

        private readonly Stopwatch _frameWatch = new();
        private readonly int _stepsPerFrame;
        private int _frame = -1;
        private int _placements;

        /// <param name="stepsPerFrame">Steps before a yield whatever the time; <see cref="int.MaxValue"/> paces by time alone.</param>
        public BulkLoadPacer(int stepsPerFrame = TileMap.BulkLoadYieldEveryPlacements) => _stepsPerFrame = stepsPerFrame;

        /// <summary>Counts one placement; true when the caller should yield before the next one.</summary>
        public bool Placed()
        {
            // The first placement after a yield starts the next frame's share.
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                _placements = 0;
                _frameWatch.Restart();
            }

            _placements++;
            if (_placements < _stepsPerFrame && _frameWatch.Elapsed.TotalMilliseconds < FrameBudgetMs)
                return false;

            // A load pumped without frames (EditMode) never sees frameCount move, so restart the share here too.
            _placements = 0;
            _frameWatch.Restart();
            return true;
        }
    }
}
