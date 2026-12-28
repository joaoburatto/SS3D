"""Blender: blender -b <kit.blend> --python Tools/export_dual_grid_walls.py

Exports the dual-grid wall quarters that Tools/split_wall_quarters.py made (its 'Dual Grid Quarters' kit row:
the frame of every quarter and, for glass, its pane, plus the glass panel's floor and the grille's whole-tile pieces)
to Assets/Art/Models/Structures/Walls/DualGridWalls.fbx, one mesh per piece named after it without the DG_ prefix
(Steel_Q_EdgeE, Glass_Q_EdgeE_Pane, GlassPanel_Floor, Grille_Tile_L, ...). Each mesh keeps its pivot at the tile
centre; a quarter lies in the tile's north-east quadrant. The axes are baked so Unity reads +X east, +Z north and +Y
up, like SteelWalls.fbx.

The shuttle's wall and window are cut here again from their whole pieces (split_wall_quarters.hull_kit), so edit those, save and
export; the blend's own cut copies follow at the next split. A cut copy you edited by hand is exported as it is.

Unity side: DualGridWallPrefabRecipe (SS3D -> Construction -> Run Content Prefab Recipes) loads these by name into the
DualGridWallKit assets (SS3D.Systems.Tile.Connections.DualGrid).
"""
import sys
from pathlib import Path

import bpy

KIT_COLLECTION = 'Dual Grid Quarters'
PREFIX = 'DG_'

root = Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Structures/Walls/DualGridWalls.fbx'

sys.dont_write_bytecode = True
sys.path.insert(0, str(root / 'Tools'))
import split_wall_quarters as split  # noqa: E402

for kit_name in sorted(split.HULL_KITS):
    spec = split.KITS[kit_name]
    missing = sorted(name for name in split.source_names(spec) if name not in bpy.data.objects)
    if missing:
        raise RuntimeError(f"The blend has no {', '.join(missing)}: reload the latest one from SS3D-Art")
    quarters, frame_materials, pane_materials = split.hull_kit(kit_name)
    cuts = {}
    for quarter, (frame, pane) in quarters.items():
        name = f'{PREFIX}{kit_name}_{quarter}'
        cuts[name] = split.finish_mesh(frame, split.TEMP + quarter, frame_materials)
        if pane is not None:
            cuts[name + '_Pane'] = split.finish_mesh(pane, split.TEMP + quarter + '_Pane', pane_materials)
    kept = split.hand_edited(cuts)
    if kept:
        print('Kept your hand-edited quarters:', ', '.join(sorted(kept)))
    for name, fresh in cuts.items():
        if name in kept:
            bpy.data.meshes.remove(fresh)
            continue
        old = bpy.data.meshes[name]
        old.user_remap(fresh)
        bpy.data.meshes.remove(old)
        fresh.name = name

kit = bpy.data.collections[KIT_COLLECTION]
parts = {}
for obj in kit.objects:
    for part in [obj] + list(obj.children):
        if part.type == 'MESH' and part.data.name.startswith(PREFIX):
            parts.setdefault(part.data.name, part)
depsgraph = bpy.context.evaluated_depsgraph_get()
meshes = []
for name, part in parts.items():
    mesh = part.data
    if part.modifiers:  # such as Smooth by Angle
        mesh = bpy.data.meshes.new_from_object(part.evaluated_get(depsgraph), depsgraph=depsgraph)
        part.data.name = split.TEMP + name
        mesh.name = name
    meshes.append(mesh)

scene = bpy.data.scenes.new('DualGridExport')
for mesh in meshes:
    obj = bpy.data.objects.new(mesh.name[len(PREFIX):], mesh)
    scene.collection.objects.link(obj)

window = bpy.context.window
window.scene = scene
bpy.ops.object.select_all(action='DESELECT')
for obj in scene.objects:
    obj.select_set(True)
bpy.ops.export_scene.fbx(
    filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
    use_mesh_modifiers=False, mesh_smooth_type='OFF', use_tspace=False, add_leaf_bones=False,
    bake_anim=False, path_mode='STRIP')
print('EXPORTED', len(meshes), 'meshes to', destination.relative_to(root))
