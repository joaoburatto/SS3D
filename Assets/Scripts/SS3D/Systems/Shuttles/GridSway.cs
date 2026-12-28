using System;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// The slow drift of a grid that nothing holds, so it looks afloat (owner, 2026-12-26). It goes in the plane and about the
    /// vertical only, as a grid does: the deck stays level. All zero is no drift. Pure C#.
    /// </summary>
    [Serializable]
    public struct GridSway
    {
        /// <summary>How long it takes to get going once nothing holds the grid.</summary>
        private const float EaseSeconds = 4f;

        [Tooltip("How far it drifts each way, metres.")]
        [SerializeField] private float _metres;

        [Tooltip("How far it turns each way about its root, degrees.")]
        [SerializeField] private float _degrees;

        [Tooltip("How long one sway takes, seconds. 0 is no sway.")]
        [SerializeField] private float _seconds;

        public GridSway(float metres, float degrees, float seconds)
        {
            _metres = metres;
            _degrees = degrees;
            _seconds = seconds;
        }

        /// <summary>Where a grid on <paramref name="course"/> is, <paramref name="seconds"/> after it was let go.</summary>
        public readonly GridFrame At(in GridFrame course, float seconds)
        {
            if (_seconds <= 0f)
            {
                return course;
            }

            float share = Mathf.SmoothStep(0f, 1f, seconds / EaseSeconds);

            // Three waves that never line up, so it doesn't go round in the same loop.
            Vector3 drift = new(Wave(seconds, 1f, 0f), 0f, Wave(seconds, 1.37f, 0.3f));
            return new GridFrame(course.Position + (drift * (_metres * share)), course.Yaw + (Wave(seconds, 1.71f, 0.6f) * _degrees * share));
        }

        private readonly float Wave(float seconds, float slower, float start) =>
            Mathf.Sin(((seconds / (_seconds * slower)) + start) * 2f * Mathf.PI);
    }
}
