"""Build Phase 3 high-detail Cold Night Sci-Fi Industrial .glb assets (Tools #4-#8, Vehicles #2-#3, T4-T6 Hero Scrap)."""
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


def cone(color, pos, r1, r2, depth, sides=12, angles=(0, 0, 0)):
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
# 1. Tool_ThermalTorch (Lv.4 Industrial Thermal Weld Torch)
# ============================================================================
box(34, (0, 0.0, -0.04), (0.075, 0.095, 0.22), (16, 0, 0))
box(13, (0, -0.18, 0.05), (0.14, 0.36, 0.13))
# Twin pressurized fuel tanks flanking body
for s in (-1, 1):
    cyl(33, (0.095 * s, -0.16, 0.03), 0.048, 0.28, "y", 14)
    cyl(59, (0.095 * s, -0.02, 0.03), 0.052, 0.03, "y", 14)
    cyl(59, (0.095 * s, -0.30, 0.03), 0.052, 0.03, "y", 14)
# Thermal pressure bar + copper nozzle shroud + glowing molten tip
box(48, (0, -0.18, 0.125), (0.05, 0.22, 0.02))
cyl(15, (0, -0.45, 0.05), 0.048, 0.24, "y", 14)
for i in range(4):
    cyl(59, (0, -0.38 - i * 0.045, 0.05), 0.058, 0.015, "y", 14)
cone(14, (0, -0.62, 0.05), 0.052, 0.024, 0.11, 12, (90, 0, 0))
cyl(48, (0, -0.68, 0.05), 0.022, 0.035, "y", 12)  # Glowing hot pilot nozzle
export_asset("Tool_ThermalTorch", keep_origin=True)


# ============================================================================
# 2. Tool_SonicResonator (Lv.5 High-Frequency Sonic Resonator)
# ============================================================================
box(34, (0, 0.0, -0.05), (0.075, 0.095, 0.22), (14, 0, 0))
box(36, (0, -0.22, 0.05), (0.18, 0.42, 0.17))
box(49, (0, -0.22, 0.145), (0.08, 0.24, 0.02))  # Magenta frequency bar
# Stepped acoustic dish rings + twin tuning prongs
for i, (y_off, rad) in enumerate(((-0.46, 0.09), (-0.54, 0.125), (-0.63, 0.16))):
    torus(14 if i != 1 else 49, (0, y_off, 0.05), rad, 0.020, 20, 8, (90, 0, 0))
ico(49, (0, -0.52, 0.05), 0.055, 2)  # Glowing sonic core
for s in (-1, 1):
    box(32, (0.13 * s, -0.52, 0.05), (0.032, 0.36, 0.045))
    box(49, (0.13 * s, -0.71, 0.05), (0.024, 0.05, 0.035))
export_asset("Tool_SonicResonator", keep_origin=True)


# ============================================================================
# 3. Tool_PlasmaCutter (Lv.6 Heavy Precision Plasma Rifle)
# ============================================================================
box(34, (0, 0.02, -0.05), (0.07, 0.09, 0.22), (16, 0, 0))
box(36, (0, -0.24, 0.06), (0.14, 0.50, 0.16))
box(32, (0, -0.18, 0.155), (0.10, 0.32, 0.04))  # Top yellow rail
# Exposed glowing cyan plasma core chamber
cyl(40, (0, -0.34, 0.06), 0.052, 0.24, "y", 16)
for s in (-1, 1):
    box(13, (0.085 * s, -0.48, 0.06), (0.036, 0.56, 0.085))
    box(40, (0.085 * s, -0.56, 0.06), (0.042, 0.30, 0.022))
# Tri-prong precision emitter muzzle
for a_deg in (90, 210, 330):
    a = math.radians(a_deg)
    box(14, (0.065 * math.cos(a), -0.82, 0.06 + 0.065 * math.sin(a)), (0.026, 0.18, 0.026), (0, a_deg, 0))
export_asset("Tool_PlasmaCutter", keep_origin=True)


# ============================================================================
# 4. Tool_MagnetCannon (Lv.7 Gravity Magnet Demolition Cannon)
# ============================================================================
box(34, (0, 0.04, -0.05), (0.085, 0.11, 0.24), (15, 0, 0))
box(30, (0, -0.22, 0.06), (0.24, 0.44, 0.22))
# Heavy twin copper-wound electromagnet arms cradling floating gravity orb
for s in (-1, 1):
    box(13, (0.16 * s, -0.52, 0.06), (0.08, 0.44, 0.16))
    for i in range(4):
        box(15, (0.16 * s, -0.38 - i * 0.075, 0.06), (0.105, 0.036, 0.19))
    box(14, (0.14 * s, -0.76, 0.06), (0.07, 0.09, 0.15), (0, 0, 18 * s))
ico(55, (0, -0.58, 0.06), 0.088, 2)  # Levitating purple-cyan gravity core
torus(40, (0, -0.58, 0.06), 0.115, 0.015, 20, 8, (90, 20, 0))
export_asset("Tool_MagnetCannon", keep_origin=True)


# ============================================================================
# 5. Tool_QuantumRay (Lv.8 Endgame Quantum Deconstructor)
# ============================================================================
box(30, (0, 0.02, -0.04), (0.075, 0.10, 0.22), (14, 0, 0))
box(30, (0, -0.24, 0.06), (0.19, 0.48, 0.18))
box(31, (0, -0.24, 0.16), (0.14, 0.44, 0.045))  # Sleek cool white-titanium shroud
# Floating crystalline quantum barrel + 3 glowing violet/cyan gyro rings
ico(50, (0, -0.56, 0.06), 0.072, 2)
torus(47, (0, -0.56, 0.06), 0.125, 0.018, 24, 8, (90, 0, 0))
torus(47, (0, -0.72, 0.06), 0.095, 0.016, 24, 8, (90, 0, 0))
torus(40, (0, -0.86, 0.06), 0.062, 0.014, 20, 8, (90, 0, 0))
for a_deg in (0, 120, 240):
    a = math.radians(a_deg)
    box(31, (0.12 * math.cos(a), -0.66, 0.06 + 0.12 * math.sin(a)), (0.032, 0.46, 0.032), (0, a_deg, 0))
export_asset("Tool_QuantumRay", keep_origin=True)


# ============================================================================
# 6. Vehicle_CrawlerMech (Vehicle #2: Heavy Tracked Demolition Mech)
# ============================================================================
# Twin armored crawler track pods
for s in (-1, 1):
    box(10, (1.18 * s, 0, 0.46), (0.64, 3.10, 0.72))
    box(36, (1.18 * s, 0, 0.88), (0.72, 2.75, 0.18))  # Track fender guard
    for y in (-1.15, -0.38, 0.38, 1.15):
        cyl(58, (1.18 * s, y, 0.42), 0.32, 0.68, "x", 12)
        cyl(59, (1.18 * s, y, 0.42), 0.14, 0.72, "x", 8)
# Lower chassis & rotating waist
box(13, (0, 0, 0.82), (1.85, 2.55, 0.46))
cyl(59, (0, -0.15, 1.24), 0.78, 0.40, "z", 16)
# Upper armored torso + tilted tinted cockpit canopy + work headlights
box(36, (0, -0.18, 2.15), (1.95, 1.85, 1.48))
box(32, (0, -0.18, 2.94), (1.75, 1.55, 0.16))  # Industrial yellow roof plate
box(56, (0, -1.06, 2.28), (1.42, 0.34, 0.86), (-18, 0, 0))  # Sloped cockpit glass
box(52, (0, -0.92, 1.98), (1.10, 0.08, 0.22))  # Internal glowing HUD dash
for s in (-1, 1):
    box(51, (0.72 * s, -1.14, 2.74), (0.34, 0.12, 0.18))  # Twin headlights
    box(44, (0.86 * s, -0.18, 3.06), (0.16, 0.22, 0.14))  # Roof amber beacons
# Right Arm: Heavy Hydraulic Crusher Drill
box(32, (1.28, -0.45, 2.05), (0.48, 0.75, 0.56))
cyl(15, (1.28, -1.20, 1.95), 0.24, 0.88, "y", 14)
cyl(40, (1.28, -1.68, 1.95), 0.20, 0.12, "y", 14)
cone(14, (1.28, -2.18, 1.95), 0.22, 0.03, 0.86, 8, (90, 0, 0))
# Left Arm: Articulated Grapple Claw
box(32, (-1.28, -0.45, 2.05), (0.48, 0.75, 0.56))
box(13, (-1.28, -1.25, 1.95), (0.32, 0.95, 0.32))
for s_claw in (-1, 1):
    box(14, (-1.28 + 0.22 * s_claw, -1.92, 1.95), (0.12, 0.58, 0.24), (0, 0, 22 * s_claw))
# Rear 240-750 Slot Armored Cargo Hopper + Magnetic Suction Ring
box(36, (0, 1.38, 1.78), (1.92, 1.48, 1.15))
box(32, (0, 1.38, 2.38), (1.98, 1.54, 0.12))
torus(40, (0, 2.15, 1.78), 0.52, 0.08, 20, 8, (90, 0, 0))  # Rear magnetic intake
export_asset("Vehicle_CrawlerMech")


# ============================================================================
# 7. Vehicle_HoverSkiff (Vehicle #3: Magnetic Hover Recovery Skiff)
# ============================================================================
# Sleek cobalt wedge hull + glowing nose trim
box(37, (0, -0.15, 0.72), (2.25, 4.40, 0.52))
box(37, (0, -2.45, 0.66), (1.65, 1.05, 0.40), (8, 0, 0))  # Tapered prow
box(51, (0, -2.98, 0.68), (1.10, 0.10, 0.14))  # Wide LED front bar
# Open aerodynamic cockpit with slanted dark glass + glowing dash
box(56, (0, -1.32, 1.28), (1.42, 0.95, 0.62), (-28, 0, 0))
box(34, (0, -0.62, 1.12), (0.92, 0.75, 0.32))
box(52, (0, -1.06, 1.16), (0.86, 0.08, 0.20), (-20, 0, 0))
# 4 Outrigger Hover Repulsor Pods with downward cyan glow rings
for sx in (-1, 1):
    for sy in (-1.45, 1.35):
        box(36, (1.28 * sx, sy, 0.66), (0.62, 0.88, 0.30))
        torus(40, (1.38 * sx, sy, 0.44), 0.34, 0.06, 18, 8, (0, 0, 0))
# Sweeping Rear Cargo Deck + Twin Magnetic Wake Rails + Ion Thrusters
box(13, (0, 1.05, 1.08), (1.98, 2.10, 0.36))
for s in (-1, 1):
    box(37, (1.02 * s, 1.05, 1.34), (0.14, 2.15, 0.44))
    box(40, (1.10 * s, 1.05, 1.38), (0.05, 2.02, 0.08))  # Magnetic wake cyan rails
    cyl(59, (0.64 * s, 2.38, 0.84), 0.32, 0.55, "y", 16)
    cyl(40, (0.64 * s, 2.66, 0.84), 0.24, 0.08, "y", 16)  # Ion thruster glow
export_asset("Vehicle_HoverSkiff")


# ============================================================================
# 8. Scrap_ExcavatorWreck (T4 Heavy Shipyard Wreck)
# ============================================================================
for s in (-1, 1):
    box(10, (1.15 * s, 0, 0.42), (0.58, 3.20, 0.74))
box(13, (0, 0, 0.84), (1.95, 2.50, 0.36))
box(25, (0.15, 0.25, 1.72), (2.20, 2.65, 1.32), (0, 0, 12))  # Crooked crane-gold body
box(56, (-0.52, -0.45, 1.98), (0.95, 1.25, 0.92), (0, 0, 12))  # Cab glass
box(11, (0.58, 1.48, 1.65), (1.85, 0.42, 0.98), (0, 0, 12))  # Rusted counterweight
# Articulated broken excavator boom + toothed bucket
box(25, (0.65, -1.65, 2.55), (0.36, 2.45, 0.42), (32, 0, 8))
box(25, (0.85, -3.15, 1.95), (0.30, 1.85, 0.34), (-52, 0, 8))
box(13, (0.95, -3.72, 0.72), (0.92, 0.95, 0.78), (-24, 0, 8))  # Bucket
for i in range(4):
    cone(14, (0.62 + i * 0.22, -4.18, 0.42), 0.07, 0.015, 0.28, 6, (75, 0, 8))
export_asset("Scrap_ExcavatorWreck")


# ============================================================================
# 9. Scrap_TransformerBank (T5 Underground Energy Pit Prop)
# ============================================================================
box(13, (0, 0, 0.16), (2.95, 1.95, 0.32))
box(27, (0, 0, 1.38), (2.45, 1.55, 2.15))  # Deep indigo HV housing
for s in (-1, 1):
    for i in range(6):
        box(59, (-1.0 + i * 0.40, 0.86 * s, 1.38), (0.12, 0.24, 1.75))  # Cooling fins
# 3 Tall Copper/Silver Insulator Bushings + Glowing Cyan HV Arc Bars
for x in (-0.76, 0.0, 0.76):
    cyl(15, (x, 0, 3.05), 0.14, 1.25, "z", 12)
    for z in (2.72, 2.98, 3.24, 3.48):
        cyl(28, (x, 0, z), 0.24, 0.09, "z", 14)
    cyl(40, (x, 0, 3.74), 0.11, 0.18, "z", 12)
box(40, (0, 0, 3.76), (1.62, 0.08, 0.08))  # Glowing HV busbar connecting bushings
box(44, (0, -0.82, 1.45), (0.58, 0.06, 0.42))  # Amber high-voltage sign
export_asset("Scrap_TransformerBank")


# ============================================================================
# 10. Scrap_TitanArmorWing (T6 12-Part Titan Swept Armor Skirt)
# ============================================================================
box(30, (0, 0, 1.75), (2.45, 0.92, 3.20), (14, 0, 0))
box(31, (0, -0.44, 1.85), (1.92, 0.24, 2.55), (14, 0, 0))
for i in range(3):
    box(44, (0, -0.62, 1.05 + i * 0.62), (1.35, 0.08, 0.20), (14, 0, 0))
for s in (-1, 1):
    box(59, (1.16 * s, 0.08, 1.75), (0.34, 1.15, 3.35), (14, 0, 0))
    box(40, (1.16 * s, -0.52, 2.85), (0.14, 0.12, 0.75), (14, 0, 0))
export_asset("Scrap_TitanArmorWing")

print("Built and exported all 10 Phase 3 hero GLBs (Tools #4-#8, Mech, Skiff, T4-T6).")
