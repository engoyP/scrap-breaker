"""Salvage for the starter yard. Measurements in metres, service faces toward -Y."""
from math import cos, radians, sin

from build_phase1_assets import arc, beam, box, drum, group, loft, prism, ring


def crate():
    # Shadow gaps between the planks reveal a dark wood liner.
    box(9, (0, 0, .5), (.882, .882, .87))
    for n in range(-2, 3):
        box(8, (n * .152, 0, .955), (.145, .79, .055))
    for i in range(4):
        with group((0, 0, .5), (0, 0, i * 90)):
            for n in range(-2, 3):
                box(8, (n * .154, -.447, 0), (.146, .046, .779))
            box(8, (-.44, -.44, 0), (.112, .112, .996))
            for s in (-1, 1):
                box(8, (0, -.443, s * .44), (.78, .109, .12))
                # Folded steel shoes with angled returns and hex fasteners.
                for x in (-1, 1):
                    outline = [(x * u, s * v) for u, v in (
                        (.497, .498), (.258, .498), (.282, .422), (.39, .395),
                        (.419, .278), (.497, .256))]
                    prism(58, outline, -.501, .021, 'y')
                    drum(59, (.45 * x, -.516, s * .45), .026, .014, 'y', 6)
            box(8, (0, -.475, 0), (1.05, .044, .092), (0, 45, 0))
            if i % 2 == 0:
                box(8, (0, -.502, 0), (1.05, .044, .092), (0, -45, 0))
                # Shipping stencil with two upright arrows.
                box(57, (0, -.475, -.281), (.239, .017, .143))
                for x in (-.052, .052):
                    prism(9, [(x + a, -.28 + b) for a, b in (
                        (-.015, -.05), (.015, -.05), (.015, .005), (.04, .005),
                        (0, .05), (-.04, .005), (-.015, .005))], -.484, .009, 'y')
                box(59, (0, -.51, .439), (.293, .033, .091))
                box(40, (-.033, -.529, .439), (.154, .01, .032))
                for n in range(2):
                    box(57, (.072 + .033 * n, -.529, .439), (.015, .01, .047))
            else:
                box(13, (0, -.401, .492), (.087, .22, .03))
                for n in range(3):
                    box(57, (.154 + n * .046, -.47, .222), (.024, .013, .119),
                        (0, 29, 0))


def tires():
    # Hollow beads and inset rims. A slightly buckled rim props up the last tire.
    layers = [(-.037, .014, .119, 0), (.032, -.008, .355, 0), (-.005, .001, .689, 12)]
    for i, (x, y, z, tilt) in enumerate(layers):
        with group((x, y, z), (tilt, 0, 0)):
            ring(10, (0, 0, 0), .442, .249, .221, sides=24)
            ring(14, (0, 0, 0), .259, .212, .209, sides=16)
            ring(58, (0, 0, .099), .266, .235, .031, sides=16)
            ring(34, (0, 0, .105), .39, .291, .025, sides=24)
            for n in range(18):
                # Offset the tread between layers to break repeating vertical lines.
                with group((0, 0, 0), (0, 0, 20 * n + 8 * i)):
                    box(34, (.448, 0, 0), (.055, .113, .186), (14, 0, 0))
            if i == 2:
                for a in range(0, 360, 72):
                    with group((0, 0, 0), (0, 0, a)):
                        box(58, (.14, 0, .017), (.178, .054, .049), (0, 12, 9))
                ring(11, (0, 0, .031), .082, .037, .085, sides=10)
    # Tensioned orange webbing follows the angled top and returns under the pile.
    path = [(-.417, .008), (-.474, .108), (-.49, .379), (-.493, .701),
            (-.351, .748), (.428, .914), (.486, .813), (.485, .113),
            (.414, .008), (-.417, .008)]
    for p, q in zip(path, path[1:]):
        dy, dz = q[0] - p[0], q[1] - p[1]
        length = (dy * dy + dz * dz) ** .5
        oy, oz = dz * .009 / length, -dy * .009 / length
        prism(33, [(p[0] - oy, p[1] - oz), (q[0] - oy, q[1] - oz),
                   (q[0] + oy, q[1] + oz), (p[0] + oy, p[1] + oz)], -.092, .104)
    box(59, (-.092, -.482, .386), (.14, .048, .181))
    for x in (-.154, -.03):
        box(14, (x, -.499, .375), (.019, .056, .164), (8, 0, 0))
    drum(58, (-.092, -.51, .424), .026, .172, 'x', 8)
    box(32, (-.092, -.524, .327), (.106, .029, .044))


def barrel():
    # Rolled rim and recessed lid, with two socket plugs of different gauges.
    drum(16, (0, 0, .503), .365, .95, sides=24)
    for z in (.035, .988):
        ring(58, (0, 0, z), .398, .338, .07, sides=24)
    drum(16, (0, 0, .975), .345, .031, sides=24)
    for x, y, r in ((-.185, .103, .077), (.171, -.116, .05)):
        drum(13, (x, y, .997), r, .035, sides=12)
        drum(14, (x, y, 1.033), .77 * r, .061, sides=8)
        box(59, (x, y, 1.063), (.92 * r, .021, .011), (0, 0, 23))
    for z in (.298, .715):
        ring(35, (0, 0, z), .389, .347, .069, sides=24)
        ring(58, (0, 0, z + .026), .382, .356, .018, sides=24)
    ring(11, (0, 0, .785), .369, .345, .092, sides=24)
    for a, b, z in ((-163, -118, .807), (-91, -56, .784), (-25, 41, .769), (80, 125, .797)):
        arc(12, (0, 0, z), .375, .351, .046, a, b, 'z', 6)
    for a in (0, 180):
        with group((0, 0, .504), (0, 0, a)):
            badge = [(-.139, -.101), (-.099, -.142), (.099, -.142), (.139, -.101),
                     (.139, .101), (.099, .142), (-.099, .142), (-.139, .101)]
            prism(14, badge, -.349, .057, 'y')
            prism(7, [(x * .91, z * .91) for x, z in badge], -.378, .015, 'y')
            for z in (-.054, .027):
                prism(44, [(x, z + y) for x, y in (
                    (-.093, 0), (0, .061), (.093, 0), (.093, -.048),
                    (0, .013), (-.093, -.048))], -.386, .013, 'y')


def _wheel(side, rear):
    # Deep-dish, five-spoke rim with a missing rear hubcap.
    ring(10, (0, 0, 0), .359, .192, .222, 'x', 20)
    drum(59, (0, 0, 0), .208, .088, 'x')
    ring(14, (.071 * side, 0, 0), .221, .185, .081, 'x')
    ring(34, (.113 * side, 0, 0), .308, .282, .017, 'x', 20)
    for r in range(0, 360, 72):
        with group((0, 0, 0), (r + (27 if rear else 0), 0, 0)):
            box(58, (.076 * side, .113, 0), (.047, .168, .056), (8, 0, -4 * side))
    drum(11 if rear else 13, (.103 * side, 0, 0), .076, .041, 'x', 8)


def _body_side(s):
    # Cut wheel wells directly into the quarter-panel silhouette.
    profile = [(-2.005, .317)]
    for y in (-1.27, 1.27):
        profile.append((y - .425, .317))
        for a in range(180, -1, -18):
            profile.append((y + cos(radians(a)) * .425, .37 + sin(radians(a)) * .425))
        profile.append((y + .425, .317))
        arc(29, (.872 * s, y, .37), .456, .402, .076, 0, 180, 'x', 10)
        arc(18, (.899 * s, y, .37), .465, .441, .041, 13, 167, 'x', 10)
    profile.extend([(1.948, .317), (2.019, .526), (2.019, .966),
                    (1.731, 1.008), (-.88, .97), (-1.928, .884), (-2.005, .793)])
    prism(18, profile, .752 * s, .242)
    # Recessed door seams, sill, pull and dented rocker strip.
    prism(24, [(-.831, .388), (.809, .388), (.676, .935), (-.708, .914)],
          .872 * s, .018)
    prism(18, [(-.792, .411), (.765, .411), (.65, .91), (-.692, .894)],
          .879 * s, .021)
    box(29, (.874 * s, 0, .345), (.081, 1.696, .104))
    box(58, (.894 * s, .45, .824), (.044, .225, .043))
    prism(11, [(-.738, .421), (-.401, .516), (-.569, .452), (-.326, .457),
               (-.429, .411)], .889 * s, .015)
    for i in range(3):
        box(13, (.882 * s, .815 + i * .094, .837), (.021, .046, .146), (-27, 0, 0))


def _cab():
    # Point-matched trapezoids give a slanted windscreen, tapering sides and long hatch.
    def section(x, front, rear, z):
        return [(-x, front, z), (x, front, z), (x, rear, z), (-x, rear, z)]

    loft(56, section(.797, -.896, 1.728, .949), section(.642, -.242, .723, 1.54))
    loft(18, section(.686, -.304, .79, 1.509), section(.633, -.229, .704, 1.604))
    for s in (-1, 1):
        for y0, y1, width in ((-.877, -.237, .078), (.286, .357, .09), (1.64, .688, .143)):
            beam(18, (.794 * s, y0, .96), (.645 * s, y1, 1.53), width)
        beam(58, (.799 * s, -.829, .994), (.799 * s, 1.618, 1.009), .041)
        beam(29, (.766 * s, -.665, 1.033), (.87 * s, -.635, 1.103), .057)
        box(18, (.861 * s, -.649, 1.124), (.152, .128, .098), (0, -9 * s, 0))
        box(14, (.867 * s, -.585, 1.122), (.124, .016, .066))
    # Fracture lines lie on the windscreen plane.
    def glass(x, t):
        return x, -.901 + t * .654, .951 + t * .591

    for ray in (((.04, 0), (.18, .32), (.141, .47), (.262, .615), (.207, 1)),
                ((.141, .47), (-.07, .509), (-.193, .65)),
                ((.262, .615), (.37, .661), (.561, .592))):
        for a, b in zip(ray, ray[1:]):
            beam(58, glass(*a), glass(*b), .011)


def _engine():
    # Damaged induction core and leads are visible through the torn front of the hood.
    box(29, (0, -1.418, .725), (1.132, 1.105, .127))
    for s in (-1, 1):
        box(13, (.423 * s, -1.466, .834), (.248, .803, .135))
        for n in range(3):
            y = -1.723 + n * .165
            beam(15 if n == 0 else 58, (.182 * s, y, .918), (.486 * s, y, .893), .054, sides=8)
    drum(59, (0, -1.597, .859), .252, .209, sides=10)
    drum(40, (0, -1.597, .944), .218, .104, sides=10)
    ring(14, (0, -1.597, .996), .253, .19, .038, sides=10)
    drum(29, (0, -1.597, 1.005), .106, .04, sides=8)
    with group((-.022, -.886, .962), (-35, -7, 1)):
        prism(18, [(-.648, .03), (.648, .03), (.648, -.975), (.479, -.922),
                   (.341, -1.028), (.235, -.678), (.127, -.85), (-.108, -.785),
                   (-.239, -1.057), (-.65, -1.057)], 0, .064, 'z')
        prism(11, [(-.646, -.703), (-.412, -.832), (-.485, -.855),
                   (-.274, -1.049), (-.641, -1.049)], .032, .013, 'z')
        for s in (-1, 1):
            box(24, (.409 * s, -.484, .031), (.19, .477, .025), (0, 0, 4 * s))
            for n in range(4):
                box(13, (.408 * s, -.634 + n * .095, .053), (.166, .041, .023))


def car():
    box(29, (0, 0, .48), (1.314, 3.919, .363))
    box(18, (0, .552, .795), (1.435, 2.838, .349))
    for s in (-1, 1):
        _body_side(s)
        with group((s * .762, -1.27, .359), (0, 0, 4)):
            _wheel(s, False)
    with group((0, 1.27, .392), (0, 2.4, 0)):
        drum(11, (0, 0, 0), .07, 1.525, 'x', 8)
        for s in (-1, 1):
            with group((s * .762, 0, 0), (0, 0, -7 if s == -1 else 0)):
                _wheel(s, True)
    _cab()
    _engine()
    # Bumper wraps a deep dark intake. One headlight assembly has been stripped.
    box(29, (0, -1.961, .667), (1.479, .101, .416))
    for n in range(5):
        box(13, (0, -2.024, .532 + .064 * n), (1.026, .036, .032))
    for s in (-1, 1):
        box(58, (s * .512, -2.032, .653), (.054, .068, .34))
        box(59, (s * .693, -2.005, .711), (.302, .056, .191))
        for n in range(2):
            drum(17 if s == 1 else 7, ((.633 + n * .125) * s, -2.038, .713),
                 .049, .024, 'y', 8)
        box(19, (.61 * s, 2.012, .79), (.453, .061, .119))
    box(58, (0, -2.024, .39), (1.729, .16, .141), (0, -3, 0))
    box(13, (0, 1.995, .423), (1.716, .171, .182))
    ring(14, (.529, 1.994, .271), .075, .051, .225, 'y', 10)


def _turbine():
    # Two independently wound bobbins bracket the cooling fins.
    drum(29, (-.302, 0, .693), .373, 1.073, 'x', 20)
    for x in (-.799, -.481, -.109, .18):
        drum(36, (x, 0, .693), .431, .073, 'x', 20)
        ring(58, (x, 0, .693), .437, .404, .027, 'x', 20)
    for center in (-.639, .035):
        for n in range(-2, 3):
            ring(15, (center + n * .043, 0, .693), .408, .356, .039, 'x', 20)
    for n in range(-2, 3):
        drum(13, (-.295 + n * .055, 0, .693), .43, .031, 'x', 20)
    ring(14, (-.842, 0, .693), .371, .309, .037, 'x', 20)
    for a in range(0, 360, 45):
        with group((-.847, 0, .693), (a, 0, 0)):
            box(13, (0, .193, 0), (.047, .239, .049), (12, 0, 0))
    drum(20, (-.861, 0, .693), .109, .077, 'x', 8)


def _muffler():
    with group((-.209, .061, 1.02), (0, -17, 0)):
        ring(29, (0, 0, .249), .089, .068, .501)
        drum(59, (0, 0, .203), .107, .356)
        # Interrupted cylindrical shell leaves rows of open slots over the muffler.
        for z in (.112, .237, .362):
            ring(58, (0, 0, z), .132, .094, .047, sides=12)
        for a in range(0, 360, 30):
            arc(58, (0, 0, .237), .13, .118, .247, a, a + 17, 'z', 1)
        ring(14, (0, 0, .493), .103, .069, .044)


def _control_panel():
    box(20, (.519, 0, .729), (.635, .876, 1.072))
    box(59, (.517, -.443, .897), (.542, .061, .531))
    for x, c, angle in ((.391, 40, 24), (.644, 44, -38)):
        drum(58, (x, -.474, .993), .109, .061, 'y')
        drum(7, (x, -.504, .993), .091, .019, 'y')
        arc(c, (x, -.515, .993), .083, .057, .015, -32, 212, 'y', 12)
        with group((x, -.524, .993), (0, angle, 0)):
            box(57, (0, 0, .026), (.017, .019, .079))
    for i in range(3):
        box(17 if i < 2 else 33, (.355 + .094 * i, -.482, .742), (.061, .074, .093),
            (15 if i == 1 else -15, 0, 0))
    drum(19, (.69, -.478, .743), .058, .079, 'y', 8)
    for i in range(4):
        box(13, (.518, -.444, .308 + i * .075), (.432, .053, .039), (21, 0, 0))
    box(13, (.842, 0, .793), (.028, .656, .654))
    for i in range(6):
        box(59, (.862, 0, .558 + i * .094), (.051, .517, .051), (0, -19, 0))


def generator():
    box(13, (0, 0, .117), (1.9, 1.15, .17))
    for s in (-1, 1):
        box(10, (s * .617, 0, .042), (.354, 1.101, .084))
        box(29, (-.292, s * .187, .283), (.964, .143, .202))
    _turbine()
    _muffler()
    _control_panel()
    for s in (-1, 1):
        y = s * .512
        beam(29, (-.801, y, 1.388), (.801, y, 1.388), .105, sides=8)
        beam(36, (.787 * s, -.51, 1.388), (.787 * s, .51, 1.388), .102, sides=8)
        for k in (-1, 1):
            x = k * .891
            elbow = (.778 * k, y, 1.388)
            beam(29, (x, y, .141), (x, y, 1.301), .11, sides=8)
            beam(29, (x, y, 1.26), elbow, .115, sides=8)
            beam(20, (x, y, 1.093), (.597 * k, y, 1.383), .074)
            drum(58, (x, y, .293), .067, .166, sides=8)
    # Looped service lead held by an orange clip, terminating at the cabinet.
    for n in range(3):
        ring(34, (-.399 + .051 * n, -.461 - n * .038, .409), .202, .163, .037, 'y')
    box(33, (-.332, -.498, .58), (.092, .155, .073))
    beam(34, (-.269, -.533, .23), (.028, -.524, .23), .047, sides=8)
    beam(34, (.018, -.524, .23), (.162, -.48, .364), .046, sides=8)
    beam(58, (.152, -.473, .352), (.25, -.399, .429), .076, sides=8)
