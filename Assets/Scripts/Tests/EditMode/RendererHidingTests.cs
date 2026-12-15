using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using SS3D.Rendering.URP;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="RendererHiding"/> at station scale: BoxStation hides about 20,000 plenums under its floors.
    /// </summary>
    public sealed class RendererHidingTests
    {
        private const int Below = 3000;
        private const int Above = 9000;

        private readonly List<GameObject> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject created in _created)
            {
                if (created != null)
                    Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        [Test]
        public void HidingStaysCheapPastThePruneThreshold()
        {
            List<Renderer> renderers = new(Below + Above);
            for (int i = 0; i < Below + Above; i++)
            {
                GameObject go = new("Hidden " + i, typeof(MeshRenderer));
                _created.Add(go);
                renderers.Add(go.GetComponent<MeshRenderer>());
            }

            try
            {
                double belowPerHide = TimePerHide(renderers, 0, Below);
                double abovePerHide = TimePerHide(renderers, Below, Below + Above);

                // A prune on every hide past the threshold scanned the whole registry each time: hundreds of
                // times the cost of a hide below it. Pruning when the registry doubles keeps it a few times at most.
                Assert.Less(abovePerHide, (belowPerHide * 20) + 0.002,
                    $"a hide past the prune threshold took {abovePerHide:F4} ms, below it {belowPerHide:F4} ms");
                Assert.IsTrue(renderers.TrueForAll(r => r.forceRenderingOff));
            }
            finally
            {
                foreach (Renderer renderer in renderers)
                    RendererHiding.Set(renderer, RendererHiding.Reason.UnderfloorCover, false);
            }
        }

        [Test]
        public void ShowingAgainClearsOnlyItsOwnReason()
        {
            GameObject go = new("Hidden twice", typeof(MeshRenderer));
            _created.Add(go);
            Renderer renderer = go.GetComponent<MeshRenderer>();

            RendererHiding.Set(renderer, RendererHiding.Reason.UnderfloorCover, true);
            RendererHiding.Set(renderer, RendererHiding.Reason.OutOfSight, true);
            RendererHiding.Set(renderer, RendererHiding.Reason.UnderfloorCover, false);

            Assert.IsTrue(renderer.forceRenderingOff, "still out of sight");
            RendererHiding.Set(renderer, RendererHiding.Reason.OutOfSight, false);
            Assert.IsFalse(renderer.forceRenderingOff);
        }

        private static double TimePerHide(List<Renderer> renderers, int from, int to)
        {
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = from; i < to; i++)
                RendererHiding.Set(renderers[i], RendererHiding.Reason.UnderfloorCover, true);
            return watch.Elapsed.TotalMilliseconds / (to - from);
        }
    }
}
