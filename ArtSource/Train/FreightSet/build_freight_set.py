"""Moderne goederenwagens bij de treinsets uit train_kit.py — op verzoek van @mlemson.

TankWagon_Blockout — ketelwagon (olie/water): donkergroene ketel met bolle koppen en spanbanden op zadels, vlakke
  kopbordessen met een kopbalk waar de koppeling uit komt, en aan elke kant een gele ladder die buiten de ketelkop om
  naar de loopbrug bovenop loopt. Je loopt er dus óverheen naar de volgende wagon.
  Vulgat: een echt gat bovenin de ketel met een hals (koker de ketel in), klep `TankHatch` (scharniert om lokale X,
  dicht in het model) en vloeistofspiegel `TankLiquid` (schuift langs lokale Y: 0 = vol, -1,2 = leeg). Onderhoudspunten: `RepairPoint_Valve` (lekkende afsluiter met geel
  handwiel, perronkant), `RepairPoint_AxleBox`, `RepairPoint_BrakeHose`.

CargoWagon_Blockout — moderne gesloten goederenwagon: blauwe bak met ribben en gele bies, gewelfd lichtgrijs dak,
  lege doorloopbare laadruimte, gele ladder op de perronkant naar het dak. Aan beide kanten een grote schuifdeur
  (`SlideDoor_Near`/`SlideDoor_Far`, dicht in het model) die langs lokale X opent; TrainVehicleDoors bedient hem.
  Onderhoudspunten: `RepairPoint_DoorLatch` (grendelkast), `RepairPoint_AxleBox`, `RepairPoint_BrakeHose`.

ContainerWagon_Blockout — platte wagon met een open container (issue #234): rode bak met ribben, een gele rand bovenop,
  hoekstukken met gele hijsogen en gele twistlocks op de vloer. De container is een eigen knoop `Container` (pivot
  midden-onder, op de twistlocks) die een kraan er los af kan tillen; `Point_Lift_1..4` = de hijsogen,
  `Point_Lift` = midden boven de bak (enkele haak), `Zone_Cargo` = midden van de binnenruimte (5,94 x 1,25 x 2,28 m,
  vloer 0,10 boven de onderkant). Binnen en buiten een laddertje om in en uit de bak te klimmen.
  Onderhoudspunten: `RepairPoint_AxleBox`, `RepairPoint_BrakeHose`.

Zelfde maatvoering en koppelingen als de andere wagons (zie train_kit.py). Geen bedrijfslogo's.

Uitvoer: Assets/Art/Models/Train/{TankWagon,CargoWagon,ContainerWagon}/*.fbx en ArtSource/Exports/*.glb
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
import train_kit as tk  # noqa: E402
from train_kit import mk, box, ZC, W, SILL_Y, ROOF_TOP  # noqa: E402

COLORS = {
    "Body": ("locker_blue", 2, 0.25, 0.0, {"paint": 1.4}),
    "BodyLow": ("locker_blue", 0, 0.25, -0.05, {"paint": 1.2}),
    "Panel": ("locker_blue", 3, 0.25, 0.05, {"paint": 1.4}),
    "Roof": ("metal", 3, 0.25, 0.0, {"paint": 1.5}),
    "Tank": ("pine", 1, 0.35, 0.0, {"paint": 1.6}),
    "TankLow": ("pine", 0, 0.30, -0.05, {"paint": 1.3}),
    "Yellow": ("accent_yellow", 2, 0.25, 0.0, {"paint": 1.2}),
    "Crate": ("crate", 2, 0.15, 0.0),
    "Deck": ("metal", 1, 0.25, 0.0, {"paint": 1.2}),
    "Liquid": ("water", 1, 0.70, 0.0, {"cells": 0.0, "grime": 0.0}),
    "Container": ("train_red", 2, 0.25, 0.0, {"paint": 1.4}),
    "ContainerLow": ("train_red", 0, 0.25, -0.05, {"paint": 1.2}),
    "ContainerIn": ("train_red", 1, 0.15, -0.25, {"paint": 0.8}),
}
R, CY = 1.14, 1.44            # ketelstraal en hartlijn
TOP = CY + R                  # bovenkant ketel
HOLE = 0.29                   # halve maat van het vulgat bovenin de ketel


def build_tank():
    c = tk.Car("TankWagon_Blockout", "TankWagon", "Freight", 7.2)
    c.materials(COLORS)
    L = c.L
    it, tr = c.m("Interact"), c.m("Trim")
    xc, ec = 2.40, 0.62
    st = []
    for sg in (-1, 1):
        ring = []
        for k in range(6, -1, -1) if sg < 0 else range(0, 7):
            t = k * math.pi / 2 / 6
            r = max(0.05, R * math.cos(t))
            ring.append(dict(x=sg * (xc + ec * math.sin(t)), a=r, yb=CY - r, yt=CY + r, n=2.0))
        st += ring
    mid = dict(a=R, yb=CY - R, yt=CY + R, n=2.0)
    st = st[:7] + [dict(mid, x=-HOLE), dict(mid, x=HOLE)] + st[7:]

    def tank_mat(i, j, p):
        return None if abs(p[0]) < HOLE and p[1] > CY + R * 0.95 else c.m("Tank")      # vulgat: geen vlak
    tank = tk.loft(st, N=24, mat_fn=tank_mat, cap0=True, cap1=True)
    hoops = []
    for x in (-1.9, -0.65, 0.65, 1.9):
        h = mk.cylinder(R + 0.03, 0.09, 24, 0.01, mat=c.m("TankLow"), axis="x")
        h.sharp = True
        hoops.append(h.transform(t=(x, CY, ZC)))
    saddles = [box(x - 0.24, x + 0.24, 0.08, CY - 0.55, ZC - 0.92, ZC + 0.92, 0.06, tr, div=2) for x in (-1.9, 1.9)]
    c.add("Body", mk.merge(tank, *hoops, *saddles))

    # loopbrug bovenop (twee delen), daartussen de vulhals: een echte koker die door het gat de ketel in loopt
    walk = [box(xa, xb, TOP - 0.06, TOP + 0.05, ZC - 0.40, ZC + 0.40, 0.02, c.m("Deck")) for (xa, xb) in ((-2.45, -0.52), (0.52, 2.45))]
    neck = mk.lathe([(0.25, -1.30), (0.275, -1.30), (0.275, 0.16), (0.25, 0.16)], 16, mat=tr, closed=True)
    collar = mk.lathe([(0.275, -0.16), (0.45, -0.16), (0.45, 0.06), (0.37, 0.14), (0.275, 0.14)], 16, mat=c.m("TankLow"), closed=True)
    bottom = mk.cylinder(0.262, 0.03, 16, 0.0, mat=c.m("Wheel"), axis="y").transform(t=(0, -1.30, 0))
    bottom.sharp = True
    c.add("Roof", mk.merge(*walk, mk.merge(neck, collar, bottom).transform(t=(0.0, TOP, ZC))))
    # klep: scharniert om lokale X aan de overkant; dicht = rotatie 0, open = ongeveer -105 graden
    lid = mk.merge(mk.cylinder(0.32, 0.05, 16, 0.012, mat=tr, axis="y").transform(t=(0, 0.025, 0.31)),
                   tk.tube((-0.12, 0.085, 0.50), (0.12, 0.085, 0.50), 0.022, it),
                   box(-0.14, -0.10, 0.04, 0.085, 0.48, 0.52, 0.006, it), box(0.10, 0.14, 0.04, 0.085, 0.48, 0.52, 0.006, it),
                   box(-0.10, 0.10, -0.03, 0.03, -0.05, 0.03, 0.012, c.m("Metal")))
    c.add("TankHatch", lid, (0.0, TOP + 0.17, ZC - 0.31))
    # vloeistofspiegel in de koker: schuif langs lokale Y voor het vulniveau (0 = vol tot de hals, -1,2 = leeg)
    liquid = mk.cylinder(0.248, 0.02, 16, 0.0, mat=c.m("Liquid"), axis="y")
    liquid.sharp = True
    c.add("TankLiquid", liquid, (0.0, TOP - 0.55, ZC))
    deck = [box(-L / 2, L / 2, 0.0, 0.12, ZC - 1.25, ZC + 1.25, 0.04, c.m("Deck"))]
    for sg in (-1, 1):
        xa, xb = sorted((sg * (L / 2 - 0.09), sg * L / 2))
        for (za, zb) in ((ZC - 1.22, ZC - 0.50), (ZC + 0.50, ZC + 1.22)):      # doorgang in het midden blijft vrij
            deck.append(box(xa, xb, 0.10, 0.62, za, zb, 0.03, tr))
        xa, xb = sorted((sg * (L / 2 - 0.12), sg * (L / 2 + 0.16)))
        deck.append(box(xa, xb, -0.06, 0.34, ZC - 0.30, ZC + 0.30, 0.05, tr, div=2))       # kopbalk: hier komt de koppeling uit
    c.add("Deck", mk.merge(*deck))

    # ladders: recht omhoog vanaf het bordes en schuin over de ketelkop naar de loopbrug
    lad = []
    for sg in (-1, 1):
        xl = sg * 3.26
        curve = []                                      # 12 cm buiten de bolle ketelkop langs, tot op de loopbrug
        for deg in (78, 62, 46, 30, 15, 0):
            t = math.radians(deg)
            curve.append((sg * (xc + (ec + 0.14) * math.sin(t)), CY + (R + 0.12) * math.cos(t)))
        for k, dz in enumerate((-0.22, 0.22)):
            pts = [(xl, 0.12, ZC + dz), (xl, 1.50, ZC + dz)] + [(x, y, ZC + dz) for (x, y) in curve]
            pts.append((sg * (xc - 0.10), TOP + 0.02, ZC + dz))
            lad += tk.pipe_run(pts, 0.03 - 0.0004 * k, it)
        for y in (0.40, 0.67, 0.94, 1.21, 1.48):
            lad.append(tk.tube((xl, y, ZC - 0.22), (xl, y, ZC + 0.22), 0.024, it))
        for (x, y) in curve[:-1]:
            lad.append(tk.tube((x, y, ZC - 0.22), (x, y, ZC + 0.22), 0.024, it))
    c.add("RoofLadder", mk.merge(*lad))

    # afsluiter: vaste leiding onder de ketel; heel = geel handwiel, kapot = wiel scheef + straal
    pipe = mk.merge(tk.tube((0.0, CY - R + 0.05, 0.75), (0.0, -0.04, 0.75), 0.075, tr), tk.tube((0.0, 0.0, 0.70), (0.0, 0.0, 1.22), 0.055, tr),
                    box(-0.11, 0.11, -0.11, 0.11, 1.16, 1.36, 0.03, c.m("Metal"), div=2))
    wheel = mk.merge(mk.lathe([(0.15, -0.025), (0.20, -0.025), (0.20, 0.025), (0.15, 0.025)], 10, mat=it, closed=True),
                     box(-0.17, 0.17, -0.015, 0.015, -0.025, 0.025, 0.008, it),
                     mk.cylinder(0.035, 0.09, 8, 0.008, mat=c.m("Metal"), axis="y").transform(t=(0, -0.05, 0)))
    good = wheel.transform(R=mk.rot_x(math.pi / 2), t=(0.0, 0.0, 0.10))
    bad = mk.merge(wheel.transform(R=mk.rot_x(math.pi / 2) @ mk.rot_z(0.5), t=(0.05, -0.10, 0.12)),
                   *c.puffs([(0.0, -0.26, 0.20, 0.10), (0.02, -0.46, 0.30, 0.14), (-0.03, -0.68, 0.42, 0.19)], "Steam"))
    c.add("ValvePipe", pipe.transform(t=(0.6, 0.28, ZC)))
    c.repair("Valve", (0.6, 0.28, ZC + 1.36), good, bad, (0.0, 0.11, -0.10), (0, 1, 0))

    c.underframe((-2.30, 2.30), belly="TankLow")
    c.axle_box("AxleBox", -2.30)
    c.add("Ends", c.hose("BrakeHose", 1, dz=0.86))
    c.couplers(-L / 2 - 0.12, L / 2 + 0.12)
    c.finish()
    return c


CARGO_DOOR = (-0.95, 0.95)      # laadopening
CARGO_DOOR_TOP = 1.86


def cargo_door(c):
    """Schuifdeur van de goederenwagon: stalen blad met randen en een schoor, grepen binnen en buiten, looprollen."""
    w, h = (CARGO_DOOR[1] - CARGO_DOOR[0]) / 2 + 0.08, CARGO_DOOR_TOP - SILL_Y + 0.10
    it, tr, low = c.m("Interact"), c.m("Trim"), c.m("BodyLow")
    parts = [box(-w, w, 0.0, h, -0.03, 0.03, 0.02, c.m("Panel"))]
    parts.append(tk.frame(-w + 0.10, w - 0.10, 0.10, h - 0.10, 0.09, 0.02, 0.052, 0.012, low))
    for x in (-w / 3, w / 3):
        parts.append(box(x - 0.035, x + 0.035, 0.11, h - 0.11, 0.02, 0.046, 0.010, low))
    parts.append(box(-w + 0.11, w - 0.11, 0.80, 0.88, 0.02, 0.060, 0.010, c.m("Yellow")))
    gx = w - 0.22
    for z in (0.115, -0.085):                       # greep buiten en binnen
        parts.append(tk.tube((gx, 0.62, z), (gx, 1.22, z), 0.028, it))
        for y in (0.66, 1.18):
            parts.append(box(gx - 0.022, gx + 0.022, y - 0.022, y + 0.022, min(z, 0), max(z, 0), 0.008, it))
    for x in (-w + 0.28, w - 0.28):
        roll = mk.cylinder(0.065, 0.05, 10, 0.01, mat=tr, axis="z")
        roll.sharp = True
        parts.append(roll.transform(t=(x, h + 0.045, 0.0)))
    return mk.merge(*parts)


def build_cargo():
    c = tk.Car("CargoWagon_Blockout", "CargoWagon", "Freight", 7.2)
    c.materials(COLORS)
    L = c.L
    d0, d1 = CARGO_DOOR
    c.body([], [], (1.0, 1.7), [CARGO_DOOR], [CARGO_DOOR], door_top=CARGO_DOOR_TOP)
    ribs = [x for x in [-3.0 + 0.6 * k for k in range(11)] if not d0 - 0.15 < x < 2.2]
    specs = [(x - 0.035, x + 0.035, 0.26, 1.88, "BodyLow", 0.040) for x in ribs]
    specs += [(-L / 2 + 0.12, L / 2 - 0.12, 1.96, 2.04, "BodyLow", 0.055), (-L / 2 + 0.12, d0 - 0.12, 0.17, 0.25, "Yellow", 0.055),
              (2.18, L / 2 - 0.12, 0.17, 0.25, "Yellow", 0.055)]
    c.bands("Livery", specs)
    c.add("LatchBox", c.side_panel("DoorLatch", 1.56, 0.62, w=0.72, h=0.44, mat="Yellow"))
    c.add("Roof", c.roof())
    c.add("RoofLadder", c.side_ladder(-3.30))

    # deurkader, drempel en looprail (lang genoeg om de deur helemaal open te schuiven)
    rail0, rail1 = d0 - 2.03, d1 + 0.10
    fixed = [tk.frame(d0, d1, 0.08, CARGO_DOOR_TOP, 0.08, -0.01, 0.05, 0.02, c.m("Yellow"), open_bottom=True),
             box(d0 + 0.02, d1 - 0.02, 0.05, SILL_Y + 0.02, -0.14, 0.045, 0.012, c.m("Trim")),
             box(rail0, rail1, 2.055, 2.115, 0.02, 0.17, 0.012, c.m("Trim")),
             box(rail0, rail1, 1.99, 2.075, 0.142, 0.172, 0.010, c.m("Metal")),
             box(rail0, rail1, 0.02, 0.09, -0.02, 0.15, 0.015, c.m("Trim"))]
    near = mk.merge(*fixed)
    c.add("SlideDoorTracks", mk.merge(near, tk.mirror_far(near)))
    leaf = cargo_door(c)
    c.add("SlideDoor_Near", leaf, (0.0, SILL_Y - 0.04, 0.10))
    c.add("SlideDoor_Far", leaf.transform(s=(1, 1, -1)), (0.0, SILL_Y - 0.04, -W - 0.10))

    c.add("Interior", c.floor())
    c.underframe((-2.30, 2.30))
    c.axle_box("AxleBox", -2.30)
    c.add("Ends", mk.merge(*c.end(1), *c.end(-1), c.hose("BrakeHose", 1)))
    c.couplers(-L / 2 - 0.12, L / 2 + 0.12)
    c.finish()
    return c


CT = (3.05, 1.35, 1.22, 0.08, 0.10)      # container: halve lengte, hoogte, halve breedte, wanddikte, vloerdikte
CY0 = 0.16                                # onderkant container (op de twistlocks)


def _container(c):
    """Open container in eigen maat (pivot midden-onder)."""
    hx, h, hz, t, fl = CT
    cm, lo, it = c.m("Container"), c.m("ContainerLow"), c.m("Interact")
    r = 0.04
    parts = [mk.hollow_box((-hx, hx, 0.0, h, -hz, hz), (-hx + t, hx - t, fl, h, -hz + t, hz - t),
                           [(1, 1, -hx + r, hx - r, -hz + r, hz - r, -hx + t, hx - t, -hz + t, hz - t)],
                           radius=r, step=0.30, div=2, mat=cm, inner_mat=c.m("ContainerIn"))]
    # vloer van planken binnenin, 1 cm boven de bodem van de bak
    parts.append(box(-hx + t + 0.01, hx - t - 0.01, fl - 0.02, fl + 0.01, -hz + t + 0.01, hz - t - 0.01, 0.006, c.m("Floor")))
    # gele bovenrand: steekt 6 mm over de binnenwand en 4 cm buiten de buitenwand
    rim = mk.frame_ring(-hx + t + 0.006, hx - t - 0.006, -(hz - t - 0.006), hz - t - 0.006, t + 0.046, h - 0.04, h + 0.07,
                        0.025, mat=it)
    parts.append(rim.transform(R=mk.rot_x(-math.pi / 2)))
    # ribben op de lange zijden en de kopse kanten
    for sz in (-1, 1):
        for k in range(14):
            x = -hx + 0.42 + k * 0.40
            parts.append(box(x - 0.045, x + 0.045, 0.14, h - 0.06, sz * hz - 0.01 if sz > 0 else -hz - 0.025,
                             hz + 0.025 if sz > 0 else -hz + 0.01, 0.012, lo))
    for sx in (-1, 1):
        for zz in (-0.70, 0.0, 0.70):
            if sx > 0 and zz == 0.0:
                continue                                          # daar zit de ladder
            parts.append(box(sx * hx - 0.01 if sx > 0 else -hx - 0.025, hx + 0.025 if sx > 0 else -hx + 0.01, 0.14,
                             h - 0.06, zz - 0.045, zz + 0.045, 0.012, lo))
    # hoekstijlen en hoekstukken met hijsogen
    eyes = []
    for sx in (-1, 1):
        for sz in (-1, 1):
            x0, x1 = sorted((sx * (hx - 0.12), sx * (hx + 0.02)))
            z0, z1 = sorted((sz * (hz - 0.12), sz * (hz + 0.02)))
            parts.append(box(x0, x1, 0.02, h - 0.05, z0, z1, 0.02, lo))
            x0, x1 = sorted((sx * (hx - 0.16), sx * (hx + 0.03)))
            z0, z1 = sorted((sz * (hz - 0.16), sz * (hz + 0.03)))
            parts.append(box(x0, x1, -0.02, 0.14, z0, z1, 0.02, c.m("Trim")))
            ex, ez = sx * (hx - 0.10), sz * (hz - 0.10)
            parts.append(box(ex - 0.07, ex + 0.07, h + 0.06, h + 0.10, ez - 0.05, ez + 0.05, 0.015, c.m("Trim")))
            eye = mk.torus(0.065, 0.02, 12, 6, mat=it).transform(R=mk.rot_x(math.pi / 2), t=(ex, h + 0.15, ez))
            parts.append(eye)
            eyes.append((ex, h + 0.15, ez))
    # ladders: buiten op de voorkop (+X), binnen tegen de achterkop (-X)
    for (x, ys) in ((hx + 0.07, (0.18, 0.48, 0.78, 1.08)), (-hx + t + 0.06, (0.40, 0.70, 1.00))):
        for dz in (-0.20, 0.20):
            parts.append(tk.tube((x, ys[0] - 0.12, dz), (x, h + 0.30, dz), 0.026, it))
            xb = hx + 0.005 if x > 0 else -hx + t - 0.005
            for y in (ys[0], h - 0.20):
                parts.append(box(*sorted((x, xb)), y - 0.02, y + 0.02, dz - 0.02, dz + 0.02, 0.006, c.m("Metal")))
        for y in ys:
            parts.append(tk.tube((x, y, -0.20), (x, y, 0.20), 0.02, it))
    return mk.merge(*parts), eyes


def build_container():
    c = tk.Car("ContainerWagon_Blockout", "ContainerWagon", "Freight", 7.2)
    c.materials(COLORS)
    L = c.L
    tr, it = c.m("Trim"), c.m("Interact")
    deck = [box(-L / 2, L / 2, 0.0, 0.12, ZC - 1.25, ZC + 1.25, 0.04, c.m("Deck"))]
    for sz in (-1, 1):
        za, zb = sorted((ZC + sz * 1.18, ZC + sz * 1.29))
        deck.append(box(-L / 2 + 0.10, L / 2 - 0.10, -0.02, 0.10, za, zb, 0.02, c.m("BodyLow")))
        za, zb = sorted((ZC + sz * 1.285, ZC + sz * 1.30))
        deck.append(box(-L / 2 + 0.30, L / 2 - 0.30, 0.02, 0.07, za, zb, 0.008, c.m("Yellow")))
    for sg in (-1, 1):
        xa, xb = sorted((sg * (L / 2 - 0.09), sg * L / 2))
        for (za, zb) in ((ZC - 1.22, ZC - 0.50), (ZC + 0.50, ZC + 1.22)):      # doorgang in het midden blijft vrij
            deck.append(box(xa, xb, 0.10, 0.62, za, zb, 0.03, tr))
        xa, xb = sorted((sg * (L / 2 - 0.12), sg * (L / 2 + 0.16)))
        deck.append(box(xa, xb, -0.06, 0.34, ZC - 0.30, ZC + 0.30, 0.05, tr, div=2))
    hx, h, hz = CT[0], CT[1], CT[2]
    for sx in (-1, 1):                                                   # twistlocks onder de hoekstukken
        for sz in (-1, 1):
            x, z = sx * (hx - 0.065), ZC + sz * (hz - 0.065)
            deck.append(box(x - 0.05, x + 0.05, 0.10, 0.19, z - 0.04, z + 0.04, 0.015, it))
    c.add("Deck", mk.merge(*deck))
    cont, eyes = _container(c)
    c.add("Container", cont, (0.0, CY0, ZC))
    for i, (ex, ey, ez) in enumerate(eyes, 1):
        c.add(f"Point_Lift_{i}", None, (ex, ey, ez), parent="Container")
    c.add("Point_Lift", None, (0.0, h + 0.15, 0.0), parent="Container")
    c.add("Zone_Cargo", None, (0.0, CT[4] + (h - CT[4]) / 2, 0.0), parent="Container")
    c.underframe((-2.30, 2.30))
    c.axle_box("AxleBox", -2.30)
    c.add("Ends", c.hose("BrakeHose", 1, dz=0.86))
    c.couplers(-L / 2 - 0.12, L / 2 + 0.12)
    c.finish()
    return c


def main(which=("tank", "cargo", "container")):
    if "tank" in which:
        build_tank().export("TankWagon", "FreightSet")
    if "cargo" in which:
        build_cargo().export("CargoWagon", "FreightSet")
    if "container" in which:
        build_container().export("ContainerWagon", "FreightSet")


if __name__ == "__main__":
    main(tuple(sys.argv[1:]) or ("tank", "cargo", "container"))
