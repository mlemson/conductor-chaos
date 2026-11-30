"""Onboard Chaos (work/onboard-chaos-issues.md, OC-01/02/03/05): props voor chaos in en om de trein.

Gereedschap (vastpakken met de hand; `Grip` = waar de hand zit, het werkanker zegt waar het gereedschap op werkt)
    Prop_Extinguisher   rode brandblusser met manometer, slang en spuithoorn            (Grip, Nozzle)
    Prop_Welder         lasbrander: oranje gasfles als handvat, messing kop, gebogen brander (Grip, Flame)
    Prop_Mop            dweil: houten steel, gele greep, klem en een kop van dikke slierten (Grip, MopHead)
    Prop_MopBucket      gele emmer op wieltjes met wringer en water                    (Handle)
    Prop_CatchNet       vangnet: lange steel, metalen hoepel, net van touw              (Grip, NetHoop)
Koffie & eten
    Prop_CoffeePot      geëmailleerde koffiekan met tuit en hengsel                     (Grip, Spout)
    Prop_CoffeeCup      kop op schotel; `Coffee` = de vulling (verborgen = leeg)
    Prop_Tray           rond dienblad met opstaande rand
    Prop_Sandwich       driehoekig broodje (sla, tomaat, ham) op een bordje
    Prop_Toaster        broodrooster met twee sneetjes, hendel en draaiknop             (Smoke)
    Prop_CoffeeCart     koffiekar: kastje op wielen, duwbeugel, koffieketel met kraantje, kopjes en broodjes
Absurd grote bagage (Luggage_*; pivot midden-onder, past op zijn kant door een wagondeur van 0,95 m)
    Piano, Plant, Sofa, Flamingo, Clock, BassCase, Surfboard, Birdcage, Carpet, Armchair
Troep op de vloer en vuur (Mess_*, Fx_*; pivot op de vloer, onderkant 6 mm erboven, geen botsvorm)
    Mess_CoffeePuddle, Mess_Mud, Mess_GoatDroppings, Mess_Soot, Mess_Foam, Mess_FootprintMud, Mess_FootprintCoffee
    Fx_Flame            facetvlam: krans van tongen (Flame_A..E), middentong, gele kern en vonkjes, los te laten flakkeren
    Fx_Smoke            rookwolk van grijze facetbollen (broodrooster, brand)

Conventies zoals de stationskit: Y omhoog, voorkant +Z, 1 unit = 1 m. Vlakken liggen niet samen in één vlak:
onderdelen steken in elkaar of liggen >= 6 mm uit elkaar (Tools/zfight.py). Kleuren: M_Stn_* en M_Chaos_*
(station_common.MATERIALS), alle uit palette.json.
Bouwen: python ArtSource/Environment/Station/build_station_kit.py chaos
"""
import math

import numpy as np

from station_common import DEG, ball, capsule, col_box, cyl, mk, rbox, slab, tube

CREAM, YELLOW, NAVY, DARK, METAL = "M_Stn_Cream", "M_Stn_Yellow", "M_Stn_Navy", "M_Stn_Dark", "M_Stn_Metal"
TIMBER, TIMBER_D, WOOD_L, WHITE = "M_Stn_Timber", "M_Stn_TimberDark", "M_Stn_WoodLight", "M_Stn_White"


def _nodes(mesh, cols=(), extra=()):
    nodes = [("Mesh", mesh, None, (0, 0, 0), None, True)]
    for i, c in enumerate(cols):
        nodes.append(("Col_Main" if i == 0 else f"Col_{i + 1}", c, None, (0, 0, 0), None, False))
    return nodes + list(extra)


def _anchor(name, pos, parent=None):
    return (name, None, parent, tuple(float(v) for v in pos), None, True)


def _xz(mesh):
    """slab() extrudeert langs Z; dit legt hem plat: polygoon in XZ, dikte langs Y."""
    return mesh.transform(R=mk.rot_x(-90 * DEG))


def _wobbly_loop(rng, rx, rz, n=14, wobble=0.18, lobes=0.0):
    """Rommelige gesloten omtrek (plas, vlek): ellips met ruis en eventueel uitstulpingen."""
    a0 = rng.uniform(0, 2 * math.pi)
    pts = []
    for k in range(n):
        a = a0 + 2 * math.pi * k / n
        f = 1.0 + rng.uniform(-wobble, wobble) + lobes * max(0.0, math.sin(3 * a + a0)) ** 3
        pts.append((rx * f * math.cos(a), rz * f * math.sin(a)))
    return pts


def _wheel(r=0.05, w=0.035, mat=DARK, hub=METAL):
    return mk.merge(cyl(r, w, 12, 0.008, mat, axis="x"), cyl(r * 0.45, w + 0.012, 8, 0.003, hub, axis="x"))


def _caster(r=0.045):
    """Zwenkwieltje met beugel; bovenkant op y = 2r + 0.03."""
    fork = mk.merge(rbox(-0.03, 0.03, r, 2 * r + 0.03, -0.012, 0.012, 0.006, METAL),
                    cyl(0.028, 0.012, 10, 0.003, METAL, axis="y").transform(t=(0, 2 * r + 0.034, 0)))
    return mk.merge(fork, _wheel(r, 0.026).transform(t=(0, r, 0)))


# =================================================================== gereedschap
def extinguisher():
    """Rode blusser (0,60 m): ronde schouder, crème etiket met vlammetje, manometer, hendel als greep, slang
    langs de zijkant naar een zwarte spuithoorn die naar voren (+Z) wijst."""
    r, h = 0.095, 0.46
    body = mk.lathe([(0.0, 0.0), (r - 0.015, 0.0), (r, 0.018), (r, h - 0.06), (r - 0.022, h - 0.018),
                     (0.05, h), (0.0, h + 0.004)], 16, mat="M_Stn_Red")
    foot = mk.lathe([(0.0, -0.006), (r + 0.006, -0.006), (r + 0.006, 0.03), (0.0, 0.03)], 16, mat=DARK)
    label = mk.lathe([(r - 0.01, 0.15), (r + 0.006, 0.15), (r + 0.006, 0.31), (r - 0.01, 0.31)], 16, closed=True,
                     mat=CREAM)
    flame = slab([(-0.035, 0.0), (0.035, 0.0), (0.03, 0.04), (0.012, 0.08), (0.0, 0.11), (-0.008, 0.07),
                  (-0.03, 0.05)], [], 0.0, 0.010, 0.002, "M_Stn_Red").transform(t=(0, 0.175, r + 0.004))
    neck = cyl(0.032, 0.05, 12, 0.006, METAL, axis="y").transform(t=(0, h + 0.02, 0))
    valve = rbox(-0.035, 0.035, h + 0.035, h + 0.085, -0.045, 0.05, 0.012, METAL)
    gauge = mk.merge(cyl(0.032, 0.022, 14, 0.006, METAL, axis="z").transform(t=(0.0, h + 0.07, 0.06)),
                     cyl(0.025, 0.006, 14, 0.0, CREAM, axis="z").transform(t=(0.0, h + 0.07, 0.074)),
                     rbox(-0.003, 0.003, 0.0, 0.02, 0.077, 0.081, 0.0, "M_Stn_Red")
                     .transform(R=mk.rot_z(-0.6), t=(0, h + 0.07, 0)))
    # hendel: bovenste beugel (greep) en onderste beugel, scharnier achter
    lever_top = rbox(-0.022, 0.022, h + 0.105, h + 0.13, -0.17, 0.04, 0.009, DARK)
    lever_low = rbox(-0.02, 0.02, h + 0.085, h + 0.1, -0.15, 0.03, 0.007, METAL)
    pin = rbox(-0.008, 0.008, h + 0.06, h + 0.11, -0.012, 0.012, 0.003, "M_Stn_Yellow")
    hose = tube([(0.03, h + 0.06, -0.03), (0.075, h + 0.03, -0.06), (0.12, h - 0.10, -0.03),
                 (0.125, 0.22, 0.02), (0.11, 0.14, 0.08), (0.06, 0.20, 0.135), (0.03, 0.40, 0.13)],
                0.014, DARK, smooth=True, n=36, seg=8)
    clip = rbox(0.09, 0.115, 0.20, 0.25, -0.02, 0.05, 0.006, METAL)
    horn = mk.lathe([(0.0, 0.0), (0.018, 0.0), (0.022, 0.06), (0.045, 0.14), (0.04, 0.15), (0.0, 0.15)], 10,
                    mat=DARK).transform(R=mk.rot_x(math.pi / 2 - 0.25), t=(0.03, 0.40, 0.13))
    mesh = mk.merge(body, foot, label, flame, neck, valve, gauge, lever_top, lever_low, pin, hose, clip, horn)
    col = (col_box(-r, r, 0.0, h + 0.13, -r, r), col_box(-0.03, 0.06, 0.38, 0.56, 0.10, 0.29))
    tip = np.array([0.03, 0.40, 0.13]) + 0.15 * np.array([0.0, math.sin(0.25), math.cos(0.25)])
    return _nodes(mesh, col, [_anchor("Grip", (0.0, h + 0.12, -0.07)), _anchor("Nozzle", tip)])


def welder():
    """Lasbrander: oranje gasfles (0,30 m) is het handvat, met crème band en waarschuwingsstreep; messing
    kraankop met rode knop en een gebogen brander met donkere mond. Zonder vlam (die maakt Unity)."""
    r, h = 0.068, 0.30
    tank = mk.lathe([(0.0, 0.0), (r - 0.012, 0.0), (r, 0.015), (r, h - 0.05), (r - 0.025, h - 0.012),
                     (0.03, h), (0.0, h + 0.002)], 14, mat="M_Chaos_Orange")
    band = mk.lathe([(r - 0.01, 0.10), (r + 0.006, 0.10), (r + 0.006, 0.17), (r - 0.01, 0.17)], 14, closed=True,
                    mat=CREAM)
    stripes = [rbox(-0.012, 0.012, 0.112, 0.158, r - 0.004, r + 0.014, 0.003, DARK)
               .transform(R=mk.rot_y(a)) for a in (0.0, 0.5, -0.5)]
    foot = mk.lathe([(0.0, -0.006), (r + 0.005, -0.006), (r + 0.005, 0.022), (0.0, 0.022)], 14, mat=DARK)
    head = mk.merge(cyl(0.026, 0.05, 10, 0.005, "M_Chaos_Brass", axis="y").transform(t=(0, h + 0.02, 0)),
                    rbox(-0.03, 0.03, h + 0.035, h + 0.085, -0.03, 0.04, 0.01, "M_Chaos_Brass"))
    knob = mk.merge(cyl(0.012, 0.03, 8, 0.0, "M_Chaos_Brass", axis="x").transform(t=(0.04, h + 0.06, 0.0)),
                    cyl(0.026, 0.018, 10, 0.004, "M_Stn_Red", axis="x").transform(t=(0.06, h + 0.06, 0.0)))
    path = [(0.0, h + 0.075, 0.03), (0.0, h + 0.10, 0.09), (0.0, h + 0.10, 0.16), (0.0, h + 0.075, 0.22)]
    pipe = tube(path, 0.011, METAL, smooth=True, n=18, seg=8)
    end = np.array(path[-1])
    d = np.array(path[-1]) - np.array(path[-2])
    d /= np.linalg.norm(d)
    mouth = mk.lathe([(0.0, 0.0), (0.016, 0.0), (0.02, 0.05), (0.014, 0.055), (0.0, 0.055)], 10, mat=DARK)
    ang = math.atan2(-d[1], d[2])
    mouth = mouth.transform(R=mk.rot_x(math.pi / 2 + ang), t=end - d * 0.01)
    guard = mk.torus(0.022, 0.006, 10, 4, mat="M_Chaos_Brass").transform(R=mk.rot_x(math.pi / 2 + ang),
                                                                          t=end - d * 0.005)
    ring = mk.torus(0.035, 0.008, 12, 4, mat=DARK).transform(R=mk.rot_z(math.pi / 2), t=(0, h + 0.13, -0.02))
    mesh = mk.merge(tank, band, *stripes, foot, head, knob, pipe, mouth, guard, ring)
    tip = end + d * 0.05
    col = (col_box(-r, r, 0.0, h + 0.09, -r, r), col_box(-0.025, 0.025, h + 0.05, h + 0.12, 0.02, 0.27))
    return _nodes(mesh, col, [_anchor("Grip", (0.0, 0.16, 0.0)), _anchor("Flame", tip)])


def mop():
    """Dweil (1,25 m) liggend langs +Z: dikke kop van crème slierten die over de vloer uitwaaieren aan -Z, gele greep
    aan +Z; Grip midden op de steel. De steel rust op de klem (iets boven de vloer)."""
    L, y = 1.05, 0.05
    stick = capsule((0, y, -0.02), (0, y + 0.02, L), 0.017, seg=8, rings=2, mat=WOOD_L)
    grip = capsule((0, y + 0.016, L - 0.20), (0, y + 0.02, L + 0.01), 0.024, seg=10, rings=2, mat=YELLOW)
    clamp = mk.merge(cyl(0.034, 0.07, 10, 0.006, METAL, axis="z").transform(t=(0, y, 0.0)),
                     rbox(-0.075, 0.075, y - 0.022, y + 0.022, -0.065, -0.025, 0.01, METAL))
    rng = np.random.default_rng(5)
    strands = []
    for k in range(22):                                   # waaier: elke sliert een eigen richting (geen dubbele vlakken)
        u = k / 21
        x = -0.06 + 0.12 * u
        yy = y - 0.01 + (0.016 if k % 2 else 0.0)
        fan = -1.15 + 2.3 * u + rng.uniform(-0.06, 0.06)
        length = rng.uniform(0.25, 0.34)
        end = (x + math.sin(fan) * length * 0.75, 0.018, -0.05 - math.cos(fan) * length)
        mid = ((x + end[0]) / 2, y * 0.75 + 0.01 + 0.006 * (k % 3), (-0.05 + end[2]) / 2)
        strands.append(tube([(x, yy, -0.045), mid, end], 0.019, "M_Chaos_MopStrands", smooth=True, n=8, seg=6))
    mesh = mk.merge(stick, grip, clamp, *strands)
    col = (col_box(-0.025, 0.025, y - 0.03, y + 0.045, -0.02, L + 0.02), col_box(-0.16, 0.16, 0.0, y + 0.03, -0.36, -0.02))
    return _nodes(mesh, col, [_anchor("Grip", (0.0, y + 0.012, 0.62)), _anchor("MopHead", (0.0, 0.02, -0.2))])


def mop_bucket():
    """Gele emmer op vier zwenkwieltjes (0,55 m) met water, marine wringer met pershendel, trekbeugel en een
    'gladde vloer'-pictogram."""
    w, d, h, base = 0.42, 0.34, 0.34, 0.12
    outer = [(-w / 2, -d / 2), (w / 2, -d / 2), (w / 2, d / 2), (-w / 2, d / 2)]
    inner = [(-w / 2 + 0.03, -d / 2 + 0.03), (w / 2 - 0.03, -d / 2 + 0.03), (w / 2 - 0.03, d / 2 - 0.03),
             (-w / 2 + 0.03, d / 2 - 0.03)]
    wall = _xz(slab(outer, [inner], -h, 0.0, 0.015, "M_Chaos_Warning")).transform(t=(0, base + h, 0))
    floor = rbox(-w / 2 + 0.01, w / 2 - 0.01, base + 0.012, base + 0.04, -d / 2 + 0.01, d / 2 - 0.01, 0.012, "M_Chaos_Warning")
    rim = rbox(-w / 2 - 0.012, w / 2 + 0.012, base + h - 0.025, base + h + 0.005, -d / 2 - 0.012, d / 2 + 0.012,
               0.01, "M_Chaos_WarningDark")
    water = rbox(-w / 2 + 0.028, w / 2 - 0.028, base + 0.04, base + h - 0.09, -d / 2 + 0.028, d / 2 - 0.028, 0.006,
                 "M_Stn_Water")
    # wringer: twee zijplaten met een trechter ertussen op de rechterhelft van de emmer
    x0, x1, top = 0.0, w / 2 + 0.028, base + h + 0.2
    plates = [slab([(x0, base + h - 0.045), (x1, base + h - 0.045), (x1, top - 0.05), (x1 - 0.06, top), (x0 + 0.04, top)],
                   [], z - 0.012, z + 0.012, 0.006, "M_Stn_NavyLight") for z in (-d / 2 + 0.03, d / 2 - 0.03)]
    funnel = mk.merge(rbox(x0 + 0.04, x1 - 0.02, base + h + 0.02, base + h + 0.05, -d / 2 + 0.04, d / 2 - 0.04, 0.008,
                           "M_Stn_Navy"),
                      rbox(x0 + 0.05, x0 + 0.08, base + h + 0.04, top - 0.02, -d / 2 + 0.04, d / 2 - 0.04, 0.008,
                           "M_Stn_Navy"))
    pivot = (x1 - 0.03, top - 0.04)
    lever = mk.merge(tube([(pivot[0], pivot[1], -d / 2 + 0.01), (pivot[0], pivot[1], d / 2 - 0.01)], 0.012, METAL, seg=6),
                     tube([(pivot[0], pivot[1], 0.0), (pivot[0] + 0.03, pivot[1] + 0.12, 0.0),
                           (pivot[0] - 0.04, pivot[1] + 0.3, 0.0)], 0.014, "M_Stn_Navy", smooth=True, n=10, seg=6),
                     capsule((pivot[0] - 0.04, pivot[1] + 0.3, -0.05), (pivot[0] - 0.04, pivot[1] + 0.3, 0.05), 0.02,
                             seg=8, rings=2, mat="M_Stn_Red"))
    handle = tube([(-w / 2 - 0.01, base + h - 0.04, -0.06), (-w / 2 - 0.1, base + h + 0.02, -0.06),
                   (-w / 2 - 0.1, base + h + 0.02, 0.06), (-w / 2 - 0.01, base + h - 0.04, 0.06)], 0.013, METAL, seg=6)
    casters = [_caster(0.04).transform(t=(sx * (w / 2 - 0.05), 0.0, sz * (d / 2 - 0.05)))
               for sx in (1, -1) for sz in (1, -1)]
    zf = d / 2 + 0.003
    sign = mk.merge(slab([(-0.075, 0.0), (0.075, 0.0), (0.0, 0.13)], [[(-0.05, 0.015), (0.05, 0.015), (0.0, 0.1)]],
                         0.0, 0.006, 0.002, DARK),
                    slab([(-0.05, 0.015), (0.05, 0.015), (0.0, 0.1)], [], -0.002, 0.004, 0.001, CREAM),
                    ball(0.009, DARK, 6, 4, sy=0.7).transform(t=(0.0, 0.03, 0.006)),
                    rbox(-0.006, 0.006, 0.045, 0.085, 0.002, 0.009, 0.002, DARK)).transform(t=(-0.07, base + 0.08, zf))
    mesh = mk.merge(wall, floor, rim, water, *plates, funnel, lever, handle, *casters, sign)
    col = (col_box(-w / 2 - 0.10, w / 2 + 0.05, 0.0, top + 0.05, -d / 2 - 0.012, d / 2 + 0.012),)
    return _nodes(mesh, col, [_anchor("Handle", (-w / 2 - 0.10, base + h + 0.02, 0.0))])


def catch_net():
    """Vangnet (1,30 m): steel met greep schuin omhoog naar een metalen hoepel; het net hangt als zak onder de
    hoepel en draagt hem (de punt van de zak raakt de vloer)."""
    L, R, depth = 0.95, 0.22, 0.26
    c = np.array([0.0, depth + 0.02, L + R + 0.02])
    a = np.array([0.0, 0.025, -0.05])
    b = np.array([0.0, c[1], L])
    stick = capsule(a, b, 0.018, seg=8, rings=2, mat=TIMBER)
    grip = capsule(a, a + (b - a) * 0.24, 0.025, seg=10, rings=2, mat=NAVY)
    ferrule = capsule(a + (b - a) * 0.95, b + (b - a) * 0.02, 0.026, seg=10, rings=1, mat=METAL)
    hoop = mk.torus(R, 0.014, 26, 6, mat=METAL).transform(t=c)
    rope = []

    def bag(an, t):
        rr = R * (1 - t ** 1.5 * 0.88)
        return c + np.array([rr * math.cos(an), -depth * math.sin(t * math.pi / 2), rr * math.sin(an)])
    for k in range(12):
        an = 2 * math.pi * k / 12
        rope.append(tube([bag(an, t) for t in np.linspace(0.0, 1.0, 8)], 0.008, "M_Chaos_Netting", seg=4, smooth=True,
                         n=12))
    for t in (0.22, 0.45, 0.66, 0.84):
        rope.append(tube([bag(2 * math.pi * k / 28, t) for k in range(28)], 0.008, "M_Chaos_Netting", seg=4, closed=True))
    knot = ball(0.03, "M_Chaos_Netting", 8, 5).transform(t=bag(0, 1.0) + np.array([0, 0.0, 0]))
    mesh = mk.merge(stick, grip, ferrule, hoop, *rope, knot)
    col = (col_box(-0.03, 0.03, 0.0, c[1] + 0.03, -0.07, L + 0.01),
           col_box(-R - 0.015, R + 0.015, 0.0, c[1] + 0.015, L + 0.005, L + 2 * R + 0.04))
    return _nodes(mesh, col, [_anchor("Grip", a + (b - a) * 0.1), _anchor("NetHoop", c)])


# =================================================================== koffie & eten
def coffee_pot():
    """Geëmailleerde koffiekan (0,27 m), marine met gele randen; slanke zwanenhalstuit naar +Z, hengsel aan -Z."""
    prof = [(0.0, 0.0), (0.085, 0.0), (0.095, 0.012), (0.098, 0.08), (0.085, 0.17), (0.068, 0.215), (0.074, 0.23),
            (0.0, 0.232)]
    body = mk.lathe(prof, 16, mat=NAVY)
    base = mk.lathe([(0.0, -0.004), (0.09, -0.004), (0.09, 0.018), (0.0, 0.018)], 16, mat=YELLOW)
    rim = mk.torus(0.071, 0.009, 16, 5, mat=YELLOW).transform(t=(0, 0.228, 0))
    lid = mk.merge(mk.lathe([(0.0, 0.226), (0.066, 0.226), (0.05, 0.25), (0.0, 0.258)], 14, mat=NAVY),
                   ball(0.018, YELLOW, 8, 5).transform(t=(0, 0.268, 0)))
    path = [(0, 0.05, 0.07), (0, 0.09, 0.12), (0, 0.16, 0.15), (0, 0.22, 0.17), (0, 0.245, 0.2)]
    spout = tube(path, 0.016, NAVY, smooth=True, n=16, seg=8, caps=(True, False))
    spout_lip = mk.torus(0.016, 0.005, 10, 4, mat=YELLOW).transform(R=mk.rot_x(-0.9), t=path[-1])
    tip = np.array(path[-1]) + np.array([0, 0.008, 0.01])
    handle = tube([(0, 0.19, -0.07), (0, 0.21, -0.14), (0, 0.13, -0.16), (0, 0.05, -0.11), (0, 0.04, -0.085)],
                  0.016, NAVY, smooth=True, n=16, seg=8)
    mesh = mk.merge(body, base, rim, lid, spout, spout_lip, handle)
    col = (col_box(-0.1, 0.1, 0.0, 0.27, -0.1, 0.1), col_box(-0.02, 0.02, 0.03, 0.22, -0.17, -0.08))
    return _nodes(mesh, col, [_anchor("Grip", (0.0, 0.14, -0.155)), _anchor("Spout", tip)])


def _cup():
    prof = [(0.0, 0.0), (0.03, 0.0), (0.034, 0.008), (0.048, 0.03), (0.052, 0.075), (0.046, 0.075),
            (0.042, 0.03), (0.0, 0.016)]
    cup = mk.lathe(prof, 14, mat=CREAM)
    rim = mk.torus(0.049, 0.004, 14, 4, mat=YELLOW).transform(t=(0, 0.075, 0))
    handle = mk.torus(0.022, 0.007, 10, 4, mat=CREAM).transform(R=mk.rot_x(math.pi / 2), t=(0.058, 0.045, 0))
    return mk.merge(cup, rim, handle)


def coffee_cup():
    """Kop op schotel. `Coffee` (eigen knoop) is de koffie in de kop: Unity verbergt hem als de kop leeg is."""
    saucer = mk.lathe([(0.0, 0.0), (0.06, 0.0), (0.085, 0.012), (0.088, 0.018), (0.06, 0.012), (0.0, 0.01)], 16,
                      mat=CREAM)
    saucer_rim = mk.torus(0.084, 0.004, 16, 4, mat=YELLOW).transform(t=(0, 0.016, 0))
    cup = _cup().transform(t=(0, 0.011, 0))
    coffee = mk.lathe([(0.0, 0.0), (0.043, 0.0), (0.043, 0.006), (0.0, 0.006)], 14, mat="M_Chaos_Coffee")
    col = (col_box(-0.088, 0.088, 0.0, 0.09, -0.088, 0.088),)
    return _nodes(mk.merge(saucer, saucer_rim, cup), col, [("Coffee", coffee, None, (0, 0.074, 0), None, True)])


def tray():
    """Rond metalen dienblad (r 0,22 m) met opstaande rand en twee grepen."""
    plate = mk.lathe([(0.0, 0.0), (0.2, 0.0), (0.215, 0.012), (0.222, 0.035), (0.212, 0.037), (0.2, 0.016),
                      (0.0, 0.014)], 24, mat=METAL)
    rim = mk.torus(0.218, 0.006, 24, 4, mat=METAL).transform(t=(0, 0.036, 0))
    handles = [mk.torus(0.035, 0.008, 10, 4, mat=METAL).transform(R=mk.rot_y(math.pi / 2) @ mk.rot_x(math.pi / 2),
                                                                    t=(s * 0.235, 0.03, 0)) for s in (1, -1)]
    col = (col_box(-0.24, 0.24, 0.0, 0.04, -0.222, 0.222),)
    return _nodes(mk.merge(plate, rim, *handles), col)


def _sandwich_half(rng, flip=1):
    """Driehoekig half broodje rechtop op de lange kant: twee sneden met korst en beleg ertussen."""
    tri = [(-0.07, 0.0), (0.07, 0.0), (0.0, 0.11)]
    parts = []
    for z0, z1 in ((-0.033, -0.012), (0.012, 0.033)):
        parts.append(slab(tri, [], z0, z1, 0.008, "M_Chaos_Bread"))
        parts.append(slab([(-0.083, -0.008), (0.083, -0.008), (0.0, 0.125)], [[(p[0] * 0.86, p[1] * 0.86 + 0.007)
                                                                             for p in tri]],
                          z0 + 0.003, z1 - 0.003, 0.004, "M_Chaos_Crust"))
    # sla: gekartelde rand die net uitsteekt
    zig = []
    for k in range(13):
        t = k / 12
        x = -0.074 + 0.148 * t
        zig.append((x, -0.006 + (0.012 if k % 2 else 0.0)))
    lettuce = slab(zig + [(0.0, 0.112)], [], -0.012, -0.004, 0.002, "M_Chaos_Lettuce")
    ham = slab([(-0.068, 0.012), (0.068, 0.012), (0.0, 0.104)], [], -0.004, 0.004, 0.003, "M_Chaos_Ham")
    tomato = [cyl(0.022, 0.008, 10, 0.002, "M_Chaos_Tomato", axis="z").transform(t=(x, 0.03, 0.008))
              for x in (-0.03, 0.03)]
    return mk.merge(*parts, lettuce, ham, *tomato)


def sandwich():
    """Bordje met twee driehoekige helften (sla, tomaat, ham) die tegen elkaar leunen."""
    plate = mk.lathe([(0.0, 0.0), (0.09, 0.0), (0.13, 0.014), (0.132, 0.02), (0.09, 0.012), (0.0, 0.011)], 18,
                     mat=WHITE)
    rng = np.random.default_rng(3)
    a = _sandwich_half(rng).transform(R=mk.rot_x(-0.35), t=(0.0, 0.012, 0.035))
    b = _sandwich_half(rng).transform(R=mk.rot_y(math.pi) @ mk.rot_x(-0.35), t=(0.0, 0.012, -0.035))
    col = (col_box(-0.132, 0.132, 0.0, 0.12, -0.132, 0.132),)
    return _nodes(mk.merge(plate, a, b), col)


def toaster():
    """Ronde broodrooster (metaal) met twee sleuven, sneetjes die eruit steken, rode hendel en draaiknop."""
    W, D, H = 0.27, 0.17, 0.18
    body = mk.rounded_box(W, H, D, 0.05, 2, mat=METAL).transform(t=(0, H / 2 + 0.012, 0))
    feet = [rbox(-W / 2 + 0.02, -W / 2 + 0.06, 0.0, 0.016, -D / 2 + 0.02, D / 2 - 0.02, 0.006, DARK),
            rbox(W / 2 - 0.06, W / 2 - 0.02, 0.0, 0.016, -D / 2 + 0.02, D / 2 - 0.02, 0.006, DARK)]
    slots = [rbox(-0.105, 0.105, H + 0.002, H + 0.018, z - 0.018, z + 0.018, 0.006, DARK) for z in (-0.035, 0.035)]
    toast = []
    for k, z in enumerate((-0.035, 0.035)):
        sl = slab([(-0.085, 0.0), (0.085, 0.0), (0.085, 0.07), (0.07, 0.09), (0.03, 0.098), (-0.03, 0.098),
                   (-0.07, 0.09), (-0.085, 0.07)], [], -0.011, 0.011, 0.006, "M_Chaos_Crust")
        toast.append(sl.transform(R=mk.rot_z(0.04 * (1 if k else -1)), t=(0.0, H - 0.04 + 0.02 * k, z)))
    band = rbox(-W / 2 - 0.004, W / 2 + 0.004, 0.03, 0.05, -D / 2 - 0.004, D / 2 + 0.004, 0.012, DARK)
    lever = mk.merge(rbox(W / 2 - 0.01, W / 2 + 0.016, H * 0.45, H * 0.85, -0.012, 0.012, 0.004, DARK),
                     rbox(W / 2 + 0.008, W / 2 + 0.05, H * 0.6, H * 0.6 + 0.03, -0.025, 0.025, 0.01, "M_Stn_Red"))
    dial = mk.merge(cyl(0.024, 0.016, 12, 0.004, CREAM, axis="z").transform(t=(0.06, 0.1, D / 2 + 0.006)),
                    rbox(0.057, 0.063, 0.1, 0.12, D / 2 + 0.012, D / 2 + 0.018, 0.0, "M_Stn_Red"))
    cord = tube([(-W / 2 + 0.02, 0.03, -D / 2 - 0.0), (-W / 2 - 0.03, 0.02, -D / 2 - 0.05),
                 (-W / 2 - 0.08, 0.008, -D / 2 - 0.02)], 0.007, DARK, smooth=True, n=10, seg=5)
    mesh = mk.merge(body, *feet, *slots, *toast, band, lever, dial, cord)
    col = (col_box(-W / 2, W / 2 + 0.05, 0.0, H + 0.06, -D / 2, D / 2),)
    return _nodes(mesh, col, [_anchor("Smoke", (0.0, H + 0.08, 0.0))])


def coffee_cart(loose_items=True):
    """Koffiekar (0,95 x 0,48 m, duwbeugel aan -X): marine kastje met houten blad en gele lijst op vier wieltjes,
    grote koffieketel met kraantje, kopjes op een rij, broodjes onder een stolp en een suikerpot.
    loose_items=False: alleen de ketel (in de game staan er echte kopjes en de koffiekan op het blad)."""
    L, W, H, base = 0.82, 0.46, 0.66, 0.12
    cab = rbox(-L / 2, L / 2, base, H - 0.03, -W / 2, W / 2, 0.025, NAVY)
    top = rbox(-L / 2 - 0.025, L / 2 + 0.025, H - 0.03, H, -W / 2 - 0.025, W / 2 + 0.025, 0.012, WOOD_L)
    lip = [rbox(-L / 2 - 0.025, L / 2 + 0.025, H, H + 0.03, W / 2 + 0.008, W / 2 + 0.025, 0.006, TIMBER),
           rbox(-L / 2 - 0.025, L / 2 + 0.025, H, H + 0.03, -W / 2 - 0.025, -W / 2 - 0.008, 0.006, TIMBER),
           rbox(L / 2 + 0.008, L / 2 + 0.025, H, H + 0.03, -W / 2 - 0.008, W / 2 + 0.008, 0.006, TIMBER)]
    trim = rbox(-L / 2 - 0.006, L / 2 + 0.006, H - 0.09, H - 0.06, -W / 2 - 0.006, W / 2 + 0.006, 0.01, YELLOW)
    doors = []
    for s in (1, -1):                                     # deurtjes 12 mm voor de kast, aan beide lange kanten
        z0, z1 = (W / 2 - 0.004, W / 2 + 0.012) if s > 0 else (-W / 2 - 0.012, -W / 2 + 0.004)
        for x0, x1 in ((-L / 2 + 0.05, -0.015), (0.015, L / 2 - 0.05)):
            doors.append(rbox(x0, x1, base + 0.05, H - 0.13, z0, z1, 0.01, "M_Stn_NavyLight"))
            knob_x = x1 - 0.03 if x0 < 0 else x0 + 0.03
            doors.append(ball(0.014, YELLOW, 8, 5).transform(t=(knob_x, H - 0.2, s * (W / 2 + 0.018))))
    wheels = [_caster(0.05).transform(t=(sx * (L / 2 - 0.08), 0.0, sz * (W / 2 - 0.07)))
              for sx in (1, -1) for sz in (1, -1)]
    bumper = rbox(-L / 2 - 0.02, L / 2 + 0.02, base - 0.02, base + 0.03, -W / 2 - 0.02, W / 2 + 0.02, 0.015, DARK)
    # duwbeugel aan -X
    bar = tube([(-L / 2 + 0.03, H - 0.06, W / 2 - 0.06), (-L / 2 - 0.12, H + 0.02, W / 2 - 0.06),
                (-L / 2 - 0.15, H + 0.08, W / 2 - 0.06), (-L / 2 - 0.15, H + 0.08, -W / 2 + 0.06),
                (-L / 2 - 0.12, H + 0.02, -W / 2 + 0.06), (-L / 2 + 0.03, H - 0.06, -W / 2 + 0.06)],
               0.016, METAL, seg=8)
    grip = capsule((-L / 2 - 0.15, H + 0.08, -W / 2 + 0.09), (-L / 2 - 0.15, H + 0.08, W / 2 - 0.09), 0.024,
                   seg=10, rings=2, mat="M_Stn_Red")
    # koffieketel
    urn_x = L / 2 - 0.2
    urn = mk.lathe([(0.0, 0.0), (0.1, 0.0), (0.11, 0.02), (0.11, 0.25), (0.095, 0.29), (0.06, 0.31), (0.0, 0.315)],
                   16, mat=METAL).transform(t=(urn_x, H + 0.0, 0.0))
    urn_bands = [mk.torus(0.111, 0.006, 16, 4, mat="M_Chaos_Brass").transform(t=(urn_x, H + y, 0)) for y in (0.05, 0.22)]
    urn_knob = ball(0.022, "M_Chaos_Brass", 8, 5).transform(t=(urn_x, H + 0.33, 0))
    urn_handles = [tube([(urn_x, H + 0.24, s * 0.1), (urn_x, H + 0.24, s * 0.15), (urn_x, H + 0.15, s * 0.15),
                         (urn_x, H + 0.15, s * 0.1)], 0.01, DARK, seg=6) for s in (1, -1)]
    tap = mk.merge(cyl(0.012, 0.06, 8, 0.0, "M_Chaos_Brass", axis="x").transform(t=(urn_x - 0.13, H + 0.07, 0)),
                   cyl(0.01, 0.03, 8, 0.0, "M_Chaos_Brass", axis="y").transform(t=(urn_x - 0.155, H + 0.05, 0)),
                   rbox(-0.008, 0.008, 0.0, 0.035, -0.006, 0.006, 0.002, DARK).transform(t=(urn_x - 0.13, H + 0.085, 0)))
    cups = [_cup().transform(R=mk.rot_y(0.5 * k + 1.2), t=(x, H, z)) for k, (x, z) in
            enumerate(((-0.03, -0.14), (-0.03, 0.0), (-0.03, 0.14), (0.09, -0.14)))]
    stack = [_cup().transform(R=mk.rot_y(0.7 * k), t=(-0.25, H + 0.06 * k, 0.12)) for k in range(3)]
    # stolp met broodjes
    dome_c = np.array([-0.22, H, -0.11])
    board = cyl(0.11, 0.02, 16, 0.005, TIMBER, axis="y").transform(t=dome_c + np.array([0, 0.01, 0]))
    bun = [ball(0.04, "M_Chaos_Crust", 10, 6, sy=0.65).transform(t=dome_c + np.array([dx, 0.035, dz]))
           for dx, dz in ((-0.04, 0.0), (0.04, 0.02), (0.0, -0.045))]
    dome = mk.lathe([(0.0, 0.17), (0.04, 0.165), (0.08, 0.13), (0.1, 0.07), (0.1, 0.02), (0.094, 0.02),
                     (0.094, 0.07), (0.075, 0.125), (0.038, 0.157), (0.0, 0.162)], 14, mat="M_Stn_Glass") \
        .transform(t=dome_c)
    dome_knob = ball(0.018, "M_Chaos_Brass", 8, 5).transform(t=dome_c + np.array([0, 0.18, 0]))
    sugar = mk.merge(mk.lathe([(0.0, 0.0), (0.04, 0.0), (0.045, 0.05), (0.035, 0.065), (0.0, 0.068)], 12, mat=WHITE),
                     ball(0.012, YELLOW, 6, 4).transform(t=(0, 0.075, 0))).transform(t=(0.1, H, 0.15))
    loose = [*cups, sugar, *stack, board, *bun, dome, dome_knob] if loose_items else []
    mesh = mk.merge(cab, top, *lip, trim, *doors, *wheels, bumper, bar, grip, urn, *urn_bands, urn_knob, *urn_handles,
                    tap, *loose)
    # blad op bladhoogte (spullen staan erop, niet 3 cm erboven) en de randjes als losse botsvormen
    col = (col_box(-L / 2 - 0.02, L / 2 + 0.025, 0.0, H, -W / 2 - 0.025, W / 2 + 0.025),
           col_box(-L / 2 - 0.025, L / 2 + 0.025, H - 0.01, H + 0.03, W / 2 + 0.008, W / 2 + 0.025),
           col_box(-L / 2 - 0.025, L / 2 + 0.025, H - 0.01, H + 0.03, -W / 2 - 0.025, -W / 2 - 0.008),
           col_box(L / 2 + 0.008, L / 2 + 0.025, H - 0.01, H + 0.03, -W / 2 - 0.008, W / 2 + 0.008),
           col_box(urn_x - 0.16, urn_x + 0.11, H, H + 0.33, -0.11, 0.11),
           col_box(-L / 2 - 0.17, -L / 2 + 0.03, H - 0.08, H + 0.11, -W / 2 + 0.04, W / 2 - 0.04))
    return _nodes(mesh, col, [_anchor("Handle", (-L / 2 - 0.15, H + 0.08, 0.0)),
                              _anchor("Tap", (urn_x - 0.155, H + 0.03, 0.0))])


# =================================================================== absurd grote bagage
def piano():
    """Staande piano (1,30 x 1,18 x 0,56 m): donkerhout, crème toetsen met zwarte, klep, ingelijst front,
    gedraaide pootjes op wieltjes, drie messing pedalen en greepuitsparingen in de zijkanten."""
    W, H, D = 1.30, 1.18, 0.56
    P, PD = "M_Chaos_Piano", "M_Chaos_PianoDark"
    case = rbox(-W / 2, W / 2, 0.10, H, -D / 2, 0.02, 0.03, P)
    top = rbox(-W / 2 - 0.03, W / 2 + 0.03, H, H + 0.04, -D / 2 - 0.02, 0.05, 0.012, PD)
    cheeks = [rbox(W / 2 - 0.06, W / 2, 0.10, 0.78, -0.02, D / 2 - 0.02, 0.02, P),
              rbox(-W / 2, -W / 2 + 0.06, 0.10, 0.78, -0.02, D / 2 - 0.02, 0.02, P)]
    shelf = rbox(-W / 2 + 0.05, W / 2 - 0.05, 0.66, 0.70, -0.02, D / 2 - 0.06, 0.008, PD)
    keybed = rbox(-W / 2 + 0.06, W / 2 - 0.06, 0.70, 0.72, -0.02, D / 2 - 0.08, 0.006, CREAM)
    n_white = 36
    kw = (W - 0.14) / n_white
    keys = []
    for k in range(n_white):
        x = -W / 2 + 0.07 + kw * (k + 0.5)
        keys.append(rbox(x - kw / 2 + 0.002, x + kw / 2 - 0.002, 0.72, 0.745, D / 2 - 0.22, D / 2 - 0.085, 0.003,
                         CREAM))
        if k % 7 not in (2, 6) and k < n_white - 1:
            keys.append(rbox(x + kw / 2 - kw * 0.3, x + kw / 2 + kw * 0.3, 0.745, 0.77, D / 2 - 0.22, D / 2 - 0.14,
                             0.003, DARK))
    fall = rbox(-W / 2 + 0.06, W / 2 - 0.06, 0.78, 0.83, D / 2 - 0.25, D / 2 - 0.20, 0.008, PD)
    front = []
    for x0, x1 in ((-W / 2 + 0.1, -0.03), (0.03, W / 2 - 0.1)):
        front.append(rbox(x0, x1, 0.86, H - 0.08, 0.02, 0.034, 0.01, PD))
        front.append(rbox(x0 + 0.05, x1 - 0.05, 0.91, H - 0.13, 0.028, 0.042, 0.008, P))
    front.append(rbox(-W / 2 + 0.1, W / 2 - 0.1, 0.18, 0.62, 0.02, 0.034, 0.01, PD))
    front.append(rbox(-W / 2 + 0.16, W / 2 - 0.16, 0.24, 0.56, 0.028, 0.042, 0.008, P))
    music = rbox(-0.22, 0.22, 0.86, 0.98, 0.038, 0.05, 0.006, CREAM)
    notes = [mk.merge(ball(0.012, DARK, 6, 4).transform(t=(x, y, 0.054)),
                      rbox(x + 0.008, x + 0.013, y, y + 0.04, 0.051, 0.057, 0.0, DARK))
             for x, y in ((-0.12, 0.9), (-0.05, 0.92), (0.04, 0.895), (0.12, 0.925))]
    legs = [mk.lathe([(0.0, 0.0), (0.035, 0.0), (0.04, 0.08), (0.03, 0.16), (0.045, 0.3), (0.04, 0.4), (0.0, 0.4)],
                     10, mat=PD).transform(t=(s * (W / 2 - 0.05), 0.08, D / 2 - 0.08)) for s in (1, -1)]
    casters = [_caster(0.035).transform(t=(sx * (W / 2 - 0.09), 0.0, z)) for sx in (1, -1) for z in (-D / 2 + 0.08, -0.06)]
    plinth = rbox(-W / 2 + 0.01, W / 2 - 0.01, 0.07, 0.12, -D / 2 + 0.01, 0.01, 0.01, PD)
    pedals = [rbox(x - 0.02, x + 0.02, 0.12, 0.14, 0.02, 0.09, 0.008, "M_Chaos_Brass") for x in (-0.08, 0.0, 0.08)]
    candle = [mk.merge(cyl(0.035, 0.012, 10, 0.003, "M_Chaos_Brass", axis="y").transform(t=(s * 0.48, H + 0.046, -0.1)),
                       cyl(0.016, 0.12, 8, 0.0, CREAM, axis="y").transform(t=(s * 0.48, H + 0.11, -0.1)))
              for s in (1, -1)]
    slots = [rbox(s * W / 2 - 0.012 if s > 0 else -W / 2 - 0.006, s * W / 2 + 0.006 if s > 0 else -W / 2 + 0.012,
                  0.52, 0.58, -D / 2 + 0.08, -0.06, 0.01, DARK) for s in (1, -1)]
    mesh = mk.merge(case, top, *cheeks, shelf, keybed, *keys, fall, *front, music, *notes, *legs, *casters, plinth,
                    *pedals, *candle, *slots)
    col = (col_box(-W / 2 - 0.03, W / 2 + 0.03, 0.0, H + 0.04, -D / 2 - 0.02, 0.05),
           col_box(-W / 2, W / 2, 0.0, 0.83, 0.05, D / 2 - 0.02))
    return _nodes(mesh, col, [_anchor("Grip_L", (W / 2, 0.55, -0.15)), _anchor("Grip_R", (-W / 2, 0.55, -0.15))])


def _monstera_leaf(rng, size, mat="M_Chaos_LeafDark"):
    """Hartvormig gespleten blad (monstera): voet in de oorsprong, punt naar +Y, met drie spleten per kant en een
    nerf; het blad buigt naar achteren en hangt naar de punt toe iets over."""
    L, W = size, size * 0.62
    right = []
    n = 16
    for k in range(n + 1):
        u = k / n
        x = W * math.sin(math.pi * u) ** 0.75 * (1.0 - 0.25 * u)
        y = L * u - 0.12 * L * (1 - u) ** 6
        right.append((x, y))
    cut = []
    for k, (x, y) in enumerate(right):
        cut.append((x, y))
        if k in (4, 7, 10):                                   # spleet: naar de nerf toe en terug
            cut.append((x * 0.35, y + 0.015 * L))
            nx, ny = right[k + 1]
            cut.append((nx * 0.38, ny - 0.01 * L))
    left = [(-x, y) for x, y in reversed(cut[1:-1])]
    outline = [(0.0, 0.03 * L)] + cut[1:] + left
    leaf = slab(outline, [], -0.005, 0.005, 0.0, mat)
    rib = tube([(0, 0.0, 0.006), (0, L * 0.5, 0.006), (0, L * 0.95, 0.006)], 0.007, "M_Stn_Leaf", seg=5)
    leaf = mk.merge(leaf, rib)
    V = leaf.V.copy()
    V[:, 2] -= (V[:, 0] / W) ** 2 * W * 0.35 + (V[:, 1] / L) ** 2 * L * 0.28
    leaf.V = V
    return leaf


def big_plant():
    """Reuzenkamerplant (1,40 m): terracotta pot met rand en schotel, aarde, en een volle bos grote hartvormige
    gespleten bladeren in drie lagen (onder breed uitwaaierend, boven rechtop), in twee groentinten."""
    pot = mk.lathe([(0.0, 0.03), (0.2, 0.03), (0.26, 0.42), (0.29, 0.43), (0.29, 0.5), (0.0, 0.5)], 14,
                   mat="M_Stn_RoofRed")
    saucer = mk.lathe([(0.0, 0.0), (0.27, 0.0), (0.28, 0.04), (0.0, 0.04)], 14, mat="M_Stn_RoofRedDark")
    band = mk.lathe([(0.275, 0.43), (0.296, 0.43), (0.296, 0.49), (0.275, 0.49)], 14, closed=True, mat="M_Stn_RoofRedDark")
    soil = mk.lathe([(0.0, 0.47), (0.26, 0.47), (0.26, 0.515), (0.0, 0.53)], 14, mat="M_Stn_Soil")
    rng = np.random.default_rng(11)
    leaves, stems = [], []
    layers = ((8, 0.18, 0.32, 0.42, 0.25, 0.40), (7, 0.42, 0.6, 0.3, 0.75, 0.38), (5, 0.68, 0.85, 0.16, 1.2, 0.33))
    for li, (n, hmin, hmax, reach, tilt, size) in enumerate(layers):
        for k in range(n):
            a = 2 * math.pi * (k + rng.uniform(-0.2, 0.2) + 0.5 * li) / n
            h = rng.uniform(hmin, hmax)
            rch = reach * rng.uniform(0.85, 1.1)
            tip = np.array([math.cos(a) * rch, 0.5 + h, math.sin(a) * rch])
            stems.append(tube([(math.cos(a) * 0.03, 0.5, math.sin(a) * 0.03),
                               (math.cos(a) * rch * 0.3, 0.5 + h * 0.8, math.sin(a) * rch * 0.3), tip],
                              0.012, "M_Stn_Leaf", smooth=True, n=10, seg=6))
            leaf = _monstera_leaf(rng, size * rng.uniform(0.9, 1.1), "M_Stn_Leaf" if (k + li) % 3 == 0 else "M_Chaos_LeafDark")
            R = mk.rot_y(-a + math.pi / 2) @ mk.rot_x(-(math.pi / 2 - tilt) + rng.uniform(-0.12, 0.12)) @ \
                mk.rot_z(rng.uniform(-0.25, 0.25))
            leaves.append(leaf.transform(R=R, t=tip))
    mesh = mk.merge(pot, saucer, band, soil, *stems, *leaves)
    col = (col_box(-0.29, 0.29, 0.0, 0.5, -0.29, 0.29), col_box(-0.6, 0.6, 0.5, 1.45, -0.6, 0.6))
    return _nodes(mesh, col, [_anchor("Grip", (0.0, 0.45, 0.0))])


def sofa():
    """Tweezitsbank (1,50 x 0,80 x 0,78 m): pruimkleurig met capitonneknopen, dikke kussens, ronde armleuningen
    en houten pootjes."""
    W, D = 1.50, 0.80
    U, UD = "M_Chaos_Plum", "M_Chaos_PlumDark"
    base = rbox(-W / 2 + 0.1, W / 2 - 0.1, 0.13, 0.36, -D / 2 + 0.02, D / 2 - 0.04, 0.025, UD)
    back = rbox(-W / 2 + 0.12, W / 2 - 0.12, 0.30, 0.78, -D / 2, -D / 2 + 0.2, 0.025, U)
    arms = [mk.merge(rbox(s * (W / 2) - 0.16 if s > 0 else -W / 2, s * W / 2 if s > 0 else -W / 2 + 0.16, 0.12, 0.56,
                          -D / 2, D / 2 - 0.02, 0.025, U),
                     cyl(0.1, D, 14, 0.03, U, axis="z").transform(t=(s * (W / 2 - 0.08), 0.56, -0.01)))
            for s in (1, -1)]
    cushions = [rbox(x0, x1, 0.34, 0.47, -D / 2 + 0.18, D / 2 - 0.02, 0.025, U)
                for x0, x1 in ((-W / 2 + 0.165, -0.008), (0.008, W / 2 - 0.165))]
    buttons = [ball(0.016, UD, 6, 4).transform(t=(x, y, -D / 2 + 0.205)) for x in (-0.45, -0.15, 0.15, 0.45)
               for y in (0.52, 0.66)]
    legs = [mk.lathe([(0.0, 0.0), (0.03, 0.0), (0.04, 0.12), (0.0, 0.12)], 8, mat=TIMBER_D)
            .transform(t=(sx * (W / 2 - 0.08), 0.0, sz * (D / 2 - 0.1))) for sx in (1, -1) for sz in (1, -1)]
    mesh = mk.merge(base, back, *arms, *cushions, *buttons, *legs)
    col = (col_box(-W / 2, W / 2, 0.0, 0.47, -D / 2, D / 2), col_box(-W / 2 + 0.12, W / 2 - 0.12, 0.3, 0.78, -D / 2,
                                                                     -D / 2 + 0.2))
    return _nodes(mesh, col, [_anchor("Grip_L", (W / 2, 0.45, 0.0)), _anchor("Grip_R", (-W / 2, 0.45, 0.0))])


def flamingo():
    """Opblaasflamingo (1,10 m): roze zwemband met kraal-naden, S-hals, kop met crème/donkere snavel en
    ogen; licht maar groot en lomp."""
    PK, PKD = "M_Chaos_Pink", "M_Chaos_PinkDark"
    ring = mk.torus(0.36, 0.15, 22, 10, mat=PK, ry=0.13).transform(t=(0, 0.13, 0))
    seams = [mk.torus(0.36 + 0.152, 0.007, 24, 3, mat=PKD).transform(t=(0, 0.13, 0))]
    neck_path = [(0.0, 0.2, 0.36), (0.0, 0.45, 0.44), (0.0, 0.7, 0.36), (0.0, 0.85, 0.2), (0.0, 0.95, 0.24),
                 (0.0, 1.0, 0.33)]
    neck = tube(neck_path, 0.075, PK, smooth=True, n=26, seg=10)
    head = ball(0.11, PK, 14, 9).transform(t=(0.0, 1.02, 0.34))
    beak = mk.merge(mk.lathe([(0.0, 0.0), (0.045, 0.0), (0.04, 0.06), (0.0, 0.065)], 10, mat=CREAM)
                    .transform(R=mk.rot_x(math.pi / 2 + 0.6), t=(0.0, 1.0, 0.43)),
                    mk.lathe([(0.0, 0.0), (0.04, 0.0), (0.02, 0.05), (0.0, 0.07)], 10, mat=DARK)
                    .transform(R=mk.rot_x(math.pi / 2 + 0.9), t=(0.0, 0.965, 0.475)))
    eyes = []
    for s in (1, -1):
        eyes.append(ball(0.035, WHITE, 10, 6).transform(t=(s * 0.075, 1.06, 0.38)))
        eyes.append(ball(0.016, DARK, 8, 5).transform(t=(s * 0.095, 1.065, 0.395)))
    valve = cyl(0.025, 0.03, 8, 0.005, WHITE, axis="y").transform(t=(0.3, 0.27, -0.2))
    tail = mk.lathe([(0.0, 0.0), (0.08, 0.02), (0.06, 0.12), (0.0, 0.16)], 8, b=0.5, mat=PK).transform(
        R=mk.rot_x(-1.0), t=(0.0, 0.2, -0.45))
    mesh = mk.merge(ring, *seams, neck, head, beak, *eyes, valve, tail)
    col = (col_box(-0.51, 0.51, 0.0, 0.27, -0.51, 0.51), col_box(-0.12, 0.12, 0.27, 1.13, 0.15, 0.52))
    return _nodes(mesh, col, [_anchor("Grip", (0.0, 0.26, -0.36))])


def grandfather_clock():
    """Staande klok (1,75 m): houten kast met kroon, rond crème wijzerplaat, glazen deur met slinger."""
    W, D, H = 0.52, 0.32, 1.75
    P, PD = "M_Chaos_Piano", "M_Chaos_PianoDark"
    plinth = rbox(-W / 2, W / 2, 0.0, 0.3, -D / 2, D / 2, 0.02, PD)
    trunk = rbox(-W / 2 + 0.05, W / 2 - 0.05, 0.3, 1.2, -D / 2 + 0.03, D / 2 - 0.03, 0.02, P)
    hood = rbox(-W / 2, W / 2, 1.2, 1.6, -D / 2, D / 2, 0.02, P)
    crown = slab([(-W / 2 - 0.02, 0.0), (W / 2 + 0.02, 0.0), (W / 2 + 0.02, 0.05), (0.12, 0.1), (0.0, 0.16),
                  (-0.12, 0.1), (-W / 2 - 0.02, 0.05)], [], -D / 2 - 0.02, D / 2 + 0.02, 0.012, PD).transform(
        t=(0, 1.6, 0))
    finial = [ball(0.03, "M_Chaos_Brass", 8, 5).transform(t=(x, y, 0)) for x, y in ((0.0, 1.79), (0.2, 1.68), (-0.2, 1.68))]
    face_c = np.array([0.0, 1.4, D / 2 + 0.006])
    dial = mk.merge(cyl(0.17, 0.02, 20, 0.004, "M_Chaos_Brass", axis="z").transform(t=face_c),
                    cyl(0.15, 0.012, 20, 0.0, CREAM, axis="z").transform(t=face_c + np.array([0, 0, 0.012])))
    ticks = [rbox(-0.006, 0.006, 0.115, 0.14, 0.0, 0.006, 0.0, DARK).transform(R=mk.rot_z(a), t=face_c + np.array([0, 0, 0.018]))
             for a in np.linspace(0, 2 * math.pi, 13)[:-1]]
    hands = [rbox(-0.007, 0.007, 0.0, 0.1, 0.0, 0.006, 0.0, DARK).transform(R=mk.rot_z(-2.2), t=face_c + np.array([0, 0, 0.022])),
             rbox(-0.006, 0.006, 0.0, 0.13, 0.0, 0.006, 0.0, DARK).transform(R=mk.rot_z(0.3), t=face_c + np.array([0, 0, 0.026]))]
    door = mk.frame_ring(-0.14, 0.14, 0.42, 1.12, 0.03, D / 2 - 0.03, D / 2 - 0.012, 0.006, mat=PD)
    glass = rbox(-0.112, 0.112, 0.45, 1.09, D / 2 - 0.026, D / 2 - 0.02, 0.0, "M_Stn_Glass")
    rod = rbox(-0.008, 0.008, 0.62, 1.16, -0.01, 0.01, 0.0, "M_Chaos_Brass")
    bob = cyl(0.07, 0.02, 16, 0.005, "M_Chaos_Brass", axis="z").transform(t=(0.0, 0.6, 0.0))
    weights = [cyl(0.025, 0.2, 10, 0.006, "M_Chaos_Brass", axis="y").transform(t=(x, 0.95, -0.05)) for x in (-0.09, 0.09)]
    mesh = mk.merge(plinth, trunk, hood, crown, *finial, dial, *ticks, *hands, door, glass, rod, bob, *weights)
    col = (col_box(-W / 2, W / 2, 0.0, 1.76, -D / 2, D / 2 + 0.03),)
    return _nodes(mesh, col, [_anchor("Grip", (0.0, 0.6, 0.0))])


def bass_case():
    """Contrabaskist (1,80 m) als gewatteerde hoes: de echte bas-omtrek (brede onderkast, C-taille, bovenkast met
    hangende schouders, lange hals en kop), bolle voor- en achterkant, crème rits rondom, voorvak voor
    bladmuziek met rits, twee draagriemen op de rug, handgreep opzij en bovenop, wieltje en een sticker."""
    pts = np.array([(0.02, 0.0), (0.04, 0.2), (0.1, 0.31), (0.22, 0.36), (0.36, 0.34), (0.48, 0.27), (0.55, 0.245),
                    (0.63, 0.27), (0.72, 0.265), (0.82, 0.21), (0.92, 0.14), (1.0, 0.095), (1.3, 0.085),
                    (1.46, 0.1), (1.58, 0.125), (1.69, 0.115), (1.76, 0.07), (1.79, 0.0)])
    ys = np.linspace(0.02, 1.79, 46)
    from station_common import smooth_path
    sm = smooth_path(np.c_[pts, np.zeros(len(pts))], 200)
    width = np.interp(ys, sm[:, 0], sm[:, 1])
    depth = np.interp(ys, [0.0, 0.2, 0.8, 1.0, 1.3, 1.55, 1.8], [0.06, 0.15, 0.15, 0.08, 0.065, 0.08, 0.04])
    seg, n = 24, 3.2                                        # gewatteerd: doorsnede tussen ellips en afgeronde rechthoek
    V, F = [], []
    for y, w, d in zip(ys, width, depth):
        for k in range(seg):
            a = 2 * math.pi * k / seg
            c, s = math.cos(a), math.sin(a)
            V.append((max(w, 0.004) * mk.spow(c, 2 / n), y, max(d, 0.004) * mk.spow(s, 2 / n)))
    for i in range(len(ys) - 1):
        for k in range(seg):
            k2 = (k + 1) % seg
            F.append((i * seg + k, i * seg + k2, (i + 1) * seg + k2, (i + 1) * seg + k))
    bot, top = len(V), len(V) + 1
    V += [(0.0, 0.0, 0.0), (0.0, 1.8, 0.0)]
    last = (len(ys) - 1) * seg
    for k in range(seg):
        k2 = (k + 1) % seg
        F.append((bot, k2, k))
        F.append((top, last + k, last + k2))
    case = mk._orient_closed(mk.Mesh(np.array(V, float), F, ["M_Chaos_Teal"] * len(F)))
    # rits rondom op de naad (z = 0): crème bies over de hele omtrek
    side = [(w + 0.004, y, 0.0) for y, w in zip(ys, width)]
    seam = tube([(0.0, 0.0, 0.0)] + side + [(0.0, 1.8, 0.0)] + [(-x, y, z) for x, y, z in reversed(side)] +
                [(0.0, 0.0, 0.0)], 0.012, CREAM, seg=5, smooth=True, n=160, closed=True)
    pull = rbox(-0.012, 0.012, -0.035, 0.0, -0.006, 0.006, 0.004, "M_Chaos_Brass").transform(
        t=(float(np.interp(0.95, ys, width)) + 0.02, 0.95, 0.0))

    def front(y):
        return float(np.interp(y, ys, depth))
    # voorvak op de onderkast: plat kussen met rits en lus
    pocket = rbox(-0.2, 0.2, 0.12, 0.44, front(0.3) - 0.03, front(0.3) + 0.035, 0.03, "M_Chaos_TealDark")
    pocket_zip = tube([(-0.17, 0.41, front(0.3) + 0.036), (0.17, 0.41, front(0.3) + 0.036)], 0.007, CREAM, seg=5)
    tab = rbox(0.14, 0.17, 0.385, 0.425, front(0.3) + 0.03, front(0.3) + 0.045, 0.005, "M_Chaos_Brass")
    # draagriemen op de rug (twee lussen), handgreep opzij en bovenop
    straps = []
    for x in (-0.11, 0.11):
        zb = -front(0.6)
        straps.append(tube([(x, 0.98, zb + 0.01), (x * 1.1, 0.9, zb - 0.05), (x * 1.25, 0.55, zb - 0.06),
                            (x * 1.3, 0.3, zb - 0.03), (x * 1.3, 0.24, zb + 0.01)], 0.02, DARK, seg=6, smooth=True, n=16))
    w_side = float(np.interp(0.62, ys, width))
    handle = tube([(w_side - 0.01, 0.52, 0.04), (w_side + 0.05, 0.56, 0.04), (w_side + 0.05, 0.72, 0.04),
                   (w_side - 0.01, 0.76, 0.04)], 0.018, DARK, seg=6)
    top_handle = tube([(0.0, 1.2, front(1.2) - 0.01), (0.0, 1.24, front(1.2) + 0.05), (0.0, 1.38, front(1.38) + 0.05),
                       (0.0, 1.42, front(1.42) - 0.01)], 0.015, DARK, seg=6)
    wheel = mk.merge(_wheel(0.045, 0.034).transform(t=(0.0, 0.045, -0.09)),
                     rbox(-0.03, 0.03, 0.03, 0.09, -0.12, -0.06, 0.008, METAL))
    zs = front(0.62)
    sticker = cyl(0.06, 0.012, 16, 0.0, YELLOW, axis="z").transform(t=(-0.12, 0.66, zs - 0.004))
    star = slab([(math.cos(a) * (0.036 if k % 2 == 0 else 0.016), math.sin(a) * (0.036 if k % 2 == 0 else 0.016))
                 for k, a in enumerate(np.linspace(math.pi / 2, math.pi / 2 + 2 * math.pi, 10, endpoint=False))], [],
                0.0, 0.006, 0.001, "M_Stn_Red").transform(t=(-0.12, 0.66, zs + 0.004))
    mesh = mk.merge(case, seam, pull, pocket, pocket_zip, tab, *straps, handle, top_handle, wheel, sticker, star)
    col = (col_box(-0.37, 0.37, 0.0, 0.98, -0.19, 0.19), col_box(-0.14, 0.14, 0.98, 1.8, -0.09, 0.09))
    return _nodes(mesh, col, [_anchor("Grip", (w_side + 0.05, 0.64, 0.04))])


def surfboard():
    """Surfplank (2,10 m) plat op de grond langs +Z, met teal streep, vin en enkel-leash; lomp lang in een gangpad."""
    L, W = 2.10, 0.56
    outline = []
    for k in range(40):
        a = 2 * math.pi * k / 40
        x = math.cos(a)
        z = math.sin(a)
        w = W / 2 * (1 - 0.35 * max(0.0, z) ** 3) * (0.9 + 0.1 * math.cos(a) ** 2)
        outline.append((x * w, z * L / 2))
    board = _xz(slab(outline, [], -0.035, 0.035, 0.025, YELLOW)).transform(t=(0, 0.06, 0))
    V = board.V.copy()
    V[:, 1] += (V[:, 2] / (L / 2)) ** 4 * 0.12                         # neus en staart iets omhoog
    board.V = V
    stripe = _xz(slab([(-0.04, -L / 2 + 0.18), (0.04, -L / 2 + 0.18), (0.04, L / 2 - 0.2), (-0.04, L / 2 - 0.2)],
                      [], 0.0, 0.008, 0.002, "M_Chaos_Teal")).transform(t=(0, 0.095, 0))
    V = stripe.V.copy()
    V[:, 1] += (V[:, 2] / (L / 2)) ** 4 * 0.12
    stripe.V = V
    fin = slab([(0.0, 0.0), (0.14, 0.0), (0.04, -0.13)], [], -0.008, 0.008, 0.003, "M_Chaos_Teal").transform(
        R=mk.rot_y(math.pi / 2), t=(0.0, 0.03, -L / 2 + 0.22))
    leash = tube([(0.0, 0.1, -L / 2 + 0.06), (0.1, 0.06, -L / 2 - 0.05), (0.18, 0.02, -L / 2 + 0.06),
                  (0.15, 0.015, -L / 2 + 0.22)], 0.008, DARK, smooth=True, n=14, seg=5)
    stand = [rbox(-0.2, 0.2, 0.0, 0.035, z - 0.03, z + 0.03, 0.01, TIMBER) for z in (-0.5, 0.5)]
    mesh = mk.merge(board, stripe, fin, leash, *stand)
    col = (col_box(-W / 2, W / 2, 0.0, 0.2, -L / 2, L / 2),)
    return _nodes(mesh, col, [_anchor("Grip", (W / 2, 0.06, 0.0))])


def birdcage():
    """Vogelkooi (0,72 m): messing koepel van spijlen, voet, ring bovenop en een geel vogeltje op een stokje."""
    R, H = 0.2, 0.42
    B = "M_Chaos_Brass"
    base = mk.lathe([(0.0, 0.0), (0.23, 0.0), (0.24, 0.05), (0.21, 0.07), (0.0, 0.07)], 18, mat=B)
    floor = mk.lathe([(0.0, 0.07), (0.205, 0.07), (0.205, 0.085), (0.0, 0.085)], 18, mat=CREAM)
    bars = []
    for k in range(14):
        a = 2 * math.pi * k / 14
        pts = [(R * math.cos(a), 0.07, R * math.sin(a)), (R * math.cos(a), 0.07 + H, R * math.sin(a))]
        for t in np.linspace(0.15, 1.0, 5):
            ang = t * math.pi / 2
            pts.append((R * math.cos(ang) * math.cos(a), 0.07 + H + R * 0.9 * math.sin(ang), R * math.cos(ang) * math.sin(a)))
        bars.append(tube(pts, 0.006, B, seg=4, smooth=True, n=14))
    rings = [mk.torus(R, 0.008, 22, 4, mat=B).transform(t=(0, y, 0)) for y in (0.08, 0.27, 0.07 + H)]
    top = mk.merge(ball(0.035, B, 10, 6).transform(t=(0, 0.07 + H + R * 0.9, 0)),
                   mk.torus(0.045, 0.01, 12, 4, mat=B).transform(R=mk.rot_x(math.pi / 2), t=(0, 0.07 + H + R * 0.9 + 0.075, 0)))
    perch = cyl(0.008, 2 * R - 0.02, 8, 0.0, TIMBER, axis="x").transform(t=(0, 0.24, 0))
    bird = mk.merge(ball(0.05, YELLOW, 12, 8, sy=0.9).transform(t=(0, 0.3, 0)),
                    ball(0.035, YELLOW, 10, 7).transform(t=(0, 0.36, 0.035)),
                    mk.lathe([(0.0, 0.0), (0.012, 0.0), (0.0, 0.03)], 6, mat="M_Chaos_Orange")
                    .transform(R=mk.rot_x(math.pi / 2), t=(0, 0.36, 0.065)),
                    ball(0.009, DARK, 6, 4).transform(t=(0.022, 0.372, 0.06)),
                    ball(0.009, DARK, 6, 4).transform(t=(-0.022, 0.372, 0.06)),
                    mk.lathe([(0.0, 0.0), (0.03, 0.01), (0.0, 0.07)], 6, b=0.3, mat=YELLOW)
                    .transform(R=mk.rot_x(-2.2), t=(0, 0.29, -0.04)))
    mesh = mk.merge(base, floor, *bars, *rings, top, perch, bird)
    col = (col_box(-0.24, 0.24, 0.0, 0.7, -0.24, 0.24),)
    return _nodes(mesh, col, [_anchor("Grip", (0.0, 0.07 + H + R * 0.9 + 0.075, 0.0))])


def rolled_carpet():
    """Opgerold tapijt (2,0 m) langs X: kastanjerood met gouden band, spiraal aan de kopse kanten, kwastjes."""
    L, r = 2.0, 0.16
    roll = cyl(r, L, 18, 0.03, "M_Chaos_Maroon", axis="x").transform(t=(0, r, 0))
    bands = [cyl(r + 0.006, 0.08, 18, 0.004, "M_Chaos_Brass", axis="x").transform(t=(x, r, 0)) for x in (-L / 2 + 0.22, L / 2 - 0.22)]
    spiral = []
    for s in (1, -1):
        pts = []
        for k in range(40):
            t = k / 39
            a = t * 3 * 2 * math.pi
            rr = 0.02 + (r - 0.03) * t
            pts.append((s * (L / 2 + 0.002), r + rr * math.sin(a), rr * math.cos(a)))
        spiral.append(tube(pts, 0.006, "M_Chaos_Brass", seg=4))
    tassels = [capsule((s * L / 2, r - 0.1 + 0.05 * k, -0.1 + 0.07 * k), (s * (L / 2 + 0.09), r - 0.13 + 0.05 * k, -0.1 + 0.07 * k),
                       0.01, seg=5, rings=1, mat=CREAM) for s in (1, -1) for k in range(4)]
    mesh = mk.merge(roll, *bands, *spiral, *tassels)
    col = (col_box(-L / 2 - 0.05, L / 2 + 0.05, 0.0, 2 * r, -r, r),)
    return _nodes(mesh, col, [_anchor("Grip_L", (L / 2 - 0.3, 2 * r, 0.0)), _anchor("Grip_R", (-L / 2 + 0.3, 2 * r, 0.0))])


def armchair():
    """Oorfauteuil (0,85 x 0,80 x 1,10 m): kalkgroen met oren, rolleuningen, zitkussen en gedraaide pootjes."""
    W, D = 0.85, 0.8
    U, UD = "M_Stn_Chalk", "M_Stn_ChalkDark"
    seat = rbox(-W / 2 + 0.12, W / 2 - 0.12, 0.155, 0.42, -D / 2 + 0.05, D / 2 - 0.04, 0.025, U)
    cushion = rbox(-W / 2 + 0.13, W / 2 - 0.13, 0.40, 0.52, -D / 2 + 0.2, D / 2 - 0.03, 0.025, U)
    back = rbox(-W / 2 + 0.1, W / 2 - 0.1, 0.3, 1.08, -D / 2, -D / 2 + 0.2, 0.025, U)
    wings = [rbox(s * (W / 2 - 0.13) if s > 0 else -W / 2 + 0.03, s * (W / 2 - 0.03) if s > 0 else -W / 2 + 0.13,
                  0.62, 1.0, -D / 2 + 0.02, -D / 2 + 0.32, 0.025, U) for s in (1, -1)]
    arms = [mk.merge(rbox(s * (W / 2 - 0.14) if s > 0 else -W / 2, s * W / 2 if s > 0 else -W / 2 + 0.14, 0.15, 0.62,
                          -D / 2 + 0.1, D / 2 - 0.02, 0.025, U),
                     cyl(0.085, D - 0.12, 14, 0.03, U, axis="z").transform(t=(s * (W / 2 - 0.07), 0.62, 0.05)))
            for s in (1, -1)]
    skirt = rbox(-W / 2 - 0.012, W / 2 + 0.012, 0.14, 0.2, -D / 2 + 0.06, D / 2 - 0.0, 0.02, UD)
    legs = [mk.lathe([(0.0, 0.0), (0.028, 0.0), (0.035, 0.07), (0.025, 0.1), (0.035, 0.15), (0.0, 0.15)], 8, mat=TIMBER_D)
            .transform(t=(sx * (W / 2 - 0.07), 0.0, sz * (D / 2 - 0.08))) for sx in (1, -1) for sz in (1, -1)]
    mesh = mk.merge(seat, cushion, back, *wings, *arms, skirt, *legs)
    col = (col_box(-W / 2, W / 2, 0.0, 0.7, -D / 2, D / 2), col_box(-W / 2 + 0.03, W / 2 - 0.03, 0.3, 1.1, -D / 2, -D / 2 + 0.32))
    return _nodes(mesh, col, [_anchor("Grip_L", (W / 2, 0.5, 0.0)), _anchor("Grip_R", (-W / 2, 0.5, 0.0))])


# =================================================================== troep en vuur
LIFT = 0.006            # alle vloertroep ligt minstens zo hoog boven de vloer (geen z-fighting met de wagonvloer)


def _puddle(seed, rx, rz, mat, thick=0.008, drops=4, lobes=0.4):
    rng = np.random.default_rng(seed)
    parts = [_xz(slab(_wobbly_loop(rng, rx, rz, 18, 0.14, lobes), [], 0.0, thick, thick * 0.6, mat))
             .transform(t=(0, LIFT, 0))]
    for _ in range(drops):
        a = rng.uniform(0, 2 * math.pi)
        d = rng.uniform(1.15, 1.45)
        r = rng.uniform(0.02, 0.045)
        parts.append(_xz(slab(_wobbly_loop(rng, r, r, 8, 0.12), [], 0.0, thick * 0.8, thick * 0.4, mat))
                     .transform(t=(math.cos(a) * rx * d, LIFT, math.sin(a) * rz * d)))
    return mk.merge(*parts)


def _radius_fn(rng, rx, rz, lobes=5, wobble=0.12, splat=0.0):
    """Gladde, rommelige omtrek r(θ) rond de oorsprong: ellips + een paar ruisgolven + uitstulpingen (spatten)."""
    waves = [(k, rng.uniform(0, 2 * math.pi), rng.uniform(0.3, 1.0) * wobble / k ** 0.6) for k in range(2, 7)]
    bumps = [(rng.uniform(0, 2 * math.pi), rng.uniform(0.15, 0.35), rng.uniform(0.2, 0.5) * splat) for _ in range(lobes)]

    def r(theta):
        base = 1.0 / math.sqrt((math.cos(theta) / rx) ** 2 + (math.sin(theta) / rz) ** 2)
        f = 1.0 + sum(a * math.sin(k * theta + p) for k, p, a in waves)
        for c, w, a in bumps:
            d = math.atan2(math.sin(theta - c), math.cos(theta - c))
            f += a * math.exp(-(d / w) ** 2)
        return base * f
    return r


def _blob(r, thick, mat, seg=48, rings=5, paint=None, noise=0.0, seed=0, flat=6.0):
    """Vloeistofvlek als één gesloten vorm: vlakke onderkant op LIFT, bolle bovenkant met afgeronde rand
    (profiel y = thick * (1 - t^flat)^0.5). paint(x, z, t) -> materiaal per bovenvlak (glans, droogrand),
    zodat kleurvlakken ín het oppervlak liggen en niet als losse plaat erop (geen z-fighting)."""
    rng = np.random.default_rng(seed)
    thetas = [2 * math.pi * k / seg for k in range(seg)]
    R = [r(t) for t in thetas]
    ts = [k / rings for k in range(1, rings + 1)]
    V = [(0.0, LIFT + thick, 0.0)]
    for t in ts:
        h = thick * max(0.0, 1.0 - t ** flat) ** 0.5
        for k, th in enumerate(thetas):
            jitter = 1.0 + (rng.uniform(-noise, noise) if t < 1.0 else 0.0)
            V.append((R[k] * t * math.cos(th), LIFT + h * jitter, R[k] * t * math.sin(th)))
    bottom = len(V)
    V.append((0.0, LIFT, 0.0))
    F, M = [], []

    def ring(i):
        return 1 + i * seg

    def top_mat(face):
        if paint is None:
            return mat
        c = np.mean([V[i] for i in face], axis=0)
        rr = math.hypot(c[0], c[2])
        th = math.atan2(c[2], c[0])
        return paint(c[0], c[2], rr / max(r(th), 1e-6))
    for k in range(seg):
        k2 = (k + 1) % seg
        f = (0, ring(0) + k2, ring(0) + k)
        F.append(f), M.append(top_mat(f))
        for i in range(rings - 1):
            f = (ring(i) + k, ring(i) + k2, ring(i + 1) + k2, ring(i + 1) + k)
            F.append(f), M.append(top_mat(f))
        f = (bottom, ring(rings - 1) + k, ring(rings - 1) + k2)
        F.append(f), M.append(mat)
    m = mk.Mesh(np.array(V, float), F, M)
    return mk._orient_closed(m)


def _drops(rng, r, n, mat, thick, near=(1.12, 1.5), size=(0.012, 0.035)):
    out = []
    for _ in range(n):
        a = rng.uniform(0, 2 * math.pi)
        d = r(a) * rng.uniform(*near)
        s = rng.uniform(*size)
        rr = _radius_fn(rng, s, s * rng.uniform(0.7, 1.0), 0, 0.08)
        out.append(_blob(rr, thick * rng.uniform(0.6, 0.9), mat, 12, 2, seed=int(rng.integers(1e6)))
                   .transform(R=mk.rot_y(-a), t=(math.cos(a) * d, 0.0, math.sin(a) * d)))
    return out


def coffee_puddle():
    """Plas koffie (0,6 x 0,45 m): bolle, glanzende plas met een donkere droogrand, een lichtere glansveeg en
    spetters eromheen (één oppervlak per vlek, kleuren ingesneden)."""
    rng = np.random.default_rng(21)
    r = _radius_fn(rng, 0.29, 0.21, lobes=6, wobble=0.10, splat=1.0)

    def paint(x, z, t):
        if t > 0.86:
            return "M_Chaos_CoffeeDark"
        if 0.42 < t < 0.62 and 2.2 < math.atan2(z, x) < 3.2:      # glansboog langs de facetten
            return "M_Chaos_CoffeeLight"
        return "M_Chaos_Coffee"
    main = _blob(r, 0.009, "M_Chaos_Coffee", 72, 11, paint)
    return _nodes(mk.merge(main, *_drops(rng, r, 7, "M_Chaos_Coffee", 0.007)))


def mud():
    """Modderplas (0,7 x 0,5 m): dikke klonterige modder met een natte glans in het midden, een donkere rand,
    losse klodders en twee laarsafdrukken die eruit lopen."""
    rng = np.random.default_rng(8)
    r = _radius_fn(rng, 0.33, 0.24, lobes=5, wobble=0.14, splat=0.8)

    def paint(x, z, t):
        if t > 0.88:
            return "M_Chaos_MudDark"
        if 0.3 < t < 0.55 and (2.0 < math.atan2(z, x) < 3.0 or -1.2 < math.atan2(z, x) < -0.5):
            return "M_Chaos_MudWet"
        return "M_Chaos_Mud"
    main = _blob(r, 0.016, "M_Chaos_Mud", 52, 6, paint, noise=0.35, seed=3, flat=3.0)
    lumps = [_blob(_radius_fn(rng, s, s * 0.8, 0, 0.15), s * 0.55, "M_Chaos_Mud", 12, 3, seed=k)
             .transform(t=(rng.uniform(-0.2, 0.18), 0.008, rng.uniform(-0.13, 0.13)))
             for k, s in enumerate(rng.uniform(0.03, 0.055, 6))]
    prints = []
    for k in range(2):                                   # laarsafdruk: zool en hak als twee platte vlekjes
        x, z = 0.46 + 0.24 * k, (0.06 if k % 2 else -0.05)
        sole = _blob(_radius_fn(rng, 0.05, 0.035, 0, 0.05), 0.005, "M_Chaos_Mud", 16, 2, seed=10 + k)
        heel = _blob(_radius_fn(rng, 0.032, 0.03, 0, 0.05), 0.005, "M_Chaos_Mud", 12, 2, seed=20 + k)
        prints += [sole.transform(t=(x + 0.04, 0, z)), heel.transform(t=(x - 0.05, 0, z))]
    return _nodes(mk.merge(main, *lumps, *prints, *_drops(rng, r, 5, "M_Chaos_Mud", 0.01)))


def goat_droppings():
    """Hoopje geitenkeutels: glimmende donkerbruine balletjes (geen plas)."""
    rng = np.random.default_rng(13)
    balls = []
    for k in range(11):
        a = rng.uniform(0, 2 * math.pi)
        d = rng.uniform(0.0, 0.09) + (0.0 if k < 6 else 0.05)
        r = rng.uniform(0.014, 0.019)
        h = r * 0.9 + (0.022 if k in (1, 3) else 0.0)
        balls.append(ball(r, "M_Chaos_Dropping", 7, 5).transform(t=(math.cos(a) * d, LIFT + h, math.sin(a) * d)))
    return _nodes(mk.merge(*balls))


def _footprint(mat, seed):
    """Eén schoenafdruk (linker voet, neus naar +Z): zool met profielribbels ingesneden en een losse hak."""
    rng = np.random.default_rng(seed)
    sole_r = _radius_fn(rng, 0.045, 0.07, 0, 0.06)

    def ribs(x, z, t):
        return mat + "Dark" if t < 0.8 and (int((z + 0.2) / 0.022) % 2 == 0) else mat
    sole = _blob(sole_r, 0.004, mat, 24, 4, ribs, flat=3.0).transform(t=(0.0, 0.0, 0.035))
    heel = _blob(_radius_fn(rng, 0.036, 0.03, 0, 0.05), 0.004, mat, 16, 3, flat=3.0).transform(t=(0.004, 0.0, -0.075))
    return _nodes(mk.merge(sole, heel))


def footprint_mud():
    """Modderige schoenafdruk: blijft achter als je door modder bent gelopen."""
    return _footprint("M_Chaos_Mud", 51)


def footprint_coffee():
    """Koffie-schoenafdruk: blijft achter als je door een koffieplas bent gelopen."""
    return _footprint("M_Chaos_Coffee", 53)


def soot():
    """Roetvlek (0,7 m) na een brandje: zwart in het midden, naar buiten grijs uitwaaierend in vlammige punten,
    met kooltjes en twee gloeiende sintels."""
    rng = np.random.default_rng(17)
    r = _radius_fn(rng, 0.33, 0.29, lobes=9, wobble=0.12, splat=1.4)

    def paint(x, z, t):
        return "M_Chaos_Soot" if t < 0.62 else "M_Chaos_SootLight"
    main = _blob(r, 0.005, "M_Chaos_Soot", 64, 5, paint, flat=2.0)
    coals = [rbox(-0.025, 0.025, 0.0, 0.03, -0.018, 0.018, 0.008, "M_Chaos_Soot").transform(
        R=mk.rot_y(rng.uniform(0, 3)) @ mk.rot_x(rng.uniform(-0.3, 0.3)),
        t=(rng.uniform(-0.13, 0.13), LIFT + 0.004, rng.uniform(-0.1, 0.1))) for _ in range(5)]
    embers = [ball(0.014, "M_Chaos_FlameRed", 6, 4).transform(t=(rng.uniform(-0.08, 0.08), LIFT + 0.012,
                                                                  rng.uniform(-0.08, 0.08))) for _ in range(2)]
    return _nodes(mk.merge(main, *coals, *embers))


def foam():
    """Bluskuim: een berg witte bellen (0,5 m) op een dunne natte rand, die na het blussen blijft liggen."""
    rng = np.random.default_rng(19)
    parts = [_puddle(41, 0.15, 0.12, "M_Chaos_Foam", 0.006, 0, lobes=0.2)]
    centres = []
    for k in range(28):
        a = rng.uniform(0, 2 * math.pi)
        d = rng.uniform(0.0, 0.16) ** 0.8
        r = rng.uniform(0.03, 0.06) * (1.25 - d * 2.2)
        y = LIFT + r * 0.5 + max(0.0, 0.1 - d * 0.6) * (0.6 if k > 18 else 0.0)
        c = np.array([math.cos(a) * d, y, math.sin(a) * d])
        if any(np.linalg.norm(c - q) < 0.02 for q in centres):
            continue
        centres.append(c)
        parts.append(ball(r, "M_Chaos_Foam", 9, 6, sy=0.85).transform(t=c))
    return _nodes(mk.merge(*parts))


def _tongue(h, w, d, bend, twist, mat, seg=7, rings=9, pinch=0.45, seed=0):
    """Eén vlamtong: platte druppel (breedte w, diepte d) met smalle voet en scherpe punt, die in een S-bocht
    (bend: (x, z) uitwijking halverwege en aan de punt) omhoog kronkelt en licht om zijn as draait."""
    prof = [(0.0, 0.0)]
    for i in range(1, rings):
        u = i / rings
        width = math.sin(math.pi * min(1.0, u / 0.85) ** 0.75) * (1.0 - u) ** 0.35
        width = max(width, 0.0) * (pinch + (1 - pinch) * min(1.0, u / 0.25))
        prof.append((width, h * u))
    prof.append((0.0, h))
    m = mk.lathe(prof, seg, a=w, b=d, mat=mat, phase=seed * 0.37)
    V = m.V.copy()
    u = np.clip(V[:, 1] / h, 0, 1)
    ang = twist * u
    c, s = np.cos(ang), np.sin(ang)
    x, z = V[:, 0] * c - V[:, 2] * s, V[:, 0] * s + V[:, 2] * c
    (mx, mz), (tx, tz) = bend
    shape_mid, shape_tip = np.sin(math.pi * u), u ** 2.2
    V[:, 0] = x + mx * shape_mid + tx * shape_tip
    V[:, 2] = z + mz * shape_mid + tz * shape_tip
    m.V = V
    return m


def flame():
    """Facetvlam (0,6 m) zoals in de conceptbladen: een krans van rood-oranje tongen (Flame_A..E) die kronkelend
    omhoog likken rond een oranje middentong (Flame_Mid) en een gele kern die er aan alle kanten onderuit gloeit
    (Flame_Core), plus losse vonkjes (Flame_Sparks). Elke tong heeft zijn draaipunt aan de voet, zodat Unity ze
    los kan laten flakkeren."""
    nodes = []
    ring = (("Flame_A", 0.0, 0.52, "M_Chaos_FlameRed"), ("Flame_B", 1.3, 0.40, "M_Chaos_FlameOuter"),
            ("Flame_C", 2.5, 0.46, "M_Chaos_FlameRed"), ("Flame_D", 3.8, 0.36, "M_Chaos_FlameOuter"),
            ("Flame_E", 5.0, 0.42, "M_Chaos_FlameRed"))
    rng = np.random.default_rng(7)
    for k, (name, a, h, mat) in enumerate(ring):
        pos = (math.cos(a) * 0.085, 0.0, math.sin(a) * 0.085)
        out = (math.cos(a) * 0.035, math.sin(a) * 0.035)
        bend = ((out[0] + rng.uniform(-0.03, 0.03), out[1] + rng.uniform(-0.03, 0.03)),
                (-out[0] * 1.6, -out[1] * 1.6))
        nodes.append((name, _tongue(h, 0.085, 0.06, bend, rng.uniform(-1.2, 1.2), mat, seed=k), None, pos, None, True))
    nodes.append(("Flame_Mid", _tongue(0.62, 0.1, 0.08, ((0.02, -0.02), (-0.03, 0.02)), 0.9, "M_Chaos_FlameOuter",
                                       seed=9), None, (0.0, 0.0, 0.0), None, True))
    nodes.append(("Flame_Core", _tongue(0.34, 0.155, 0.145, ((0.0, 0.01), (0.01, 0.0)), -0.6, "M_Chaos_Flame",
                                        pinch=0.95, seed=3), None, (0.0, 0.0, 0.0), None, True))
    sparks = [mk.lathe([(0.0, 0.0), (0.012, 0.015), (0.0, 0.035)], 4, mat="M_Chaos_Flame")
              .transform(R=mk.rot_z(rng.uniform(-0.4, 0.4)), t=(rng.uniform(-0.16, 0.16), rng.uniform(0.45, 0.75),
                                                                 rng.uniform(-0.16, 0.16))) for _ in range(5)]
    nodes.append(("Flame_Sparks", mk.merge(*sparks), None, (0.0, 0.0, 0.0), None, True))
    return nodes

def smoke_puff():
    """Rookwolk (0,55 m): een uitdijende wolk van grijze facetbollen, onderin donker en dicht, bovenin lichter en
    breder (broodrooster, brand). Unity laat hem opstijgen en vervagen."""
    rng = np.random.default_rng(29)
    balls, centres = [], []
    for level in range(5):
        u = level / 4
        y = 0.07 + 0.42 * u
        for k in range(2 + level):
            a = 2 * math.pi * k / (2 + level) + rng.uniform(-0.4, 0.4) + level
            off = (0.02 + 0.11 * u) * rng.uniform(0.6, 1.0)
            r = (0.055 + 0.065 * u) * rng.uniform(0.85, 1.15)
            mat = "M_Chaos_SmokeDark" if u < 0.3 or (k + level) % 4 == 0 else "M_Chaos_Smoke"
            c = np.array([math.cos(a) * off, y + rng.uniform(-0.02, 0.03), math.sin(a) * off])
            if any(np.linalg.norm(c - q) < 0.03 for q in centres):
                continue
            centres.append(c)
            balls.append(ball(r, mat, 9, 6, sy=0.82).transform(t=c))
    return _nodes(mk.merge(*balls))



# shortcut: maten zijn hier in één tabel; dichtheid/straal zoals de stationsprops
ASSETS = {
    "Prop_Extinguisher": (extinguisher, 2400, 0.04),
    "Prop_Welder": (welder, 2400, 0.04),
    "Prop_Mop": (mop, 2400, 0.04),
    "Prop_MopBucket": (mop_bucket, 1600, 0.06),
    "Prop_CatchNet": (catch_net, 2400, 0.04),
    "Prop_CoffeePot": (coffee_pot, 3000, 0.03),
    "Prop_CoffeeCup": (coffee_cup, 3000, 0.02),
    "Prop_Tray": (tray, 3000, 0.03),
    "Prop_Sandwich": (sandwich, 3000, 0.02),
    "Prop_Toaster": (toaster, 3000, 0.03),
    "Prop_CoffeeCart": (coffee_cart, 1600, 0.06),
    "Prop_CoffeeCartService": (lambda: coffee_cart(False), 1600, 0.06),
    "Luggage_Piano": (piano, 900, 0.10),
    "Luggage_Plant": (big_plant, 900, 0.10),
    "Luggage_Sofa": (sofa, 900, 0.10),
    "Luggage_Flamingo": (flamingo, 1200, 0.08),
    "Luggage_Clock": (grandfather_clock, 900, 0.10),
    "Luggage_BassCase": (bass_case, 900, 0.10),
    "Luggage_Surfboard": (surfboard, 900, 0.08),
    "Luggage_Birdcage": (birdcage, 1600, 0.05),
    "Luggage_Carpet": (rolled_carpet, 900, 0.08),
    "Luggage_Armchair": (armchair, 900, 0.10),
    "Mess_CoffeePuddle": (coffee_puddle, 1600, 0.05),
    "Mess_Mud": (mud, 1600, 0.05),
    "Mess_GoatDroppings": (goat_droppings, 3000, 0.02),
    "Mess_Soot": (soot, 1600, 0.05),
    "Mess_FootprintMud": (footprint_mud, 3000, 0.02),
    "Mess_FootprintCoffee": (footprint_coffee, 3000, 0.02),
    "Mess_Foam": (foam, 1600, 0.05),
    "Fx_Flame": (flame, 1600, 0.05),
    "Fx_Smoke": (smoke_puff, 1600, 0.05),
}
