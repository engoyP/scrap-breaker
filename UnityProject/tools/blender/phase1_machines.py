"""The collection trike and the recycling depot. Blender -Y faces Unity +Z."""
from math import cos, sin, tau, degrees

from build_phase1_assets import box, drum, ring, beam, prism, loft, arc, group


def _deck(x, y, z, width, length, cut):
    """Chamfered horizontal footprint, also used for sloping cab armour."""
    a, b = width / 2, length / 2
    return [(x + u, y + v, z) for u, v in (
        (-a + cut, -b), (a - cut, -b), (a, -b + cut), (a, b - cut),
        (a - cut, b), (-a + cut, b), (-a, b - cut), (-a, -b + cut))]


def _wheel(x, y, side=0):
    # The front wheel exposes both rock guards. Only the outboard face shows at the rear.
    z = .341
    drum(10, (x, y, z), .317, .254, "x", 20)
    for i in range(16):
        angle = tau * i / 16
        box(34, (x, y + .315*cos(angle), z + .315*sin(angle)),
            (.278, .052, .089), (degrees(angle), 0, (-1)**i * 5))
    for s in (side,) if side else (-1, 1):
        drum(59, (x + s*.127, y, z), .219, .021, "x")
        ring(14, (x + s*.14, y, z), .206, .172, .034, "x")
        drum(35, (x + s*.144, y, z), .136, .034, "x", 12)
        drum(13, (x + s*.171, y, z), .067, .053, "x", 8)
        for j in range(5):
            angle = tau*j/5
            drum(31, (x + s*.166, y + .098*cos(angle), z + .098*sin(angle)), .017, .02, "x", 6)


def _cargo_bed():
    # A genuinely open bin with a stepped sill, raised rub rails and a raked gate.
    box(13, (0, .659, .773), (1.49, 1.218, .108))
    box(35, (0, .66, .839), (1.506, 1.22, .061))
    for x in (-.53, -.265, 0, .265, .53):
        box(36, (x, .67, .875), (.058, 1.14, .028))
    box(35, (0, .087, 1.132), (1.47, .089, .594))
    box(14, (0, .082, 1.431), (1.566, .107, .047))
    for s in (-1, 1):
        # A double-acting hydraulic ram forward of each wheel, with bright exposed shaft.
        start, join, end = (s*.592, .378, .418), (s*.592, .18, .655), (s*.592, .034, .83)
        beam(36, start, join, .123, sides=12)
        beam(14, join, end, .072, sides=12)
        for _, y, z in (start, end):
            drum(32, (s*.61, y, z), .069, .123, "x", 8)
        prism(35, [(.046, .809), (1.24, .809), (1.348, 1.394),
                   (1.258, 1.431), (.046, 1.431)], s*.722, .075)
        box(14, (s*.736, .696, 1.438), (.134, 1.324, .058))
        box(36, (s*.742, .651, .838), (.125, 1.239, .098))
        for i in range(5):
            box(35, (s*.78, .132 + i*.275, 1.132), (.062, .077, .539), (-9, 0, 0))
        box(32, (s*.77, .116, 1.336), (.088, .169, .073))
        box(57, (s*.765, 1.241, 1.337), (.088, .166, .074))
        drum(59, (s*.752, 1.244, .883), .07, .129, "x", 8)
        box(13, (s*.58, 1.263, .744), (.349, .135, .173))
        box(42, (s*.58, 1.335, .757), (.232, .035, .067))
    with group((0, 1.283, 1.13), (-10, 0, 0)):
        box(35, (0, 0, 0), (1.412, .073, .579))
        box(14, (0, 0, .289), (1.448, .096, .047))
        for x in (-.565, -.416, .416, .565):
            box(36, (x, .045, 0), (.058, .048, .538))
        box(13, (0, .042, .057), (.575, .048, .115))
        box(32, (0, .072, .054), (.359, .042, .048))
    # Slide-out power cassette between the rear wheels.
    box(59, (0, 1.108, .553), (.863, .389, .285))
    box(36, (0, 1.311, .56), (.76, .048, .215))
    box(34, (0, 1.342, .56), (.643, .029, .156))
    for j in range(6):
        box(40, (-.258 + j*.102, 1.361, .56), (.069, .022, .094), (0, 15, 0))


def _cockpit():
    # Fork fairing. Its top edge narrows and sets back from the headlamp pods.
    loft(35, _deck(0, -1.014, .763, .748, .46, .1),
         _deck(0, -.992, 1.211, 1.049, .496, .11))
    box(59, (0, -1.239, .994), (.902, .086, .247))
    box(13, (0, -1.227, .824), (.816, .133, .087))
    for z in (.943, .998, 1.053):
        box(58, (0, -1.291, z), (.282, .04, .025))
    # Low tinted wind deflector. The opaque palette must leave the sight line above it open.
    glass = [(-1.206, 1.21), (-1.164, 1.196), (-1.036, 1.427), (-1.068, 1.441)]
    prism(56, glass, 0, .934)
    box(58, (0, -1.057, 1.431), (.949, .041, .032))
    box(13, (0, -1.00, 1.21), (1.052, .449, .065))
    box(32, (0, -1.237, 1.201), (.622, .037, .059))
    # Helmet is at (0, -.35, 1.7), 68 degree vertical FOV. Tilt the display towards it.
    box(13, (0, -.942, 1.274), (.352, .099, .11))
    with group((0, -.963, 1.405), (25, 0, 0)):
        box(34, (0, 0, 0), (.494, .108, .24))
        box(58, (0, .053, 0), (.422, .022, .188))
        box(52, (0, .068, 0), (.394, .016, .159))
        box(56, (0, .079, 0), (.357, .012, .121))
        for i in range(5):
            box(44 if i == 4 else 40, (-.146 + i*.039, .089, -.02 + .006*i),
                (.025, .011, .034 + .012*i))
        for z, length in ((.024, .118), (-.019, .075)):
            box(52, (.154 - length/2, .089, z), (length, .01, .019))
    drum(59, (0, -.775, 1.256), .026, 1.036, "x", 12)
    for s in (-1, 1):
        box(58, (s*.298, -1.28, .998), (.245, .054, .164), (0, -s*9, 0))
        box(51, (s*.298, -1.312, .998), (.213, .03, .116), (0, -s*9, 0))
        box(44, (s*.465, -1.183, 1.114), (.054, .069, .105), (0, 0, s*37))
        drum(34, (s*.401, -.775, 1.256), .044, .211, "x", 12)
        drum(33, (s*.303, -.775, 1.256), .049, .037, "x", 12)
        # Inverted U side frames and kick rails, with angled front legs.
        x = s*.508
        path = [(x, -.031, .522), (x, -.031, 1.928), (x, -.163, 2.069),
                (x, -.659, 2.069), (x, -1.176, 1.217), (x, -.939, .511)]
        for p, q in zip(path, path[1:]):
            beam(13, p, q, .081, sides=12)
        beam(35, (x, -.028, 1.014), (x, -.407, .526), .084, sides=12)
        box(58, (s*.485, -.552, .469), (.269, .934, .069))
        box(32, (s*.616, -.547, .467), (.029, .483, .051))
        beam(13, (x, -.986, 1.475), (s*.669, -.977, 1.59), .027, sides=12)
        box(35, (s*.68, -.983, 1.627), (.17, .075, .124), (0, 0, -s*12))
        box(14, (s*.68, -.941, 1.627), (.14, .021, .087), (0, 0, -s*12))
    # Contoured seat, overhead sunshield and a caged amber rotary beacon.
    box(34, (0, -.368, .782), (.603, .514, .148), (-5, 0, 0))
    box(34, (0, -.12, 1.074), (.58, .119, .551), (-8, 0, 0))
    box(59, (0, -.111, 1.413), (.342, .14, .166))
    loft(35, _deck(0, -.411, 2.052, 1.193, .862, .094),
         _deck(0, -.405, 2.144, 1.07, .741, .107))
    box(13, (0, -.808, 2.058), (.846, .099, .061))
    drum(59, (0, -.365, 2.169), .131, .068, sides=12)
    drum(44, (0, -.365, 2.266), .097, .147, sides=12)
    drum(14, (0, -.365, 2.345), .103, .026, sides=12)
    for s in (-1, 1):
        box(59, (s*.096, -.365, 2.267), (.024, .043, .151), (17, 0, 0))


def trike():
    # Keep both the mudguard and the extended top of the rear gate within the 2.78 m chassis.
    axle = -1.026
    _wheel(0, axle)
    arc(35, (0, axle, .341), .407, .369, .352, 37, 151, "x", 10)
    drum(13, (0, .758, .341), .093, 1.25, "x", 12)
    box(13, (0, .23, .403), (.96, 1.68, .216))
    box(36, (0, .044, .617), (.865, 1.277, .242))
    for s in (-1, 1):
        _wheel(s*.613, .758, s)
        x = s*.204
        beam(36, (x, axle - .008, .31), (x, -.972, .619), .099, sides=12)
        beam(28, (x, -.972, .619), (x, -.896, .982), .066, sides=12)
        drum(32, (s*.235, axle, .341), .054, .059, "x", 8)
        box(33, (s*.778, .749, .742), (.06, .672, .055))
    _cargo_bed()
    _cockpit()


def _beacon():
    # Open tapered lattice. The four faces share corner posts and alternate diagonal bracing.
    cy = .503
    loft(13, _deck(0, cy, 3.536, 2.18, 2.18, .25), _deck(0, cy, 4.033, 1.712, 1.712, .21))
    box(58, (0, cy, 4.06), (1.766, 1.766, .097))
    drum(59, (0, cy, 5.552), .241, 3.05, sides=8)
    for sign in (-1, 1):
        box(43, (.223*sign, cy, 5.578), (.063, .114, 2.844))
        box(43, (0, cy + .223*sign, 5.578), (.114, .063, 2.844))
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]

    def point(face, tier):
        u, v = corners[face % 4]
        span = .749 - tier*.094
        return u*span, cy + v*span, 4.083 + tier*.992

    for face in range(4):
        beam(58, point(face, 0), point(face, 3), .141)
        for tier in range(3):
            a, b = face, face + 1
            if (face + tier) % 2:
                a, b = b, a
            beam(36, point(a, tier), point(b, tier + 1), .109)
            if tier:
                beam(14, point(a, tier), point(b, tier), .084)
    # Emerald collar lights bracket a suspended crown of downward-facing chevrons.
    drum(36, (0, cy, 7.115), .86, .197, sides=12)
    drum(43, (0, cy, 7.299), .837, .184, sides=12)
    drum(59, (0, cy, 7.996), .669, 1.258, sides=12)
    for angle in (0, 90, 180, 270):
        with group((0, cy, 7.93), (0, 0, angle)):
            prism(13, [(-.608, -.324), (0, -.593), (.608, -.324), (.608, .495),
                       (0, .276), (-.608, .495)], -.592, .209, "y")
            for z in (-.375, .009):
                prism(43, [(-.493, z + .222), (0, z), (.493, z + .222),
                           (.493, z + .48), (0, z + .258), (-.493, z + .48)], -.705, .074, "y")
    drum(43, (0, cy, 8.689), .837, .198, sides=12)
    drum(58, (0, cy, 8.849), .878, .138, sides=12)
    drum(43, (0, cy, 9.048), .603, .262, sides=12)
    drum(13, (0, cy, 9.228), .666, .124, sides=12)
    drum(43, (0, cy, 9.38), .223, .228, sides=8)


def _shredder():
    # Both cutter shafts sit back in a real shadow box. The gate flares towards the deck.
    box(63, (0, .786, 1.52), (2.88, .309, 2.184))
    box(22, (0, -.031, 2.404), (2.866, 1.531, .173))
    box(22, (0, -.079, .594), (2.871, 1.541, .298))
    prism(13, [(-1.721, .187), (-.531, .187), (-.531, .853), (-1.721, .423)],
          0, 2.942)
    box(58, (0, -1.719, .367), (2.84, .092, .158))
    box(48, (0, -1.772, .368), (1.511, .038, .053))
    for i in range(-3, 4):
        box(36, (i*.331, -1.181, .618), (.092, 1.062, .049), (20, 0, 0))
    for s in (-1, 1):
        x = s*.536
        drum(13, (x, .058, 1.523), .36, 1.749, sides=12)
        # Offset the cutting discs so opposite teeth mesh instead of colliding.
        for level in range(5):
            z = .88 + level*.304 + s*.073
            drum(58, (x, .058, z), .496, .13, sides=12)
            for j in range(3):
                angle = tau * (j/6 - .403 + (level % 2)*.061)
                box(14, (x + .486*cos(angle), .058 + .486*sin(angle), z),
                    (.153, .174, .132), (0, 0, degrees(angle) + s*25))
        # Broad flared cheeks with angled entry rails and recessed warning lamps.
        prism(36, [(-1.661, .171), (.996, .171), (.996, 2.56), (-.935, 2.56),
                   (-1.332, 2.239), (-1.661, .804)], s*1.368, .319)
        box(32, (s*1.371, -1.514, 1.537), (.298, .142, 1.528), (-13, 0, 0))
        box(48, (s*1.371, -1.596, 1.54), (.098, .035, 1.292), (-13, 0, 0))
        box(59, (s*1.368, -1.664, .615), (.342, .17, .312))
        box(44, (s*1.368, -1.756, .619), (.195, .035, .085))
    prism(13, [(-1.377, 2.313), (-.656, 2.313), (-.656, 2.736),
               (-1.175, 2.736), (-1.377, 2.591)], 0, 3.093)
    box(7, (0, -1.381, 2.478), (2.913, .039, .218))
    for j in range(-5, 6):
        box(44, (j*.241, -1.408, 2.478), (.118, .029, .238), (0, 28, 0))
    box(48, (0, -1.329, 2.303), (2.54, .056, .063))


def _kiosk():
    x = -2.11
    box(59, (x, -1.144, .259), (1.062, .912, .232))
    prism(6, [(-1.529, .319), (-.789, .319), (-.789, 2.121), (-1.248, 2.121),
              (-1.524, 1.273), (-1.72, 1.101), (-1.72, .924), (-1.457, .795)], x, .896)
    box(43, (x, -1.62, .294), (.692, .05, .084))
    with group((x, -1.427, 1.698), (-18, 0, 0)):
        box(58, (0, 0, 0), (.986, .125, .947))
        box(59, (0, -.062, 0), (.9, .11, .827))
        box(52, (0, -.124, .037), (.747, .027, .572))
        # A downward transfer icon, repeated on the tower and the canopy.
        prism(56, [(-.179, .126), (0, -.024), (.179, .126), (.179, .233),
                   (0, .083), (-.179, .233)], -.145, .016, "y")
        box(56, (0, -.145, -.123), (.424, .017, .049))
        for i in range(3):
            box(43 if i == 0 else 14, (-.308 + i*.112, -.123, -.317), (.078, .024, .027))
    with group((x, -1.656, 1.146), (-45, 0, 0)):
        box(13, (0, 0, 0), (.932, .106, .334))
        for i in range(3):
            for j in range(2):
                box(17, (-.313 + .128*i, -.072, -.052 + .104*j), (.103, .051, .083))
        box(43, (.228, -.077, .002), (.255, .05, .162))
    box(13, (x, -1.287, 2.174), (1.054, .611, .119))


def _canopy():
    # Twin cantilever outriggers, roof plates, lighting and a visible Warren truss.
    loft(6, _deck(0, -.018, 3.137, 6.606, 3.605, .267),
         _deck(0, -.057, 3.508, 6.791, 3.686, .386))
    loft(58, _deck(0, -.057, 3.508, 6.816, 3.71, .391),
         _deck(0, -.017, 3.619, 6.569, 3.5, .307))
    box(58, (0, -1.465, 2.827), (5.912, .096, .083))
    for i in range(14):
        beam(36, ((i-7)*.412, -1.465, 2.836 + (i%2)*.323),
             ((i-6)*.412, -1.465, 3.159 - (i%2)*.323), .07)
    for s in (-1, 1):
        x = s*2.931
        box(36, (x, -.623, 1.665), (.433, .62, 3.049))
        box(13, (x, -.63, .496), (.594, .814, .754))
        box(58, (x, -.634, .881), (.546, .727, .119))
        box(43, (x, -.945, 1.717), (.123, .054, 1.432))
        beam(36, (x, -.833, 2.126), (x, -1.635, 3.161), .19, .266)
        beam(36, (x, -.419, 2.126), (x, .601, 3.161), .19, .266)
        box(13, (x, -.151, 3.066), (.333, 3.041, .202))
        box(51, (s*1.931, -.466, 3.07), (1.44, .293, .089))
        box(43, (s*1.712, -1.875, 3.344), (2.49, .086, .116))
        box(43, (s*3.353, -.06, 3.344), (.091, 2.744, .091))
        # Bent overhead conduits run outside the truss and feed down the service piers.
        x = s*2.534
        for offset, color in ((0, 14), (.213, 15)):
            path = [(x + s*offset, 1.257, 1.418), (x + s*offset, 1.257, 3.701),
                    (x + s*offset, 1.029, 3.902), (x + s*offset, -.674, 3.902),
                    (x + s*offset, -.918, 3.66)]
            for p, q in zip(path, path[1:]):
                beam(color, p, q, .148, sides=12)
    prism(13, [(-.441, 3.178), (0, 2.955), (.441, 3.178),
               (.441, 3.644), (-.441, 3.644)], -1.857, .157, "y")
    prism(43, [(-.31, 3.303), (0, 3.121), (.31, 3.303),
               (.31, 3.495), (0, 3.313), (-.31, 3.495)], -1.95, .069, "y")


def station():
    box(6, (0, 0, .081), (6.468, 3.813, .162))
    box(13, (0, 1.423, 1.621), (6.117, .857, 3.027))
    # Supply cabinet and hose drum balance the blue till on the opposite side.
    box(4, (2.116, .295, 1.444), (1.064, 1.484, 2.582))
    box(59, (2.116, -.457, 2.054), (.847, .092, .938))
    for i in range(5):
        box(58, (2.116, -.519, 1.745 + .156*i), (.687, .124, .069), (-26, 0, 0))
    drum(14, (2.116, -.645, .963), .318, .438, "y")
    for i in range(4):
        drum(34, (2.116, -.554 - .101*i, .963), .391, .082, "y")
    ring(32, (2.116, -.903, .963), .451, .309, .087, "y")
    drum(13, (2.116, -.932, .963), .171, .194, "y", 8)
    _shredder()
    _kiosk()
    _canopy()
    _beacon()
