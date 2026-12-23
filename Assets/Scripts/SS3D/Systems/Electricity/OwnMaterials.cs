using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Rendering.URP;
using SS3D.Systems.Furniture;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// A renderer's own copies of its material slots, for values one object sets at runtime: power glow
    /// (<see cref="EmissiveMaterialSlots"/>), panel indicators (<see cref="ConsumerPowerVisual"/>), door lights. Not
    /// property blocks: a renderer carrying any block leaves the SRP Batcher and draws alone, and BoxStation's 700 doors
    /// drawn that way cost ~8 ms a frame (2026-12-14). A slot a <see cref="DoorwayClip"/> clips already draws that door's
    /// copy, which is used rather than copied again. Added to the renderer's object the first time one of its slots is
    /// asked for; the copies it made go with it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OwnMaterials : MonoBehaviour
    {
        [RoundScoped]
        private static readonly List<Material> Scratch = new(4);

        private readonly List<OwnSlot> _slots = new(2);

        private struct OwnSlot
        {
            public int Index;
            public Material Copy;
            public Material Original;
            public bool Made;
        }

        /// <summary>Whether <paramref name="renderer"/> already draws its own copy of slot <paramref name="index"/>.</summary>
        public static bool Has(Renderer renderer, int index) =>
            renderer != null && renderer.TryGetComponent(out OwnMaterials own) && own.Find(index) >= 0;

        /// <summary>
        /// The material slot <paramref name="index"/> drew before it was copied, else <paramref name="current"/>: read the
        /// slot's own values from it, as the copy holds whatever was last written.
        /// </summary>
        public static Material Original(Renderer renderer, int index, Material current)
        {
            if (renderer == null || !renderer.TryGetComponent(out OwnMaterials own))
            {
                return current;
            }

            int at = own.Find(index);
            return at >= 0 ? own._slots[at].Original : current;
        }

        /// <summary>
        /// <paramref name="renderer"/>'s own copy of slot <paramref name="index"/>, put on the slot the first time; null when
        /// the slot is empty. Runtime objects only: on a prefab asset it would add this component to the asset.
        /// </summary>
        public static Material Slot(Renderer renderer, int index)
        {
            if (renderer == null)
            {
                return null;
            }

            if (!renderer.TryGetComponent(out OwnMaterials own))
            {
                own = renderer.gameObject.AddComponent<OwnMaterials>();
            }

            return own.Get(renderer, index);
        }

        private int Find(int index)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].Index == index)
                {
                    return i;
                }
            }

            return -1;
        }

        private Material Get(Renderer renderer, int index)
        {
            int at = Find(index);
            if (at >= 0)
            {
                return _slots[at].Copy;
            }

            renderer.GetSharedMaterials(Scratch);
            Material current = index >= 0 && index < Scratch.Count ? Scratch[index] : null;
            if (current == null)
            {
                return null;
            }

            OwnSlot slot = new() { Index = index };
            DoorwayClip clip = current.IsKeywordEnabled(DoorwayClipShader.Keyword) ? GetComponentInParent<DoorwayClip>(true) : null;
            if (clip != null && clip.Clips(renderer))
            {
                // The door's copy, which holds its box: DoorwayClip owns it and puts it on the slot too, if it hasn't yet.
                slot.Original = clip.OriginalOf(current);
                slot.Copy = clip.OwnCopy(slot.Original);
            }
            else
            {
                slot.Original = current;
                slot.Copy = new Material(current) { name = current.name + " (" + name + ")" };
                slot.Made = true;
            }

            if (slot.Copy != current)
            {
                Scratch[index] = slot.Copy;
                renderer.SetSharedMaterials(Scratch);
            }

            _slots.Add(slot);
            return slot.Copy;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's copies alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Scratch.Clear();
            return 0;
        }

        private void OnDestroy()
        {
            foreach (OwnSlot slot in _slots)
            {
                if (!slot.Made || slot.Copy == null)
                {
                    continue;
                }

                if (UnityEngine.Application.isPlaying)
                {
                    Destroy(slot.Copy);
                }
                else
                {
                    DestroyImmediate(slot.Copy);
                }
            }

            _slots.Clear();
        }
    }
}
