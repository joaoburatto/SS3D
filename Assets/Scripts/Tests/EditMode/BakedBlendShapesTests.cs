using NUnit.Framework;
using SS3D.Systems.Furniture;
using SS3D.Tests;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// An airlock's indicator panels are blend-shape-only skinned meshes the door turns into plain meshes when it wakes,
    /// sharing one copy per set of weights: as skinned renderers BoxStation's panels cost about 2 ms a frame with the
    /// station in view (systems/furniture.md Pitfalls, 2026-12-14).
    /// </summary>
    public sealed class BakedBlendShapesTests : EditModeTest
    {
        private const string PanelPrefabPath = "Assets/Content/WorldObjects/Structures/Doors/AirlockPanel.prefab";

        private Mesh _mesh;

        [SetUp]
        public void MakeMesh()
        {
            // A quad whose one shape lifts its first corner by a metre at full weight.
            _mesh = new Mesh
            {
                vertices = new[] { Vector3.zero, Vector3.right, Vector3.forward, new Vector3(1f, 0f, 1f) },
                normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up },
                triangles = new[] { 0, 2, 1, 1, 2, 3 },
            };
            _mesh.AddBlendShapeFrame("Lift", 100f, new[] { Vector3.up, Vector3.zero, Vector3.zero, Vector3.zero }, null, null);
        }

        [TearDown]
        public void DestroyMesh()
        {
            Object.DestroyImmediate(_mesh);
        }

        [Test]
        public void Replace_DrawsTheWeightedShape_AsAPlainMeshOnTheSameObject()
        {
            SkinnedMeshRenderer skinned = MakePart(50f);
            GameObject part = skinned.gameObject;

            Assert.That(BakedBlendShapes.CanReplace(skinned), Is.True);
            BakedBlendShapes baked = BakedBlendShapes.Replace(skinned);

            Assert.That(part.GetComponent<SkinnedMeshRenderer>() == null, Is.True);
            Assert.That(baked.Renderer.gameObject, Is.SameAs(part));
            Mesh shown = part.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(shown.blendShapeCount, Is.Zero);
            Assert.That(shown.vertices[0], Is.EqualTo(new Vector3(0f, 0.5f, 0f)));
        }

        [Test]
        public void PartsWithTheSameWeights_ShareOneCopy_AndSetWeightSwapsIt()
        {
            BakedBlendShapes first = BakedBlendShapes.Replace(MakePart(0f));
            BakedBlendShapes second = BakedBlendShapes.Replace(MakePart(0f));
            Mesh resting = Shown(first);

            Assert.That(Shown(second), Is.SameAs(resting));

            second.SetWeight(0, 100f);
            Assert.That(Shown(second), Is.Not.SameAs(resting));
            Assert.That(Shown(second).vertices[0], Is.EqualTo(Vector3.up));

            second.SetWeight(0, 0f);
            Assert.That(Shown(second), Is.SameAs(resting));
        }

        [Test]
        public void AirlockPanel_CanBeDrawnPlain()
        {
            // Needs Read/Write on SS13Airlocks.fbx: without it every panel on the station stays skinned.
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PanelPrefabPath);

            Assert.That(prefab, Is.Not.Null);
            Assert.That(BakedBlendShapes.CanReplace(prefab.GetComponent<SkinnedMeshRenderer>()), Is.True);
        }

        private SkinnedMeshRenderer MakePart(float weight)
        {
            CreateGameObject(out GameObject go);
            SkinnedMeshRenderer skinned = go.AddComponent<SkinnedMeshRenderer>();
            skinned.sharedMesh = _mesh;
            skinned.SetBlendShapeWeight(0, weight);
            return skinned;
        }

        private static Mesh Shown(BakedBlendShapes baked) => baked.Renderer.GetComponent<MeshFilter>().sharedMesh;
    }
}
