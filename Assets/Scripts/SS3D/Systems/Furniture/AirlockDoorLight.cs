using System.Collections.Generic;
using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Paints an airlock's door light, for <see cref="AirLockOpener.SetDoorLightColor"/>: tints the light's material slot
    /// on each renderer in that renderer's own copy of it (<see cref="OwnMaterials"/>: the door's <see cref="DoorwayClip"/>
    /// copy on the leaves, so no extra material), and on a door with indicator panels sets their blend shapes 1 and 2
    /// (green while opening, red while closing, both off otherwise): on the plain copies the door made of them
    /// (<see cref="BakedBlendShapes"/>), or on a skinned part that stayed skinned. Not a property block: every door paints its
    /// idle light at start, and the block took all its leaves off the SRP Batcher (BoxStation, 2026-12-14). Presentation only.
    /// </summary>
    public sealed class AirlockDoorLight
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly IReadOnlyList<Renderer> _renderers;
        private readonly IReadOnlyList<SkinnedMeshRenderer> _skinned;
        private readonly IReadOnlyList<BakedBlendShapes> _baked;
        private readonly int _materialIndex;
        private readonly List<Material> _sharedMaterialsScratch = new(4);
        private int _colorPropertyId;
        private bool _resolved;
        private bool _hasSlot;

        public AirlockDoorLight(IReadOnlyList<Renderer> renderers, IReadOnlyList<SkinnedMeshRenderer> skinned,
            IReadOnlyList<BakedBlendShapes> baked, int materialIndex)
        {
            _renderers = renderers;
            _skinned = skinned;
            _baked = baked;
            _materialIndex = materialIndex;
        }

        public void Paint(Color color)
        {
            if (_renderers != null)
            {
                Resolve();
                if (_hasSlot && _colorPropertyId != 0)
                {
                    for (int i = 0; i < _renderers.Count; i++)
                    {
                        Material light = OwnMaterials.Slot(_renderers[i], _materialIndex);
                        if (light != null)
                        {
                            light.SetColor(_colorPropertyId, color);
                        }
                    }
                }
            }

            float opening = color == AirLockOpener.DoorLightOpeningColor ? 100f : 0f;
            float closing = color == AirLockOpener.DoorLightClosingColor ? 100f : 0f;
            if (_baked != null)
            {
                for (int i = 0; i < _baked.Count; i++)
                {
                    _baked[i].SetWeight(1, opening);
                    _baked[i].SetWeight(2, closing);
                }
            }

            if (_skinned == null)
            {
                return;
            }

            for (int i = 0; i < _skinned.Count; i++)
            {
                SkinnedMeshRenderer skinnedRenderer = _skinned[i];
                if (skinnedRenderer == null)
                {
                    continue;
                }

                skinnedRenderer.SetBlendShapeWeight(1, opening);
                skinnedRenderer.SetBlendShapeWeight(2, closing);
            }
        }

        /// <summary>Finds the colour property on the light slot's material, once (reading sharedMaterials allocates).</summary>
        private void Resolve()
        {
            if (_resolved)
            {
                return;
            }

            _resolved = true;
            for (int i = 0; i < _renderers.Count; i++)
            {
                Renderer renderer = _renderers[i];
                if (renderer == null)
                {
                    continue;
                }

                _sharedMaterialsScratch.Clear();
                renderer.GetSharedMaterials(_sharedMaterialsScratch);
                if (_materialIndex >= _sharedMaterialsScratch.Count)
                {
                    continue;
                }

                Material material = _sharedMaterialsScratch[_materialIndex];
                if (material == null)
                {
                    continue;
                }

                if (material.HasProperty(BaseColorId))
                {
                    _hasSlot = true;
                    _colorPropertyId = BaseColorId;
                    return;
                }

                if (material.HasProperty(ColorId))
                {
                    _hasSlot = true;
                    _colorPropertyId = ColorId;
                    return;
                }
            }
        }
    }
}
