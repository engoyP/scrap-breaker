"""Render 4 high-res 16:9 (1280x720) First-Person Cold-Night Industrial Ruin scenes
using the real Blender 5.3 GLB assets for ArtAudio/preview.html Section 3 HUD Simulator.

Scenes:
  1. hud_scene_normal.png  - T2 Car Wreck demolition yard + Circular Saw FP + Hub green beacon + Drone
  2. hud_scene_locked.png  - T3 Heavy Steel Girder + Excavator (hardness locked against Lv.2 Saw)
  3. hud_scene_full.png    - Full backpack return view toward glowing Hub Recycling Station + Dump Trike
  4. hud_scene_titan.png   - T6 Sleeping Titan Core & Outer Plates colosseum + Quantum Ray FP
"""
import math
from pathlib import Path
import bpy
from mathutils import Vector, Euler

PROJECT = Path(__file__).resolve().parents[2]
MODELS_DIR = PROJECT / "Assets/_Project/Art/Models"
TEX_DIR = PROJECT / "Assets/_Project/Art/Textures"
OUT_DIR = PROJECT.parent / "ArtAudio/hud_scenes"
OUT_DIR.mkdir(parents=True, exist_ok=True)


def create_shared_material():
    mat = bpy.data.materials.new("ColdNightWorldPBR")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    bsdf = nodes.get("Principled BSDF")

    tex_a = nodes.new("ShaderNodeTexImage")
    tex_a.image = bpy.data.images.load(str(TEX_DIR / "palette_albedo_512.png"))
    tex_a.interpolation = "Closest"
    links.new(tex_a.outputs["Color"], bsdf.inputs["Base Color"])

    tex_e = nodes.new("ShaderNodeTexImage")
    tex_e.image = bpy.data.images.load(str(TEX_DIR / "palette_emission_512.png"))
    tex_e.interpolation = "Closest"
    links.new(tex_e.outputs["Color"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = 5.5

    tex_m = nodes.new("ShaderNodeTexImage")
    tex_m.image = bpy.data.images.load(str(TEX_DIR / "palette_metallic_smooth_512.png"))
    tex_m.image.colorspace_settings.name = "Non-Color"
    tex_m.interpolation = "Closest"
    sep = nodes.new("ShaderNodeSeparateColor")
    links.new(tex_m.outputs["Color"], sep.inputs["Color"])
    links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])

    inv = nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    links.new(tex_m.outputs["Alpha"], inv.inputs[1])
    links.new(inv.outputs[0], bsdf.inputs["Roughness"])
    return mat


def create_asphalt_material():
    mat = bpy.data.materials.new("ColdNightWetGround")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    bsdf = nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (0.022, 0.036, 0.062, 1.0)
    bsdf.inputs["Metallic"].default_value = 0.25

    tex_coord = nodes.new("ShaderNodeTexCoord")
    noise = nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 6.5
    noise.inputs["Detail"].default_value = 8.0
    noise.inputs["Roughness"].default_value = 0.6
    links.new(tex_coord.outputs["Object"], noise.inputs["Vector"])

    # Wet puddle variation in roughness (0.14 shiny puddles -> 0.58 damp asphalt)
    ramp = nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.36
    ramp.color_ramp.elements[0].color = (0.12, 0.12, 0.12, 1.0)
    ramp.color_ramp.elements[1].position = 0.62
    ramp.color_ramp.elements[1].color = (0.56, 0.56, 0.56, 1.0)
    links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    links.new(ramp.outputs["Color"], bsdf.inputs["Roughness"])

    bump = nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.14
    bump.inputs["Distance"].default_value = 0.04
    links.new(noise.outputs["Fac"], bump.inputs["Height"])
    links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def create_emissive_mat(name, color, strength=8.0, alpha=1.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    bsdf = nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (color[0], color[1], color[2], 1.0)
    bsdf.inputs["Emission Color"].default_value = (color[0], color[1], color[2], 1.0)
    bsdf.inputs["Emission Strength"].default_value = strength
    if alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
    return mat


def create_metal_dark_mat(name="YardSilhouetteSteel", base=(0.04, 0.06, 0.10, 1.0), rough=0.45):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = base
    bsdf.inputs["Metallic"].default_value = 0.78
    bsdf.inputs["Roughness"].default_value = rough
    return mat


def base_setup():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 6
    scene.cycles.diffuse_bounces = 2
    scene.cycles.glossy_bounces = 3
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.exposure = 0.35

    # Cold night gradient world
    world = bpy.data.worlds.new("ColdNightRuins")
    scene.world = world
    world.use_nodes = True
    nodes = world.node_tree.nodes
    links = world.node_tree.links
    nodes.clear()

    out = nodes.new("ShaderNodeOutputWorld")
    bg = nodes.new("ShaderNodeBackground")
    bg.inputs["Strength"].default_value = 1.05

    tc = nodes.new("ShaderNodeTexCoord")
    sep = nodes.new("ShaderNodeSeparateXYZ")
    ramp = nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.0
    ramp.color_ramp.elements[0].color = (0.015, 0.025, 0.055, 1.0)
    e1 = ramp.color_ramp.elements.new(0.08)
    e1.color = (0.045, 0.088, 0.165, 1.0)  # Horizon cold mist glow
    ramp.color_ramp.elements[1].position = 0.55
    ramp.color_ramp.elements[1].color = (0.006, 0.014, 0.036, 1.0)  # Deep midnight zenith

    links.new(tc.outputs["Generated"], sep.inputs["Vector"])
    links.new(sep.outputs["Z"], ramp.inputs["Fac"])
    links.new(ramp.outputs["Color"], bg.inputs["Color"])
    links.new(bg.outputs["Background"], out.inputs["Surface"])

    # Ground plane
    bpy.ops.mesh.primitive_plane_add(size=180.0, location=(0, 20, 0))
    ground = bpy.context.object
    ground.data.materials.append(create_asphalt_material())

    # Subtle glowing floor grid guidelines / lane markings
    lane_mat = create_emissive_mat("LaneCyan", (0.05, 0.65, 0.95), strength=1.8)
    for x in (-9.0, 9.0):
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=(x, 18.0, 0.015))
        bar = bpy.context.object
        bar.scale = (0.09, 32.0, 0.02)
        bar.data.materials.append(lane_mat)

    # Distant industrial gantry silhouettes for horizon depth
    sil_mat = create_metal_dark_mat()
    warn_mat = create_emissive_mat("WarnAmber", (1.0, 0.55, 0.10), strength=6.0)
    for gx, gy, gh, gw in [
        (-28, 42, 16, 1.4), (-16, 48, 22, 1.6), (18, 46, 20, 1.6),
        (32, 38, 15, 1.3), (0, 56, 26, 2.2), (-40, 28, 12, 1.2)
    ]:
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=(gx, gy, gh * 0.5))
        p = bpy.context.object
        p.scale = (gw, gw, gh)
        p.data.materials.append(sil_mat)
        # Crossbeam
        bpy.ops.mesh.primitive_cube_add(size=1.0, location=(gx + 4.5, gy, gh * 0.85))
        b = bpy.context.object
        b.scale = (9.0, 0.7, 0.7)
        b.data.materials.append(sil_mat)
        # Tiny amber obstruction light at top
        bpy.ops.mesh.primitive_uv_sphere_add(radius=0.22, location=(gx, gy, gh + 0.3))
        bulb = bpy.context.object
        bulb.data.materials.append(warn_mat)

    # Cold moonlight directional Sun
    sun_data = bpy.data.lights.new("ColdMoonSun", type="SUN")
    sun_data.energy = 1.65
    sun_data.color = (0.58, 0.78, 1.0)
    sun_data.angle = math.radians(3.5)
    sun_obj = bpy.data.objects.new("ColdMoonSun", sun_data)
    scene.collection.objects.link(sun_obj)
    sun_obj.rotation_euler = Euler((math.radians(52), math.radians(15), math.radians(-35)), "XYZ")

    # Camera
    cam_data = bpy.data.cameras.new("FPCam")
    cam_data.lens = 29.0  # Crisp FPS FOV (~64 deg horiz)
    cam_data.clip_start = 0.05
    cam_data.clip_end = 250.0
    cam_obj = bpy.data.objects.new("FPCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    shared_mat = create_shared_material()
    return scene, cam_obj, shared_mat


def place_glb(name, shared_mat, loc=(0, 0, 0), rot_deg=(0, 0, 0), scale=1.0, ground_align=True):
    glb = MODELS_DIR / f"{name}.glb"
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(glb))
    imported = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in imported if o.type == "MESH"]
    for o in meshes:
        o.data.materials.clear()
        o.data.materials.append(shared_mat)

    root = bpy.data.objects.new(f"Root_{name}", None)
    bpy.context.scene.collection.objects.link(root)
    for o in imported:
        if o.parent is None:
            o.parent = root

    root.scale = (scale, scale, scale) if isinstance(scale, (int, float)) else scale
    root.rotation_euler = Euler(tuple(math.radians(a) for a in rot_deg), "XYZ")
    root.location = Vector(loc)
    bpy.context.view_layer.update()

    if ground_align and meshes:
        pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
        min_z = min(p.z for p in pts)
        root.location.z += (loc[2] - min_z)
        bpy.context.view_layer.update()
    return root


def add_point_light(name, loc, energy, color, radius=0.4):
    ld = bpy.data.lights.new(name, type="POINT")
    ld.energy = energy
    ld.color = color
    ld.shadow_soft_size = radius
    lo = bpy.data.objects.new(name, ld)
    bpy.context.scene.collection.objects.link(lo)
    lo.location = loc
    return lo


def add_area_light(name, loc, target, energy, color, size=2.5):
    ld = bpy.data.lights.new(name, type="AREA")
    ld.energy = energy
    ld.color = color
    ld.size = size
    lo = bpy.data.objects.new(name, ld)
    bpy.context.scene.collection.objects.link(lo)
    lo.location = Vector(loc)
    direction = Vector(target) - Vector(loc)
    lo.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    return lo


def add_hub_beacon_column(x, y):
    """Tall emerald hologram beacon beam above the Recycling Station."""
    beam_mat = create_emissive_mat("HubBeaconBeam", (0.12, 0.96, 0.62), strength=7.5)
    bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=0.14, depth=34.0, location=(x, y, 22.0))
    beam = bpy.context.object
    beam.data.materials.append(beam_mat)
    add_point_light("HubEmeraldGlow", (x, y, 8.0), 4800, (0.15, 0.98, 0.62), radius=1.8)
    add_point_light("HubDeckWarm", (x + 2.0, y - 3.5, 4.5), 1600, (1.0, 0.90, 0.72), radius=1.2)


def aim_camera(cam, loc, target):
    cam.location = Vector(loc)
    direction = Vector(target) - Vector(loc)
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.view_layer.update()


def attach_fp_tool(cam, name, shared_mat, offset=(0.46, -0.34, -0.96), rot_world_deg=(6, 0, -14), scale=0.62):
    """Mount a first-person tool cleanly in camera space (lower-right viewmodel).
    World-space assets have Forward=-Y, Up=+Z; Blender Camera local space has Forward=-Z, Up=+Y.
    Wrapping under a +90deg X adapter maps asset Forward(-Y) -> Camera Forward(-Z) and Up(+Z) -> Up(+Y).
    """
    adapter = bpy.data.objects.new(f"FPAdapter_{name}", None)
    bpy.context.scene.collection.objects.link(adapter)
    adapter.parent = cam
    adapter.location = Vector(offset)
    adapter.rotation_euler = Euler((math.radians(-90.0), 0.0, 0.0), "XYZ")

    root = place_glb(name, shared_mat, loc=(0, 0, 0), rot_deg=rot_world_deg, scale=scale, ground_align=False)
    root.parent = adapter
    root.location = Vector((0, 0, 0))

    # Crisp rim fill light on FP tool so industrial yellow/cyan details pop cleanly
    ld = bpy.data.lights.new("FPToolKey", type="POINT")
    ld.energy = 42.0
    ld.color = (0.80, 0.92, 1.0)
    ld.shadow_soft_size = 0.25
    lo = bpy.data.objects.new("FPToolKey", ld)
    bpy.context.scene.collection.objects.link(lo)
    lo.parent = cam
    lo.location = Vector((offset[0] - 0.32, offset[1] + 0.45, offset[2] + 0.22))
    bpy.context.view_layer.update()
    return root


# ---------------------------------------------------------------------------
# SCENE 1: Normal Demolition (T2 Car Wreck + Hub Beacon + Hauler Drone + Saw)
# ---------------------------------------------------------------------------
def render_scene_normal():
    scene, cam, mat = base_setup()
    aim_camera(cam, (0.0, -5.2, 1.72), (0.0, 4.4, 1.18))

    # Hero target right in front of reticle: T2 Car Wreck angled to showcase glowing cyan core
    place_glb("Scrap_CarWreck", mat, loc=(0.15, 2.85, 0.0), rot_deg=(0, 0, -26), scale=1.12)
    add_point_light("CarCoreCyan", (0.75, 2.45, 1.32), 180, (0.0, 0.94, 1.0), radius=0.35)
    add_area_light("CarHeroRim", (-3.8, 0.2, 4.2), (0.2, 2.8, 1.0), 440, (0.55, 0.80, 1.0), size=2.4)
    add_area_light("CarWarmBack", (4.0, 5.8, 3.2), (0.2, 2.8, 0.9), 260, (1.0, 0.65, 0.30), size=2.0)

    # Surrounding T1/T2 props for rich industrial yard depth
    place_glb("Scrap_Generator", mat, loc=(-4.6, 5.4, 0.0), rot_deg=(0, 0, 32), scale=1.12)
    place_glb("Scrap_OilDrum", mat, loc=(-2.9, 2.5, 0.0), rot_deg=(0, 0, 18), scale=1.02)
    place_glb("Scrap_OilDrum", mat, loc=(-3.6, 3.0, 0.0), rot_deg=(0, 0, 82), scale=0.98)
    place_glb("Scrap_TireStack", mat, loc=(4.1, 4.0, 0.0), rot_deg=(0, 0, -20), scale=1.12)
    place_glb("Scrap_WoodCrate", mat, loc=(3.4, 2.1, 0.0), rot_deg=(0, 0, 24), scale=0.98)
    place_glb("Scrap_SteelGirder", mat, loc=(7.0, 11.5, 0.0), rot_deg=(0, 0, -38), scale=1.22)

    # Fresh loot drops glowing near the car wreck
    place_glb("Pickup_MetalChunk", mat, loc=(-1.3, 0.95, 0.0), rot_deg=(0, 0, 22), scale=1.12)
    place_glb("Pickup_RareGold", mat, loc=(1.45, 0.75, 0.0), rot_deg=(0, 0, -35), scale=1.15)
    place_glb("Pickup_CircuitCore", mat, loc=(-0.55, 0.65, 0.0), rot_deg=(0, 0, 60), scale=1.08)

    # Hovering Hauler Drone on mid-left returning to Hub
    place_glb("Drone_Hauler", mat, loc=(-5.2, 8.8, 3.6), rot_deg=(8, -10, 28), scale=1.30, ground_align=False)
    add_point_light("DroneLight", (-5.2, 8.8, 3.1), 120, (0.18, 0.86, 1.0), radius=0.4)

    # Distant Recycling Station on left horizon + full emerald beacon column in frame
    place_glb("Hub_RecyclingStation", mat, loc=(-12.2, 31.0, 0.0), rot_deg=(0, 0, -18), scale=1.08)
    add_hub_beacon_column(-12.2, 31.0)

    # Parked Dump Trike on mid-right
    place_glb("Vehicle_DumpTrike", mat, loc=(6.5, 6.8, 0.0), rot_deg=(0, 0, -125), scale=1.05)

    # First-Person Circular Saw in lower-right foreground (blade + yellow guard clearly framed above HUD panel!)
    attach_fp_tool(cam, "Tool_CircularSaw", mat, offset=(0.36, -0.15, -0.76), rot_world_deg=(4, -16, 28), scale=0.66)

    scene.render.filepath = str(OUT_DIR / "hud_scene_normal.png")
    bpy.ops.render.render(write_still=True)


# ---------------------------------------------------------------------------
# SCENE 2: Hardness Locked (T3 Steel Girder + T4 Excavator + Amber/Crimson Rim)
# ---------------------------------------------------------------------------
def render_scene_locked():
    scene, cam, mat = base_setup()
    aim_camera(cam, (0.0, -5.8, 1.70), (0.0, 4.2, 1.45))

    # Massive T3 Steel Girder angled dramatically at center view
    place_glb("Scrap_SteelGirder", mat, loc=(-0.2, 3.7, 0.0), rot_deg=(0, 0, 22), scale=1.22)
    place_glb("Scrap_ExcavatorWreck", mat, loc=(5.4, 8.6, 0.0), rot_deg=(0, 0, -35), scale=1.18)
    place_glb("Scrap_TransformerBank", mat, loc=(-6.2, 9.6, 0.0), rot_deg=(0, 0, 28), scale=1.12)
    place_glb("Scrap_OilDrum", mat, loc=(-3.2, 2.6, 0.0), rot_deg=(0, 0, 45), scale=1.02)
    place_glb("Scrap_TireStack", mat, loc=(3.6, 2.8, 0.0), rot_deg=(0, 0, -15), scale=1.08)

    # Dramatic crimson/amber hazard backlight highlighting hardened steel armor
    add_area_light("LockRedRim", (-2.8, 0.8, 3.6), (-0.2, 3.7, 1.4), 420, (1.0, 0.24, 0.32), size=2.4)
    add_area_light("LockAmberKey", (3.8, 1.5, 4.0), (-0.2, 3.7, 1.3), 380, (1.0, 0.62, 0.16), size=2.4)
    add_point_light("GirderCoreWarn", (0.1, 3.0, 1.7), 180, (1.0, 0.32, 0.25), radius=0.45)

    place_glb("Hub_RecyclingStation", mat, loc=(-14.0, 33.0, 0.0), rot_deg=(0, 0, -24), scale=1.05)
    add_hub_beacon_column(-14.0, 33.0)

    # Holding Lv.2 Circular Saw angled in guard/recoil pose (blade clearly visible above bottom-right HUD!)
    attach_fp_tool(cam, "Tool_CircularSaw", mat, offset=(0.36, -0.15, -0.78), rot_world_deg=(10, -18, 32), scale=0.66)

    scene.render.filepath = str(OUT_DIR / "hud_scene_locked.png")
    bpy.ops.render.render(write_still=True)


# ---------------------------------------------------------------------------
# SCENE 3: Full Pack Return (Facing Hub Recycling Station + Loaded Trike + Loot)
# ---------------------------------------------------------------------------
def render_scene_full():
    scene, cam, mat = base_setup()
    aim_camera(cam, (0.0, -7.2, 1.85), (-0.2, 9.0, 2.5))

    # Hub Recycling Station prominently ahead as the return destination!
    place_glb("Hub_RecyclingStation", mat, loc=(-0.3, 15.8, 0.0), rot_deg=(0, 0, -6), scale=1.18)
    add_hub_beacon_column(-0.3, 15.8)

    # Parked Dump Trike & Crawler Mech flanking the return corridor
    place_glb("Vehicle_DumpTrike", mat, loc=(4.4, 3.6, 0.0), rot_deg=(0, 0, -148), scale=1.12)
    add_point_light("TrikeHeadlight", (3.1, 5.2, 1.1), 240, (1.0, 0.94, 0.76), radius=0.4)
    place_glb("Vehicle_CrawlerMech", mat, loc=(-6.6, 7.6, 0.0), rot_deg=(0, 0, 38), scale=1.08)

    # Rich scattered scrap + compressed orb + drones heading home
    place_glb("Pickup_CompressedOrb", mat, loc=(-1.4, 0.8, 0.42), rot_deg=(12, 18, 0), scale=1.40, ground_align=False)
    add_point_light("OrbGlow", (-1.4, 0.8, 0.72), 130, (0.50, 0.42, 1.0), radius=0.35)
    place_glb("Pickup_RareGold", mat, loc=(0.75, 0.1, 0.0), rot_deg=(0, 0, 28), scale=1.22)
    place_glb("Pickup_CircuitCore", mat, loc=(-0.2, 1.2, 0.0), rot_deg=(0, 0, -40), scale=1.18)
    place_glb("Scrap_CarWreck", mat, loc=(-5.2, 2.4, 0.0), rot_deg=(0, 0, 58), scale=1.02)
    place_glb("Drone_Hauler", mat, loc=(2.8, 7.8, 3.8), rot_deg=(6, 10, -25), scale=1.32, ground_align=False)
    place_glb("Drone_Hauler", mat, loc=(-3.6, 10.6, 4.7), rot_deg=(5, -8, 18), scale=1.28, ground_align=False)

    # Holding Lv.3 Pneumatic Breaker (chisel at -Y -> Z=198 maps to camera forward-left!)
    attach_fp_tool(cam, "Tool_PneumaticBreaker", mat, offset=(0.40, -0.26, -0.78), rot_world_deg=(-4, 6, 198), scale=0.68)

    scene.render.filepath = str(OUT_DIR / "hud_scene_full.png")
    bpy.ops.render.render(write_still=True)


# ---------------------------------------------------------------------------
# SCENE 4: T6 Titan Reactor Awakening (12-Part Colosseum + Quantum Ray FP)
# ---------------------------------------------------------------------------
def render_scene_titan():
    scene, cam, mat = base_setup()
    aim_camera(cam, (0.0, -10.4, 2.05), (0.0, 5.2, 2.75))

    # Central towering Sleeping Titan Reactor Core + Flanking Outer Plates & Armor Wings
    place_glb("Titan_Core", mat, loc=(0.0, 5.6, 0.0), rot_deg=(0, 0, 0), scale=1.55)
    place_glb("Titan_OuterPlate", mat, loc=(-4.0, 4.2, 0.0), rot_deg=(0, 0, 32), scale=1.30)
    place_glb("Titan_OuterPlate", mat, loc=(4.0, 4.2, 0.0), rot_deg=(0, 0, -32), scale=1.30)
    place_glb("Scrap_TitanArmorWing", mat, loc=(-7.2, 7.6, 0.0), rot_deg=(0, 0, 48), scale=1.28)
    place_glb("Scrap_TitanArmorWing", mat, loc=(7.2, 7.6, 0.0), rot_deg=(0, 0, -48), scale=1.28)
    place_glb("Scrap_TransformerBank", mat, loc=(-8.5, 1.8, 0.0), rot_deg=(0, 0, 72), scale=1.05)
    place_glb("Vehicle_HoverSkiff", mat, loc=(6.8, 0.6, 0.65), rot_deg=(0, 0, -138), scale=1.02, ground_align=False)

    # Intense icy-cyan core light + violet quantum energy wash
    add_point_light("TitanCoreBeam", (0.0, 4.4, 3.2), 3400, (0.28, 0.95, 1.0), radius=1.2)
    add_area_light("TitanVioletFill", (-6.5, -1.5, 4.8), (0.0, 5.4, 2.3), 560, (0.68, 0.30, 1.0), size=3.2)
    add_area_light("TitanRimRight", (6.8, 1.5, 5.2), (0.0, 5.4, 2.4), 500, (0.20, 0.85, 1.0), size=3.0)

    # First-person Lv.8 Quantum Ray (rings at -Y -> Z=196 maps to camera forward-left toward Titan Core!)
    attach_fp_tool(cam, "Tool_QuantumRay", mat, offset=(0.40, -0.26, -0.76), rot_world_deg=(-4, 6, 196), scale=0.72)

    scene.render.filepath = str(OUT_DIR / "hud_scene_titan.png")
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    import sys
    only = set(sys.argv[sys.argv.index("--") + 1:]) if "--" in sys.argv else None
    if not only or "normal" in only:
        print("Rendering Scene 1/4: hud_scene_normal.png ...")
        render_scene_normal()
    if not only or "locked" in only:
        print("Rendering Scene 2/4: hud_scene_locked.png ...")
        render_scene_locked()
    if not only or "full" in only:
        print("Rendering Scene 3/4: hud_scene_full.png ...")
        render_scene_full()
    if not only or "titan" in only:
        print("Rendering Scene 4/4: hud_scene_titan.png ...")
        render_scene_titan()
    print("HUD SCENES RENDERED SUCCESSFULLY.")
