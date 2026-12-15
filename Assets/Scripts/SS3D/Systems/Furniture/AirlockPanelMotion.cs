using System.Collections;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Runs a door's animator only while its panels move, for <see cref="AirLockOpener"/> and the firelock. At rest the
    /// animator is switched off with its state and pose kept: BoxStation's 700 idle door animators cost about 1 ms a frame
    /// while visible (2026-12-14). While moving it animates off-camera too: the solid colliders ride on the animated panels,
    /// so a culled animator leaves an open door physically shut, and a dedicated server never has a camera to un-cull it.
    /// </summary>
    public sealed class AirlockPanelMotion
    {
        /// <summary>
        /// Least seconds a door keeps animating off-camera after a state change. Covers the standard open/close clip
        /// (1.08 s) plus a margin; a door with longer clips keeps animating for those.
        /// </summary>
        public const float MinSeconds = 1.5f;

        /// <summary>Margin past the longest clip before an off-camera door is culled again.</summary>
        public const float Margin = 0.2f;

        private readonly MonoBehaviour _host;
        private readonly Animator _animator;
        private readonly AnimatorCullingMode _resting;
        private readonly float _seconds;
        private Coroutine _timer;
        private bool _moving;
        private bool _posed;

        public AirlockPanelMotion(MonoBehaviour host, Animator animator)
        {
            _host = host;
            _animator = animator;
            _resting = animator.cullingMode;
            _seconds = SecondsFor(animator.runtimeAnimatorController);
            // Switched off between moves, it has to wake in the state and pose it left, not the controller's entry state.
            animator.keepAnimatorStateOnDisable = true;
            animator.writeDefaultValuesOnDisable = false;
        }

        /// <summary>True while the door animates regardless of camera visibility.</summary>
        public bool InMotion => _moving;

        /// <summary>How long a state change animates off-camera: the longest clip plus <see cref="Margin"/>, at least <see cref="MinSeconds"/>.</summary>
        public static float SecondsFor(RuntimeAnimatorController controller)
        {
            float longest = 0f;
            if (controller != null)
            {
                AnimationClip[] clips = controller.animationClips;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null)
                    {
                        longest = Mathf.Max(longest, clips[i].length);
                    }
                }
            }

            return Mathf.Max(MinSeconds, longest + Margin);
        }

        /// <summary>
        /// Wakes the animator before the host sets its state: until the panels settle if the door <paramref name="moved"/>,
        /// else, the first time, for the frames it takes to pose the door as it spawned. Asleep, the animator is off: set
        /// its state only while <see cref="Animator.enabled"/>.
        /// </summary>
        public void Show(bool moved)
        {
            if (moved)
            {
                Wake(_seconds);
            }
            else if (!_posed)
            {
                Wake(0f);
            }
        }

        private void Wake(float seconds)
        {
            if (!_host.isActiveAndEnabled)
            {
                return;
            }

            if (_timer != null)
            {
                _host.StopCoroutine(_timer);
            }

            _posed = true;
            _moving = seconds > 0f;
            _animator.enabled = true;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _timer = _host.StartCoroutine(SleepAfter(seconds));
        }

        private IEnumerator SleepAfter(float seconds)
        {
            // Two frames at least, so the animator evaluates once after waking whenever in the frame that was.
            yield return null;
            yield return null;
            if (seconds > 0f)
            {
                yield return new WaitForSeconds(seconds);
            }

            _animator.cullingMode = _resting;
            _animator.enabled = false;
            _moving = false;
            _timer = null;
        }
    }
}
