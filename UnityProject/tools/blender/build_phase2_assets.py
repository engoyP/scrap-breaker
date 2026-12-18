"""Build Phase 2 high-detail Cold Night Sci-Fi Industrial .glb assets in Blender 5.3 headless."""
import json
import math
from pathlib import Path
import bpy
from mathutils import Vector

PROJECT = Path(__file__).resolve().parents[2]
ART = PROJECT / "Assets/_Project/Art"
PALETTE_JSON = PROJECT.parent / "ArtAudio/textures/palette_map.json"
entries = json.loads(PALETTE_JSON.read_text(encoding="utf-8-sig"))["entries"]
UV = {p["index"]: p["uvCenter"] for p in entries}

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.scene.unit_settings.system = 'METRIC'

material = bpy.data.materials.new("ColdNight")
material.use_nodes = True
nodes = material.node_tree.nodes
links = material.node_tree.links
bsdf = nodes.get("Principled BSDF")
img_a = nodes.new("ShaderNodeTexImage")
img_a.image = bpy.data.images.load(str(ART / "Textures/palette_albedo_512.png"))
img_a.interpolation = "Closest"
links.new(img_a.outputs[0], bsdf.inputs["Base Color"])

pieces = []


def apply_bevel_and_uv(color_idx, angles=(0, 0, 0), bevel_scale=0.085):
    obj = bpy.context.object
    obj.rotation_euler = tuple(map(math.radians, angles))
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    dims = obj.dimensions
    min_dim = max(0.008, min(d for d in dims if d > 0.0001))
    b_width = max(0.004, min(0.028, min_dim * bevel_scale))
    bevel = obj.modifiers.new("Bevel", "BEVEL")
    bevel.width = b_width
    bevel.segments = 2
    bevel.use_clamp_overlap = True
    bevel.angle_limit = math.radians(32)
    bpy.ops.object.modifier_apply(modifier=bevel.name)
    mesh = obj.data
    for poly in mesh.polygons:
        poly.use_smooth = True
    layer = mesh.uv_layers.active or mesh.uv_layers.new()
    u, v = UV[color_idx]
    for loop in layer.data:
        loop.uv = (u, v)
    mesh.materials.append(material)
    pieces.append(obj)


def box(color, pos, size, angles=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=pos)
    bpy.context.object.scale = size
    apply_bevel_and_uv(color, angles)


def cyl(color, pos, r, depth, axis="z", sides=16, angles=None):
    bpy.ops.mesh.primitive_cylinder_add(vertices=sides, radius=r, depth=depth, location=pos)
    rot = angles if angles is not None else {"x": (0, 90, 0), "y": (90, 0, 0), "z": (0, 0, 0)}[axis]
    apply_bevel_and_uv(color, rot)


def cone(color, pos, r1, r2, depth, sides=8, angles=(0, 0, 0)):
    bpy.ops.mesh.primitive_cone_add(vertices=sides, radius1=r1, radius2=r2, depth=depth, location=pos)
    apply_bevel_and_uv(color, angles)


def torus(color, pos, r_maj, r_min, maj_seg=24, min_seg=10, angles=(0, 0, 0)):
    bpy.ops.mesh.primitive_torus_add(major_segments=maj_seg, minor_segments=min_seg,
                                     major_radius=r_maj, minor_radius=r_min, location=pos)
    apply_bevel_and_uv(color, angles, bevel_scale=0.04)


def ico(color, pos, radius, subdiv=2):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=subdiv, radius=radius, location=pos)
    apply_bevel_and_uv(color, (0, 0, 0), bevel_scale=0.03)


def export_asset(name, keep_origin=False):
    bpy.ops.object.select_all(action="SELECT")
    bpy.context.view_layer.objects.active = pieces[0]
    bpy.ops.object.join()
    obj = bpy.context.object
    obj.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if not keep_origin:
        low = Vector(min(v.co[i] for v in obj.data.vertices) for i in range(3))
        high = Vector(max(v.co[i] for v in obj.data.vertices) for i in range(3))
        offset = (low + high) / 2
        offset.z = low.z
        for v in obj.data.vertices:
            v.co -= offset
    out = ART / "Models" / f"{name}.glb"
    out.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(out), export_format='GLB', use_selection=True,
                              export_yup=True, export_texcoords=True, export_tangents=False)
    bpy.ops.object.delete()
    pieces.clear()


# ============================================================================
# 1. Tool_PneumaticBreaker (Lv.3 Hero FP Tool!)
# ============================================================================
# Main armored yellow body + twin T-handles + copper cylinder + shock collar + steel chisel
box(32, (0, -0.18, 0.04), (0.19, 0.42, 0.19))
box(13, (0, -0.22, 0.14), (0.14, 0.30, 0.05))
for i in range(5):
    box(7, (0, -0.09 - i * 0.045, 0.168), (0.11, 0.018, 0.014))
# Rear T-handle bar + carbon grips
cyl(59, (0, 0.06, 0.06), 0.028, 0.36, "x", 12)
for s in (-1, 1):
    cyl(34, (0.14 * s, 0.06, 0.06), 0.036, 0.14, "x", 12)
    box(33, (0.09 * s, -0.02, 0.05), (0.04, 0.14, 0.06))
# Side pressure gauge & amber glow
cyl(59, (0.10, -0.16, 0.05), 0.048, 0.03, "x", 12)
cyl(44, (0.115, -0.16, 0.05), 0.032, 0.014, "x", 12)
# Copper pneumatic chamber & ribbed rings
cyl(15, (0, -0.46, 0.04), 0.075, 0.22, "y", 16)
for i in range(4):
    cyl(59, (0, -0.39 - i * 0.048, 0.04), 0.086, 0.018, "y", 16)
# Glowing cyan shock collar
cyl(40, (0, -0.58, 0.04), 0.068, 0.04, "y", 16)
# Twin shock springs / pistons flanking barrel
for s in (-1, 1):
    cyl(14, (0.09 * s, -0.48, 0.04), 0.018, 0.26, "y", 10)
    box(32, (0.09 * s, -0.36, 0.04), (0.042, 0.042, 0.05))
# Heavy faceted chisel striker bit
cyl(14, (0, -0.71, 0.04), 0.036, 0.24, "y", 8)
cone(14, (0, -0.89, 0.04), 0.038, 0.006, 0.14, 6, (90, 0, 0))
export_asset("Tool_PneumaticBreaker", keep_origin=True)


# ============================================================================
# 2. Gadget_C4 (Timed Demolition Charge)
# ============================================================================
box(38, (0, 0, 0.065), (0.28, 0.20, 0.10))
for s in (-1, 1):
    cyl(34, (0.08 * s, 0, 0.068), 0.052, 0.21, "y", 12)
    box(59, (0.14 * s, 0, 0.03), (0.04, 0.16, 0.045))
box(13, (0, 0.01, 0.125), (0.16, 0.11, 0.035))
box(42, (0, 0.01, 0.145), (0.11, 0.055, 0.014))  # Red countdown LED
box(44, (-0.07, -0.05, 0.125), (0.025, 0.025, 0.02))
cyl(58, (0.10, 0.07, 0.17), 0.010, 0.11, "z", 8)
export_asset("Gadget_C4")


# ============================================================================
# 3. Gadget_CryoSpray (Liquid Nitrogen Brittle Spray)
# ============================================================================
cyl(28, (0, 0, 0.22), 0.095, 0.36, "z", 18)
cyl(13, (0, 0, 0.05), 0.102, 0.06, "z", 18)
cyl(13, (0, 0, 0.39), 0.102, 0.06, "z", 18)
# Glowing ice-blue cryogenic level strips
for i in range(3):
    a = math.tau * i / 3
    box(45, (0.096 * math.cos(a), 0.096 * math.sin(a), 0.22), (0.022, 0.032, 0.22), (0, 0, math.degrees(a)))
# Valve neck + fan nozzle + trigger grip
cyl(58, (0, 0, 0.45), 0.045, 0.08, "z", 12)
box(34, (0, 0.04, 0.50), (0.07, 0.16, 0.06))
cone(45, (0, -0.11, 0.50), 0.052, 0.022, 0.10, 8, (-90, 0, 0))
box(32, (0, 0.12, 0.44), (0.045, 0.04, 0.14), (15, 0, 0))
export_asset("Gadget_CryoSpray")


# ============================================================================
# 4. Gadget_AcidBomb (Corrosive Containment Grenade)
# ============================================================================
cyl(46, (0, 0, 0.16), 0.095, 0.22, "z", 12)  # Glowing lime acid core
cyl(13, (0, 0, 0.045), 0.108, 0.065, "z", 12)
cyl(13, (0, 0, 0.275), 0.108, 0.065, "z", 12)
for i in range(4):
    a = math.tau * i / 4 + math.pi / 4
    box(59, (0.104 * math.cos(a), 0.104 * math.sin(a), 0.16), (0.026, 0.034, 0.25), (0, 0, math.degrees(a)))
cyl(32, (0, 0, 0.33), 0.055, 0.05, "z", 10)
cyl(42, (0, 0, 0.365), 0.025, 0.025, "z", 8)
export_asset("Gadget_AcidBomb")


# ============================================================================
# 5. Gadget_BlackHole (Portable Singularity Grenade)
# ============================================================================
ico(47, (0, 0, 0.18), 0.095, 2)  # Glowing quantum violet event core
torus(39, (0, 0, 0.18), 0.135, 0.018, 24, 10, (0, 0, 0))
torus(58, (0, 0, 0.18), 0.145, 0.015, 24, 10, (60, 25, 0))
torus(55, (0, 0, 0.18), 0.122, 0.013, 24, 10, (-55, 40, 0))
for i in range(4):
    a = math.tau * i / 4
    box(13, (0.14 * math.cos(a), 0.14 * math.sin(a), 0.18), (0.04, 0.04, 0.05), (0, 0, math.degrees(a)))
export_asset("Gadget_BlackHole")


# ============================================================================
# 6. Drone_Hauler (VTOL Quad-Duct Automated Hauler Drone)
# ============================================================================
# Armored central chassis + top battery + front camera eye
box(36, (0, 0, 0.42), (0.56, 0.68, 0.24))
box(32, (0, 0.04, 0.56), (0.38, 0.44, 0.09))
box(53, (0, -0.35, 0.43), (0.28, 0.04, 0.09))  # Front glowing cyan scanner eye
box(44, (0, 0.35, 0.43), (0.22, 0.04, 0.07))   # Rear amber tail light
# 4 angled arms + ducted VTOL rotor shrouds + cyan nav rings
for sx in (-1, 1):
    for sy in (-1, 1):
        arm_x, arm_y = 0.56 * sx, 0.52 * sy
        box(59, (0.34 * sx, 0.32 * sy, 0.44), (0.48, 0.08, 0.07), (0, 0, math.degrees(math.atan2(sy, sx))))
        torus(13, (arm_x, arm_y, 0.46), 0.23, 0.042, 20, 8, (0, 0, 0))
        torus(53, (arm_x, arm_y, 0.50), 0.22, 0.014, 20, 8, (0, 0, 0))
        cyl(14, (arm_x, arm_y, 0.46), 0.055, 0.08, "z", 10)
        box(58, (arm_x, arm_y, 0.46), (0.34, 0.04, 0.014), (0, 0, 35 * sx * sy))
# Under-slung magnetic cargo cradle & glowing clamp ring
cyl(59, (0, 0, 0.24), 0.16, 0.10, "z", 12)
torus(40, (0, 0, 0.17), 0.19, 0.025, 18, 8, (0, 0, 0))
for i in range(3):
    a = math.tau * i / 3
    box(32, (0.20 * math.cos(a), 0.20 * math.sin(a), 0.12), (0.045, 0.055, 0.16), (0, 0, math.degrees(a)))
export_asset("Drone_Hauler")


# ============================================================================
# 7. Pickup_CompressedOrb (Black Hole Compressed High-Density Scrap Ball)
# ============================================================================
ico(55, (0, 0, 0.20), 0.18, 2)  # Glowing purple-cyan compressed core
torus(14, (0, 0, 0.20), 0.19, 0.024, 20, 8, (0, 0, 0))
torus(59, (0, 0, 0.20), 0.19, 0.024, 20, 8, (90, 0, 0))
torus(14, (0, 0, 0.20), 0.19, 0.024, 20, 8, (0, 90, 0))
export_asset("Pickup_CompressedOrb")


# ============================================================================
# 8. Scrap_SteelGirder (T3 Heavy Structural Steel Truss)
# ============================================================================
# Twin top/bottom I-beam flanges + web + diagonal cross struts + cyan stress joints
for z in (0.14, 1.38):
    box(23, (0, 0, z), (3.6, 0.62, 0.18))
    box(13, (0, 0, z), (3.64, 0.16, 0.22))
for x in (-1.65, -0.55, 0.55, 1.65):
    box(23, (x, 0, 0.76), (0.20, 0.50, 1.18))
    box(58, (x, 0.27, 0.76), (0.26, 0.04, 0.34))
    box(58, (x, -0.27, 0.76), (0.26, 0.04, 0.34))
for i, cx in enumerate((-1.10, 0.0, 1.10)):
    ang = 44 if i % 2 == 0 else -44
    box(13, (cx, 0, 0.76), (1.42, 0.18, 0.18), (0, ang, 0))
    box(40, (cx, 0, 0.76), (0.16, 0.24, 0.16))  # Cyan weld/stress weakpoint marker
export_asset("Scrap_SteelGirder")


# ============================================================================
# 9. Titan_OuterPlate (Modular Armored Cooling Pylon for 3-Part Proto-Titan)
# ============================================================================
box(30, (0, 0, 1.45), (1.55, 0.78, 2.75))  # Obsidian titanium armor slab
box(31, (0, -0.34, 1.55), (1.28, 0.22, 2.25))  # Cool silver upper armor panel
for i in range(4):
    box(44, (0, -0.47, 0.85 + i * 0.45), (0.92, 0.06, 0.14))  # Glowing amber heat vents
for s in (-1, 1):
    box(59, (0.72 * s, 0, 1.45), (0.22, 0.92, 2.85))
    cyl(15, (0.64 * s, 0.36, 1.45), 0.14, 2.1, "z", 12)  # Rear copper coolant pipes
box(40, (0, -0.46, 2.55), (0.48, 0.09, 0.22))  # Top cyan lock indicator
export_asset("Titan_OuterPlate")


# ============================================================================
# 10. Titan_Core (Exposed Glowing Proto-Titan Reactor Core)
# ============================================================================
cyl(30, (0, 0, 0.28), 1.45, 0.56, "z", 12)  # Heavy base plinth
cyl(30, (0, 0, 3.35), 1.25, 0.48, "z", 12)  # Upper containment crown
cyl(50, (0, 0, 1.82), 0.82, 2.65, "z", 16)  # Blazing ice-white-cyan core column!
for z in (1.05, 1.82, 2.58):
    torus(40, (0, 0, z), 0.98, 0.09, 24, 10, (0, 0, 0))
for i in range(6):
    a = math.tau * i / 6
    box(31, (1.16 * math.cos(a), 1.16 * math.sin(a), 1.82), (0.20, 0.28, 2.75), (0, 0, math.degrees(a)))
    cyl(15, (0.98 * math.cos(a), 0.98 * math.sin(a), 1.82), 0.075, 2.55, "z", 10)
export_asset("Titan_Core")

print("Built and exported all 10 Phase 2 high-detail GLBs.")
