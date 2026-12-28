"""Blender: blender -b --factory-startup <SS3D-Art>/Assets/Models/Structures/Walls/DualGridWalls.blend
    --python Tools/export_shuttle_bottom.py [-- <repo root>]
Exports the shell under a shuttle's floor (ShuttlePlenum) to Assets/Art/Models/Structures/Floors/ShuttleBottom.fbx.

The blend's 'ShuttleBottom' collection holds the artist's whole-tile pieces ('... I' and '... L'): a skirt down every open
side that slopes in underneath. The game's AdvancedAdjacencyConnector wants 15 shapes, which also tell a filled corner
from an empty one, so each is put together from four quarters: the L's corner where two sides are open, half of the I where
one is, a cut across the corner where only the diagonal tile is missing, and nothing where all three neighbours stand. That
cut is bent from the I, so it always meets the skirts beside it. The T and X pieces are not read.

Blender +Y is north, +X east, as in DualGridWalls.fbx. The blend is not saved.
"""
import re
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

COLLECTION = 'ShuttleBottom'
SHARP_ANGLE = 0.52  # 30 degrees: crisp corners like the hull wall above, marked sharp in the blend or not

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
root = Path(args[0]) if args else Path(__file__).resolve().parents[1]
destination = root / 'Assets/Art/Models/Structures/Floors/ShuttleBottom.fbx'

# Which neighbours each shape has, facing as AdvancedConnector turns it from. tSingleLeft and tSingleRight follow what
# AdjacencyShapeResolver returns, which is the other way round from the connector's tooltips.
SHAPES = {
    'o': '',
    'u': 'N',
    'i': 'N S',
    'lNone': 'N E',
    'lSingle': 'N E NE',
    'tNone': 'S W E',
    'tSingleLeft': 'S W E SE',
    'tSingleRight': 'S W E SW',
    'tDouble': 'S W E SE SW',
    'xNone': 'N E S W',
    'xSingle': 'N E S W NE',
    'xSide': 'N E S W NE NW',
    'xOpposite': 'N E S W NE SW',
    'xTriple': 'N E S W NE NW SW',
    'xQuad': 'N E S W NE SE SW NW',
}

# Each quarter's two sides and its diagonal, turned counterclockwise from the north-east one: (east side, north side).
QUARTERS = [('E', 'N', 'NE'), ('N', 'W', 'NW'), ('W', 'S', 'SW'), ('S', 'E', 'SE')]


def piece(letter):
    found = [obj for obj in bpy.data.collections[COLLECTION].all_objects
        if obj.type == 'MESH' and re.search(rf' {letter}(\.\d+)?$', obj.name)]
    if len(found) != 1:
        raise RuntimeError(f"'{COLLECTION}' should hold one piece ending in ' {letter}', it has {[obj.name for obj in found]}")
    return found[0]


def north_east(letter, turn):
    """The piece turned counterclockwise by quarter turns, cut to the tile's north-east quarter."""
    evaluated = piece(letter).evaluated_get(bpy.context.evaluated_depsgraph_get())
    built = bmesh.new()
    built.from_mesh(evaluated.to_mesh())
    built.transform(Matrix.Rotation(turn * 1.5707963267948966, 4, 'Z'))
    for normal in ((1, 0, 0), (0, 1, 0)):
        bmesh.ops.bisect_plane(built, geom=built.verts[:] + built.edges[:] + built.faces[:], dist=1e-4,
            plane_co=(0, 0, 0), plane_no=normal, clear_inner=True)
    mesh = bpy.data.meshes.new('quarter')
    built.to_mesh(mesh)
    built.free()
    if not mesh.polygons:
        raise RuntimeError(f"Piece '{letter}' has nothing in the quarter taken from it")
    return mesh


def around_notch(north_open):
    """The north skirt's quarter bent across the tile's north-east corner: from the skirt of the tile north to the one east."""
    mesh = north_open.copy()
    for vert in mesh.vertices:
        t, depth, z = vert.co.x * 2.0, vert.co.y, vert.co.z
        vert.co = Vector((depth, 0.5, z)).lerp(Vector((0.5, depth, z)), t)
    return mesh


OUTER = north_east('L', 2)       # its open sides are west and south
NORTH_OPEN = north_east('I', 0)  # it runs east-west
EAST_OPEN = north_east('I', 1)
INNER = around_notch(NORTH_OPEN)


def build(name, neighbours):
    built = bmesh.new()
    for turn, (east, north, corner) in enumerate(QUARTERS):
        if east in neighbours and north in neighbours:
            part = None if corner in neighbours else INNER
        elif east in neighbours:
            part = NORTH_OPEN
        elif north in neighbours:
            part = EAST_OPEN
        else:
            part = OUTER
        if part is None:
            continue
        turned = part.copy()
        turned.transform(Matrix.Rotation(turn * 1.5707963267948966, 4, 'Z'))
        built.from_mesh(turned)
    bmesh.ops.remove_doubles(built, verts=built.verts[:], dist=1e-4)
    for face in built.faces:
        face.material_index = 0

    if not built.faces:
        # TileAdjacencyView skips a missing mesh and keeps the last one, so a tile with no open side needs one: a 1 mm speck
        # facing down.
        built.faces.new([built.verts.new(at) for at in ((0, 0, -0.1), (0, 0.001, -0.1), (0.001, 0, -0.1))])
    built.normal_update()
    for edge in built.edges:
        if len(edge.link_faces) == 2 and edge.calc_face_angle() > SHARP_ANGLE:
            edge.smooth = False

    mesh = bpy.data.meshes.new(name)
    built.to_mesh(mesh)
    built.free()
    mesh.materials.append(shell)
    return mesh


shell = piece('I').material_slots[0].material
shell.name = 'Palette05'
scene = bpy.data.scenes.new('ShuttleBottomExport')
for name, neighbours in SHAPES.items():
    scene.collection.objects.link(bpy.data.objects.new('ShuttleBottom_' + name, build('ShuttleBottom_' + name, neighbours.split())))

bpy.context.window.scene = scene
bpy.ops.object.select_all(action='DESELECT')
for obj in scene.objects:
    obj.select_set(True)
bpy.ops.export_scene.fbx(
    filepath=str(destination), use_selection=True, object_types={'MESH'},
    axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
    use_mesh_modifiers=False, mesh_smooth_type='OFF', use_tspace=False, add_leaf_bones=False,
    bake_anim=False, path_mode='STRIP')
print('EXPORTED', [(obj.name, len(obj.data.polygons)) for obj in scene.objects])
