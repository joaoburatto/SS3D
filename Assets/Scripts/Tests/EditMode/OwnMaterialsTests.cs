using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Tests;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Values one object sets at runtime (power glow, door lights) go in the renderer's own copy of the slot, never a
    /// property block: a block takes the renderer off the SRP Batcher, and BoxStation's 700 doors drew one by one
    /// (systems/furniture.md Pitfalls, 2026-12-14).
    /// </summary>
    public sealed class OwnMaterialsTests : EditModeTest
    {
        private const string DoorwayMaterialPath = "Assets/Content/WorldObjects/World/Materials/PaletteDoorway.mat";

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private readonly List<Material> _materials = new();

        [TearDown]
        public void DestroyMaterials()
        {
            // Edit mode runs no OnDestroy, so the copies are gathered from the renderers.
            foreach (GameObject go in instantiated)
            {
                foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
                {
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        if (material != null && !EditorUtility.IsPersistent(material) && !_materials.Contains(material))
                        {
                            _materials.Add(material);
                        }
                    }
                }
            }

            foreach (Material material in _materials)
            {
                if (material != null)
                {
                    Object.DestroyImmediate(material);
                }
            }

            _materials.Clear();
        }

        [Test]
        public void UnpoweredGlow_GoesInAnOwnCopy_NotABlock()
        {
            MeshRenderer renderer = Renderer(Lit(Color.cyan));
            Material original = renderer.sharedMaterial;
            EmissiveMaterialSlots slots = new();
            slots.Cache(new Renderer[] { renderer });

            slots.ApplyPowered(false);

            AssertNoBlock(renderer);
            Assert.That(renderer.sharedMaterial, Is.Not.SameAs(original), "the slot draws its own copy");
            Assert.That(renderer.sharedMaterial.GetColor(EmissionColorId), Is.EqualTo(Color.black), "dark");
            Assert.That(original.GetColor(EmissionColorId), Is.EqualTo(Color.cyan), "the shared material is untouched");

            slots.Cache(new Renderer[] { renderer });
            slots.ApplyPowered(true);
            Assert.That(renderer.sharedMaterial.GetColor(EmissionColorId), Is.EqualTo(Color.cyan),
                "lit again with the material's own glow, even after caching the darkened copy");
        }

        [Test]
        public void PoweredAtLoad_KeepsTheSharedMaterial()
        {
            MeshRenderer renderer = Renderer(Lit(Color.cyan));
            Material original = renderer.sharedMaterial;
            EmissiveMaterialSlots slots = new();
            slots.Cache(new Renderer[] { renderer });

            slots.ApplyPowered(true);

            Assert.That(renderer.sharedMaterial, Is.SameAs(original), "no copy while the slot shows its material's own values");
            Assert.That(OwnMaterials.Has(renderer, 0), Is.False);
            AssertNoBlock(renderer);
        }

        [Test]
        public void DoorLight_GoesInAnOwnCopy_NotABlock()
        {
            MeshRenderer renderer = Renderer(Lit(Color.black), Lit(Color.black));
            Material other = renderer.sharedMaterials[0];
            Material light = renderer.sharedMaterials[1];
            Color before = light.GetColor(BaseColorId);
            AirlockDoorLight doorLight = new(new Renderer[] { renderer }, null, null, 1);

            doorLight.Paint(AirLockOpener.DoorLightClosingColor);

            AssertNoBlock(renderer);
            Material painted = renderer.sharedMaterials[1];
            Assert.That(painted, Is.Not.SameAs(light), "the light slot draws its own copy");
            // A colour comes back through the linear-space conversion with float drift.
            Assert.That(Vector4.Distance(painted.GetColor(BaseColorId), AirLockOpener.DoorLightClosingColor), Is.LessThan(1e-4f), "painted closing red");
            Assert.That(light.GetColor(BaseColorId), Is.EqualTo(before), "the shared material is untouched");
            Assert.That(renderer.sharedMaterials[0], Is.SameAs(other), "the other slot keeps its material");
        }

        [Test]
        public void ClippedSlot_SharesTheDoorsCopy()
        {
            GameObject door = new("Own materials door");
            instantiated.Add(door);
            DoorwayClip clip = door.AddComponent<DoorwayClip>();
            GameObject leaf = new("Leaf");
            leaf.transform.SetParent(door.transform);
            MeshRenderer renderer = leaf.AddComponent<MeshRenderer>();
            Material doorway = new(AssetDatabase.LoadAssetAtPath<Material>(DoorwayMaterialPath));
            _materials.Add(doorway);
            renderer.sharedMaterial = doorway;
            SerializedObject serialized = new(clip);
            SerializedProperty renderers = serialized.FindProperty("_renderers");
            renderers.arraySize = 1;
            renderers.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            Material own = OwnMaterials.Slot(renderer, 0);

            Assert.That(own, Is.SameAs(clip.OwnCopy(doorway)), "the door's copy, which holds its box, not a second one");
            Assert.That(clip.OwnCopy(own), Is.SameAs(own), "handed its own copy, the clip gives it back rather than copying it");
            Assert.That(renderer.sharedMaterial, Is.SameAs(own));
            Assert.That(OwnMaterials.Original(renderer, 0, own), Is.SameAs(doorway), "the slot's own values are read from the original");
        }

        private static void AssertNoBlock(Renderer renderer)
        {
            MaterialPropertyBlock block = new();
            renderer.GetPropertyBlock(block);
            Assert.That(block.isEmpty, Is.True, "no renderer-wide block");
            for (int i = 0; i < renderer.sharedMaterials.Length; i++)
            {
                renderer.GetPropertyBlock(block, i);
                Assert.That(block.isEmpty, Is.True, "no block on slot " + i);
            }
        }

        private MeshRenderer Renderer(params Material[] materials)
        {
            GameObject go = new("Own materials test");
            instantiated.Add(go);
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            return renderer;
        }

        private Material Lit(Color emission)
        {
            Material material = new(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor(EmissionColorId, emission);
            _materials.Add(material);
            return material;
        }
    }
}
