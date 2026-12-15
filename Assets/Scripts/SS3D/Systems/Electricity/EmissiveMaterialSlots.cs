using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Drives <c>_Lumin</c> / <c>_EmissionColor</c> per material slot, keeping each material's own powered values: a
    /// single value for the whole renderer wrote e.g. <c>Palette</c>'s black emission onto the <c>PaletteEmission</c>
    /// submesh, so multi-material machines never glowed. The values go in the renderer's own copy of the slot
    /// (<see cref="OwnMaterials"/>), made the first time the slot shows anything but its material's values; a property
    /// block would take the renderer off the SRP Batcher (700 unpowered doors on BoxStation, 2026-12-14).
    /// </summary>
    public sealed class EmissiveMaterialSlots
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int LuminId = Shader.PropertyToID("_Lumin");

        private struct Slot
        {
            public Renderer Renderer;
            public int MaterialIndex;
            public float Lumin;
            public Color Emission;
            public bool HasLumin;
            public bool HasEmission;
        }

        private readonly List<Slot> _slots = new();
        private bool _hasApplied;
        private float _lastLuminScale;
        private Color _lastEmission;
        private bool _lastWasOverride;

        public int Count => _slots.Count;

        /// <summary>
        /// Records every material carrying <c>_Lumin</c> or <c>_EmissionColor</c> on <paramref name="renderers"/>.
        /// <paramref name="include"/> can narrow which materials count (e.g. only <c>_EMISSION</c>-keyword ones).
        /// </summary>
        public void Cache(IEnumerable<Renderer> renderers, Func<Material, bool> include = null)
        {
            _slots.Clear();
            _hasApplied = false;
            if (renderers == null)
                return;

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                    continue;

                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    // The powered values are the material's own, not a copy's this already darkened.
                    Material material = OwnMaterials.Original(renderer, i, materials[i]);
                    if (material == null || (include != null && !include(material)))
                        continue;

                    bool hasLumin = material.HasProperty(LuminId);
                    bool hasEmission = material.HasProperty(EmissionColorId);
                    if (!hasLumin && !hasEmission)
                        continue;

                    _slots.Add(new Slot
                    {
                        Renderer = renderer,
                        MaterialIndex = i,
                        Lumin = hasLumin ? material.GetFloat(LuminId) : 0f,
                        Emission = hasEmission ? material.GetColor(EmissionColorId) : Color.black,
                        HasLumin = hasLumin,
                        HasEmission = hasEmission,
                    });
                }
            }
        }

        /// <summary>Each material's powered lumin × <paramref name="luminScale"/>, emission × <paramref name="emissionTint"/>.</summary>
        public void Apply(float luminScale, Color emissionTint) => Write(luminScale, emissionTint, isOverride: false);

        /// <summary>Each material's powered lumin × <paramref name="luminScale"/>; emission replaced by <paramref name="emission"/>.</summary>
        public void ApplyEmissionOverride(float luminScale, Color emission) => Write(luminScale, emission, isOverride: true);

        /// <summary>Shorthand for fully powered (material values) or fully dark.</summary>
        public void ApplyPowered(bool powered) => Apply(powered ? 1f : 0f, powered ? Color.white : Color.black);

        private void Write(float luminScale, Color emission, bool isOverride)
        {
            if (_hasApplied
                && _lastWasOverride == isOverride
                && Mathf.Approximately(_lastLuminScale, luminScale)
                && _lastEmission == emission)
            {
                return;
            }

            _hasApplied = true;
            _lastLuminScale = luminScale;
            _lastEmission = emission;
            _lastWasOverride = isOverride;

            foreach (Slot slot in _slots)
            {
                if (slot.Renderer == null)
                    continue;

                float lumin = slot.Lumin * luminScale;
                Color color = isOverride ? emission : Multiply(slot.Emission, emission);
                // A slot still showing its material's own values needs no copy (every powered machine at load).
                if (!OwnMaterials.Has(slot.Renderer, slot.MaterialIndex)
                    && (!slot.HasLumin || Mathf.Approximately(lumin, slot.Lumin))
                    && (!slot.HasEmission || color == slot.Emission))
                    continue;

                Material material = OwnMaterials.Slot(slot.Renderer, slot.MaterialIndex);
                if (material == null)
                    continue;

                if (slot.HasLumin)
                    material.SetFloat(LuminId, lumin);

                if (slot.HasEmission)
                    material.SetColor(EmissionColorId, color);
            }
        }

        private static Color Multiply(Color a, Color b) => new(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
    }
}
