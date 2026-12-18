"""Phase 1 procedural hard-surface kit. Blender 5.3, metres, -Y forward, Z up.

Run with --background --python-exit-code 1 --python build_phase1_assets.py
Optionally append -- ModelName ... for a subset. All shapes bake to one mesh
with one palette material. Each disconnected solid gets its own bevel clamp.
"""
from contextlib import contextmanager
import json
import math
from pathlib import Path
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

PROJECT = Path(__file__).resolve().parents[2]
ART = PROJECT / "Assets/_Project/Art"
palette = PROJECT.parent / "ArtAudio/textures/palette_map.json"
entries = json.loads(palette.read_text(encoding="utf-8-sig"))["entries"]
uv = {p["index"]: p["uvCenter"] for p in entries}
pieces = []
frame = Matrix.Identity(4)


def setup():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = 'METRIC'
    mat = bpy.data.materials.new("ColdNight")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    image = nodes.new("ShaderNodeTexImage")
    image.image = bpy.data.images.load(str(ART / "Textures/palette_albedo_512.png"))
    image.interpolation = "Closest"
    mat.node_tree.links.new(image.outputs[0], nodes.get("Principled BSDF").inputs["Base Color"])
    return mat


def placement(origin, angles):
    return Matrix.Translation(origin) @ Euler(tuple(map(math.radians, angles))).to_matrix().to_4x4()


@contextmanager
def group(origin, angles=(0, 0, 0)):
    """Nested local frame for tilting a whole subassembly around its pivot."""
    global frame
    old = frame
    frame = frame @ placement(origin, angles)
    try:
        yield
    finally:
        frame = old


def solid(color, vertices, faces, size=None, transform=None):
    if size is None:
        size = [max(col) - min(col) for col in zip(*vertices)]
    if min(size) <= 0:
        raise ValueError(f"Flat or negative primitive {size}")
    mesh = bpy.data.meshes.new("Stock")
    mesh.from_pydata(vertices, [], faces)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    mesh.transform(frame if transform is None else frame @ transform)
    mesh.update()
    obj = bpy.data.objects.new("Stock", mesh)
    bpy.context.scene.collection.objects.link(obj)
    bevel = obj.modifiers.new("Rolled edge", "BEVEL")
    bevel.width = max(.004, min(.032, min(size) * .09))
    bevel.segments = 2
    bevel.use_clamp_overlap = True
    bevel.limit_method = 'ANGLE'
    bevel.angle_limit = math.radians(32)
    bevel.harden_normals = True
    pieces.append((obj, color))


def strip(n, a=0, b=None, closed=True):
    if b is None:
        b = a + n
    return [(a+i, a+(i+1)%n, b+(i+1)%n, b+i) for i in range(n if closed else n-1)]


def loft(color, lower, upper, size=None, transform=None):
    """Connect two matching polygon profiles, including tapered and sheared sections."""
    n = len(lower)
    assert n == len(upper) and n >= 3
    faces = [tuple(range(n)), tuple(range(n, n*2))] + strip(n)
    solid(color, list(lower) + list(upper), faces, size, transform)


def block(color, size, transform):
    x, y, z = (d/2 for d in size)
    base = [(-x, -y, -z), (x, -y, -z), (x, y, -z), (-x, y, -z)]
    loft(color, base, [(a, b, z) for a, b, _ in base], size, transform)


def box(color, pos, size, angles=(0, 0, 0)):
    block(color, size, placement(pos, angles))


def section(points, distance, axis):
    return [((distance, u, v) if axis == "x" else (u, distance, v) if axis == "y"
             else (u, v, distance)) for u, v in points]


def prism(color, points, center, depth, axis="x"):
    """Extrude a polygon in the YZ, XZ or XY plane along the selected axis."""
    loft(color, section(points, center-depth/2, axis), section(points, center+depth/2, axis))


def circle(radius, sides, start=0, end=360, closed=True):
    points = []
    for i in range(sides if closed else sides+1):
        a = math.radians(start + (end-start)*i/sides)
        points.append((radius*math.cos(a), radius*math.sin(a)))
    return points


def drum(color, pos, radius, depth, axis="z", sides=16):
    with group(pos):
        prism(color, circle(radius, sides), 0, depth, axis)


def beam(color, start, end, width, depth=None, sides=0):
    """Two-point strut or tube. The width of a tube is its outside diameter."""
    delta = Vector(end) - Vector(start)
    transform = Matrix.Translation(Vector(start) + delta/2) @ delta.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    if sides:
        points = circle(width/2, sides)
        loft(color, section(points, -delta.length/2, 'z'), section(points, delta.length/2, 'z'),
             (width, width, delta.length), transform)
    else:
        block(color, (width, depth or width, delta.length), transform)


def arc(color, pos, outer, inner, depth, start, end, axis="x", sides=12):
    """Annular segment with real internal walls and capped ends, or a seamless ring."""
    closed = abs(end-start) == 360
    n = sides if closed else sides + 1
    vertices, faces = [], []
    for j, (r, offset) in enumerate(((outer, -1), (outer, 1), (inner, 1), (inner, -1))):
        vertices.extend(section(circle(r, sides, start, end, closed), offset*depth/2, axis))
        faces.extend(strip(n, j*n, (j+1)%4*n, closed))
    if not closed:
        faces.extend([(0, n, n*2, n*3), (n-1, n*2-1, n*3-1, n*4-1)])
    with group(pos):
        solid(color, vertices, faces, (outer-inner, depth, outer*2))


def ring(color, pos, outer, inner, depth, axis="z", sides=16):
    arc(color, pos, outer, inner, depth, 0, 360, axis, sides)


def save(name, material):
    # Evaluate all per-island bevels together. Joining first would let one
    # tiny screw limit the bevel width of a whole hull.
    for piece, _ in pieces:
        piece.select_set(True)
    bpy.context.view_layer.objects.active = pieces[0][0]
    bpy.ops.object.convert(target='MESH')
    # UV interpolation by the bevel modifier can shift a centre by one ULP.
    # Write each island's exact palette address after bevels are baked.
    for piece, color in pieces:
        mesh = piece.data
        # At a clamped 4 mm fillet the two bevel rails can meet. Weld only
        # within this part to preserve panel gaps and avoid zero-area triangles.
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
        bmesh.ops.dissolve_degenerate(bm, edges=list(bm.edges), dist=1e-7)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        mesh.uv_layers.new().data.foreach_set("uv", list(uv[color]) * len(mesh.loops))
    bpy.ops.object.join()
    pieces.clear()
    obj = bpy.context.object
    obj.name = obj.data.name = name
    mesh = obj.data
    mesh.materials.append(material)
    if not name.startswith("Tool_"):
        low = Vector(min(v.co[i] for v in mesh.vertices) for i in range(3))
        high = Vector(max(v.co[i] for v in mesh.vertices) for i in range(3))
        offset = (low + high) / 2
        offset.z = low.z
        mesh.transform(Matrix.Translation(-offset))
    bpy.ops.object.shade_smooth()
    mesh.set_sharp_from_angle(angle=math.radians(55))
    normal = obj.modifiers.new("Area weighted panels", "WEIGHTED_NORMAL")
    normal.mode = 'FACE_AREA_WITH_ANGLE'
    normal.keep_sharp = True
    bpy.ops.object.modifier_apply(modifier=normal.name)
    output = ART / "Models" / (name + ".glb")
    output.parent.mkdir(exist_ok=True, parents=True)
    bpy.ops.export_scene.gltf(filepath=str(output), export_format='GLB', use_selection=True,
                              export_yup=True, export_texcoords=True, export_tangents=False,
                              export_normals=True, export_animations=False)
    bpy.ops.object.delete()
    bpy.data.orphans_purge(do_recursive=True)


def hammer():
    # Grip pivot at the operator's palm. Ribs bulge through the middle.
    drum(34, (0, 0, .006), .035, .264, sides=12)
    for i in range(11):
        z = -.113 + i*.022
        r = .037 + .005 * math.sin(math.pi*i/10)
        drum(34 if i%3 else 59, (0, 0, z), r, .015, sides=12)
    for z in (-.135, .127):
        drum(13, (0, 0, z), .047, .024, sides=10)
        drum(32, (0, 0, z+.003), .048, .009, sides=10)
    drum(59, (0, 0, -.154), .041, .018, sides=10)
    ring(14, (0, 0, -.165), .033, .024, .009, sides=10)
    drum(40, (0, 0, -.165), .019, .006, sides=10)
    drum(32, (0, 0, .207), .036, .15, sides=8)
    # Inlaid charge rail facing the player, and separate side power buses.
    for angle in (0, 90, -90):
        with group((0, 0, 0), (0, 0, angle)):
            box(34, (0, .033, .197), (.029, .012, .104))
            box(40, (0, .040, .206), (.011, .005, .064))
            box(40, (0, .040, .159), (.011, .005, .013))
    for z, r, h, c in [(.256, .044, .025, 59), (.270, .046, .012, 15),
                       (.282, .055, .016, 14), (.299, .065, .023, 13)]:
        drum(c, (0, 0, z), r, h, sides=10)

    # Cast head, amber impact band, copper field coil and replaceable face.
    z = .372
    for y, r, length, c in [(0, .089, .153, 13), (-.074, .091, .024, 59),
                            (-.092, .082, .018, 44), (-.112, .079, .029, 13),
                            (-.139, .087, .036, 15), (-.16, .085, .011, 59),
                            (-.179, .095, .033, 14), (-.199, .083, .014, 28)]:
        with group((0, y, z), (0, 22.5, 0)):
            drum(c, (0, 0, 0), r, length, "y", 8)
    for y in (-.129, -.141, -.153):
        with group((0, y, z), (0, 22.5, 0)):
            ring(15, (0, 0, 0), .091, .082, .007, "y", 8)
    ring(58, (0, -.206, z), .057, .052, .004, "y", 12)
    drum(14, (0, -.206, z), .032, .004, "y", 8)
    with group((0, 0, z)):
        casing = [(-.066, -.053), (.042, -.065), (.089, -.014),
                  (.089, .046), (.048, .077), (-.066, .069)]
        prism(32, casing, 0, .169)
        box(34, (.0, .005, .078), (.087, .104, .015))
        for y in (-.027, 0, .027):
            box(58, (0, y, .086), (.076, .014, .009))
        for side in (-1, 1):
            drum(59, (.086*side, 0, 0), .052, .015, "x", 8)
            ring(14, (.095*side, 0, 0), .042, .034, .009, "x", 12)
            drum(13, (.095*side, 0, 0), .032, .009, "x", 12)
            # Lightning stamp in the drive cap.
            prism(40, [(-.001, .023), (-.017, -.002), (-.003, -.002),
                       (-.007, -.022), (.016, .006), (.003, .006), (.009, .023)],
                  .101*side, .004)
            for y, h in ((-.046, .052), (.058, .039), (.044, -.035)):
                drum(59, (.086*side, y, h), .008, .009, "x", 6)
            # Swept split wedges: thicken at the socket, taper and part at the tips.
            sections = []
            for y, h, w, t, split in [(.057, .012, .056, .077, .031),
                                      (.121, .01, .053, .06, .033),
                                      (.175, -.008, .047, .046, .035),
                                      (.221, -.044, .04, .03, .038),
                                      (.257, -.101, .031, .009, .043)]:
                sections.append([(side*split+i*w/2, y, h+j*t/2)
                                 for i, j in ((-1,-1), (1,-1), (1,1), (-1,1))])
            for i, (a, b) in enumerate(zip(sections, sections[1:])):
                loft(14 if i == 3 else 58, a, b)
    box(34, (0, .08, .362), (.023, .013, .054))
    box(40, (0, .089, .362), (.01, .006, .035))


def saw():
    # Rear pistol grip at pivot, trigger and top bridge into the motor.
    with group((0, 0, 0), (14, 0, 0)):
        box(34, (0, 0, 0), (.068, .071, .247))
        for i in range(6):
            box(59, (0, 0, -.075+i*.026), (.074, .075, .012))
        box(33, (0, -.04, .053), (.046, .025, .063), (12, 0, 0))
    prism(32, [(.013, .076), (.009, .133), (-.205, .177), (-.227, .073), (-.147, .056),
               (-.116, .104), (-.053, .099)], 0, .085)
    # The operator looks down the bridge. Keep the illuminated insert and
    # transverse grip ribs visible even when the lower battery is off screen.
    with group((0, -.087, .153), (-11.6, 0, 0)):
        box(34, (0, 0, 0), (.066, .161, .012))
        for i in range(4):
            box(58, (0, -.059+.021*i, .007), (.05, .011, .009))
        box(40, (0, .048, .007), (.036, .012, .006))
        box(40, (0, .026, .007), (.036, .012, .006))
    box(59, (0, -.175, .021), (.146, .143, .235), (-9, 0, 0))
    # Battery sled, copper blades, latch and individual state-of-charge LEDs.
    box(13, (0, -.015, -.12), (.121, .217, .035))
    box(34, (0, -.015, -.168), (.145, .209, .079))
    box(32, (0, -.015, -.207), (.148, .215, .02))
    box(33, (0, .092, -.145), (.064, .016, .021))
    for i in range(4):
        box(40, (-.045+.03*i, .092, -.175), (.021, .009, .018))
    for s in (-1, 1):
        box(40, (.073*s, -.02, -.172), (.006, .118, .016))
        for i in range(3):
            box(15, (.062*s, -.085+i*.034, -.115), (.013, .021, .029))
    y, z, x = -.302, .026, -.105
    for u, r, width, c in [(.026, .119, .233, 13), (.082, .125, .13, 32),
                            (.154, .11, .022, 34), (.168, .094, .014, 58)]:
        drum(c, (u, y, z), r, width, "x", 16)
    for u in (.04, .068, .096, .124):
        ring(13, (u, y, z), .13, .113, .013, "x", 16)
    for i in range(7):
        box(59, (.176, y, z + (i-3)*.022), (.008, .142-.012*abs(i-3), .013))

    with group((x, y, z)):
        # Asymmetric carbide tips lean in the same cutting direction.
        drum(14, (0, 0, 0), .181, .015, "x", 48)
        for i in range(24):
            with group((0, 0, 0), (i*15, 0, 0)):
                prism(31, [(.167, -.019), (.202, -.006), (.203, .017),
                           (.185, .009), (.173, .019)], 0, .019)
        for offset in (-.008, .008):
            ring(28, (offset, 0, 0), .166, .155, .003, "x", 36)
        for i in range(6):
            with group((0, 0, 0), (i*60, 0, 0)):
                arc(58, (-.009, 0, 0), .131, .117, .004, 0, 36, sides=6)
        # A cast crescent with dark gasket, stepped side skin and louver vents.
        arc(59, (0, 0, 0), .239, .209, .083, -9, 191, sides=24)
        arc(32, (0, 0, 0), .252, .215, .076, -6, 188, sides=24)
        arc(32, (-.035, 0, 0), .242, .099, .025, -4, 185, sides=24)
        arc(59, (-.048, 0, 0), .125, .11, .008, -4, 185, sides=24)
        arc(33, (-.049, 0, 0), .227, .214, .009, 11, 171, sides=24)
        for angle in (5, 42, 135, 178):
            with group((0, 0, 0), (angle, 0, 0)):
                drum(59, (-.051, .181, 0), .012, .013, "x", 6)
        for angle in range(57, 126, 10):
            with group((0, 0, 0), (angle, 0, 0)):
                box(34, (-.049, .169, 0), (.009, .061, .018), (19, 0, 0))
                box(58, (-.054, .169, -.006), (.007, .058, .006), (19, 0, 0))
        for u, r, width, c in [(-.027, .083, .044, 59), (-.054, .067, .024, 33),
                                (-.069, .046, .015, 14), (-.081, .028, .014, 13)]:
            drum(c, (u, 0, 0), r, width, "x", 12 if c != 13 else 6)
        drum(40, (-.089, 0, 0), .013, .006, "x", 8)
        for angle in (0, 120, 240):
            with group((0, 0, 0), (angle, 0, 0)):
                drum(59, (-.067, .056, 0), .007, .006, "x", 6)
        box(34, (.009, -.239, .054), (.094, .065, .071), (-9, 0, 0))
        drum(58, (0, -.271, .052), .025, .018, 'y', 8)
        drum(42, (0, -.283, .052), .016, .009, 'y', 12)

    # Keep the inner end of the D-handle clear of the 68-degree view's HP ring.
    for v in (-.196, -.389):
        beam(13, (.012, v, .085), (.053, v, .202), .043, sides=8)
        beam(32, (.052, v, .196), (.146, v, .193), .047, sides=8)
        drum(59, (.045, v, .16), .021, .034, "x", 8)
    drum(34, (.135, -.293, .196), .032, .238, "y", 12)
    for i in range(7):
        drum(59, (.135, -.361+i*.023, .196), .034, .011, "y", 12)
    for u in (-.169, -.042):
        box(13, (u, -.292, -.096), (.039, .456, .016))
    box(58, (-.106, -.505, -.095), (.164, .034, .018))
    box(58, (-.106, -.078, -.095), (.164, .034, .018))


def metal():
    # Short rolled I-section, capped welds and two offset inspection bands.
    profile = [(-.094, 0), (.094, 0), (.094, .032), (.034, .032), (.019, .049),
               (.019, .125), (.034, .142), (.094, .142), (.094, .174),
               (-.094, .174), (-.094, .142), (-.034, .142), (-.019, .125),
               (-.019, .049), (-.034, .032), (-.094, .032)]
    prism(14, profile, 0, .323)
    for x in (-.158, .158):
        prism(28, profile, x, .014)
    for x, c, width in [(-.073, 13, .041), (.074, 13, .041), (.074, 40, .013)]:
        for z in (.016, .158):
            box(c, (x, 0, z), (width, .202 if c == 40 else .197, .043 if c == 40 else .038))
    for s in (-1, 1):
        box(40, (0, s*.024, .055), (.29, .01, .011))
        for x in (-.092, .092):
            drum(59, (x, .023*s, .095), .018, .014, "y", 8)


def foil(color, outline, y, side):
    """Flush screen-printed track on either face of a wafer, with no hidden sidewalls."""
    mesh = bpy.data.meshes.new("Foil")
    verts = section(outline, y, "y")
    mesh.from_pydata(verts, [], [tuple(range(len(verts)))])
    mesh.update()
    if mesh.polygons[0].normal.y * side < 0:
        mesh.flip_normals()
    mesh.transform(frame)
    obj = bpy.data.objects.new("Foil", mesh)
    bpy.context.scene.collection.objects.link(obj)
    pieces.append((obj, color))


def circuit():
    with group((0, 0, .138), (-19, 0, 0)):
        profile = [(-.142, -.066), (-.116, -.092), (.113, -.092), (.144, -.061),
                   (.144, .081), (.104, .117), (-.124, .117), (-.142, .099)]
        prism(21, profile, 0, .023, 'y')
        prism(16, profile, -.013, .008, 'y')
        box(34, (0, 0, -.097), (.21, .032, .042))
        for i in range(8):
            box(25, (-.0875+i*.025, 0, -.114), (.016, .034, .062))
        for s in (-1, 1):
            box(59, (0, s*.023, .016), (.119, .029, .123))
            box(30, (0, s*.04, .016), (.094, .012, .098))
            # Diamond orientation carries through to the pickup marker at a distance.
            for j, (color, r) in enumerate(((54, .039), (34, .024), (40, .012))):
                foil(color, [(-r, .016), (0, .016+r), (r, .016), (0, .016-r)],
                     s*(.047+j*.001), s)
            for direction in (-1, 1):
                for i in range(4):
                    h = -.023+i*.025
                    end = h + (.025 if i >= 2 else -.024)
                    c = 54 if i in (1, 3) else 40
                    track = [(.069, h-.005), (.074, h-.005), (.094, end-.005),
                             (.123, end-.005), (.123, end+.005), (.094, end+.005),
                             (.074, h+.005), (.069, h+.005)]
                    foil(c, [(u*direction, v) for u, v in track], s*.018, s)
                    foil(25, [(u+.123*direction, v+end) for u, v in circle(.009, 8)], s*.019, s)
                    foil(25, [(u*direction, h+v) for u, v in
                              ((.058, -.006), (.076, -.006), (.076, .006), (.058, .006))],
                         s*.021, s)
            for x in (-.042, -.021, 0, .021, .042):
                foil(14, [(x+u, v) for u, v in ((-.006, .076), (.006, .076),
                     (.006, .099), (-.006, .099))], s*.021, s)


def gold():
    # Unequal octagonal shoulders leave a large, unmistakable luminous silhouette.
    def facet(r, z):
        return [(x, y, z) for x, y in circle(r, 8)]
    loft(25, facet(.064, .032), facet(.125, .147))
    loft(41, facet(.125, .146), facet(.115, .235))
    loft(41, facet(.115, .234), facet(.049, .31))
    drum(41, (0, 0, .31), .048, .009, sides=8)
    drum(29, (0, 0, .025), .099, .05, sides=8)
    ring(25, (0, 0, .039), .106, .092, .019, sides=8)
    for a in range(0, 360, 90):
        with group((0, 0, 0), (0, 0, a+13)):
            prism(29, [(.046, .019), (.088, .004), (.147, .117), (.141, .212),
                       (.093, .278), (.085, .26), (.112, .204), (.11, .13)], 0, .038, "y")
            box(25, (.14, 0, .16), (.024, .048, .032))
            box(41, (.154, 0, .16), (.009, .023, .014))


def main():
    from phase1_machines import trike, station
    from phase1_scrap import crate, tires, barrel, car, generator
    recipes = dict(Tool_Hammer=hammer, Tool_CircularSaw=saw, Vehicle_DumpTrike=trike,
                   Hub_RecyclingStation=station, Scrap_WoodCrate=crate, Scrap_TireStack=tires,
                   Scrap_OilDrum=barrel, Scrap_CarWreck=car, Scrap_Generator=generator,
                   Pickup_MetalChunk=metal, Pickup_CircuitCore=circuit, Pickup_RareGold=gold)
    material = setup()
    material.use_fake_user = True
    names = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else list(recipes)
    for name in names:
        print(f"Building {name}", flush=True)
        recipes[name]()
        save(name, material)


if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    sys.dont_write_bytecode = True
    # Geometry modules must share this script's active transform and output mesh.
    sys.modules["build_phase1_assets"] = sys.modules[__name__]
    main()

