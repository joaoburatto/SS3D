using SS3D.Core;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// When the gas step begins: in the last frames before its tick, so worker threads run it while the frame draws. The tick then
    /// only takes the result, and one that got no head start (a long frame, a debug step) runs it whole.
    /// </summary>
    internal static class AtmosHeadStart
    {
        public const string AuditStage = "SS3D.Atmos.Tick";

        /// <summary>Whether this frame is one of the last before the tick, and no matter audit counts before it.</summary>
        public static bool IsDue(double secondsToNextTick, double tickDelta)
        {
            // The clock moves by whole network ticks, so the next frame can take it this much further.
            float ahead = Time.deltaTime + (float)tickDelta;
            return !WorldSimSuspension.IsSuspended && secondsToNextTick <= ahead && !MatterAudit.IsDueWithin(AuditStage, ahead);
        }
    }
}
