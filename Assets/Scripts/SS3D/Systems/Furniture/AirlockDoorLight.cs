using System.Collections.Generic;
using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Paints an airlock's door light, for <see cref="AirLockOpener.SetDoorLightColor"/>: tints the light's material slot
    /// on each renderer in that renderer's own copy of it (<see cref="OwnMaterials"/>: the door's <see cref="DoorwayClip"/>
    /// copy on the leaves, so no extra material), and on a skinned door with an indicator panel sets its blend shapes 1 and
    /// 2 (green while opening, red while closing, both off otherwise). A panel of its own, with no bones, is a plain mesh
    /// while both are off (<see cref="RestingSkin"/>). Not a property block: every door paints its idle light at start, and
    /// the block took all its leaves off the SRP Batcher (BoxStation, 2026-12-14). Presentation only.
    /// </summary>
    public sealed class AirlockDoorLight
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly IReadOnlyList<Renderer> _renderers;
        private readonly IReadOnlyList<SkinnedMeshRenderer> _skinned;
        private readonly List<RestingSkin> _panels = new();
        private readonly int _materialIndex;
        private readonly List<Material> _sharedMaterialsScratch = new(4);
        private int _colorPropertyId;
        private bool _resolved;
        private bool _hasSlot;

        public AirlockDoorLight(IReadOnlyList<Renderer> renderers, IReadOnlyList<SkinnedMeshRenderer> skinned, int materialIndex)
        {
            _renderers = renderers;
            _skinned = skinned;
            _materialIndex = materialIndex;
            for (int i = 0; skinned != null && i < skinned.Count; i++)
            {
                // A door in one skinned mesh moves with its bones, whatever its light does.
                if (skinned[i] == null || skinned[i].bones.Length > 0 || RestingSkin.For(skinned[i]) is not { } panel)
                {
                    continue;
                }

                panel.Rest();
                _panels.Add(panel);
            }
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

            if (_skinned == null)
            {
                return;
            }

            float opening = color == AirLockOpener.DoorLightOpeningColor ? 100f : 0f;
            float closing = color == AirLockOpener.DoorLightClosingColor ? 100f : 0f;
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

            foreach (RestingSkin panel in _panels)
            {
                if (opening > 0f || closing > 0f)
                {
                    panel.Move();
                }
                else
                {
                    panel.Rest();
                }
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
