using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.StructuralDamage;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A skinned part with blend shapes and no bones (an airlock's indicator panels, whose shapes only switch its lights)
    /// drawn as a plain mesh. <see cref="Replace"/> swaps its SkinnedMeshRenderer for a MeshFilter and MeshRenderer on the
    /// same object, showing a copy of the mesh with the weights applied: one copy per set of weights, shared by every part
    /// showing it. A skinned renderer is skinned again every frame and drawn on its own, outside the GPU Resident Drawer:
    /// BoxStation's visible panels cost about 2 ms a frame with the whole station in view (2026-12-14). Weights change
    /// through <see cref="SetWeight"/>, which swaps the copy shown. The mesh's model needs Read/Write, or the part stays
    /// skinned (<see cref="CanReplace"/>).
    /// </summary>
    public sealed class BakedBlendShapes
    {
        [SessionScoped]
        private static readonly Dictionary<(Mesh Source, string Weights), Mesh> Baked = new();

        private readonly MeshFilter _filter;
        private readonly Mesh _source;
        private readonly float[] _weights;

        private BakedBlendShapes(MeshFilter filter, MeshRenderer renderer, Mesh source, float[] weights)
        {
            _filter = filter;
            Renderer = renderer;
            _source = source;
            _weights = weights;
            Show();
        }

        public MeshRenderer Renderer { get; }

        /// <summary>
        /// Whether <paramref name="skinned"/> only has blend shapes, of one frame each, on a mesh it can read. One switched off
        /// stays as it is: only FishNet switches a door's renderers.
        /// </summary>
        public static bool CanReplace(SkinnedMeshRenderer skinned)
        {
            if (skinned == null || !skinned.enabled || skinned.rootBone != null || skinned.bones.Length > 0)
            {
                return false;
            }

            Mesh mesh = skinned.sharedMesh;
            if (mesh == null || !mesh.isReadable || mesh.blendShapeCount == 0)
            {
                return false;
            }

            for (int shape = 0; shape < mesh.blendShapeCount; shape++)
            {
                if (mesh.GetBlendShapeFrameCount(shape) != 1)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Replaces every part of <paramref name="skinned"/> that <see cref="CanReplace"/>, taking it out of the list, and
        /// points <paramref name="door"/>'s doorway clip and damage look at the new renderers. Call it from the door's
        /// Awake: whatever caches renderers later (FishNet's host visibility, the part's Selectable, the power glow)
        /// finds the plain ones. A dedicated server draws nothing and keeps them skinned.
        /// </summary>
        public static List<BakedBlendShapes> ReplaceAll(List<SkinnedMeshRenderer> skinned, Component door)
        {
            List<BakedBlendShapes> baked = new();
            if (skinned == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return baked;
            }

            door.TryGetComponent(out DoorwayClip clip);
            for (int i = skinned.Count - 1; i >= 0; i--)
            {
                SkinnedMeshRenderer part = skinned[i];
                if (!CanReplace(part))
                {
                    continue;
                }

                BakedBlendShapes plain = Replace(part);
                if (clip != null)
                {
                    clip.SwapRenderer(part, plain.Renderer);
                }

                skinned.RemoveAt(i);
                baked.Add(plain);
            }

            // It caches its renderers in Awake, which may already have run.
            if (baked.Count > 0 && door.TryGetComponent(out StructuralIntegrityPresenter presenter))
            {
                presenter.RefreshRenderers();
            }

            return baked;
        }

        /// <summary>Swaps <paramref name="skinned"/> for a plain renderer showing what it showed (see the class).</summary>
        public static BakedBlendShapes Replace(SkinnedMeshRenderer skinned)
        {
            GameObject owner = skinned.gameObject;
            Mesh source = skinned.sharedMesh;
            float[] weights = new float[source.blendShapeCount];
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = skinned.GetBlendShapeWeight(i);
            }

            Material[] materials = skinned.sharedMaterials;
            ShadowCastingMode shadows = skinned.shadowCastingMode;
            bool receiveShadows = skinned.receiveShadows;
            LightProbeUsage lightProbes = skinned.lightProbeUsage;
            ReflectionProbeUsage reflectionProbes = skinned.reflectionProbeUsage;
            Transform probeAnchor = skinned.probeAnchor;
            uint renderingLayers = skinned.renderingLayerMask;
            MotionVectorGenerationMode motionVectors = skinned.motionVectorGenerationMode;
            bool dynamicOccludee = skinned.allowOcclusionWhenDynamic;
            int priority = skinned.rendererPriority;

            // At once: an object holds one renderer. The plain one goes on the same object, so whatever finds the part
            // through its object finds the new renderer.
            Object.DestroyImmediate(skinned);

            MeshFilter filter = owner.AddComponent<MeshFilter>();
            MeshRenderer renderer = owner.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = shadows;
            renderer.receiveShadows = receiveShadows;
            renderer.lightProbeUsage = lightProbes;
            renderer.reflectionProbeUsage = reflectionProbes;
            renderer.probeAnchor = probeAnchor;
            renderer.renderingLayerMask = renderingLayers;
            renderer.motionVectorGenerationMode = motionVectors;
            renderer.allowOcclusionWhenDynamic = dynamicOccludee;
            renderer.rendererPriority = priority;
            return new BakedBlendShapes(filter, renderer, source, weights);
        }

        /// <summary>Sets one blend shape's weight (0-100, as on a SkinnedMeshRenderer) and shows the matching copy.</summary>
        public void SetWeight(int shape, float weight)
        {
            if (shape < 0 || shape >= _weights.Length || Mathf.Approximately(_weights[shape], weight))
            {
                return;
            }

            _weights[shape] = weight;
            Show();
        }

        private void Show()
        {
            _filter.sharedMesh = For(_source, _weights);
        }

        private static Mesh For(Mesh source, float[] weights)
        {
            int[] tenths = new int[weights.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                tenths[i] = Mathf.RoundToInt(weights[i] * 10f);
            }

            (Mesh, string) key = (source, string.Join(",", tenths));
            if (Baked.TryGetValue(key, out Mesh mesh) && mesh != null)
            {
                return mesh;
            }

            mesh = Bake(source, weights);
            Baked[key] = mesh;
            return mesh;
        }

        /// <summary>What a SkinnedMeshRenderer draws for these weights: each shape's one frame, scaled by weight / frame weight.</summary>
        private static Mesh Bake(Mesh source, float[] weights)
        {
            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;
            Vector3[] deltaVertices = new Vector3[vertices.Length];
            Vector3[] deltaNormals = new Vector3[vertices.Length];
            Vector3[] deltaTangents = new Vector3[vertices.Length];
            for (int shape = 0; shape < weights.Length; shape++)
            {
                if (weights[shape] == 0f)
                {
                    continue;
                }

                float amount = weights[shape] / source.GetBlendShapeFrameWeight(shape, 0);
                source.GetBlendShapeFrameVertices(shape, 0, deltaVertices, deltaNormals, deltaTangents);
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] += deltaVertices[i] * amount;
                    if (normals.Length > 0)
                    {
                        normals[i] += deltaNormals[i] * amount;
                    }

                    if (tangents.Length > 0)
                    {
                        Vector3 tangent = deltaTangents[i] * amount;
                        tangents[i] += new Vector4(tangent.x, tangent.y, tangent.z, 0f);
                    }
                }
            }

            Mesh baked = Object.Instantiate(source);
            baked.name = $"{source.name} (baked)";
            baked.ClearBlendShapes();
            baked.vertices = vertices;
            if (normals.Length > 0)
            {
                baked.normals = normals;
            }

            if (tangents.Length > 0)
            {
                baked.tangents = tangents;
            }

            baked.RecalculateBounds();
            return baked;
        }

        /// <summary>A cache, so what it holds is no leak. The copies aren't destroyed: a door still up shows them.</summary>
        [SessionReset(StateScope.Session)]
        private static int ForgetSession()
        {
            Baked.Clear();
            return 0;
        }
    }
}
