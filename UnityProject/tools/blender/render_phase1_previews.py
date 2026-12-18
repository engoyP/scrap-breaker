"""Blender 5.3 Cycles turntable stills from the actual exported Phase 1 GLBs.

Usage: blender -b --python-exit-code 1 -P render_phase1_previews.py [-- Tool_Hammer ...]
All camera/light setup is local to this script. No preview fixtures go back into Unity.
"""
from math import cos, radians, sin
from pathlib import Path
import sys
import bpy
from mathutils import Quaternion, Vector

PROJECT = Path(__file__).resolve().parents[2]
ART = PROJECT / "Assets/_Project/Art"
OUTPUT = PROJECT.parent / "ArtAudio/model_previews"
# Azimuth (from front), elevation, camera roll. Emphasize the first-person
# tools' side plates and expose the power core beneath the broken bonnet.
VIEWS = {
    "Tool_Hammer": (-61, 17, -21),
    "Tool_CircularSaw": (-64, 19, 8),
    "Vehicle_DumpTrike": (46, 19, 0),
    "Hub_RecyclingStation": (-19, 9, 0),
    "Scrap_WoodCrate": (32, 24, 0),
    "Scrap_TireStack": (32, 34, 0),
    "Scrap_OilDrum": (24, 22, 0),
    "Scrap_CarWreck": (38, 19, 0),
    "Scrap_Generator": (-29, 17, 0),
    "Pickup_MetalChunk": (40, 24, 0),
    "Pickup_CircuitCore": (-29, 28, -9),
    "Pickup_RareGold": (30, 21, 0),
}


def rgb(code):
    def linear(c):
        return c/12.92 if c <= .04045 else ((c+.055)/1.055)**2.4
    return tuple(linear(int(code[i:i+2], 16)/255) for i in (0, 2, 4)) + (1,)


def finish_material(obj):
    # Unity replaces the GLB material with URP Lit. Restore exactly those maps
    # here too, including the linear R/A channel packing and nearest filtering.
    mat = obj.data.materials[0]
    tree = mat.node_tree
    bsdf = tree.nodes.get("Principled BSDF")

    def texture(name, data=False):
        img = tree.nodes.new("ShaderNodeTexImage")
        img.image = bpy.data.images.load(str(ART / f"Textures/palette_{name}_512.png"))
        img.interpolation = 'Closest'
        if data:
            img.image.colorspace_settings.name = 'Non-Color'
            img.image.alpha_mode = 'CHANNEL_PACKED'
        return img

    for node in tree.nodes:
        if node.type == 'TEX_IMAGE':
            node.interpolation = 'Closest'
    mask = texture("metallic_smooth", True)
    channel = tree.nodes.new("ShaderNodeSeparateColor")
    tree.links.new(mask.outputs["Color"], channel.inputs[0])
    tree.links.new(channel.outputs["Red"], bsdf.inputs["Metallic"])
    rough = tree.nodes.new("ShaderNodeMath")
    rough.operation = 'SUBTRACT'
    rough.inputs[0].default_value = 1
    tree.links.new(mask.outputs["Alpha"], rough.inputs[1])
    tree.links.new(rough.outputs[0], bsdf.inputs["Roughness"])
    tree.links.new(texture("emission").outputs["Color"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = 2.2


def lighting(scene, center, camera):
    scene.world = bpy.data.worlds.new("Midnight")
    scene.world.color = (.13, .17, .26)
    bpy.ops.mesh.primitive_plane_add(size=100, location=(0, 0, -.002))
    mat = bpy.data.materials.new("Navy seamless")
    mat.use_nodes = True
    floor = mat.node_tree.nodes.get("Principled BSDF")
    floor.inputs["Base Color"].default_value = rgb("0B1220")
    floor.inputs["Roughness"].default_value = .49
    floor.inputs["Specular IOR Level"].default_value = .065
    floor.inputs["Emission Color"].default_value = rgb("0B1220")
    floor.inputs["Emission Strength"].default_value = .45
    bpy.context.object.data.materials.append(mat)

    def panel(name, offset, width, height, color, watts):
        pos = center + camera @ Vector(offset)
        bpy.ops.object.light_add(type='AREA', location=pos)
        light = bpy.context.object
        light.name = name
        light.rotation_euler = (center-pos).to_track_quat('-Z', 'Y').to_euler()
        light.data.energy = watts
        light.data.color = rgb(color)[:3]
        light.data.shape = 'RECTANGLE'
        light.data.size, light.data.size_y = width, height

    panel("Warm softbox", (-2.35, 2.8, 2.6), 3.1, 2.4, "FFF2DF", 245)
    panel("Blue rim strip", (1.8, 2.1, -1.9), 1.2, 3.2, "69BCFF", 380)
    panel("Steel fill", (2.6, .1, 1.8), 1.3, 3.2, "B7D6FF", 115)
    panel("Low front bounce", (-.8, -.75, 3.2), 3.1, 1.25, "CDE1FF", 80)
    panel("Top edge", (-1.6, 1.2, -1.4), 1.9, .65, "C3E5FF", 105)


def compose(scene):
    graph = bpy.data.node_groups.new("Cold Night glow", 'CompositorNodeTree')
    scene.compositing_node_group = graph
    graph.interface.new_socket(name="Image", in_out='OUTPUT', socket_type='NodeSocketColor')
    source = graph.nodes.new("CompositorNodeRLayers")
    glow = graph.nodes.new("CompositorNodeGlare")
    glow.inputs["Type"].default_value = 'Fog Glow'
    glow.inputs["Quality"].default_value = 'High'
    glow.inputs["Threshold"].default_value = .95
    glow.inputs["Strength"].default_value = .72
    glow.inputs["Size"].default_value = .59
    out = graph.nodes.new("NodeGroupOutput")
    graph.links.new(source.outputs["Image"], glow.inputs["Image"])
    graph.links.new(glow.outputs["Image"], out.inputs["Image"])


def frame_model(scene, obj, name):
    # Fit the actual silhouette rather than the corners of its bounding box.
    azimuth, angle, roll = map(radians, VIEWS[name])
    direction = Vector((sin(azimuth)*cos(angle), -cos(azimuth)*cos(angle), sin(angle)))
    rot = direction.to_track_quat('Z', 'Y') @ Quaternion((0, 0, 1), roll)
    inv = rot.inverted()
    obj.data.transform(obj.matrix_world)
    obj.matrix_world.identity()
    vertices = obj.data.vertices
    ground_z = min(v.co.z for v in vertices)
    origin = Vector((0, 0, ground_z))
    points = [inv @ (v.co - origin) for v in vertices]
    low = Vector(min(p[i] for p in points) for i in range(3))
    high = Vector(max(p[i] for p in points) for i in range(3))
    scale = 2/max((high-low).xy)
    obj.scale = (scale,) * 3
    obj.location = -origin*scale
    center = rot @ ((low+high)*(.5*scale))
    bpy.ops.object.camera_add(location=center+direction*7, rotation=rot.to_euler())
    scene.camera = bpy.context.object
    scene.camera.data.type = 'ORTHO'
    scene.camera.data.ortho_scale = 2.37
    lighting(scene, center, direction.to_track_quat('Z', 'Y'))


def render(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.seed = 20
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 3
    scene.cycles.sample_clamp_indirect = 3
    scene.render.resolution_x = scene.render.resolution_y = 512
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.filepath = str(OUTPUT / f"{name}.png")
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Medium High Contrast'
    bpy.ops.import_scene.gltf(filepath=str(ART / f"Models/{name}.glb"), merge_vertices=False)
    obj, = [o for o in scene.objects if o.type == 'MESH']
    finish_material(obj)
    frame_model(scene, obj, name)
    compose(scene)
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    OUTPUT.mkdir(parents=True, exist_ok=True)
    names = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else VIEWS
    for name in names:
        print(f"Preview {name}", flush=True)
        render(name)

