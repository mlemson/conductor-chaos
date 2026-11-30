"""Restauratiewagon (Onboard Chaos OC-13, issue #276) — naar het conceptblad 'de ontspoorde restauratiewagon'.

Zelfde bak en maatvoering als het dieselrijtuig met deuren (train_kit.py, DieselSet), zodat hij achter elke loc past:
bordeaux met crème raamband en gouden bies, een dubbele zijdeur in het midden (`SideDoorLeaf_L/R[_Far]`) waar ook de
koffiekar (0,52 m breed) door kan, en een gouden koffiekop-embleem naast de deur.

Binnen (gangpad 1,0 m breed, dus de koffiekar kan erdoor):
  * links van de deur twee tafelvakken (aan elke kant een tafel met wit tafelkleed, vaasje met gele bloemen en twee
    banken die naar elkaar kijken), gordijnen bij de ramen en messing wandlampjes;
  * rechts van de deur aan de perronkant nog een tafelvak, aan de overkant de bar: houten toonbank met messing
    koffieketel, broodrooster met sneetjes, kopjes op een rij en een taartstolp. Knopen `Bar_Top` (bovenkant van de
    toonbank, voor spullen die je erop zet), `Bar_Urn_Tap` (kraantje van de ketel: de koffiekan vult hier bij) en
    `Bar_Toaster` (bovenkant van het broodrooster: daar slaat tijdens de rit soms de vlam in, ChaosFire).
  * vaste lege ankers `Table_1..5` (midden van elk tafelblad) voor kopjes/broodjes uit de gameplay.

Onderhoudspunten zoals het rijtuig: `RepairPoint_Vent` (dakventilator), `RepairPoint_AxleBox`, `RepairPoint_BrakeHose`.
Rijrichting +X, perronkant op z = 0, vloer op y = 0.10.

Uitvoer: Assets/Art/Models/Train/DiningCar/DiningCar_Blockout.fbx en ArtSource/Exports/DiningCar_Blockout.glb
Gebruik: python ArtSource/Train/DiningCar/build_dining_car.py
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
import train_kit as tk  # noqa: E402
from train_kit import mk, box, ZC, W, FLOOR, WALL, ROOF_TOP, Y0  # noqa: E402

COLORS = {
    "Body": ("train_red", 2, 0.25, 0.0, {"paint": 1.5}),
    "BodyLow": ("train_red", 1, 0.25, -0.18, {"paint": 1.3}),
    "Panel": ("train_red", 3, 0.25, 0.06, {"paint": 1.5}),
    "Cream": ("parchment", 3, 0.20, 0.0, {"paint": 1.2}),
    "Roof": ("plinth_stone", 1, 0.20, -0.06, {"paint": 1.6}),
    "Gold": ("gold_trim", 2, 0.40, 0.0),
    "Seat": ("cap_maroon", 2, 0.15, 0.10, {"paint": 1.2}),
    "Head": ("parchment", 3, 0.15, 0.0),
    "Wood": ("interior_wood", 2, 0.20, 0.0, {"paint": 1.2}),
    "WoodDark": ("interior_wood", 1, 0.20, -0.25, {"paint": 1.0}),
    "Cloth": ("cloud_snow", 3, 0.10, 0.15, {"paint": 0.8}),
    "Curtain": ("cap_maroon", 2, 0.10, 0.05, {"paint": 1.3}),
    "Brass": ("gs_brass", 2, 0.45, 0.05, {"paint": 0.8}),
    "Cup": ("parchment", 3, 0.30, 0.30, {"paint": 0.6}),
    "Toast": ("track_wood", 2, 0.10, -0.05, {}),
    "Flower": ("accent_yellow", 2, 0.20, 0.10, {}),
    "Leaf": ("grass", 2, 0.15, 0.0, {}),
    "Cake": ("mustache_cream", 2, 0.15, 0.0, {}),
}

DOOR = (-0.55, 0.55)
Z_NEAR_IN = ZC + W / 2 - WALL          # binnenkant perronwand (-0.10)
Z_FAR_IN = ZC - W / 2 + WALL           # binnenkant overkant (-2.50)
AISLE = 0.50                           # half gangpad rond ZC
TABLE_Y = 0.76


def table(c, x, near):
    """Tafel aan de wand: houten poot en blad, wit kleed met overhangende rand, vaasje met drie gele bloemen."""
    z0, z1 = (ZC + AISLE + 0.06, Z_NEAR_IN - 0.02) if near else (Z_FAR_IN + 0.02, ZC - AISLE - 0.06)
    zc = (z0 + z1) / 2
    hx = 0.30
    parts = [box(x - 0.05, x + 0.05, Y0 + FLOOR, TABLE_Y - 0.04, zc - 0.05, zc + 0.05, 0.015, c.m("WoodDark")),
             box(x - 0.2, x + 0.2, Y0 + FLOOR, Y0 + FLOOR + 0.04, zc - 0.16, zc + 0.16, 0.012, c.m("WoodDark")),
             box(x - hx, x + hx, TABLE_Y - 0.04, TABLE_Y - 0.005, z0, z1, 0.01, c.m("Wood")),
             box(x - hx - 0.025, x + hx + 0.025, TABLE_Y - 0.11, TABLE_Y + 0.008, z0 - 0.02 if not near else z0 - 0.025,
                 z1 + 0.02 if near else z1 + 0.025, 0.012, c.m("Cloth"))]
    vz = zc + (0.16 if near else -0.16)
    vase = mk.lathe([(0.0, 0.0), (0.03, 0.0), (0.04, 0.05), (0.022, 0.1), (0.026, 0.12), (0.0, 0.12)], 10,
                    mat=c.m("Cream")).transform(t=(x, TABLE_Y + 0.008, vz))
    parts.append(vase)
    for k, (dx, dz, h) in enumerate(((0.0, 0.0, 0.24), (0.04, 0.02, 0.2), (-0.035, -0.02, 0.21))):
        parts.append(tk.tube((x + dx * .3, TABLE_Y + 0.1, vz), (x + dx, TABLE_Y + h, vz + dz), 0.006, c.m("Leaf"), seg=5))
        parts.append(mk.ellipsoid(0.03, 0.02, 0.03, 8, 5, mat=c.m("Flower")).transform(t=(x + dx, TABLE_Y + h, vz + dz)))
    return mk.merge(*parts), (x, TABLE_Y + 0.008, zc - (0.08 if near else -0.08))


def booth(c, x_wall, sgn, near):
    """Tafelvak: bank tegen de kopse wand/scheiding, tafel, bank die ernaar kijkt. sgn = richting van de wand af."""
    side = (1,) if near else (-1,)
    benches = c.benches([(x_wall, sgn), (x_wall + sgn * 1.42, -sgn)], "Seat", "Head", sides=side)
    t, anchor = table(c, x_wall + sgn * 0.71, near)
    return mk.merge(*benches, t), anchor


def bar(c, x0, x1):
    """Toonbank aan de overkant met messing koffieketel, broodrooster, kopjes en taartstolp."""
    z0, z1 = Z_FAR_IN + 0.01, ZC - AISLE - 0.02
    h = 0.95
    parts = [box(x0, x1, Y0 + FLOOR, h - 0.05, z0, z1 - 0.04, 0.02, c.m("WoodDark")),
             box(x0 - 0.03, x1 + 0.03, h - 0.05, h, z0, z1, 0.012, c.m("Wood")),
             box(x0 + 0.04, x1 - 0.04, Y0 + FLOOR + 0.06, Y0 + FLOOR + 0.1, z1 - 0.045, z1 - 0.03, 0.006, c.m("Brass"))]
    n = 3
    pw = (x1 - x0 - 0.12) / n
    for k in range(n):                                     # panelen aan de gangpadkant
        a = x0 + 0.06 + k * pw
        parts.append(box(a + 0.05, a + pw - 0.05, 0.25, h - 0.18, z1 - 0.045, z1 - 0.032, 0.008, c.m("Wood")))
    # ketel
    ux, uz = x1 - 0.32, (z0 + z1) / 2 - 0.04
    urn = mk.lathe([(0.0, 0.0), (0.12, 0.0), (0.13, 0.03), (0.13, 0.3), (0.11, 0.35), (0.06, 0.38), (0.0, 0.385)], 14,
                   mat=c.m("Brass")).transform(t=(ux, h, uz))
    knob = mk.ellipsoid(0.03, 0.03, 0.03, 8, 5, mat=c.m("WoodDark")).transform(t=(ux, h + 0.41, uz))
    tap = mk.merge(tk.tube((ux, h + 0.08, uz + 0.12), (ux, h + 0.08, uz + 0.2), 0.012, c.m("Brass")),
                   tk.tube((ux, h + 0.08, uz + 0.2), (ux, h + 0.04, uz + 0.2), 0.01, c.m("Brass")))
    tap_point = (ux, h + 0.03, uz + 0.2)
    # broodrooster met sneetjes
    tx = x1 - 0.75
    toaster = mk.merge(box(tx - 0.13, tx + 0.13, h, h + 0.17, uz - 0.08, uz + 0.08, 0.04, c.m("Metal")),
                       box(tx - 0.1, tx + 0.1, h + 0.165, h + 0.175, uz - 0.05, uz - 0.02, 0.004, c.m("Trim")),
                       box(tx - 0.1, tx + 0.1, h + 0.165, h + 0.175, uz + 0.02, uz + 0.05, 0.004, c.m("Trim")),
                       box(tx - 0.08, tx + 0.08, h + 0.12, h + 0.24, uz - 0.045, uz - 0.025, 0.01, c.m("Toast")),
                       box(tx - 0.08, tx + 0.08, h + 0.12, h + 0.23, uz + 0.025, uz + 0.045, 0.01, c.m("Toast")),
                       box(tx + 0.13, tx + 0.155, h + 0.07, h + 0.1, uz - 0.015, uz + 0.015, 0.005, c.m("Hot")))
    cups = []
    for k in range(4):                                     # kopjes op een rij
        cx = x0 + 0.18 + k * 0.14
        cups.append(mk.lathe([(0.0, 0.0), (0.03, 0.0), (0.042, 0.06), (0.036, 0.06), (0.0, 0.02)], 10,
                             mat=c.m("Cup")).transform(t=(cx, h, uz + 0.06)))
        cups.append(mk.torus(0.018, 0.005, 8, 4, mat=c.m("Cup")).transform(R=mk.rot_x(math.pi / 2),
                                                                         t=(cx + 0.045, h + 0.035, uz + 0.06)))
    # taartstolp
    sx = x0 + 0.3
    stand = mk.merge(mk.lathe([(0.0, 0.0), (0.06, 0.0), (0.02, 0.02), (0.02, 0.08), (0.13, 0.08), (0.13, 0.095),
                               (0.0, 0.095)], 12, mat=c.m("Cup")).transform(t=(sx, h, uz - 0.12)),
                     mk.lathe([(0.0, 0.0), (0.09, 0.0), (0.09, 0.07), (0.0, 0.07)], 10, mat=c.m("Cake"))
                     .transform(t=(sx, h + 0.095, uz - 0.12)),
                     mk.lathe([(0.0, 0.0), (0.12, 0.0), (0.12, 0.012), (0.1, 0.1), (0.05, 0.15), (0.0, 0.16)], 12,
                              mat=c.m("GlassShine")).transform(t=(sx, h + 0.098, uz - 0.12)))
    return mk.merge(*parts, urn, knob, tap, toaster, *cups, stand), tap_point, (x0 + x1) / 2, h, (tx, h + 0.17, uz)


def curtains(c, wins, near):
    """Gordijnen aan beide kanten van elk raam (2 cm voor de binnenwand) met een messing roede erboven."""
    z = Z_NEAR_IN - 0.02 if near else Z_FAR_IN + 0.02
    dz = -0.025 if near else 0.025
    out = []
    for (a, b) in wins:
        for x in (a - 0.02, b - 0.12):
            out.append(box(x, x + 0.14, 0.92, 1.86, min(z, z + dz), max(z, z + dz), 0.012, c.m("Curtain")))
        out.append(tk.tube((a - 0.08, 1.88, z + dz / 2), (b + 0.08, 1.88, z + dz / 2), 0.012, c.m("Brass")))
    return out


def sconces(c, xs, near):
    z = Z_NEAR_IN - 0.01 if near else Z_FAR_IN + 0.01
    s = -1 if near else 1
    out = []
    for x in xs:
        out.append(box(x - 0.04, x + 0.04, 1.62, 1.72, min(z, z + s * 0.03), max(z, z + s * 0.03), 0.01, c.m("Brass")))
        out.append(mk.lathe([(0.0, 0.0), (0.05, 0.0), (0.07, 0.08), (0.0, 0.1)], 10, mat=c.m("Lamp"))
                   .transform(t=(x, 1.74, z + s * 0.08)))
    return out


def emblem(c):
    """Gouden schijf met crème koffiekopje, aan beide kanten naast de deur."""
    parts = []
    for z, sgn in ((0.03, 1), (-W - 0.03, -1)):
        disc = mk.cylinder(0.2, 0.05, 16, 0.012, mat=c.m("Gold"), axis="z").transform(t=(1.05, 1.32, z))
        cup = mk.prism([(-0.08, 0.06), (0.08, 0.06), (0.06, -0.07), (-0.06, -0.07)], 0.0, 0.03, 0.006, mat=c.m("Cream"))
        handle = mk.torus(0.04, 0.012, 10, 4, mat=c.m("Cream")).transform(t=(0.09, 0.0, 0.015))
        steam = [tk.tube((x, 0.08, 0.015), (x + 0.015, 0.13, 0.015), 0.01, c.m("Cream"), seg=5) for x in (-0.03, 0.02)]
        icon = mk.merge(cup, handle, *steam)
        if sgn < 0:
            icon = icon.transform(s=(-1, 1, -1))
        parts += [disc, icon.transform(t=(1.05, 1.31, z + sgn * 0.025))]
    return mk.merge(*parts)


def build_dining_car():
    c = tk.Car("DiningCar_Blockout", "DiningCar", "DiningCar", 7.2)
    c.materials(COLORS)
    L = c.L
    wins = [(-3.18, -2.32), (-2.08, -1.22), (1.22, 2.08), (2.32, 3.18)]
    near = [(-2.74, -2.32)] + wins[1:]                     # smal raam naast de dakladder
    cut = [(DOOR[0] - 0.30, DOOR[1] + 0.30)]
    c.body(near, wins, (1.00, 1.68), doors_near=[DOOR], doors_far=[DOOR])
    c.window_band("WindowBand", 0.90, 1.78, "Cream", doors_near=cut, doors_far=cut)
    c.windows()
    specs = []
    for (y0, y1, mat, depth) in ((0.800, 0.850, "Gold", 0.036), (1.91, 1.99, "BodyLow", 0.030)):
        specs += [(a_, b_, y0, y1, mat, depth) for (a_, b_) in tk.segs(-L / 2 + 0.12, L / 2 - 0.12, cut)]
    c.bands("Livery", specs + [(a - 0.06, b + 0.06, 0.24, 0.70, "Panel", 0.028) for (a, b) in wins])
    for far in (False, True):
        c.side_door(DOOR[0], DOOR[1], far=far, leaf="Body", frame_mat="Cream", panel="Panel")
    c.add("Emblem", emblem(c))

    vent_house = c.fan("Vent", 1.60, ZC, r=0.34)
    c.add("Roof", mk.merge(c.roof(), vent_house))
    c.add("RoofLadder", c.side_ladder(-3.04))

    # interieur: tafelvakken links van de deur (beide kanten), rechts een tafelvak (perronkant) en de bar (overkant)
    pieces, anchors = [c.floor()], []
    for near_side in (True, False):
        m, a = booth(c, -3.31, 1, near_side)
        pieces.append(m)
        anchors.append(a)
    m, a = booth(c, 3.31, -1, True)
    pieces.append(m)
    anchors.append(a)
    bar_mesh, tap_point, bar_x, bar_h, toaster_top = bar(c, 1.05, 3.35)
    pieces.append(bar_mesh)
    pieces += curtains(c, near[1:], True) + curtains(c, wins, False)
    pieces += sconces(c, (-2.2, -1.1, 1.65, 2.75), True) + sconces(c, (-2.2, -1.1), False)
    c.add("Interior", mk.merge(*pieces))
    for k, a in enumerate(anchors):
        c.add(f"Table_{k + 1}", None, a)
    c.add("Bar_Top", None, (bar_x, bar_h, (Z_FAR_IN + ZC - AISLE) / 2))
    c.add("Bar_Urn_Tap", None, tap_point)
    c.add("Bar_Toaster", None, toaster_top)

    c.underframe((-2.30, 2.30))
    c.axle_box("AxleBox", -2.30)
    c.add("Ends", mk.merge(*c.end(1), *c.end(-1), c.hose("BrakeHose", 1)))
    c.couplers(-L / 2 - 0.12, L / 2 + 0.12)
    c.finish()
    return c


def main():
    build_dining_car().export("DiningCar", "DiningCar")


if __name__ == "__main__":
    main()
