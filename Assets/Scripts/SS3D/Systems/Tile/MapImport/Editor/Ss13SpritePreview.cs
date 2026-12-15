using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Systems.Tile.MapImport.Sources;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// The selected SS13 type's sprite beside the SS3D tile object its row places. The sprite comes from the SS13 checkout
    /// the map sits in (its DM source says which .dmi and state; nothing is copied into the project). The SS3D side draws
    /// the prefab's meshes from the south and above, as SS13 draws its sprites, without running any of its scripts. Drop a
    /// tile object or its prefab on the SS3D side to make it the row's target.
    /// </summary>
    internal sealed class Ss13SpritePreview : IDisposable
    {
        private const float MaxBox = 240f;
        private const int RenderSize = 256;
        private const float ViewPitch = 50f;

        private static readonly string[] DirNames = { "S", "N", "E", "W" };
        private static readonly string[] DirTips = { "South", "North", "East", "West" };
        private static readonly Color Background = new(0.13f, 0.13f, 0.13f);

        // Scanning a codebase's DM source takes a second or two; one scan serves every window until a domain reload.
        private static string ScannedRoot;
        private static DmTypeIcons ScannedIcons;
        private static Dictionary<string, TileObjectSo> TileObjectsByPrefab;
        private static GUIStyle WrappedGrey;

        private readonly Dictionary<string, Sheet> _sheets = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(TileObjectSo, int), Texture2D> _renders = new();
        private readonly List<Part> _parts = new();
        private PreviewRenderUtility _utility;
        private int _dir;
        private int _yaw;

        /// <param name="sourceRoot">The SS13 codebase folder (code/ and icons/); null when there is none.</param>
        /// <param name="link">Makes a dropped tile object the target of the type's row.</param>
        /// <param name="width">The room the inspector has: the two boxes share it, so they never spill out.</param>
        public void Draw(string sourceRoot, Ss13TypeCount type, TileObjectSo target, TileObjectSo extra, Action<TileObjectSo> link,
            float width)
        {
            float box = Mathf.Clamp(Mathf.Floor((width - 24f - 8f) / 2f), 64f, MaxBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical(GUILayout.Width(box));
            Rect spriteBox = GUILayoutUtility.GetRect(box, box, GUILayout.Width(box), GUILayout.Height(box));
            bool found = TryGetSprite(sourceRoot, type, out Sheet sheet, out DmiState state, out string about);
            if (found)
                DrawCell(spriteBox, sheet, state, _dir);
            else
                Placeholder(spriteBox, about);
            Ss13ConverterTheme.Outline(spriteBox, Ss13ConverterTheme.Section);
            GUILayout.Label(new GUIContent(found ? about : "SS13", found ? about : null), Ss13ConverterTheme.Dim);
            EditorGUILayout.BeginHorizontal();
            for (int dir = 0; found && dir < Mathf.Min(4, state.Dirs); dir++)
            {
                if (Ss13ConverterTheme.QuietButton(null, DirNames[dir], DirTips[dir], Ss13ConverterTheme.Text, GUILayout.Width(24)))
                    _dir = dir;

                // The white line under the facing shown.
                Rect last = GUILayoutUtility.GetLastRect();
                if (dir == _dir % state.Dirs)
                    Ss13ConverterTheme.Fill(new Rect(last.x, last.yMax - 2f, last.width, 2f), Ss13ConverterTheme.Active);
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            Rect arrow = GUILayoutUtility.GetRect(24f, box, GUILayout.Width(24f), GUILayout.Height(box));
            Ss13ConverterTheme.DrawIcon(new Rect(arrow.x + 4f, arrow.center.y - 8f, 16f, 16f), "ArrowNarrowRight", Ss13ConverterTheme.TextDim);

            EditorGUILayout.BeginVertical(GUILayout.Width(box));
            Rect targetBox = GUILayoutUtility.GetRect(box, box, GUILayout.Width(box), GUILayout.Height(box));
            DrawTarget(targetBox, target, extra);
            TileObjectSo dropped = Dropped(targetBox);
            if (dropped != null)
                link(dropped);
            Ss13ConverterTheme.Outline(targetBox, DragAndDrop.visualMode == DragAndDropVisualMode.Link && targetBox.Contains(Event.current.mousePosition)
                ? Ss13ConverterTheme.Active
                : Ss13ConverterTheme.Section);
            GUILayout.Label(target != null ? target.name : "nothing placed", Ss13ConverterTheme.Dim);
            EditorGUILayout.BeginHorizontal();
            if (Ss13ConverterTheme.IconButton("Refresh", "Turn the model a quarter", Ss13ConverterTheme.Text))
                _yaw = (_yaw + 1) % 4;
            using (new EditorGUI.DisabledScope(target == null))
            {
                if (Ss13ConverterTheme.IconButton("LocationMarker", "Show the asset in the Project window", Ss13ConverterTheme.Text))
                    EditorGUIUtility.PingObject(target);
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>A small sprite, for a list row or a folder's grid; nothing when it has none.</summary>
        /// <param name="backdrop">Draws the dark box behind it, as the grid does.</param>
        public void DrawThumb(Rect rect, string sourceRoot, Ss13TypeCount type, bool backdrop)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            if (backdrop)
                EditorGUI.DrawRect(rect, Background);
            if (TryGetSprite(sourceRoot, type, out Sheet sheet, out DmiState state, out _))
                DrawCell(rect, sheet, state, 0, false);
        }

        public void Dispose()
        {
            foreach (Sheet sheet in _sheets.Values)
            {
                if (sheet != null)
                    Object.DestroyImmediate(sheet.Texture);
            }

            foreach (Texture2D render in _renders.Values)
            {
                if (render != null)
                    Object.DestroyImmediate(render);
            }

            _sheets.Clear();
            _renders.Clear();
            _utility?.Cleanup();
            _utility = null;
        }

        private bool TryGetSprite(string sourceRoot, Ss13TypeCount type, out Sheet sheet, out DmiState state, out string about)
        {
            sheet = null;
            state = null;
            DmTypeIcons icons = IconsIn(sourceRoot);
            if (icons == null)
            {
                about = "No SS13 codebase for the map (a folder with code/ and icons/). Set it on the map's entry.";
                return false;
            }

            if (!icons.TryResolve(type.Path, out string icon, out string declaredState))
            {
                about = "Its DM source declares no icon.";
                return false;
            }

            sheet = SheetAt(Path.Combine(sourceRoot, icon));
            if (sheet == null)
            {
                about = "Can't read " + icon;
                return false;
            }

            string wanted = type.IconState.Length > 0 ? type.IconState : declaredState;
            state = sheet.Metadata.Find(wanted) ?? sheet.Metadata.Find(string.Empty);
            about = state == null
                ? $"No state \"{wanted}\" in {Path.GetFileName(icon)}"
                : $"{Path.GetFileName(icon)} · {(state.Name.Length == 0 ? "(no state)" : state.Name)}";
            return state != null;
        }

        public static DmTypeIcons IconsIn(string sourceRoot)
        {
            if (string.IsNullOrEmpty(sourceRoot))
                return null;
            if (ScannedRoot == sourceRoot)
                return ScannedIcons;
            if (!Directory.Exists(Path.Combine(sourceRoot, "code")))
                return null;

            try
            {
                EditorUtility.DisplayProgressBar("SS13 Map Converter", "Reading the SS13 codebase's type icons", 0.5f);
                ScannedIcons = DmTypeIcons.Scan(sourceRoot);
                ScannedRoot = sourceRoot;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            return ScannedIcons;
        }

        // Null, cached, when the file is missing or isn't a DMI.
        private Sheet SheetAt(string file)
        {
            if (_sheets.TryGetValue(file, out Sheet sheet))
                return sheet;

            sheet = null;
            if (File.Exists(file))
            {
                byte[] bytes = File.ReadAllBytes(file);
                if (DmiMetadata.TryRead(bytes, out DmiMetadata metadata))
                {
                    Texture2D texture = new(2, 2, TextureFormat.RGBA32, false)
                    {
                        filterMode = FilterMode.Point,
                        wrapMode = TextureWrapMode.Clamp,
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    if (texture.LoadImage(bytes))
                        sheet = new Sheet(texture, metadata);
                    else
                        Object.DestroyImmediate(texture);
                }
            }

            _sheets[file] = sheet;
            return sheet;
        }

        // One sheet cell, as large as fits in whole pixels so it stays crisp.
        private static void DrawCell(Rect box, Sheet sheet, DmiState state, int dir, bool backdrop = true)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            if (backdrop)
                EditorGUI.DrawRect(box, Background);
            RectInt cell = sheet.Metadata.CellRect(DmiMetadata.IconIndex(state, dir), sheet.Texture.width);
            float width = sheet.Texture.width;
            float height = sheet.Texture.height;
            Rect uv = new(cell.x / width, 1f - ((cell.y + cell.height) / height), cell.width / width, cell.height / height);
            float fit = Mathf.Min(box.width / cell.width, box.height / cell.height);
            float scale = fit >= 1f ? Mathf.Floor(fit) : fit;
            Vector2 size = new(cell.width * scale, cell.height * scale);
            GUI.DrawTextureWithTexCoords(new Rect(box.center - (size / 2f), size), sheet.Texture, uv, true);
        }

        private void DrawTarget(Rect box, TileObjectSo target, TileObjectSo extra)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            if (target == null)
            {
                Placeholder(box, "Drop a tile object or its prefab here");
                return;
            }

            EditorGUI.DrawRect(box, Background);
            DrawAsset(box, target);
            if (extra != null)
                DrawAsset(new Rect(box.xMax - 44f, box.yMax - 44f, 40f, 40f), extra);
        }

        public void DrawAsset(Rect rect, TileObjectSo asset)
        {
            Texture2D render = RenderOf(asset);
            if (render != null)
            {
                GUI.DrawTexture(rect, render, ScaleMode.ScaleToFit);
                return;
            }

            Sprite icon = asset.icon;
            if (icon != null)
            {
                Rect pixels = icon.textureRect;
                Texture2D texture = icon.texture;
                Rect uv = new(pixels.x / texture.width, pixels.y / texture.height, pixels.width / texture.width, pixels.height / texture.height);
                GUI.DrawTextureWithTexCoords(rect, texture, uv, true);
                return;
            }

            GUI.Label(rect, asset.name, WrappedGrey ??= new GUIStyle(Ss13ConverterTheme.Wrap) { alignment = TextAnchor.MiddleCenter });
        }

        private Texture2D RenderOf(TileObjectSo asset)
        {
            (TileObjectSo, int) key = (asset, _yaw);
            if (_renders.TryGetValue(key, out Texture2D render))
                return render;

            GameObject prefab = PrefabOf(asset);
            render = prefab != null ? Render(prefab, _yaw * 90f) : null;
            _renders[key] = render;
            return render;
        }

        private Texture2D Render(GameObject prefab, float yaw)
        {
            if (!CollectParts(prefab, out Bounds bounds))
                return null;

            _utility ??= new PreviewRenderUtility();
            Camera camera = _utility.camera;
            camera.fieldOfView = 30f;
            Quaternion view = Quaternion.Euler(ViewPitch, yaw, 0f);
            float radius = Mathf.Max(0.25f, bounds.extents.magnitude);
            float distance = radius / Mathf.Sin(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            camera.transform.SetPositionAndRotation(bounds.center - (view * Vector3.forward * distance), view);
            camera.nearClipPlane = Mathf.Max(0.01f, distance - radius - 0.5f);
            camera.farClipPlane = distance + radius + 0.5f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            _utility.lights[0].intensity = 1.1f;
            _utility.lights[0].transform.rotation = Quaternion.Euler(50f, yaw + 30f, 0f);
            _utility.lights[1].intensity = 0.5f;
            _utility.ambientColor = new Color(0.45f, 0.45f, 0.45f);

            _utility.BeginStaticPreview(new Rect(0, 0, RenderSize, RenderSize));
            foreach (Part part in _parts)
            {
                for (int sub = 0; sub < part.Mesh.subMeshCount && part.Materials.Length > 0; sub++)
                {
                    Material material = part.Materials[Mathf.Min(sub, part.Materials.Length - 1)];
                    if (material != null)
                        _utility.DrawMesh(part.Mesh, part.Matrix, material, sub);
                }
            }

            _utility.Render(true);
            Texture2D texture = _utility.EndStaticPreview();
            texture.hideFlags = HideFlags.HideAndDontSave;
            return texture;
        }

        // The meshes the prefab shows as it is saved: enabled renderers on active objects, the nearest LOD only.
        private bool CollectParts(GameObject prefab, out Bounds bounds)
        {
            _parts.Clear();
            bounds = default;
            HashSet<Renderer> farLods = new();
            foreach (LODGroup group in prefab.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] lods = group.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                {
                    foreach (Renderer renderer in lods[i].renderers)
                        farLods.Add(renderer);
                }
            }

            Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
            bool any = false;
            foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || farLods.Contains(renderer) || !IsActive(renderer.transform) || !TryMeshOf(renderer, out Mesh mesh))
                    continue;

                Matrix4x4 matrix = toRoot * renderer.transform.localToWorldMatrix;
                _parts.Add(new Part(mesh, matrix, renderer.sharedMaterials));
                Bounds part = TransformBounds(mesh.bounds, matrix);
                if (any)
                    bounds.Encapsulate(part);
                else
                    bounds = part;
                any = true;
            }

            return any;
        }

        private static bool TryMeshOf(Renderer renderer, out Mesh mesh)
        {
            mesh = null;
            if (renderer is SkinnedMeshRenderer skinned)
                mesh = skinned.sharedMesh;
            else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter))
                mesh = filter.sharedMesh;
            return mesh != null;
        }

        private static bool IsActive(Transform transform)
        {
            for (Transform at = transform; at != null; at = at.parent)
            {
                if (!at.gameObject.activeSelf)
                    return false;
            }

            return true;
        }

        private static Bounds TransformBounds(Bounds local, Matrix4x4 matrix)
        {
            Bounds world = new(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 offset = new(
                    (corner & 1) == 0 ? -local.extents.x : local.extents.x,
                    (corner & 2) == 0 ? -local.extents.y : local.extents.y,
                    (corner & 4) == 0 ? -local.extents.z : local.extents.z);
                world.Encapsulate(matrix.MultiplyPoint3x4(local.center + offset));
            }

            return world;
        }

        private static GameObject PrefabOf(TileObjectSo asset)
        {
            if (asset.PrefabAsset == null || string.IsNullOrEmpty(asset.PrefabAsset.Id))
                return null;
            return AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(asset.PrefabAsset.Id));
        }

        // A tile object, or a prefab some tile object places, dropped on the box.
        private static TileObjectSo Dropped(Rect box) => DragOver(box, out TileObjectSo dropped) ? dropped : null;

        /// <summary>
        /// Whether a tile object, or a prefab some tile object places, is dragged over <paramref name="box"/>; the drag
        /// then shows a link. <paramref name="dropped"/> is set once it lands there.
        /// </summary>
        public static bool DragOver(Rect box, out TileObjectSo dropped)
        {
            dropped = null;
            Event current = Event.current;
            EventType type = current.type;
            if ((type != EventType.DragUpdated && type != EventType.DragPerform) || !box.Contains(current.mousePosition))
                return false;

            TileObjectSo asset = null;
            foreach (Object dragged in DragAndDrop.objectReferences)
            {
                asset = AsTileObject(dragged);
                if (asset != null)
                    break;
            }

            if (asset == null)
                return false;

            // Use() turns the event's type to Used, so a drop is told by the type read before it: checked after, no drop
            // ever landed (2026-12-15).
            DragAndDrop.visualMode = DragAndDropVisualMode.Link;
            current.Use();
            if (type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                dropped = asset;
            }

            return true;
        }

        private static TileObjectSo AsTileObject(Object dragged)
        {
            if (dragged is TileObjectSo asset)
                return asset;
            if (dragged is not GameObject prefab)
                return null;

            if (TileObjectsByPrefab == null)
            {
                TileObjectsByPrefab = new Dictionary<string, TileObjectSo>(StringComparer.Ordinal);
                foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(TileObjectSo)))
                {
                    TileObjectSo candidate = AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid));
                    if (candidate != null && candidate.PrefabAsset != null && !string.IsNullOrEmpty(candidate.PrefabAsset.Id))
                        TileObjectsByPrefab.TryAdd(candidate.PrefabAsset.Id, candidate);
                }
            }

            string prefabGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab));
            return TileObjectsByPrefab.TryGetValue(prefabGuid, out TileObjectSo found) ? found : null;
        }

        private static void Placeholder(Rect box, string text)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            EditorGUI.DrawRect(box, Background);
            WrappedGrey ??= new GUIStyle(Ss13ConverterTheme.Wrap) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(box.x + 6, box.y, box.width - 12, box.height), text, WrappedGrey);
        }

        private sealed class Sheet
        {
            public Sheet(Texture2D texture, DmiMetadata metadata)
            {
                Texture = texture;
                Metadata = metadata;
            }

            public Texture2D Texture { get; }

            public DmiMetadata Metadata { get; }
        }

        private readonly struct Part
        {
            public Part(Mesh mesh, Matrix4x4 matrix, Material[] materials)
            {
                Mesh = mesh;
                Matrix = matrix;
                Materials = materials;
            }

            public Mesh Mesh { get; }

            public Matrix4x4 Matrix { get; }

            public Material[] Materials { get; }
        }
    }
}
