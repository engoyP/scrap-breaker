"""Render 512x512 Cold Night studio PNG previews for all 10 Phase 2 GLBs into ArtAudio/model_previews/."""
import math
from pathlib import Path
import bpy
from mathutils import Vector

PROJECT = Path(__file__).resolve().parents[2]
MODELS_DIR = PROJECT / "Assets/_Project/Art/Models"
TEX_DIR = PROJECT / "Assets/_Project/Art/Textures"
OUT_DIR = PROJECT.parent / "ArtAudio/model_previews"
OUT_DIR.mkdir(parents=True, exist_ok=True)

PHASE2_MODELS = [
    "Tool_PneumaticBreaker",
    "Gadget_C4",
    "Gadget_CryoSpray",
    "Gadget_AcidBomb",
    "Gadget_BlackHole",
    "Drone_Hauler",
    "Pickup_CompressedOrb",
    "Scrap_SteelGirder",
    "Titan_OuterPlate",
    "Titan_Core",
]


def setup_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 512
    scene.render.resolution_y = 512
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.exposure = 0.25

    world = bpy.data.worlds.new("ColdNightStudio")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (0.012, 0.022, 0.045, 1.0)
    bg.inputs[1].default_value = 0.85

    # Studio floor disc
    bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=18.0, depth=0.1, location=(0, 0, -0.05))
    floor = bpy.context.object
    fmat = bpy.data.materials.new("StudioFloor")
    fmat.use_nodes = True
    fbsdf = fmat.node_tree.nodes.get("Principled BSDF")
    fbsdf.inputs["Base Color"].default_value = (0.03, 0.055, 0.095, 1.0)
    fbsdf.inputs["Roughness"].default_value = 0.42
    floor.data.materials.append(fmat)

    # 3-point Cold Night studio lights
    def add_light(name, loc, energy, color, size):
        ldata = bpy.data.lights.new(name, type='AREA')
        ldata.energy = energy
        ldata.color = color
        ldata.size = size
        lobj = bpy.data.objects.new(name, ldata)
        scene.collection.objects.link(lobj)
        lobj.location = loc
        direction = Vector((0, 0, 0.5)) - Vector(loc)
        lobj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
        return lobj

    add_light("KeyMoon", (4.5, -5.0, 6.0), 420, (0.78, 0.90, 1.0), 4.0)
    add_light("FillCyan", (-5.0, -3.0, 2.5), 140, (0.30, 0.72, 1.0), 5.0)
    add_light("RimWarm", (-2.0, 5.5, 4.0), 260, (0.95, 0.86, 0.72), 3.0)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 48
    cam_obj = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    # Shared ColdNight PBR material with emission + metallic/smoothness
    mat = bpy.data.materials.new("ColdNightRender")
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
    bsdf.inputs["Emission Strength"].default_value = 3.2

    tex_m = nodes.new("ShaderNodeTexImage")
    tex_m.image = bpy.data.images.load(str(TEX_DIR / "palette_metallic_smooth_512.png"))
    tex_m.image.colorspace_settings.name = 'Non-Color'
    tex_m.interpolation = "Closest"
    sep = nodes.new("ShaderNodeSeparateColor")
    links.new(tex_m.outputs["Color"], sep.inputs["Color"])
    links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
    inv = nodes.new("ShaderNodeMath")
    inv.operation = 'SUBTRACT'
    inv.inputs[0].default_value = 1.0
    links.new(tex_m.outputs["Alpha"], inv.inputs[1])
    links.new(inv.outputs[0], bsdf.inputs["Roughness"])

    return scene, cam_obj, mat, floor


scene, cam, mat, floor = setup_scene()

for name in PHASE2_MODELS:
    glb = MODELS_DIR / f"{name}.glb"
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(glb))
    imported = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in imported if o.type == 'MESH']
    for o in meshes:
        o.data.materials.clear()
        o.data.materials.append(mat)

    # Compute world bounding box
    pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
    low = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    high = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    center = (low + high) * 0.5
    radius = max((high - low).length * 0.5, 0.08)

    floor.location.z = low.z - 0.05
    # Place 3/4 hero camera framing cleanly
    az = math.radians(-38 if not name.startswith("Tool_") else -48)
    el = math.radians(24)
    dist = radius * 2.55
    cam.location = center + Vector((
        dist * math.cos(el) * math.sin(az),
        -dist * math.cos(el) * math.cos(az),
        dist * math.sin(el)
    ))
    cam.rotation_euler = (center - cam.location).to_track_quat('-Z', 'Y').to_euler()
    cam.data.clip_start = max(0.01, dist * 0.05)
    cam.data.clip_end = max(100.0, dist * 10.0)

    scene.render.filepath = str(OUT_DIR / f"{name}.png")
    bpy.ops.render.render(write_still=True)

    for o in imported:
        bpy.data.objects.remove(o, do_unlink=True)

print("Rendered all 10 Phase 2 studio preview PNGs.")
