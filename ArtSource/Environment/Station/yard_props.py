"""Emplacement: watertoren, tappunt met slang, spuitmond en draaikraan (issues #232, #233, #235).

Alles staat op maaiveld (y = 0), pivot midden-onder, +X wijst naar het spoor.

  Yard_WaterTower   houten ton met ijzeren banden op een vakwerkonderstel, kegeldak, ladder en bordes.
                    Zet het midden 4,0 m uit het hart van het spoor. Bediening op een lage gietijzeren standaard aan
                    de spoorkant: twee korte hendels op handhoogte (blauw/geel = vulpijp, rood = water).
  Yard_HoseTap      standpijp met kwartslagkraantje, koppeling en een haspel met opgerolde rode slang.
  Yard_OilPump      hetzelfde tappunt voor olie: zwart met gele ringen, zwarte slang (#237).
  Prop_HoseNozzle   (map Props) losse spuitmond met trekker: een gewone netwerkprop die je met je handen pakt.
  Yard_HoseSegment  stuk slang van 0,5 m langs +X (pivot aan het begin), voor een slang die in het spel wordt
                    gelegd tussen Point_HoseOut van de kraan en Point_HoseIn van de spuitmond.
  Prop_Cargo*       (map Props) lading voor de kraan (#238): kist, vaten op een pallet, buizenbundel; elk met
                    stroppen naar een gele hijsring. Point_Loop = midden van de ring (daar grijpt de haak), Col_Loop =
                    botsvorm van de ring (ook met de hand te pakken).
  Yard_Crane        handbediende draaikraan: stenen voet met gietijzeren zuil, draaiend bovendeel met machinehuisje,
                    contragewicht, ladder en een gele vakwerkgiek; haak aan een kabel. Bereik 6,6 m vanaf het midden:
                    zet hem 5,5 m uit het hart van het spoor.

Knoopconventie voor latere gameplay (de prefabbouwer zet alles onder Move_* niet statisch):
  Move_<Deel>         beweegt; draait om zijn eigen pivot of schuift langs zijn eigen as (zie hieronder)
  Pose_<Deel>_<Stand> lege knoop met de positie/rotatie van Move_<Deel> in die stand (zelfde parent). Het model
                      staat in de eerste stand die hier genoemd wordt.
  Point_<Naam>        leeg anker: waar water uitkomt, waar de slang vast zit, waar de haak hangt, ...
  Col_<Naam>          verborgen botsvorm (onder Move_* beweegt hij mee)

  Watertoren  Move_Spout (vulpijp, om Z)          Pose_Spout_Up / _Down          Point_WaterOut (onder de sok)
              Move_Lever_Spout (hendel, om Z)     Pose_Lever_Spout_Up / _Down
              Move_Valve (hendel water, om Z)     Pose_Valve_Closed / _Open
              Move_Gauge (peilwijzer, langs Y)    Pose_Gauge_Full / _Empty
  Tappunt     Move_Valve (kraantje, om Y)         Pose_Valve_Closed / _Open      Point_HoseOut (koppeling)
              Move_Reel (haspel, om Z)            (draait vrij)
  Spuitmond   Move_Trigger (trekker, om Z)        Pose_Trigger_Released / _Pressed
              Point_WaterOut, Point_HoseIn
  Kraan       Move_Slew (bovendeel, om Y)         (draait vrij)                  Point_Operator (staanplek)
              Move_Lever_Slew / Move_Lever_Hoist  Pose_Lever_*_Neutral / _Forward / _Back (om Z, veert terug)
  Hendels (Lever_*, watertoren-Valve) zijn korte handgrepen langs +X die om Z kantelen; de tweede stand is steeds
  de lage, zodat "omlaag kijken met de hendel in je hand" overal hetzelfde doet (HandLever.aimDriven).
              Move_Hook (haak, langs Y)           Pose_Hook_Top / _Bottom        Point_HookTip
              Cable (kabel van katrol naar haak, 3,0 m lang: schaal Y = afstand / 3,0)
"""
import math

import numpy as np

from station_common import DEG, ball, capsule, col_box, cyl, disc, mk, rbox, tube

COL = "M_Stn_Collider"


def _poses(name, parent, pivot, states):
    """Lege Pose_-knopen: states = [(stand, rotatie 3x3 of None, positie of None)]."""
    return [(f"Pose_{name}_{st}", None, parent, tuple(pos if pos is not None else pivot), rot, True)
            for (st, rot, pos) in states]


def _band(r_in, r_out, y0, y1, mat, seg=20, phase=0.0):
    return mk.lathe([(r_in, y0), (r_out, y0), (r_out, y1), (r_in, y1)], seg, mat=mat, closed=True, phase=phase)


def _ladder(x, z, y0, y1, width=0.44, normal="z", step=0.30, mat="M_Stn_Yellow"):
    """Rechte ladder: twee bomen en sporten; de ladder staat in het vlak loodrecht op `normal`."""
    out = []
    for dx in (-width / 2, width / 2):
        a = (x + dx, y0, z) if normal == "z" else (x, y0, z + dx)
        b = (x + dx, y1, z) if normal == "z" else (x, y1, z + dx)
        out.append(capsule(a, b, 0.032, seg=8, rings=1, mat=mat))
    y = y0 + 0.30
    while y < y1 - 0.12:
        a = (x - width / 2, y, z) if normal == "z" else (x, y, z - width / 2)
        b = (x + width / 2, y, z) if normal == "z" else (x, y, z + width / 2)
        out.append(tube([a, b], 0.022, mat, seg=6, caps=False))
        y += step
    return out


LEVER_LEN = 0.26                 # korte hendel zoals in de cabine: knop 0,37-0,67 m boven de vloer (handbereik)
HUB_R, HUB_HALF = 0.045, 0.054   # naaf op de draaias (Z), 1 mm speling tot de wangen van _clevis


def _lever(knob_mat, length=LEVER_LEN, rod_mat="M_Stn_Yellow"):
    """Korte hendel langs +X vanaf de pivot (as = Z): naaf, stang en bolle knop. Wijst naar de bediener; om Z
    draaien brengt de knop omhoog (+) of omlaag (-), zoals de hendel in de cabine."""
    return mk.merge(cyl(HUB_R, 2 * HUB_HALF, 12, 0.008, "M_Stn_Dark", axis="z"),
                    capsule((0.0, 0, 0), (length, 0, 0), 0.024, seg=8, rings=1, mat=rod_mat),
                    ball(0.055, knob_mat, 12, 7).transform(t=(length + 0.03, 0, 0)))


def _lever_col(length=LEVER_LEN):
    return col_box(-0.05, length + 0.09, -0.065, 0.065, -0.065, 0.065)


def _clevis(face_x, piv, mat="M_Stn_Dark"):
    """Twee stevige wangen op een zijvlak (x = face_x) waar de naaf van _lever tussen draait (1 mm speling)."""
    px, py, pz = piv
    inner, t = 0.055, 0.045
    return [rbox(face_x - 0.01, px + 0.05, py - 0.055, py + 0.055, pz + s * inner + min(0, s) * t,
                 pz + s * inner + max(0, s) * t, 0.008, mat) for s in (-1, 1)]


# =================================================================== watertoren (#232)
LEG_FOOT, LEG_HEAD = 1.15, 0.98          # halve maat van het onderstel bij de grond en onder het bordes
DECK_Y0, DECK_Y1, DECK_HALF = 4.25, 4.45, 1.65
TANK_Y0, TANK_Y1 = 4.40, 6.50            # de ton begint in het bordes (geen gedeeld vlak)
TANK_SEG, TANK_PHASE = 20, math.pi / 20
SPOUT_PIVOT = (1.66, 4.85, 0.0)
STAND = (1.55, -0.62)                    # bedieningsstandaard (x, z)


def _tank_r(y):
    t = (y - TANK_Y0) / (TANK_Y1 - TANK_Y0)
    return 1.45 + 0.05 * math.sin(math.pi * t) - 0.07 * t


def _leg_at(y):
    t = (y - 0.30) / (DECK_Y0 + 0.02 - 0.30)
    return LEG_FOOT + (LEG_HEAD - LEG_FOOT) * t


def _tower_frame():
    parts = []
    for sx in (-1, 1):
        for sz in (-1, 1):
            parts.append(rbox(sx * LEG_FOOT - 0.27, sx * LEG_FOOT + 0.27, 0.0, 0.34, sz * LEG_FOOT - 0.27,
                              sz * LEG_FOOT + 0.27, 0.05, "M_Stn_Stone"))
            parts.append(capsule((sx * LEG_FOOT, 0.30, sz * LEG_FOOT), (sx * LEG_HEAD, DECK_Y0 + 0.02, sz * LEG_HEAD),
                                 0.12, seg=6, rings=1, mat="M_Stn_Timber"))
    # gordingen rondom (langs X iets lager dan langs Z: ze raken elkaar niet in hetzelfde vlak)
    for (y0, y1) in ((2.06, 2.22), (3.86, 4.02)):
        for s in (-1, 1):
            a = _leg_at((y0 + y1) / 2)
            parts.append(rbox(-a + 0.13, a - 0.13, y0, y1, s * a - 0.07, s * a + 0.07, 0.025, "M_Stn_TimberDark"))
            parts.append(rbox(s * a - 0.07, s * a + 0.07, y0 + 0.06, y1 + 0.06, -a + 0.13, a - 0.13, 0.025,
                              "M_Stn_TimberDark"))
    # andreaskruisen in elk vak, iets naar buiten zodat ze over de gordingen lopen
    for (ya, yb) in ((0.45, 2.10), (2.22, 3.88)):
        aa, ab = _leg_at(ya) + 0.05, _leg_at(yb) + 0.05
        for s in (-1, 1):
            for d in (-1, 1):
                parts.append(capsule((-d * aa, ya, s * aa), (d * ab, yb, s * ab), 0.055, seg=6, rings=1,
                                     mat="M_Stn_Timber"))
                parts.append(capsule((s * aa, ya, -d * aa), (s * ab, yb, d * ab), 0.055, seg=6, rings=1,
                                     mat="M_Stn_Timber"))
    # bordes met leuning (opening bij de ladder aan -Z)
    parts.append(rbox(-DECK_HALF, DECK_HALF, DECK_Y0, DECK_Y1, -DECK_HALF, DECK_HALF, 0.04, "M_Stn_Floor"))
    parts.append(rbox(-DECK_HALF - 0.04, DECK_HALF + 0.04, DECK_Y0 - 0.12, DECK_Y0 + 0.04, -DECK_HALF - 0.04,
                      DECK_HALF + 0.04, 0.03, "M_Stn_TimberDark"))
    h = DECK_HALF - 0.07
    corners = [(-h, -h), (h, -h), (h, h), (-h, h)]
    for (x, z) in corners + [(0.0, h), (h, 0.0), (-h, 0.0), (0.42, -h), (-0.42, -h)]:
        parts.append(capsule((x, DECK_Y1 - 0.02, z), (x, DECK_Y1 + 1.0, z), 0.035, seg=6, rings=1, mat="M_Stn_Navy"))
    rail = [(-0.42, -h), (-h, -h), (-h, h), (h, h), (h, -h), (0.42, -h)]
    for y in (DECK_Y1 + 0.55, DECK_Y1 + 1.0):
        parts.append(tube([(x, y - 0.002 * (k % 2), z) for k, (x, z) in enumerate(rail)], 0.03, "M_Stn_Navy", seg=6))
    # ladder van de grond naar het bordes (-Z), met beugels naar de gording en het bordes
    zl = -DECK_HALF - 0.15
    parts += _ladder(0.0, zl, 0.0, DECK_Y1 + 1.0)
    for x in (-0.22, 0.22):
        parts.append(rbox(x - 0.03, x + 0.03, DECK_Y0 + 0.02, DECK_Y0 + 0.10, zl - 0.02, -DECK_HALF - 0.04, 0.01,
                          "M_Stn_Dark"))                                   # van de ladderboom tot tegen de rand
        a = _leg_at(2.14)
        parts.append(rbox(x - 0.03, x + 0.03, 2.10, 2.17, zl - 0.02, -a + 0.05, 0.01, "M_Stn_Dark"))
    return parts


def _tower_tank():
    ys = np.linspace(TANK_Y0, TANK_Y1, 9)
    prof = [(0.0, TANK_Y0)] + [(_tank_r(y), y) for y in ys] + [(0.0, TANK_Y1)]
    parts = [mk._orient_closed(mk.lathe(prof, TANK_SEG, mat="M_Stn_Timber", phase=TANK_PHASE))]
    for t in (0.10, 0.38, 0.66, 0.90):
        y = TANK_Y0 + t * (TANK_Y1 - TANK_Y0)
        r = _tank_r(y)
        parts.append(_band(r - 0.03, r + 0.035, y - 0.05, y + 0.05, "M_Stn_Dark", TANK_SEG, TANK_PHASE))
    # kegeldak met overstek en een gele bol
    # profiel loopt onder -> boven met polen; _orient_closed zet de vlakken op volume naar buiten (#232: het dak
    # stond binnenstebuiten, van boven keek je door de kegel op de ton)
    parts.append(mk._orient_closed(mk.lathe([(0.0, 6.42), (1.58, 6.42), (1.84, 6.34), (1.86, 6.44), (0.12, 7.56),
                                             (0.0, 7.58)], 16, mat="M_Stn_Roof", phase=math.pi / 16)))
    parts.append(cyl(0.05, 0.16, 8, 0.0, "M_Stn_Dark").transform(t=(0, 7.65, 0)))   # voet net op de dakpunt
    parts.append(ball(0.13, "M_Stn_Yellow", 14, 8).transform(t=(0, 7.80, 0)))
    # aansluiting van de vulpijp: huis op de ton aan de spoorkant
    px, py, _ = SPOUT_PIVOT
    parts.append(rbox(1.30, px - 0.02, py - 0.20, py + 0.20, -0.22, 0.22, 0.05, "M_Stn_Dark"))
    return parts


def _spout():
    """Vulpijp langs +X vanaf het scharnier (as Z), met een omlaag gebogen eind en een canvas sok."""
    m = [cyl(0.15, 0.56, 14, 0.02, "M_Stn_Dark", axis="z"),
         tube([(0.02, 0.0, 0.0), (2.30, 0.0, 0.0)], 0.14, "M_Stn_Navy", seg=12),
         tube([(2.25, 0.0, 0.0), (2.50, -0.04, 0.0), (2.64, -0.18, 0.0), (2.68, -0.36, 0.0)], 0.13, "M_Stn_Navy",
              seg=12, smooth=True)]
    for x in (0.35, 1.30, 2.15):
        m.append(cyl(0.165, 0.08, 14, 0.015, "M_Stn_Yellow", axis="x").transform(t=(x, 0, 0)))
    sock = mk.lathe([(0.15, 0.0), (0.16, -0.12), (0.14, -0.32), (0.11, -0.46), (0.115, -0.50)], 12, mat="M_Stn_Sack")
    m.append(sock.transform(t=(2.68, -0.30, 0.0)))
    col = mk.merge(col_box(-0.15, 2.45, -0.16, 0.16, -0.28, 0.28), col_box(2.45, 2.85, -0.82, 0.10, -0.17, 0.17))
    return mk.merge(*m), col


STAND_HEAD = 0.10                         # halve diepte van de kop; hendels steken uit het vlak x = STAND[0] + dit
STAND_PIV_Y, STAND_LEVER_DZ = 0.52, 0.28  # hoogte van de draaias; hendels 0,56 m uit elkaar (een per hand)


def _stand_pivots():
    x, z = STAND
    px = x + STAND_HEAD + HUB_R
    return (px, STAND_PIV_Y, z + STAND_LEVER_DZ), (px, STAND_PIV_Y, z - STAND_LEVER_DZ)


def _stand():
    """Lage gietijzeren bedieningsstandaard aan de spoorkant: twee korte hendels op handhoogte naar het spoor."""
    x, z = STAND
    parts = [rbox(x - 0.12, x + 0.24, 0.0, 0.10, z - 0.46, z + 0.46, 0.03, "M_Stn_Stone"),   # vrij van de poetvoet
             mk.lathe([(0.12, 0.08), (0.12, 0.16), (0.075, 0.24), (0.065, 0.42), (0.0, 0.42)], 12,
                      mat="M_Stn_Navy").transform(t=(x, 0, z)),
             rbox(x - STAND_HEAD, x + STAND_HEAD, 0.40, 0.62, z - 0.40, z + 0.40, 0.03, "M_Stn_Navy"),
             rbox(x - STAND_HEAD + 0.02, x + STAND_HEAD - 0.02, 0.61, 0.65, z - 0.38, z + 0.38, 0.012, "M_Stn_Yellow")]
    for piv in _stand_pivots():
        parts += _clevis(x + STAND_HEAD, piv)
    col = col_box(x - STAND_HEAD - 0.02, x + STAND_HEAD, 0.0, 0.65, z - 0.42, z + 0.42)
    return parts, col


def _gauge():
    """Peilschaal op de ton (schuin naar het spoor gericht) met een gele wijzer die langs Y schuift."""
    R = mk.rot_y(50 * DEG)
    zb = 1.53
    board = [rbox(-0.15, 0.15, 4.62, 6.22, zb, zb + 0.05, 0.02, "M_Stn_Cream")]
    for y in (4.75, 5.40, 6.05):
        board.append(rbox(-0.04, 0.04, y, y + 0.06, zb - 0.06, zb + 0.005, 0.01, "M_Stn_Dark"))
    for k in range(9):
        y = 4.78 + k * 0.165
        w = 0.09 if k % 4 == 0 else 0.05
        board.append(rbox(-0.12, -0.12 + w, y - 0.012, y + 0.012, zb + 0.0485, zb + 0.058, 0.003, "M_Stn_Navy"))
    pointer = mk.prism([(0.0, 0.0), (0.12, -0.05), (0.12, 0.05)], 0.0, 0.025, c=0.0015, mat="M_Stn_Yellow")
    full, empty = R @ np.array([-0.02, 6.10, zb + 0.0502]), R @ np.array([-0.02, 4.78, zb + 0.0502])
    return mk.merge(*board).transform(R=R), pointer, R, tuple(full), tuple(empty)


def water_tower_nodes():
    parts = _tower_frame() + _tower_tank()
    stand, stand_col = _stand()
    parts += stand
    board, pointer, R_g, full, empty = _gauge()
    parts.append(board)
    spout, spout_col = _spout()
    lever_piv, valve_piv = _stand_pivots()
    # hoog = 0 (pijp op / water dicht), laag = 1 (pijp neer / water open): omlaag duwen zoals in de cabine
    up, down = mk.rot_z(35 * DEG), mk.rot_z(-35 * DEG)
    tank_col = cyl(1.45, TANK_Y1 + 0.95 - TANK_Y0, 10, 0.0, COL).transform(t=(0, (TANK_Y0 + TANK_Y1 + 0.95) / 2, 0))
    main_col = mk.merge(tank_col, col_box(-DECK_HALF, DECK_HALF, DECK_Y0 - 0.12, DECK_Y1, -DECK_HALF, DECK_HALF),
                        *[col_box(sx * LEG_HEAD - 0.20, sx * LEG_HEAD + 0.20, 0.0, DECK_Y0, sz * LEG_HEAD - 0.20,
                                  sz * LEG_HEAD + 0.20) for sx in (-1, 1) for sz in (-1, 1)],
                        col_box(-0.30, 0.30, 0.0, DECK_Y1 + 1.0, -DECK_HALF - 0.22, -DECK_HALF - 0.08), stand_col)
    rail_col = mk.merge(col_box(-DECK_HALF, DECK_HALF, DECK_Y1, DECK_Y1 + 1.05, DECK_HALF - 0.12, DECK_HALF),
                        col_box(-DECK_HALF, -DECK_HALF + 0.12, DECK_Y1, DECK_Y1 + 1.05, -DECK_HALF, DECK_HALF),
                        col_box(DECK_HALF - 0.12, DECK_HALF, DECK_Y1, DECK_Y1 + 1.05, -DECK_HALF, DECK_HALF))
    nodes = [("Tower", mk.merge(*parts), None, (0, 0, 0), None, True),
             ("Col_Main", main_col, None, (0, 0, 0), None, False),
             ("Col_Railing", rail_col, None, (0, 0, 0), None, False),
             ("Move_Spout", spout, None, SPOUT_PIVOT, mk.rot_z(75 * DEG), True),
             ("Col_Spout", spout_col, "Move_Spout", (0, 0, 0), None, False),
             ("Point_WaterOut", None, "Move_Spout", (2.68, -0.82, 0.0), None, True),
             ("Move_Lever_Spout", _lever("M_Stn_Yellow", rod_mat="M_Stn_Navy"), None, lever_piv, up, True),
             ("Col_Lever_Spout", _lever_col(), "Move_Lever_Spout", (0, 0, 0), None, False),
             ("Move_Valve", _lever("M_Stn_Red"), None, valve_piv, up, True),
             ("Col_Valve", _lever_col(), "Move_Valve", (0, 0, 0), None, False),
             ("Move_Gauge", pointer, None, full, R_g, True)]
    nodes += _poses("Spout", None, SPOUT_PIVOT, [("Up", mk.rot_z(75 * DEG), None), ("Down", mk.rot_z(-12 * DEG), None)])
    nodes += _poses("Lever_Spout", None, lever_piv, [("Up", up, None), ("Down", down, None)])
    nodes += _poses("Valve", None, valve_piv, [("Closed", up, None), ("Open", down, None)])
    nodes += _poses("Gauge", None, full, [("Full", R_g, full), ("Empty", R_g, empty)])
    return nodes


# =================================================================== tappunt + slang (#233)
TAP_Y = 0.78                 # hoogte van de uitloop
REEL = (0.95, 0.62, 0.0)     # as van de haspel (langs Z)


def hose_tap_nodes():
    parts = [rbox(-0.28, 0.28, 0.0, 0.12, -0.28, 0.28, 0.03, "M_Stn_Stone"),
             mk.lathe([(0.13, 0.10), (0.13, 0.20), (0.085, 0.27), (0.075, 0.95), (0.092, 1.00), (0.092, 1.06),
                       (0.06, 1.11), (0.0, 1.16)], 14, mat="M_Stn_Navy"),
             _band(0.07, 0.10, 0.30, 0.35, "M_Stn_Yellow", 14),
             _band(0.06, 0.088, 0.90, 0.94, "M_Stn_Yellow", 14),
             ball(0.05, "M_Stn_Yellow", 10, 6).transform(t=(0, 1.17, 0)),
             tube([(0.05, TAP_Y, 0.0), (0.30, TAP_Y, 0.0)], 0.04, "M_Stn_Navy", seg=10),
             ball(0.068, "M_Stn_Dark", 12, 7).transform(t=(0.20, TAP_Y, 0)),
             cyl(0.052, 0.07, 12, 0.012, "M_Stn_Yellow", axis="x").transform(t=(0.335, TAP_Y, 0))]
    # haspel: twee zijborden op pootjes, as met draaikoppeling aan +Z; de slang loopt van de koppeling naar de as
    rx, ry, _ = REEL
    for s in (-1, 1):
        plate = mk.prism([(-0.30, 0.0), (0.30, 0.0), (0.06, ry + 0.06), (-0.06, ry + 0.06)], -0.025, 0.025, c=0.012,
                         mat="M_Stn_Navy")
        parts.append(plate.transform(t=(rx, 0, s * 0.30)))
        parts.append(rbox(rx - 0.34, rx + 0.34, 0.0, 0.05, s * 0.30 - 0.06, s * 0.30 + 0.06, 0.015, "M_Stn_Dark"))
    parts.append(cyl(0.03, 0.76, 10, 0.0, "M_Stn_Dark", axis="z").transform(t=(rx, ry, 0.0)))
    parts.append(cyl(0.05, 0.08, 10, 0.01, "M_Stn_Yellow", axis="z").transform(t=(rx, ry, 0.40)))
    parts.append(tube([(0.37, TAP_Y, 0.0), (0.48, 0.70, 0.12), (0.62, 0.58, 0.40), (0.80, 0.60, 0.44), (rx, ry, 0.44)],
                      0.035, "M_Stn_Red", seg=8, smooth=True))
    # draaiende haspel: naaf, flenzen, opgerolde slang en een slinger aan -Z
    reel = [cyl(0.11, 0.44, 14, 0.01, "M_Stn_Dark", axis="z")]
    for s in (-1, 1):
        reel.append(disc(0.34, -0.015, 0.015, "M_Stn_Yellow", 18, 0.006).transform(t=(0, 0, s * 0.215)))
    for k in range(5):
        z = -0.16 + k * 0.08
        for (R_, sh) in ((0.16, 0.0), (0.235, 0.004)):
            reel.append(mk.torus(R_, 0.036 - sh, 14, 6, mat="M_Stn_Red").transform(R=mk.rot_x(math.pi / 2), t=(0, 0, z)))
    # slinger buiten het zijbord (de as steekt 0,39 uit het midden)
    reel.append(cyl(0.045, 0.04, 10, 0.01, "M_Stn_Yellow", axis="z").transform(t=(0, 0, -0.37)))
    reel.append(rbox(-0.035, 0.035, -0.30, 0.03, -0.415, -0.375, 0.01, "M_Stn_Yellow"))
    reel.append(capsule((0, -0.27, -0.41), (0, -0.27, -0.54), 0.03, seg=8, rings=1, mat="M_Stn_Red"))
    valve = mk.merge(cyl(0.018, 0.07, 8, 0.0, "M_Stn_Dark").transform(t=(0, 0.035, 0)),
                     rbox(-0.022, 0.022, 0.05, 0.085, -0.035, 0.30, 0.012, "M_Stn_Yellow"),
                     capsule((0, 0.068, 0.20), (0, 0.068, 0.32), 0.028, seg=8, rings=1, mat="M_Stn_Red"))
    vpiv = (0.20, TAP_Y + 0.065, 0.0)
    col = mk.merge(col_box(-0.28, 0.28, 0.0, 0.12, -0.28, 0.28), col_box(-0.10, 0.10, 0.12, 1.20, -0.10, 0.10),
                   col_box(0.05, 0.37, TAP_Y - 0.07, TAP_Y + 0.07, -0.07, 0.07),
                   col_box(rx - 0.34, rx + 0.34, 0.0, ry + 0.36, -0.33, 0.33))
    nodes = [("Tap", mk.merge(*parts), None, (0, 0, 0), None, True),
             ("Col_Main", col, None, (0, 0, 0), None, False),
             ("Point_HoseOut", None, None, (0.37, TAP_Y, 0.0), None, True),
             ("Move_Valve", valve, None, vpiv, None, True),
             ("Col_Valve", col_box(-0.04, 0.04, 0.0, 0.10, -0.04, 0.34), "Move_Valve", (0, 0, 0), None, False),
             ("Move_Reel", mk.merge(*reel), None, REEL, None, True),
             ("Point_ReelHose", None, "Move_Reel", (0.0, -0.27, 0.0), None, True)]
    nodes += _poses("Valve", None, vpiv, [("Closed", None, None), ("Open", mk.rot_y(90 * DEG), None)])
    return nodes


def oil_pump_nodes():
    """Oliepomp (#237): het tappunt in zwart met gele ringen en een zwarte slang; kraantje blijft geel-rood."""
    remap = {"M_Stn_Navy": "M_Stn_Dark", "M_Stn_Red": "M_Stn_Dark", "M_Stn_Dark": "M_Stn_Metal"}
    out = []
    for node in hose_tap_nodes():
        mesh = node[1]
        if mesh is not None and node[0] in ("Tap", "Move_Reel"):
            mesh = mesh.copy()
            mesh.M = [remap.get(m, m) for m in mesh.M]
        out.append((node[0], mesh) + tuple(node[2:]))
    return out


def hose_nozzle_nodes():
    """Spuitmond: messing loop langs +X, rode handgreep, trekker; ligt plat genoeg om op te pakken."""
    y = 0.16
    barrel = mk.lathe([(0.0, 0.0), (0.036, 0.0), (0.042, 0.03), (0.042, 0.15), (0.032, 0.20), (0.022, 0.25),
                       (0.027, 0.26), (0.027, 0.275), (0.0, 0.275)], 12, mat="M_Stn_Yellow")
    parts = [barrel.transform(R=mk.rot_z(-math.pi / 2), t=(-0.04, y, 0.0)),
             cyl(0.03, 0.07, 10, 0.01, "M_Stn_Dark", axis="x").transform(t=(-0.07, y, 0.0)),
             tube([(-0.105, y, 0.0), (-0.20, y - 0.02, 0.0), (-0.26, y - 0.09, 0.0)], 0.032, "M_Stn_Red", seg=8, smooth=True),
             capsule((-0.03, y - 0.02, 0.0), (-0.075, 0.035, 0.0), 0.03, seg=10, rings=2, mat="M_Stn_Red"),
             tube([(0.05, y - 0.04, 0.0), (0.06, 0.06, 0.0), (0.0, 0.03, 0.0), (-0.06, 0.035, 0.0)], 0.009,
                  "M_Stn_Dark", seg=6, smooth=True)]
    trigger = rbox(-0.012, 0.012, -0.085, 0.0, -0.014, 0.014, 0.006, "M_Stn_Yellow").transform(R=mk.rot_z(-12 * DEG))
    tpiv = (0.02, y - 0.04, 0.0)
    col = mk.merge(col_box(-0.30, 0.24, 0.0, y + 0.045, -0.045, 0.045))
    nodes = [("Nozzle", mk.merge(*parts), None, (0, 0, 0), None, True),
             ("Col_Main", col, None, (0, 0, 0), None, False),
             ("Move_Trigger", trigger, None, tpiv, None, True),
             ("Point_WaterOut", None, None, (0.24, y, 0.0), None, True),
             ("Point_HoseIn", None, None, (-0.26, y - 0.09, 0.0), None, True)]
    nodes += _poses("Trigger", None, tpiv, [("Released", None, None), ("Pressed", mk.rot_z(-22 * DEG), None)])
    return nodes


def hose_segment_nodes():
    return [("Hose", tube([(0.0, 0.0, 0.0), (0.5, 0.0, 0.0)], 0.035, "M_Stn_Red", seg=8), None, (0, 0, 0), None, True)]


# =================================================================== draaikraan (#235)
SLEW_Y = 2.25
JIB_FOOT = (0.55, 0.45)
JIB_TIP = (6.40, 6.25)
SHEAVE_R = 0.22
CABLE_L = 3.0
CONSOLE_X0, CONSOLE_X1, CONSOLE_Z0, CONSOLE_Z1 = -0.34, -0.14, -1.02, -0.42
# pivot 0,50 m boven het dek (0,14); 0,40 m uit elkaar. Forward (= 1) is de lage stand: hoist omlaag = haak zakt.
CRANE_LEVERS = {"Slew": ((CONSOLE_X1 + HUB_R, 0.64, -0.92), "M_Stn_Navy"),
                "Hoist": ((CONSOLE_X1 + HUB_R, 0.64, -0.52), "M_Stn_Red")}


def _jib():
    (fx, fy), (tx, ty) = JIB_FOOT, JIB_TIP
    d = np.array([tx - fx, ty - fy])
    L = float(np.linalg.norm(d))
    u = d / L
    n = np.array([-u[1], u[0]])

    def p(t, up, side):
        base = np.array([fx, fy]) + u * L * t
        depth = 0.10 + 0.42 * math.sin(math.pi * t)
        w = 0.46 + (0.13 - 0.46) * t
        q = base + n * depth * up
        return (q[0], q[1], side * w)
    ts = np.linspace(0.0, 0.97, 13)
    parts = []
    for side in (-1, 1):
        parts.append(tube([p(t, 0, side) for t in ts], 0.06, "M_Stn_Yellow", seg=8))
        parts.append(tube([p(t, 1, side) for t in ts], 0.05, "M_Stn_Yellow", seg=8))
        for i in range(1, len(ts) - 1):                                  # zigzag tussen onder- en bovenrand
            a, b = (ts[i - 1], 0) if i % 2 else (ts[i - 1], 1), (ts[i], 1) if i % 2 else (ts[i], 0)
            parts.append(tube([p(a[0], a[1], side), p(b[0], b[1], side)], 0.026, "M_Stn_YellowDark", seg=6, caps=False))
    for i, t in enumerate(ts[1:-1]):                                     # dwarsverbanden boven en onder
        up = i % 2
        parts.append(tube([p(t, up, -1), p(t, up, 1)], 0.024, "M_Stn_YellowDark", seg=6, caps=False))
    # voetscharnier en kopkatrol
    parts.append(cyl(0.09, 1.10, 12, 0.01, "M_Stn_Dark", axis="z").transform(t=(fx, fy, 0)))
    parts.append(cyl(SHEAVE_R, 0.10, 18, 0.02, "M_Stn_Dark", axis="z").transform(t=(tx, ty, 0)))
    parts.append(cyl(0.05, 0.40, 8, 0.0, "M_Stn_Yellow", axis="z").transform(t=(tx, ty, 0)))
    for s in (-1, 1):
        plate = mk.prism([(-0.30, -0.20), (0.10, -0.20), (0.30, 0.10), (0.0, 0.30), (-0.30, 0.10)], -0.02, 0.02, c=0.008,
                         mat="M_Stn_Yellow")
        parts.append(plate.transform(t=(tx, ty, s * 0.155)))
    top = p(0.97, 1, 0)
    col = col_box(-0.14, L * 0.97 + 0.10, -0.12, 0.52, -0.46, 0.46).transform(R=mk.rot_z(math.atan2(u[1], u[0])),
                                                                               t=(fx, fy, 0))
    return parts, col, (top[0], top[1])


def _crane_top():
    """Bovendeel in lokale maat (y = 0 = onderkant draaischijf)."""
    parts = [mk.lathe([(0.0, 0.0), (1.45, 0.0), (1.50, 0.05), (1.50, 0.14), (0.0, 0.14)], 18, mat="M_Stn_Floor",
                      closed=True),
             _band(1.40, 1.53, 0.02, 0.10, "M_Stn_Navy", 18)]
    # machinehuisje achterop met raampje naar de giek, schuin dak en contragewicht
    parts.append(rbox(-1.45, -0.55, 0.12, 1.70, -0.72, 0.72, 0.05, "M_Stn_Plaster"))
    for (x, z) in ((-1.45, -0.72), (-1.45, 0.72), (-0.55, -0.72), (-0.55, 0.72)):
        parts.append(rbox(x - 0.07, x + 0.07, 0.12, 1.72, z - 0.07, z + 0.07, 0.02, "M_Stn_Timber"))
    parts.append(rbox(-0.57, -0.50, 0.85, 1.42, -0.42, 0.42, 0.02, "M_Stn_Timber"))
    parts.append(rbox(-0.52, -0.49, 0.92, 1.35, -0.35, 0.35, 0.01, "M_Stn_Window"))
    roof = rbox(-0.58, 0.58, -0.05, 0.05, -0.95, 0.95, 0.03, "M_Stn_Roof").transform(R=mk.rot_z(-14 * DEG))
    parts.append(roof.transform(t=(-1.0, 1.86, 0)))
    parts.append(rbox(-1.80, -1.47, 0.12, 1.25, -0.62, 0.62, 0.05, "M_Stn_StoneDark"))
    parts.append(rbox(-1.83, -1.44, 1.22, 1.32, -0.65, 0.65, 0.03, "M_Stn_Yellow"))
    # lier voor het huisje: twee wangen, trommel met kabel
    for s in (-1, 1):
        parts.append(rbox(-0.50, -0.20, 0.12, 0.95, s * 0.34 - 0.03, s * 0.34 + 0.03, 0.012, "M_Stn_Navy"))
    parts.append(cyl(0.16, 0.62, 16, 0.02, "M_Stn_Dark", axis="z").transform(t=(-0.35, 0.72, 0)))
    for k in range(5):
        parts.append(mk.torus(0.17, 0.022, 14, 5, mat="M_Stn_Metal").transform(R=mk.rot_x(math.pi / 2),
                                                                                  t=(-0.35, 0.72, -0.18 + k * 0.09)))
    # bok achter de giek met tuien naar de kop
    apex = (-0.30, 2.75, 0.0)
    for s in (-1, 1):
        parts.append(capsule((-0.62, 0.14, s * 0.62), apex, 0.06, seg=6, rings=1, mat="M_Stn_Yellow"))
        parts.append(rbox(-0.70, -0.54, 0.12, 0.20, s * 0.62 - 0.08, s * 0.62 + 0.08, 0.02, "M_Stn_Dark"))
    parts.append(capsule((-0.36, 2.75, -0.08), (-0.36, 2.75, 0.08), 0.09, seg=10, rings=1, mat="M_Stn_Dark"))
    # voetblokken van de giek
    for s in (-1, 1):
        parts.append(rbox(0.40, 0.70, 0.12, 0.55, s * 0.50 - 0.04, s * 0.50 + 0.04, 0.015, "M_Stn_Navy"))
    # lage bedieningslessenaar met twee korte hendels naar de bediener (+X), leuning aan de voorkant
    parts.append(rbox(CONSOLE_X0, CONSOLE_X1, 0.12, 0.70, CONSOLE_Z0, CONSOLE_Z1, 0.04, "M_Stn_Navy"))
    parts.append(rbox(CONSOLE_X0 - 0.02, CONSOLE_X1 + 0.02, 0.68, 0.73, CONSOLE_Z0 - 0.02, CONSOLE_Z1 + 0.02, 0.015,
                      "M_Stn_Yellow"))
    for piv in CRANE_LEVERS.values():
        parts += _clevis(CONSOLE_X1, piv[0])
    angles = [a * DEG for a in range(-118, 72, 19)]
    for a in angles:
        parts.append(capsule((1.42 * math.cos(a), 0.12, 1.42 * math.sin(a)), (1.42 * math.cos(a), 1.05, 1.42 * math.sin(a)),
                             0.03, seg=6, rings=1, mat="M_Stn_Navy"))
    for y in (0.60, 1.05):
        parts.append(tube([(1.42 * math.cos(a), y, 1.42 * math.sin(a)) for a in angles], 0.028, "M_Stn_Navy", seg=6))
    # ladder van de grond naar de draaischijf (draait mee)
    parts += _ladder(-0.20, 1.60, -SLEW_Y + 0.05, 1.00, width=0.44, normal="z")
    for x in (-0.42, 0.02):
        parts.append(rbox(x - 0.04, x + 0.04, 0.035, 0.125, math.sqrt(1.53 ** 2 - x * x) - 0.01, 1.62, 0.01,
                          "M_Stn_Dark"))
    return parts


def crane_nodes():
    base = [mk.lathe([(0.0, 0.0), (1.25, 0.0), (1.25, 0.45), (1.10, 0.60), (0.0, 0.60)], 8, mat="M_Stn_Stone",
                     closed=True, phase=math.pi / 8),
            mk.lathe([(0.62, 0.55), (0.62, 0.75), (0.45, 0.95), (0.38, 1.90), (0.48, 2.05), (0.48, 2.15), (0.0, 2.15)], 16,
                     mat="M_Stn_Navy"),
            _band(0.40, 0.56, 2.13, 2.23, "M_Stn_Yellow", 16)]
    top = _crane_top()
    jib, jib_col, guy_end = _jib()
    top += jib
    apex = (-0.36, 2.75)
    top.append(capsule((apex[0], apex[1], 0.0), (guy_end[0], guy_end[1], 0.0), 0.035, seg=6, rings=1, mat="M_Stn_Dark"))
    top.append(capsule((apex[0], apex[1], 0.0), (-1.62, 1.30, 0.0), 0.035, seg=6, rings=1, mat="M_Stn_Dark"))
    tx, ty = JIB_TIP
    cx = tx + SHEAVE_R
    cable = tube([(0.0, 0.0, 0.0), (0.0, -CABLE_L, 0.0)], 0.02, "M_Stn_Dark", seg=6)
    # haak: geel blok met katrolschijf, rode haak
    hook = [rbox(-0.17, 0.17, -0.44, 0.0, -0.13, 0.13, 0.05, "M_Stn_Yellow"),
            rbox(-0.185, 0.185, -0.30, -0.22, -0.145, 0.145, 0.02, "M_Stn_Dark"),
            disc(0.11, -0.15, 0.15, "M_Stn_Dark", 14, 0.02).transform(t=(0, -0.16, 0)),
            cyl(0.045, 0.14, 10, 0.0, "M_Stn_Dark").transform(t=(0, -0.50, 0))]
    arc = [(0.0, -0.56, 0.0), (0.0, -0.72, 0.0)]
    arc += [(0.15 + 0.15 * math.cos(a * DEG), -0.72 + 0.15 * math.sin(a * DEG), 0.0) for a in range(180, 391, 30)]
    hook.append(tube(arc, 0.045, "M_Stn_Red", seg=8, smooth=True))
    hook = mk.merge(*hook)
    slew_col = mk.merge(cyl(1.5, 0.14, 12, 0.0, COL).transform(t=(0, 0.07, 0)),
                        col_box(-1.83, -0.50, 0.12, 1.95, -0.75, 0.75),
                        col_box(CONSOLE_X0, CONSOLE_X1, 0.12, 0.73, CONSOLE_Z0, CONSOLE_Z1),
                        col_box(-0.45, 0.05, -SLEW_Y, 1.0, 1.52, 1.68))
    rail_col = mk.merge(*[col_box(1.42 * math.cos(a) - 0.08, 1.42 * math.cos(a) + 0.08, 0.14, 1.08,
                                  1.42 * math.sin(a) - 0.08, 1.42 * math.sin(a) + 0.08) for a in
                          [a * DEG for a in range(-118, 72, 19)]])
    hook_top = (cx, ty - CABLE_L, 0.0)
    levers = []
    for name, (piv, knob) in CRANE_LEVERS.items():
        levers += [(f"Move_Lever_{name}", _lever(knob), "Move_Slew", piv, None, True),
                   (f"Col_Lever_{name}", _lever_col(), f"Move_Lever_{name}", (0, 0, 0), None, False)]
        levers += _poses(f"Lever_{name}", "Move_Slew", piv, [("Neutral", None, None), ("Forward", mk.rot_z(-30 * DEG), None),
                                                              ("Back", mk.rot_z(30 * DEG), None)])
    nodes = [("Base", mk.merge(*base), None, (0, 0, 0), None, True),
             ("Col_Main", mk.merge(cyl(1.25, 0.60, 8, 0.0, COL).transform(t=(0, 0.30, 0)),
                                   cyl(0.50, 1.65, 10, 0.0, COL).transform(t=(0, 1.40, 0))), None, (0, 0, 0), None, False),
             ("Move_Slew", mk.merge(*top), None, (0, SLEW_Y, 0), None, True),
             ("Col_Slew", slew_col, "Move_Slew", (0, 0, 0), None, False),
             ("Col_Railing", rail_col, "Move_Slew", (0, 0, 0), None, False),
             ("Col_Jib", jib_col, "Move_Slew", (0, 0, 0), None, False),
             ("Point_Operator", None, "Move_Slew", (0.42, 0.14, -0.72), None, True),
             ("Cable", cable, "Move_Slew", (cx, ty, 0.0), None, True),
             ("Move_Hook", hook, "Move_Slew", hook_top, None, True),
             ("Col_Hook", col_box(-0.18, 0.32, -0.92, 0.0, -0.14, 0.14), "Move_Hook", (0, 0, 0), None, False),
             ("Point_HookTip", None, "Move_Hook", (0.15, -0.86, 0.0), None, True)] + levers
    nodes += _poses("Hook", "Move_Slew", hook_top, [("Top", None, (cx, ty - 1.0, 0.0)),
                                                     ("Bottom", None, (cx, -SLEW_Y + 1.06, 0.0))])
    return nodes


ASSETS = {
    "Yard_WaterTower": (water_tower_nodes, 160, 0.30),
    "Yard_HoseTap": (hose_tap_nodes, 900, 0.10),
    "Yard_OilPump": (oil_pump_nodes, 900, 0.10),
    "Yard_HoseSegment": (hose_segment_nodes, 900, 0.05),
    "Yard_Crane": (crane_nodes, 160, 0.30),
}
# =================================================================== lading met hijslus (#238)
RING_R, RING_T = 0.12, 0.03


def _sling(anchors, ring_y, mat="M_Stn_Sack"):
    """Stroppen van de ankerpunten naar de onderkant van een staande gele ring; geeft (mesh, ring_mesh, ring_col)."""
    parts = []
    bottom = (0.0, ring_y - RING_R + 0.01, 0.0)
    for a in anchors:
        parts.append(capsule(a, bottom, 0.022, seg=6, rings=1, mat=mat))
        parts.append(mk.torus(0.045, 0.012, 10, 5, mat="M_Stn_Yellow").transform(t=a))     # sluiting op het anker
    ring = mk.torus(RING_R, RING_T, 18, 7, mat="M_Stn_Yellow").transform(R=mk.rot_x(math.pi / 2), t=(0, ring_y, 0))
    knot = ball(0.05, mat, 10, 6).transform(t=(0.0, ring_y - RING_R - 0.015, 0.0))
    col = col_box(-RING_R - 0.03, RING_R + 0.03, ring_y - RING_R - 0.05, ring_y + RING_R + 0.03, -0.05, 0.05)
    return mk.merge(*parts, knot), ring, col


def _cargo(body, col, anchors, ring_y):
    sling, ring, ring_col = _sling(anchors, ring_y)
    return [("Cargo", mk.merge(body, sling, ring), None, (0, 0, 0), None, True),
            ("Col_Main", col, None, (0, 0, 0), None, False),
            ("Col_Loop", ring_col, None, (0, 0, 0), None, False),
            ("Point_Loop", None, None, (0.0, ring_y, 0.0), None, True)]


def cargo_crate_nodes():
    import station_props as props
    s = 1.0
    body, col = props.crate(s)
    straps = [rbox(-s / 2 - 0.03, s / 2 + 0.03, -0.004, s + 0.025, z - 0.04, z + 0.04, 0.01, "M_Stn_Yellow")
              for z in (-0.22, 0.22)]
    anchors = [(sx * 0.40, s + 0.02, sz * 0.40) for sx in (-1, 1) for sz in (-1, 1)]
    return _cargo(mk.merge(body, *straps), col, anchors, s + 0.62)


def cargo_barrels_nodes():
    import station_props as props
    parts = []
    for z in (-0.40, 0.0, 0.40):                                         # pallet: drie balken en dekplanken
        parts.append(rbox(-0.60, 0.60, 0.0, 0.10, z - 0.06, z + 0.06, 0.015, "M_Stn_TimberDark"))
    for k in range(7):
        x = -0.54 + k * 0.18
        parts.append(rbox(x - 0.075, x + 0.075, 0.10, 0.14, -0.50, 0.50, 0.01, "M_Stn_WoodLight"))
    brl, _ = props.barrel(0.80, 0.25)
    for (x, z) in ((-0.28, -0.24), (0.28, -0.24), (-0.28, 0.24), (0.28, 0.24)):
        parts.append(brl.transform(t=(x, 0.145, z)))
    for y in (0.40, 0.72):                                               # gele spanband om de vier vaten
        parts.append(mk.prism(mk.chamfer_poly([(-0.55, -0.49), (0.55, -0.49), (0.55, 0.49), (-0.55, 0.49)], 0.18),
                              y - 0.03, y + 0.03, c=0.006, mat="M_Stn_Yellow").transform(R=mk.rot_x(-math.pi / 2)))
    col = mk.merge(col_box(-0.60, 0.60, 0.0, 0.14, -0.50, 0.50), col_box(-0.55, 0.55, 0.14, 0.95, -0.50, 0.50))
    anchors = [(sx * 0.56, 0.14, sz * 0.46) for sx in (-1, 1) for sz in (-1, 1)]
    return _cargo(mk.merge(*parts), col, anchors, 1.75)


def cargo_pipes_nodes():
    parts = []
    L, r = 2.4, 0.09
    centres = [(0.0, r), (2 * r, r), (-2 * r, r), (r, r + 1.732 * r), (-r, r + 1.732 * r), (0.0, r + 3.464 * r)]
    for (z, y) in centres:
        parts.append(cyl(r, L, 12, 0.012, "M_Stn_Navy", axis="x").transform(t=(0, y, z)))
        for sx in (-1, 1):                                               # donkere binnenkant aan de uiteinden
            parts.append(disc(r - 0.022, -0.004, 0.016, "M_Stn_Dark", 12, 0.0).transform(R=mk.rot_y(sx * math.pi / 2),
                                                                                        t=(sx * (L / 2 + 0.001), y, z)))
    top = r + 3.464 * r + r
    for x in (-0.75, 0.75):                                              # spanbanden met een oog bovenop
        parts.append(rbox(x - 0.045, x + 0.045, -0.006, top + 0.012, -3 * r - 0.012, 3 * r + 0.012, 0.012, "M_Stn_Yellow"))
    col = col_box(-L / 2, L / 2, 0.0, top, -3 * r, 3 * r)
    anchors = [(x, top + 0.04, 0.0) for x in (-0.75, 0.75)]
    return _cargo(mk.merge(*parts), col, anchors, top + 0.95)


PROPS = {"Prop_HoseNozzle": (hose_nozzle_nodes, 2400, 0.05),
         "Prop_CargoCrate": (cargo_crate_nodes, 900, 0.10),
         "Prop_CargoBarrels": (cargo_barrels_nodes, 900, 0.10),
         "Prop_CargoPipes": (cargo_pipes_nodes, 900, 0.10)}
