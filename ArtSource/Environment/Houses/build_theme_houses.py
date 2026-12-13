"""Huizen in twee thema's voor de decorkit: sneeuw (winterlevels) en woestijn (levels 6-7).
Zelfde chunky low-poly stijl als de dorpshuizen (nature_v5) en de woestijnkit: zachte, ronde volumes, kleuren alleen
uit palette.json (bestaande materialen, plus vier nieuwe op bestaande ramps). Alles is een gesloten volume; onderdelen
steken in elkaar of liggen minstens 1 cm vóór het vlak eronder (geen z-fighting). Pivot midden-onder, Y omhoog,
voorkant (deur) +Z, 1 unit = 1 m. Puur decor: geen netwerkstate.

  Houses/  House_Snow_Chalet_01      chalet: stenen onderbouw, houten bovenverdieping, balkon, dak vol sneeuw
           House_Snow_MountainHut_01 berghut: dikke stenen muren, steil sneeuwdak, afdakje met lantaarn, ski's
           House_Snow_AFrame_01      A-frame: dak tot bijna op de grond, driehoekig raam, veranda, kachelpijp
           House_Desert_Adobe_01     lemen pueblohuis met plat dak, uitstekende balken (viga's), ladder en oven
           House_Desert_Dome_01      gewit koepelhuis met aanbouw, boogdeur en boogramen
           House_Desert_Awning_01    lemen huis met gestreepte luifel, waterkruik op een bok, bankje en waterton
           House_Desert_Cantina_01   Mexicaanse cantina: pannendak dat over een arcade doorloopt, tralies, chilislinger
           House_Desert_Saloon_01    western saloon: getrapte valse voorgevel, plankenstoep, klapdeurtjes, vaten
           House_Desert_Ranch_01     country ranchhuis: golfplaat dak, lange veranda, schommelstoel, wagenwiel
(De bestaande blokhut Winter/Cabin_01 uit nature_v3 hoort er ook bij; daarom hier geen tweede blokhut.)

Het manifest HousesKit.json geeft per huis een eenvoudige botsbox (alleen de muren, niet de dakoverstek), in
modelcoördinaten (de FBX-import spiegelt X; ThemeHousePrefabs zet dat om).

Gebruik:  python ArtSource/Environment/Houses/build_theme_houses.py [naamfilter ...]
"""
import json
import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ENV = os.path.abspath(os.path.join(HERE, ".."))
sys.path.insert(0, ENV)
sys.path.insert(0, os.path.join(ENV, "Desert"))
import build_environment_kit as env  # noqa: E402
from build_environment_kit import mk, unity_assets, ROOT, R, MAT_DIR, MODEL_DIR  # noqa: E402
import build_desert_kit as desert  # noqa: E402
from nature_v3 import blob, lathe, limb  # noqa: E402

EXP_DIR = os.path.join(ROOT, "ArtSource", "Exports", "Environment", "Houses")
HOUSE_DIR = MODEL_DIR + "/Houses"

# nieuw, op bestaande ramps (de rest komt uit de natuur- en woestijnkit)
MATERIALS = {
    "M_Env_Adobe": (R["cliff"][3], R["cliff"], 0.05, 0.04, {"cells": 0.6, "cellSize": 0.9, "rim": 0.22}),
    "M_Env_AdobeLight": (R["scarf_cream"][2], R["scarf_cream"], 0.05, 0.02, {"cells": 0.6, "cellSize": 0.9, "rim": 0.22}),
    "M_Env_DoorTeal": (R["backpack_teal"][3], R["backpack_teal"], 0.05, 0.10, {"cells": 0.2, "cellSize": 0.4}),
    "M_Env_Awning": (R["shirt_coral"][2], R["shirt_coral"], 0.05, 0.05, {"cells": 0.2, "cellSize": 0.6}),
    # donker huishout op de grijsbruine gs_wood-ramp: interior_wood (M_Env_PlankDark) loopt naar oranje en vloekt met sneeuw en steen
    "M_Env_HouseTimberDark": (R["gs_wood"][0], R["gs_wood"], 0.05, -0.24, {"cells": 0.4, "cellSize": 0.5}),
}

SNOW, ICE, LOG, PLANK, WOOD = "M_Env_SnowSoft", "M_Env_Ice", "M_Env_Log", "M_Env_HouseTimberDark", "M_Env_HouseTimber"
STONE, STONE_DARK, LIT, SHUTTER = "M_Env_RuinStone", "M_Env_RuinStoneDark", "M_Env_Window", "M_Env_ShutterRed"
ADOBE, TIMBER, TIMBER_DARK, HOLE, CLAY = "M_Env_Adobe", "M_Env_Timber", "M_Env_TimberDark", "M_Env_Opening", "M_Env_RoofTile"


# ------------------------------------------------------------------ helpers
def box(x0, x1, y0, y1, z0, z1, mat, r=0.03, div=1, soft=False):
    """Blok tussen twee hoeken. soft: rondom afgerond (muren, sneeuw); anders een prisma met afgeschuinde voor- en
    achterrand (kozijnen, luiken, planken: een kwart van de driehoeken)."""
    sx, sy, sz = x1 - x0, y1 - y0, z1 - z0
    r = min(r, sx * 0.3, sy * 0.3, sz * 0.3)
    c = ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)
    if soft or div > 1:
        return mk.rounded_box(sx, sy, sz, r, div, mat=mat).transform(t=c)
    hx, hy = sx / 2, sy / 2
    return mk.prism([(-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy)], -sz / 2, sz / 2, r, mat=mat).transform(t=c)


def on_wall(m, side, u, y, half):
    """Onderdeel dat lokaal naar +Z kijkt (wandvlak z=0) op een gevel zetten: side = '+z', '-z', '+x' of '-x',
    u = positie langs de gevel (van links naar rechts gezien vanaf buiten), half = halve diepte/breedte van het blok."""
    rot = {"+z": 0.0, "-z": math.pi, "+x": math.pi / 2, "-x": -math.pi / 2}[side]
    Ry = mk.rot_y(rot)
    return m.transform(R=Ry, t=Ry @ np.array([u, y, half]))


def window(w, h, lit=LIT, frame=PLANK, shutters=None, snow=False):
    """Raam met dik kozijn, kruisroede, dorpel en eventueel luiken en een sneeuwrandje op de dorpel (lokaal naar +Z,
    midden van het glas in de oorsprong, wandvlak z=0)."""
    fw = 0.09
    parts = [box(-w / 2, w / 2, -h / 2, h / 2, -0.08, 0.02, lit, 0.015),
             mk.frame_ring(-w / 2, w / 2, -h / 2, h / 2, fw, -0.06, 0.07, 0.02, mat=frame),
             box(-0.025, 0.025, -h / 2 - 0.03, h / 2 + 0.03, -0.06, 0.045, frame, 0.01),
             box(-w / 2 - 0.03, w / 2 + 0.03, -0.025, 0.025, -0.06, 0.035, frame, 0.01)]
    sill_top = -h / 2 - fw + 0.02
    parts.append(box(-w / 2 - 0.16, w / 2 + 0.16, sill_top - 0.08, sill_top, -0.05, 0.16, frame, 0.02))
    if snow:
        parts.append(box(-w / 2 - 0.12, w / 2 + 0.12, sill_top - 0.03, sill_top + 0.05, -0.02, 0.15, SNOW, 0.03, soft=True))
    if shutters:
        sw = w / 2 + 0.04
        for s in (-1, 1):
            x0 = s * (w / 2 + fw + 0.02)
            parts.append(box(min(x0, x0 + s * sw), max(x0, x0 + s * sw), -h / 2 - 0.04, h / 2 + 0.04, -0.04, 0.055, shutters, 0.02))
            parts.append(box(min(x0, x0 + s * sw) + 0.06, max(x0, x0 + s * sw) - 0.06, -0.035, 0.035, -0.04, 0.075, frame, 0.01))
    return mk.merge(*parts)


def plank_door(w, h, mat=PLANK, frame=WOOD, pane=None):
    """Plankendeur met kozijn (U-vorm), twee dwarsregels, knop en eventueel een raampje (lokaal naar +Z, onderkant y=0)."""
    parts = [box(-w / 2, w / 2, 0.0, h, -0.08, 0.03, mat, 0.02),
             mk.frame_ring(-w / 2, w / 2, 0.0, h, 0.1, -0.06, 0.08, 0.02, mat=frame, open_bottom=True)]
    for y in (h * 0.22, h * 0.7):
        parts.append(box(-w / 2 + 0.06, w / 2 - 0.06, y - 0.05, y + 0.05, -0.04, 0.055, frame, 0.015))
    parts.append(mk.ellipsoid(0.045, 0.045, 0.04, 6, 4, mat="M_Env_Brass").transform(t=(w * 0.32, h * 0.47, 0.05)))
    if pane:
        parts.append(box(-0.18, 0.18, h * 0.76, h * 0.9, -0.08, 0.045, pane, 0.015))
    return mk.merge(*parts)


def slab_on_slope(s, run, pitch, ridge_y, x_ridge, length, th, mat, r, lift=0.0, extra=0.0, soft=False):
    """Dakplaat aan kant s (+1 = +X) met de onderkant op de lijn y = ridge_y - |x| * tan(pitch), van x_ridge tot run
    (horizontaal), lengte langs Z. extra: verlenging voorbij de nok."""
    L = (run - x_ridge) / math.cos(pitch) + extra
    m = box(-L / 2, L / 2, 0.0, th, -length / 2, length / 2, mat, r, soft=soft)
    m = m.transform(R=mk.rot_z(-s * pitch))
    xm = s * (x_ridge + run) / 2 - s * extra / 2 * math.cos(pitch)
    ym = ridge_y - abs(xm) * math.tan(pitch) + lift
    return m.transform(t=(xm, ym, 0.0))


def watertight(mesh):
    """Elke gerichte rand komt precies één keer voor en zijn tegenrand ook: gesloten en consistent gewonden."""
    E = {}
    for f in mesh.F:
        for k in range(len(f)):
            e = (f[k], f[(k + 1) % len(f)])
            E[e] = E.get(e, 0) + 1
    double = sum(1 for c in E.values() if c > 1)
    open_ = sum(1 for (a, b) in E if (b, a) not in E)
    return open_, double


def snow_roof(rng, W, D, H, pitch, eave=0.75, gable=0.75, snow=0.58, icicles=True, roll=0.27, roof=PLANK, trim=PLANK,
              ribs=None, ridge_cap=None):
    """Zadeldak met de nok langs Z (halve breedte W, halve lengte D, muurhoogte H): twee dakplaten met windveren,
    daarop een dikke, bolle sneeuwlaag, een sneeuwrol over de dakrand met ijspegels en een rol op de nok (snow=0: geen
    sneeuw). ribs = (straal, steek, materiaal): ribbels langs de helling (golfplaat, holle pannen). Geeft (onderdelen, nokhoogte)."""
    ridge = H + W * math.tan(pitch)
    run, length = W + eave, 2 * D + 2 * gable
    parts = []
    for z in (-length / 2 + 0.09, length / 2 - 0.09):        # windveer langs de gevelrand, onder de dakplaat
        for s in (-1, 1):
            parts.append(slab_on_slope(s, run - 0.1, pitch, ridge, 0.0, 0.1, 0.2, trim, 0.02, lift=-0.14, extra=0.1)
                         .transform(t=(0, 0, z + s * 0.008)))
    for s in (-1, 1):
        d = 0.015 * s                       # de platen kruisen bij de nok: verschillende lengtes, geen gedeelde kopvlakken
        parts.append(slab_on_slope(s, run, pitch, ridge, 0.0, length + d, 0.16, roof, 0.04, lift=0.0, extra=0.12, soft=True))
        if ribs:
            parts += slope_ribs(s, run, pitch, ridge, length, 0.16, *ribs)
        if snow <= 0:
            continue
        parts.append(slab_on_slope(s, run + 0.06, pitch, ridge, 0.0, length + 0.06 + d, snow, SNOW, min(0.22, snow * 0.4),
                                   lift=0.12, extra=0.2, soft=True))
        ex = s * (run + 0.02)
        ey = ridge - (run + 0.02) * math.tan(pitch) + roll + 0.03
        parts.append(mk.cylinder(roll, length + 0.1, 10, roll * 0.37, mat=SNOW, axis="z").transform(t=(ex, ey, 0.0)))
        for z in np.arange(-length / 2 + 0.3, length / 2 - 0.2, 0.42) if icicles else ():   # ijspegels onder de sneeuwrol
            h = rng.uniform(0.18, 0.42)
            icicle = lathe([(0.0, 0.05), (0.06, 0.05), (0.045, -h * 0.4), (0.0, -h)], 5, ICE)
            parts.append(icicle.transform(t=(ex + s * rng.uniform(-0.04, 0.02), ey - roll * 0.75, z + rng.uniform(-0.08, 0.08))))
    if snow > 0:
        top = 0.12 + snow / math.cos(pitch)
        parts.append(mk.cylinder(0.3, length + 0.12, 10, 0.12, mat=SNOW, axis="z").transform(t=(0.0, ridge + top - 0.2, 0.0)))
    elif ridge_cap:
        parts.append(mk.cylinder(0.13, length + 0.04, 8, 0.04, mat=ridge_cap, axis="z").transform(t=(0.0, ridge + 0.17, 0.0)))
    return parts, ridge


def slope_ribs(s, run, pitch, ridge, length, th, r, step, mat, x0=0.1, z_margin=0.12):
    """Ribbels langs de helling op de bovenkant van een dakplaat (dikte th) aan kant s: golfplaat of holle pannen."""
    run -= 0.03                          # 3 cm voor de dakrand: geen gedeeld kopvlak met de plaat
    L = (run - x0) / math.cos(pitch)
    n = np.array([s * math.sin(pitch), math.cos(pitch), 0.0])
    xm = s * (run + x0) / 2
    c = np.array([xm, ridge - abs(xm) * math.tan(pitch), 0.0]) + n * (th - r * 0.35)
    out = []
    for z in np.arange(-length / 2 + z_margin, length / 2 - z_margin + 1e-6, step):
        out.append(mk.cylinder(r, L, 6, 0.0, mat=mat, axis="x").transform(R=mk.rot_z(-s * pitch), t=(c[0], c[1], z)))
    return out


def clapboard(side, half, span, y0, y1, openings, mat, step=0.3, h=0.07):
    """Liggende latten op een gevel (lokaal naar +Z, wandvlak z=0), van -span tot span, met gaten voor ramen en deuren:
    openings = [(u, halve breedte, y_onder, y_boven)]. Latten liggen 3 cm vóór het vlak (glas ligt op 2 cm)."""
    out = []
    for y in np.arange(y0, y1, step):
        cuts = sorted((u - hw, u + hw) for (u, hw, a, b) in openings if a - h < y < b + h)
        x = -span
        for c0, c1 in cuts + [(span, span)]:
            if c0 - x > 0.15:
                out.append(box(x, c0, y - h / 2, y + h / 2, -0.03, 0.03, mat, 0.012))
            x = max(x, c1)
    return [on_wall(m, side, 0.0, 0.0, half) for m in out]


def barrel(x, z, mat=TIMBER, h=0.85, r=0.33):
    parts = [lathe([(0.0, 0.0), (r * 0.88, 0.0), (r * 1.06, h / 2), (r * 0.88, h), (0.0, h)], 12, mat).transform(t=(x, -0.02, z))]
    for y, rr in ((h * 0.18, r * 0.99), (h * 0.8, r * 1.0)):
        parts.append(mk.torus(rr, 0.022, 14, 4, mat="M_Env_IronBand").transform(t=(x, y, z)))
    return parts


def snow_drifts(rng, spots):
    """Half ingegraven sneeuwhopen: (x, z, rx, ry, rz)."""
    return [blob(rx, ry, rz, rng, 0.08, seg=9, rings=4, mat=SNOW).transform(t=(x, -0.12, z))
            for (x, z, rx, ry, rz) in spots]


def turned(mesh, cols):
    """Draai een huis dat met de voorkant naar +X gebouwd is een kwartslag, zodat de voorkant naar +Z wijst."""
    Rq = mk.rot_y(-math.pi / 2)
    out = []
    for c in cols:
        x, y, z = c["center"]
        sx, sy, sz = c["size"]
        out.append({"center": list(Rq @ np.array([x, y, z])), "size": [sz, sy, sx]})
    return mesh.transform(R=Rq), out


# ------------------------------------------------------------------ sneeuw
def chalet(rng):
    """Chalet: stenen onderbouw, houten bovenverdieping die iets overstekt, laag zadeldak (nok langs Z, gevel naar
    voren) met een dikke laag sneeuw, ijspegels, balkon onder de gevel, schoorsteen en brandhout."""
    Ws, Ds, Hs = 2.7, 2.5, 2.55             # halve breedte/diepte stenen onderbouw, hoogte
    Wt, Dt, Ht = 2.8, 2.6, 4.8              # houten verdieping (10 cm overstek)
    pitch = math.radians(27)
    ridge = Ht + Wt * math.tan(pitch)
    parts = [box(-Ws, Ws, -0.3, Hs, -Ds, Ds, STONE, 0.08, soft=True),
             box(-Wt, Wt, Hs - 0.05, Ht, -Dt, Dt, WOOD, 0.06, soft=True),
             box(-Wt - 0.06, Wt + 0.06, Hs - 0.1, Hs + 0.08, -Dt - 0.06, Dt + 0.06, PLANK, 0.03),
             box(-Wt - 0.05, Wt + 0.05, Ht - 0.08, Ht + 0.08, -Dt - 0.05, Dt + 0.05, PLANK, 0.03)]
    gable = mk.prism([(-Wt + 0.02, Ht), (Wt - 0.02, Ht), (0.0, ridge + 0.04)], -Dt, Dt, 0.03, mat=WOOD)
    parts.append(gable)
    roof, ridge = snow_roof(rng, Wt, Dt, Ht, pitch)
    parts += roof
    # schoorsteen door het dak (achter, rechts) met sneeuwkap
    cx, cz, top = 1.35, -1.1, ridge + 1.0
    parts.append(box(cx - 0.3, cx + 0.3, ridge - 1.2, top, cz - 0.3, cz + 0.3, STONE_DARK, 0.05, soft=True))
    parts.append(box(cx - 0.37, cx + 0.37, top - 0.06, top + 0.08, cz - 0.37, cz + 0.37, STONE, 0.04))
    parts.append(blob(0.34, 0.14, 0.34, rng, 0.06, seg=8, rings=4, mat=SNOW).transform(t=(cx, top + 0.1, cz)))
    # balkon onder de gevel, op twee schoren
    bz0, bz1, by = Dt, Dt + 0.95, Hs + 0.1
    parts.append(box(-2.2, 2.2, by, by + 0.14, bz0 - 0.1, bz1, PLANK, 0.03))
    for x in (-1.9, 1.9):
        parts.append(desert.beam((x, by - 0.7, Ds - 0.02), (x, by + 0.02, bz1 - 0.2), 0.14, PLANK))
    rail_y = by + 0.95
    for x in np.linspace(-2.1, 2.1, 5):
        parts.append(box(x - 0.06, x + 0.06, by + 0.1, rail_y, bz1 - 0.17, bz1 - 0.05, PLANK, 0.02))
    for x in np.linspace(-1.95, 1.95, 21):
        if min(abs(x - p) for p in np.linspace(-2.1, 2.1, 5)) > 0.1:
            parts.append(box(x - 0.055, x + 0.055, by + 0.12, rail_y - 0.08, bz1 - 0.15, bz1 - 0.09, LOG, 0.015))
    for s in (-1, 1):
        parts.append(box(s * 2.1 - 0.05, s * 2.1 + 0.05, by + 0.1, rail_y - 0.06, bz0, bz1 - 0.12, PLANK, 0.02))
    parts.append(box(-2.2, 2.2, rail_y - 0.04, rail_y + 0.06, bz1 - 0.2, bz1 - 0.02, PLANK, 0.02))
    parts.append(box(-2.16, 2.16, rail_y + 0.03, rail_y + 0.14, bz1 - 0.21, bz1 - 0.01, SNOW, 0.045, soft=True))
    # ramen en deuren
    parts.append(on_wall(plank_door(1.05, 2.05, pane=LIT), "+z", 0.0, 0.0, Ds))
    parts.append(box(-0.85, 0.85, -0.3, 0.05, Ds - 0.1, Ds + 0.5, STONE_DARK, 0.04))           # stoep
    parts.append(on_wall(plank_door(0.95, 1.8, mat=WOOD, frame=PLANK, pane=LIT), "+z", 0.0, Hs + 0.24, Dt))
    for u in (-1.75, 1.75):
        parts.append(on_wall(window(0.7, 0.8, shutters=SHUTTER, snow=True), "+z", u, 1.45, Ds))
        parts.append(on_wall(window(0.65, 0.75, shutters=SHUTTER), "+z", u, 3.75, Dt))
        parts.append(on_wall(window(0.7, 0.8, shutters=SHUTTER, snow=True), "-z", u, 1.45, Ds))
        parts.append(on_wall(window(0.65, 0.75, shutters=SHUTTER), "-z", u, 3.75, Dt))
    parts.append(on_wall(window(0.45, 0.5), "+z", 0.0, Ht + 0.72, Dt))
    parts.append(on_wall(window(0.45, 0.5), "-z", 0.0, Ht + 0.72, Dt))
    for side in ("+x", "-x"):
        for u in (-1.1, 1.1):
            parts.append(on_wall(window(0.7, 0.8, shutters=SHUTTER, snow=True), side, u, 1.45, Ws))
            parts.append(on_wall(window(0.65, 0.75, shutters=SHUTTER), side, u, 3.75, Wt))
    # brandhout onder de dakrand (-X) en sneeuwhopen tegen de muren
    for k in range(3):
        for j in range(4 - k):
            z = -1.6 + j * 0.3 + k * 0.15
            parts.append(mk.cylinder(0.14, 0.62, 7, 0.02, mat=LOG, axis="x")
                         .transform(R=mk.rot_x(rng.uniform(0, 1)), t=(-Ws - 0.3, 0.12 + k * 0.25, z)))
    parts += snow_drifts(rng, ((-Ws - 0.2, 1.4, 0.7, 0.5, 0.9), (Ws + 0.1, 0.3, 0.8, 0.45, 1.3), (Ws + 0.2, -1.9, 0.6, 0.35, 0.7),
                               (-1.7, Ds + 0.15, 0.85, 0.4, 0.55), (1.8, Ds + 0.15, 0.8, 0.38, 0.5), (0.2, -Ds - 0.1, 1.4, 0.4, 0.6)))
    walls = {"center": [0.0, ridge / 2, 0.0], "size": [2 * Wt, ridge, 2 * Dt]}
    return mk.merge(*parts), [walls]


def mountain_hut(rng, snow=True):
    """Berghut (Almhütte): lage stenen muren, steil zadeldak met de gevel naar voren (+Z) dat ver overstekt en op twee
    palen een overdekte veranda vormt; houten gevel met staande latten en een rond raampje, bank onder het raam en lantaarn bij
    de deur, bloembakken onder de luiken, schoorsteen en brandhout onder het achteroverstek.
    snow=True: dikke sneeuw, ijspegels, ski's en sneeuwhopen; snow=False: dakplanken met ribbels en stenen op het
    dak, geraniums en bloempotten."""
    W, D, H = 2.2, 2.4, 2.3
    pitch = math.radians(42)
    t = math.tan(pitch)
    shutter = "M_Env_ShutterBlue" if snow else SHUTTER
    parts = [box(-W, W, -0.3, H, -D, D, STONE, 0.1, soft=True),
             box(-W - 0.08, W + 0.08, -0.32, 0.32, -D - 0.08, D + 0.08, STONE_DARK, 0.06, soft=True),
             box(-W - 0.06, W + 0.06, H - 0.12, H + 0.06, -D - 0.06, D + 0.06, PLANK, 0.03)]
    if snow:
        roof, ridge = snow_roof(rng, W, D, H, pitch, eave=0.5, gable=1.35, snow=0.45, roll=0.22)
    else:
        roof, ridge = snow_roof(rng, W, D, H, pitch, eave=0.5, gable=1.35, snow=0, ribs=(0.045, 0.34, WOOD))
    parts += roof
    parts.append(mk.prism([(-W + 0.02, H + 0.06), (W - 0.02, H + 0.06), (0.0, ridge + 0.04)], -D, D, 0.03, mat=WOOD))
    # gevels: staande latten rond een rond raampje (voor) of een klein raam (achter)
    for side in ("+z", "-z"):
        for x in np.arange(-W + 0.3, W - 0.2, 0.27):
            y1 = ridge - abs(x) * t - 0.22 - 0.135 * t
            lo, hi = (H + 0.62, H + 1.33) if abs(x) < 0.42 else (None, None)
            for ya, yb in ((H + 0.16, y1),) if lo is None else ((H + 0.16, lo), (hi, y1)):
                if yb - ya > 0.15:
                    parts.append(on_wall(box(x - 0.05, x + 0.05, ya, yb, 0.0, 0.04, PLANK, 0.012), side, 0.0, 0.0, D))
        parts.append(on_wall(window(0.42, 0.45), side, 0.0, H + 0.98, D + 0.02))
    # veranda: plankenvloer, trapje, twee palen met een dwarsbalk onder het gevel-overstek
    pz0, pz1 = D, D + 1.3
    parts.append(box(-W + 0.1, W - 0.1, -0.2, 0.18, pz0 - 0.02, pz1, PLANK, 0.03))
    parts.append(box(-0.75, 0.75, -0.2, 0.05, pz1, pz1 + 0.4, STONE_DARK, 0.04))
    for x in (-W + 0.32, W - 0.32):
        top = ridge - abs(x) * t - 0.02
        parts.append(box(x - 0.1, x + 0.1, 0.16, top, pz1 - 0.3, pz1 - 0.1, PLANK, 0.025))
        parts.append(desert.beam((x, H - 0.45, pz1 - 0.2), (x * 0.6, H + 0.04, pz1 - 0.8), 0.09, PLANK, 0.015))
    parts.append(box(-W + 0.2, W - 0.2, H - 0.2, H + 0.02, pz1 - 0.29, pz1 - 0.11, PLANK, 0.025))
    parts.append(on_wall(plank_door(0.95, 1.9, mat=WOOD, frame=PLANK, pane=LIT), "+z", 0.0, 0.2, D + 0.012))
    lantern = [box(-0.03, 0.03, -0.03, 0.03, -0.02, 0.22, "M_Env_IronBand", 0.01),
               box(-0.09, 0.09, -0.26, 0.0, 0.14, 0.32, "M_Env_IronBand", 0.02),
               box(-0.065, 0.065, -0.235, -0.025, 0.12, 0.34, "M_Env_Lantern", 0.015),
               lathe([(0.0, 0.0), (0.13, 0.0), (0.0, 0.1)], 4, "M_Env_IronBand", phase=math.pi / 4).transform(t=(0, -0.005, 0.23))]
    parts.append(on_wall(mk.merge(*lantern), "+z", -0.75, 2.05, D))
    bench = [box(0.0, 1.1, 0.42, 0.5, 0.05, 0.45, WOOD, 0.02)]          # bank onder het rechterraam, muur als leuning
    for x in (0.1, 1.0):
        for z in (0.1, 0.38):
            bench.append(box(x - 0.04, x + 0.04, 0.0, 0.42, z - 0.035, z + 0.035, PLANK, 0.012))
    parts.append(on_wall(mk.merge(*bench), "+z", 0.9, 0.18, D + 0.01))
    # ramen met luiken en bloembakken
    def flower_box(w):
        fb = [box(-w / 2, w / 2, -0.24, 0.0, 0.02, 0.3, PLANK, 0.02)]
        if snow:
            fb.append(box(-w / 2 + 0.02, w / 2 - 0.02, -0.03, 0.08, 0.04, 0.28, SNOW, 0.035, soft=True))
            return mk.merge(*fb)
        fb.append(blob(w / 2, 0.12, 0.14, rng, 0.1, seg=8, rings=4, mat="M_Env_Bush").transform(t=(0, 0.02, 0.16)))
        for k in range(7):
            fb.append(blob(0.06, 0.055, 0.06, rng, 0.05, seg=5, rings=3, mat="M_Env_CactusFlower")
                      .transform(t=(-w / 2 + 0.1 + k * (w - 0.2) / 6, 0.12 + 0.04 * (k % 2), 0.12 + 0.07 * (k % 2))))
        return mk.merge(*fb)
    wins = [("+z", -1.45), ("+z", 1.45), ("-z", -1.1), ("-z", 1.1), ("+x", -0.8), ("+x", 0.8), ("-x", 0.0)]
    for side, u in wins:
        half = D if "z" in side else W
        parts.append(on_wall(window(0.6, 0.7, shutters=shutter, snow=snow), side, u, 1.35, half))
        if (side, u) != ("+z", 1.45) and (side == "+z" or not snow):
            parts.append(on_wall(flower_box(0.86), side, u, 0.78, half))
    # schoorsteen
    cx, cz, top = -1.0, -1.0, ridge + 0.55
    parts.append(box(cx - 0.3, cx + 0.3, ridge - 1.5, top, cz - 0.3, cz + 0.3, STONE_DARK, 0.05, soft=True))
    parts.append(box(cx - 0.36, cx + 0.36, top - 0.06, top + 0.07, cz - 0.36, cz + 0.36, STONE, 0.04))
    if snow:
        parts.append(blob(0.32, 0.13, 0.32, rng, 0.06, seg=8, rings=4, mat=SNOW).transform(t=(cx, top + 0.09, cz)))
    # brandhout onder het achteroverstek
    for k in range(3):
        for j in range(6 - k):
            x = -1.0 + j * 0.3 + k * 0.15
            parts.append(mk.cylinder(0.14, 0.62, 7, 0.02, mat=LOG, axis="z")
                         .transform(R=mk.rot_z(rng.uniform(0, 1)), t=(x, 0.12 + k * 0.25, -D - 0.45)))
    if snow:
        skis = []
        for u, mat in ((1.75, "M_Env_ShutterRed"), (1.95, "M_Env_ShutterRed")):
            ski = mk.merge(box(-0.045, 0.045, 0.0, 1.7, -0.015, 0.015, mat, 0.008),
                           box(-0.028, 0.028, 1.6, 1.78, -0.015, 0.04, mat, 0.008))
            skis.append(ski.transform(R=mk.rot_x(-0.2), t=(u, 0.0, 0.42)))
        for u, yb in ((2.2, 0.14), (2.32, 0.18)):
            skis.append(limb((u, 0.0, 0.36), (u, 1.4, 0.05), 0.018, 0.015, "M_Env_IronBand", 5))
            skis.append(mk.cylinder(0.07, 0.015, 8, 0.0, mat="M_Env_IronBand", axis="y").transform(t=(u, yb, 0.36 - yb * 0.22)))
        parts.append(on_wall(mk.merge(*skis), "+x", -0.6, -0.05, W))
        parts += snow_drifts(rng, ((W + 0.15, -1.4, 0.7, 0.42, 0.8), (-W - 0.1, 1.2, 0.8, 0.5, 1.0),
                                   (-W - 0.15, -1.5, 0.6, 0.4, 0.7), (-1.6, pz1 + 0.35, 0.8, 0.4, 0.6), (1.7, pz1 + 0.3, 0.7, 0.35, 0.5)))
    else:
        for s in (-1, 1):                                # stenen op het dak houden de planken vast
            for x, z in ((0.7, -1.9), (1.4, -0.4), (0.9, 1.1), (1.6, 2.6)):
                r = rng.uniform(0.16, 0.22)
                y = ridge - x * t + 0.16 / math.cos(pitch) + 0.045 + r * 0.5
                parts.append(blob(r, r * 0.75, r, rng, 0.1, seg=6, rings=4, mat=STONE).transform(t=(s * x, y, z + s * 0.3)))
        for x in (-0.9, 0.9):
            parts += flower_pot(rng, x, pz1 + 0.15, y=0.03, sc=0.9)
    walls = {"center": [0.0, ridge / 2, 0.0], "size": [2 * W, ridge, 2 * D]}
    porch = {"center": [0.0, 0.0, (pz0 + pz1) / 2], "size": [2 * W - 0.2, 0.36, pz1 - pz0]}
    return mk.merge(*parts), [walls, porch]


def a_frame(rng):
    """A-frame: steil dak (60 graden) tot bijna op de grond, houten voorgevel met een groot driehoekig raam, glazen
    deur, veranda met besneeuwde reling, kachelpijp en sneeuwhopen langs de dakranden."""
    W, D, H = 2.9, 2.8, 0.35
    pitch = math.radians(60)
    parts = [box(-W - 0.1, W + 0.1, -0.3, H, -D - 0.1, D + 0.1, STONE_DARK, 0.06, soft=True)]
    roof, ridge = snow_roof(rng, W, D, H, pitch, eave=0.3, gable=0.55, snow=0.3, icicles=False, roll=0.22)
    parts += roof
    parts.append(mk.prism([(-W + 0.02, H - 0.05), (W - 0.02, H - 0.05), (0.0, ridge + 0.04)], -D, D, 0.03, mat=WOOD))
    # voorgevel: deur, twee hoge ramen en een groot driehoekig raam
    parts.append(on_wall(plank_door(1.0, 2.05, mat=WOOD, frame=PLANK, pane=LIT), "+z", 0.0, H, D))
    for u in (-1.15, 1.15):
        parts.append(on_wall(window(0.5, 1.3, shutters=None), "+z", u, H + 1.15, D))
    tri = [(-1.15, 3.05), (1.15, 3.05), (0.0, 4.55)]
    parts.append(mk.prism(tri, D - 0.06, D + 0.02, 0.015, mat=LIT))
    for k, (a, b) in enumerate(((tri[0], tri[1]), (tri[1], tri[2]), (tri[2], tri[0]))):   # elk een cm verder: geen gedeelde voorvlakken
        pa, pb = np.array([a[0], a[1], D + 0.03 + 0.01 * k]), np.array([b[0], b[1], D + 0.03 + 0.01 * k])
        dirn = (pb - pa) / np.linalg.norm(pb - pa)
        parts.append(desert.beam(pa - dirn * 0.08, pb + dirn * 0.08, 0.11, PLANK, 0.02))
    parts.append(desert.beam((0.0, 3.05, D + 0.0), (0.0, 4.5, D + 0.0), 0.06, PLANK, 0.01))
    parts.append(box(-2.0, 2.0, 2.78, 2.9, D - 0.04, D + 0.06, PLANK, 0.02))
    parts.append(on_wall(window(0.5, 0.6), "-z", 0.0, 3.2, D))
    parts.append(on_wall(window(0.7, 0.8), "-z", 0.0, 1.5, D))
    # veranda met reling (opening voor het trapje in het midden)
    z0, z1, y = D - 0.1, D + 1.6, H - 0.1
    parts.append(box(-2.3, 2.3, y, y + 0.16, z0, z1, PLANK, 0.03))
    for x in (-2.15, 2.15):
        parts.append(box(x - 0.08, x + 0.08, -0.3, y + 0.02, z1 - 0.22, z1 - 0.06, PLANK, 0.02))
    rail = y + 0.16 + 0.85
    posts = (-2.2, -1.2, -0.6, 0.6, 1.2, 2.2)
    for x in posts:
        parts.append(box(x - 0.06, x + 0.06, y + 0.14, rail, z1 - 0.16, z1 - 0.04, PLANK, 0.02))
    for s in (-1, 1):
        parts.append(box(s * 2.2 - 0.05, s * 2.2 + 0.05, y + 0.14, rail - 0.06, z0 + 0.2, z1 - 0.1, LOG, 0.02))
        parts.append(box(s * 2.2 - 0.07, s * 2.2 + 0.07, rail - 0.04, rail + 0.06, z0 + 0.15, z1 - 0.19, PLANK, 0.02))
        parts.append(box(s * 2.2 - 0.065, s * 2.2 + 0.065, rail + 0.03, rail + 0.13, z0 + 0.17, z1 - 0.2, SNOW, 0.04, soft=True))
        x0, x1 = sorted((s * 0.6, s * 2.25))
        parts.append(box(x0, x1, rail - 0.04, rail + 0.06, z1 - 0.19, z1 - 0.01, PLANK, 0.02))
        parts.append(box(x0 + 0.03, x1 - 0.03, rail + 0.03, rail + 0.13, z1 - 0.2, z1 - 0.005, SNOW, 0.04, soft=True))
        for x in np.arange(min(x0, x1) + 0.2, max(x0, x1) - 0.1, 0.2):
            if min(abs(x - p) for p in posts) > 0.1:
                parts.append(box(x - 0.045, x + 0.045, y + 0.15, rail - 0.03, z1 - 0.14, z1 - 0.08, LOG, 0.012))
    for k in range(2):                                                        # trapje
        parts.append(box(-0.55, 0.55, -0.3 + k * 0.0, y - 0.04 - k * 0.15 - 0.05, z1 - 0.05 + k * 0.3, z1 + 0.28 + k * 0.3, PLANK, 0.02))
    # kachelpijp met kap en sneeuw
    px, pz = 1.15, -1.0
    ytop = ridge - abs(px) * math.tan(pitch) + 1.6
    parts.append(mk.cylinder(0.11, ytop - 2.0, 10, 0.0, mat="M_Env_IronBand", axis="y").transform(t=(px, (ytop + 2.0) / 2, pz)))
    parts.append(lathe([(0.0, 0.0), (0.24, 0.0), (0.0, 0.16)], 8, "M_Env_IronBand").transform(t=(px, ytop + 0.12, pz)))
    parts.append(blob(0.2, 0.08, 0.2, rng, 0.05, seg=7, rings=3, mat=SNOW).transform(t=(px, ytop + 0.26, pz)))
    for k in range(3):
        parts.append(mk.cylinder(0.035, 0.12, 6, 0.0, mat="M_Env_IronBand", axis="y").transform(t=(px + 0.08 * (k - 1), ytop + 0.07, pz)))
    parts += snow_drifts(rng, ((-W - 0.4, -1.6, 0.9, 0.55, 1.1), (-W - 0.35, 1.2, 0.8, 0.5, 1.0), (W + 0.4, -0.4, 0.9, 0.6, 1.4),
                               (W + 0.3, 2.0, 0.6, 0.4, 0.7), (-1.4, -D - 0.6, 1.0, 0.4, 0.6), (1.3, -D - 0.5, 0.8, 0.35, 0.5)))
    cols = [{"center": [0.0, 0.8, 0.0], "size": [2 * W + 0.2, 1.6, 2 * D]},
            {"center": [0.0, (1.6 + ridge) / 2, 0.0], "size": [2 * (W - 1.25 / math.tan(pitch) * 1.0), ridge - 1.6, 2 * D]}]
    return mk.merge(*parts), cols


# ------------------------------------------------------------------ woestijn
def adobe_house(rng):
    """Lemen pueblohuis: zacht afgeronde blokken met plat dak, een teruggezette bovenverdieping, uitstekende balken
    (viga's), turquoise deur, kleine donkere raampjes, ladder naar het dakterras, bankje, kruiken en een bolle oven."""
    W, D, H = 2.6, 2.2, 2.9
    parts = [box(-W, W, -0.25, H, -D, D, ADOBE, 0.24, div=2),
             box(-2.35, 0.35, H - 0.25, 5.1, -1.95, 0.55, ADOBE, 0.22, div=2)]
    for x in np.linspace(-2.15, 2.15, 8):                                   # viga's voor en achter
        for z0, z1 in ((D - 0.3, D + 0.38), (-D + 0.3, -D - 0.32)):
            parts.append(limb((x, H - 0.4, z0), (x + rng.uniform(-0.02, 0.02), H - 0.4, z1), 0.085, 0.08, TIMBER, 7))
    for x in np.linspace(-2.0, 0.0, 4):
        parts.append(limb((x, 4.8, 0.3), (x, 4.8, 0.88), 0.075, 0.07, TIMBER, 7))
    for z in (-1.6, 0.0, 0.8, 1.6):
        parts.append(limb((W - 0.3, H - 0.4, z), (W + 0.36, H - 0.4, z + rng.uniform(-0.02, 0.02)), 0.085, 0.08, TIMBER, 7))
    # deur met balk erboven
    dx = 0.95
    parts.append(on_wall(plank_door(0.95, 2.0, mat="M_Env_DoorTeal", frame=TIMBER_DARK), "+z", dx, 0.0, D))
    parts.append(box(dx - 0.78, dx + 0.78, 2.12, 2.34, D - 0.1, D + 0.16, TIMBER, 0.04))
    parts.append(box(dx - 0.75, dx + 0.75, -0.25, 0.06, D - 0.1, D + 0.45, "M_Env_DesertCliffStone", 0.05))
    # kleine donkere raampjes met houten latei en dorpel
    for side, u, y, half in (("+z", -1.45, 1.55, D), ("+z", -1.0, 3.95, 0.55), ("-z", 0.9, 1.55, D), ("-z", -0.9, 1.55, D),
                             ("+x", -0.9, 1.55, W), ("-x", -1.2, 1.55, W), ("-x", -1.2, 3.95, 2.35), ("-z", 1.0, 3.95, 1.95)):
        w = 0.62
        win = [box(-w / 2, w / 2, -0.34, 0.34, -0.1, 0.02, HOLE, 0.02),
               mk.frame_ring(-w / 2, w / 2, -0.34, 0.34, 0.07, -0.06, 0.06, 0.015, mat="M_Env_DoorTeal"),
               box(-w / 2 - 0.2, w / 2 + 0.2, 0.42, 0.58, -0.08, 0.12, TIMBER, 0.03),
               box(-w / 2 - 0.1, w / 2 + 0.1, -0.5, -0.4, -0.08, 0.1, TIMBER_DARK, 0.02)]
        parts.append(on_wall(mk.merge(*win), side, u, y, half))
    # ladder tegen de rechtermuur, steekt boven het dak uit
    for z in (-0.95, -0.45):
        parts.append(limb((W + 0.75, -0.15, z), (W - 0.22, 4.0, z), 0.055, 0.05, TIMBER_DARK, 6))
    for k in range(9):
        y = 0.35 + k * 0.42
        x = W + 0.75 - (y + 0.15) / 4.15 * 0.97
        parts.append(limb((x, y, -1.02), (x, y, -0.38), 0.032, 0.032, TIMBER, 5))
    # bankje tegen de voorgevel, kruiken bij de deur, oven naast het huis
    parts.append(box(-2.35, -0.25, -0.25, 0.5, D - 0.2, D + 0.42, ADOBE, 0.14, div=2))
    for (x, z, s) in ((dx + 0.85, D + 0.4, 1.0), (dx + 1.25, D + 0.22, 0.78), (-2.05, D + 0.25, 0.7)):
        pot = lathe([(0.0, 0.0), (0.16 * s, 0.0), (0.27 * s, 0.22 * s), (0.25 * s, 0.4 * s), (0.12 * s, 0.55 * s),
                     (0.13 * s, 0.63 * s), (0.0, 0.62 * s)], 10, CLAY)
        parts.append(pot.transform(t=(x, 0.48 if x < 0 else -0.02, z)))
    ox, oz = -W - 1.25, 1.0
    oven = lathe([(0.0, -0.2), (0.85, -0.2), (0.86, 0.25), (0.75, 0.75), (0.5, 1.12), (0.0, 1.3)], 12, ADOBE)
    parts.append(oven.transform(t=(ox, 0.0, oz)))
    parts.append(on_wall(mk.prism(np.array([(-0.24, 0.0), (0.24, 0.0), (0.24, 0.3), (0.0, 0.5), (-0.24, 0.3)]), -0.1, 0.05, 0.02,
                                  mat=HOLE), "+z", ox, 0.12, 0.0).transform(t=(0, 0, oz + 0.86)))
    parts.append(limb((ox + 0.3, 1.0, oz - 0.2), (ox + 0.32, 1.55, oz - 0.22), 0.09, 0.08, ADOBE, 7))
    cols = [{"center": [0.0, H / 2, 0.0], "size": [2 * W, H, 2 * D]},
            {"center": [-1.0, (H + 5.1) / 2, -0.7], "size": [2.7, 5.1 - H, 2.5]},
            {"center": [ox, 0.6, oz], "size": [1.7, 1.2, 1.7]}]
    return mk.merge(*parts), cols


def arch_open(w, h, z0, z1, mat, seg=6):
    """Rondboog (rechte zijkanten), onderkant y=0, lokaal naar +Z."""
    r = w / 2
    pts = [(-r, 0.0), (r, 0.0)] + [(r * math.cos(math.pi * k / seg), h - r + r * math.sin(math.pi * k / seg)) for k in range(seg + 1)]
    return mk.prism(pts, z0, z1, 0.02, mat=mat)


def dome(r, y0, mat, drum=0.45, seg=14, finial=True):
    """Koepel op een lage trommel met een spitse top en een koperen knop."""
    prof = [(0.0, y0 - 0.2), (r, y0 - 0.2), (r, y0 + drum), (r + 0.08, y0 + drum + 0.02), (r + 0.08, y0 + drum + 0.14),
            (r * 0.97, y0 + drum + 0.16)]
    for k in range(1, 7):
        a = math.pi / 2 * k / 6
        prof.append((r * 0.97 * math.cos(a) ** 1.1, y0 + drum + 0.16 + r * 1.05 * math.sin(a)))
    prof[-1] = (0.0, prof[-1][1] + 0.08)
    parts = [lathe(prof, seg, mat)]
    if finial:
        ytop = prof[-1][1]
        parts.append(limb((0, ytop - 0.1, 0), (0, ytop + 0.35, 0), 0.03, 0.02, "M_Env_Brass", 6))
        parts.append(mk.ellipsoid(0.08, 0.08, 0.08, 8, 5, mat="M_Env_Brass").transform(t=(0, ytop + 0.12, 0)))
    return mk.merge(*parts)


def dome_house(rng):
    """Gewit koepelhuis: zacht blok met een kroonlijst, grote koepel met koperen knop, aanbouw met een kleine koepel,
    turquoise boogdeur, boogramen, houten spuwers en kruiken."""
    W, D, H = 2.1, 2.1, 3.0
    PL, LIGHT = "M_Env_Plaster", "M_Env_AdobeLight"
    parts = [box(-W, W, -0.25, H, -D, D, PL, 0.2, div=2),
             box(-W - 0.07, W + 0.07, H - 0.22, H + 0.12, -D - 0.07, D + 0.07, LIGHT, 0.05, soft=True),
             dome(1.45, H + 0.1, PL)]
    ax0, ax1, az0, az1, ah = W - 0.2, W + 2.0, -1.7, 0.9, 2.2                 # aanbouw rechts
    parts.append(box(ax0, ax1, -0.25, ah, az0, az1, PL, 0.18, div=2))
    parts.append(box(ax0 + 0.15, ax1 + 0.06, ah - 0.18, ah + 0.1, az0 - 0.06, az1 + 0.06, LIGHT, 0.04, soft=True))
    parts.append(dome(0.78, ah + 0.08, PL, drum=0.25, seg=12).transform(t=((ax0 + ax1) / 2 + 0.1, 0, (az0 + az1) / 2)))
    # boogdeur met omlijsting en treden
    door = [arch_open(1.05, 2.15, -0.06, 0.04, "M_Env_DoorTeal"), arch_open(1.4, 2.42, -0.05, 0.02, LIGHT),
            mk.ellipsoid(0.05, 0.05, 0.04, 6, 4, mat="M_Env_Brass").transform(t=(0.3, 1.05, 0.05))]
    for x in (-0.18, 0.18):
        door.append(box(x - 0.012, x + 0.012, 0.15, 1.75, -0.02, 0.05, TIMBER_DARK, 0.005))
    parts.append(on_wall(mk.merge(*door), "+z", -0.3, 0.0, D))
    parts.append(box(-1.15, 0.55, -0.25, 0.08, D - 0.1, D + 0.5, "M_Env_DesertCliffStone", 0.04))
    parts.append(box(-1.0, 0.4, -0.25, -0.05, D + 0.45, D + 0.85, "M_Env_DesertCliffStone", 0.04))
    # boogramen: donker glas in een turquoise omlijsting met een dorpel
    def arch_window(w=0.55, h=1.0):
        return mk.merge(arch_open(w, h, -0.06, 0.05, HOLE), arch_open(w + 0.2, h + 0.12, -0.05, 0.03, "M_Env_DoorTeal").transform(t=(0, -0.06, 0)),
                        box(-w / 2 - 0.16, w / 2 + 0.16, -0.14, -0.04, -0.06, 0.12, LIGHT, 0.02))
    for side, u, y, half in (("+z", 1.25, 1.0, D), ("-z", -0.9, 1.0, D), ("-z", 0.9, 1.0, D), ("-x", 0.0, 1.0, W),
                             ("+x", 0.0, 1.9, W), ("+z", -0.3, 2.62, D)):
        parts.append(on_wall(arch_window() if y < 2.5 else arch_window(0.34, 0.42), side, u, y, half))
    parts.append(on_wall(arch_window(0.45, 0.8), "+z", (ax0 + ax1) / 2 + 0.1, 0.9, az1))
    # houten spuwers onder de kroonlijst
    for x in (-1.3, 1.3):
        for z0, z1 in ((D - 0.25, D + 0.42), (-D + 0.25, -D - 0.42)):
            parts.append(box(x - 0.08, x + 0.08, H - 0.2, H - 0.06, min(z0, z1), max(z0, z1), TIMBER, 0.02))
    for (x, z, sc) in ((1.0, D + 0.4, 1.1), (1.38, D + 0.3, 0.8), (ax1 + 0.35, 0.5, 0.9)):
        pot = lathe([(0.0, 0.0), (0.16 * sc, 0.0), (0.27 * sc, 0.22 * sc), (0.25 * sc, 0.4 * sc), (0.12 * sc, 0.55 * sc),
                     (0.13 * sc, 0.63 * sc), (0.0, 0.62 * sc)], 10, CLAY)
        parts.append(pot.transform(t=(x, -0.02, z)))
    cols = [{"center": [0.0, H / 2, 0.0], "size": [2 * W, H, 2 * D]},
            {"center": [(ax0 + ax1) / 2, ah / 2, (az0 + az1) / 2], "size": [ax1 - ax0, ah, az1 - az0]}]
    return mk.merge(*parts), cols


def awning_house(rng):
    """Lemen huis met plat dak en een gestreepte luifel op palen, turquoise deur en luiken, en onder de luifel een
    grote waterkruik op een houten bok met deksel en schepbeker, een bankje en een waterton."""
    W, D, H = 2.5, 2.0, 2.9
    LIGHT, AW, PL = "M_Env_AdobeLight", "M_Env_Awning", "M_Env_Plaster"
    parts = [box(-W, W, -0.25, H, -D, D, LIGHT, 0.18, div=2),
             box(-W - 0.05, W + 0.05, H - 0.25, H + 0.22, -D - 0.05, D + 0.05, ADOBE, 0.06, soft=True)]
    for x in np.linspace(-2.0, 2.0, 6):                                      # dakrand: kleine kantelen
        parts.append(box(x - 0.22, x + 0.22, H + 0.1, H + 0.42, D - 0.18, D + 0.05 - 0.012, ADOBE, 0.05, soft=True))
    parts.append(on_wall(plank_door(0.95, 2.0, mat="M_Env_DoorTeal", frame=TIMBER_DARK), "+z", -1.0, 0.0, D))
    parts.append(box(-1.7, -0.3, -0.25, 0.06, D - 0.1, D + 0.4, "M_Env_DesertCliffStone", 0.04))
    teal = "M_Env_DoorTeal"
    for side, u, half in (("+z", 1.2, D), ("-z", 1.2, D), ("-z", -1.2, D), ("+x", 0.0, W), ("-x", 0.0, W)):
        parts.append(on_wall(window(0.62, 0.72, lit=HOLE, frame=TIMBER_DARK, shutters=teal), side, u, 1.5, half))
    # luifel: zeven banen, afwisselend koraal en wit, schuin van de muur naar twee palen, met een gegolfde zoom
    y_wall, y_front, z_front, xw = 2.5, 2.05, D + 1.75, 2.35
    a = math.atan2(y_wall - y_front, z_front - D)
    L = math.hypot(y_wall - y_front, z_front - D) + 0.1
    n = 7
    xs = np.linspace(-xw, xw, n + 1)
    for k in range(n):
        mat = AW if k % 2 == 0 else PL
        strip = box(xs[k], xs[k + 1], 0.0, 0.05, -0.1, L - 0.1, mat, 0.012).transform(R=mk.rot_x(a), t=(0, y_wall, D))
        parts.append(strip)
        cx, half = (xs[k] + xs[k + 1]) / 2, (xs[k + 1] - xs[k]) / 2
        scallop = [(cx - half, 0.0)] + [(cx - half * math.cos(math.pi * j / 6), -0.2 * math.sin(math.pi * j / 6)) for j in range(1, 6)] + [(cx + half, 0.0)]
        parts.append(mk.prism(scallop, -0.02, 0.02, 0.008, mat=mat).transform(t=(0, y_front + 0.03, z_front - 0.01)))
    parts.append(box(-xw - 0.08, xw + 0.08, y_front - 0.08, y_front + 0.02, z_front - 0.2, z_front - 0.06, TIMBER, 0.02))
    for x in (-xw + 0.1, xw - 0.1):
        parts.append(limb((x, -0.1, z_front - 0.13), (x, y_front - 0.02, z_front - 0.13), 0.075, 0.07, TIMBER_DARK, 7))
        parts.append(limb((x, y_front - 0.06, z_front - 0.13), (x, y_wall - 0.04, D + 0.02), 0.04, 0.04, TIMBER, 6))
    # waterkruik op een bok, met deksel en schepbeker
    jx, jz = 1.15, D + 0.75
    for sx in (-1, 1):
        for sz in (-1, 1):
            parts.append(limb((jx + sx * 0.32, -0.05, jz + sz * 0.32), (jx + sx * 0.2, 0.48, jz + sz * 0.2), 0.035, 0.03, TIMBER_DARK, 5))
    parts.append(box(jx - 0.3, jx + 0.3, 0.42, 0.5, jz - 0.3, jz + 0.3, TIMBER, 0.02))
    jar = lathe([(0.0, 0.0), (0.12, 0.0), (0.3, 0.2), (0.36, 0.45), (0.3, 0.72), (0.15, 0.86), (0.14, 0.95), (0.19, 1.0),
                 (0.19, 1.04), (0.0, 1.03)], 14, CLAY)
    parts.append(jar.transform(t=(jx, 0.49, jz)))
    parts.append(mk.cylinder(0.23, 0.05, 12, 0.015, mat=TIMBER, axis="y").transform(t=(jx, 1.55, jz)))
    parts.append(mk.ellipsoid(0.04, 0.035, 0.04, 6, 4, mat=TIMBER_DARK).transform(t=(jx, 1.6, jz)))
    cup = lathe([(0.0, 0.0), (0.07, 0.0), (0.08, 0.1), (0.0, 0.095)], 8, CLAY)
    parts.append(cup.transform(t=(jx + 0.16, 0.5, jz - 0.12)))
    parts.append(limb((jx + 0.23, 0.59, jz - 0.12), (jx + 0.34, 0.66, jz - 0.12), 0.012, 0.012, TIMBER_DARK, 4))
    # bankje tegen de gevel en een waterton aan de zijkant
    parts.append(box(0.2, 2.1, 0.38, 0.46, D + 0.02, D + 0.42, TIMBER, 0.02).transform(t=(-2.1, 0, 0)))
    for x in (-1.75, -0.15):
        parts.append(box(x - 0.05, x + 0.05, -0.05, 0.4, D + 0.07, D + 0.37, TIMBER_DARK, 0.015))
    bx, bz = W + 0.45, -0.9
    barrel = lathe([(0.0, 0.0), (0.3, 0.0), (0.36, 0.42), (0.3, 0.85), (0.0, 0.85)], 12, TIMBER)
    parts.append(barrel.transform(t=(bx, -0.02, bz)))
    for y, r in ((0.15, 0.335), (0.68, 0.34)):
        parts.append(mk.torus(r, 0.022, 14, 4, mat="M_Env_IronBand").transform(t=(bx, y, bz)))
    cols = [{"center": [0.0, (H + 0.42) / 2, 0.0], "size": [2 * W, H + 0.42, 2 * D]}]
    return mk.merge(*parts), cols


# ------------------------------------------------------------------ woestijn: Amerikaans / Mexicaans / country
def flower_pot(rng, x, z, y=-0.02, sc=1.0):
    """Terracotta pot met een bolletje groen en rode bloemetjes (geranium)."""
    parts = [lathe([(0.0, 0.0), (0.15 * sc, 0.0), (0.21 * sc, 0.3 * sc), (0.24 * sc, 0.32 * sc), (0.24 * sc, 0.36 * sc),
                    (0.0, 0.35 * sc)], 10, CLAY).transform(t=(x, y, z)),
             blob(0.24 * sc, 0.2 * sc, 0.24 * sc, rng, 0.1, seg=7, rings=4, mat="M_Env_Bush").transform(t=(x, y + 0.42 * sc, z))]
    for k in range(5):
        a = 2 * math.pi * k / 5 + rng.uniform(-0.3, 0.3)
        parts.append(blob(0.065 * sc, 0.06 * sc, 0.065 * sc, rng, 0.05, seg=5, rings=3, mat="M_Env_CactusFlower")
                     .transform(t=(x + math.cos(a) * 0.17 * sc, y + (0.5 + 0.08 * (k % 2)) * sc, z + math.sin(a) * 0.17 * sc)))
    return parts


def cantina(rng):
    """Mexicaanse cantina: lichte gepleisterde muren, laag zadeldak van holle terracotta pannen dat aan de voorkant
    doorloopt over een arcade van drie bogen, turquoise boogdeur, ramen met smeedijzeren tralies, chilislinger en
    geraniums. Gebouwd met de voorkant naar +X."""
    W, D, H = 2.3, 3.2, 2.8
    LIGHT = "M_Env_AdobeLight"
    pitch = math.radians(20)
    ridge = H + W * math.tan(pitch)
    parts = [box(-W, W, -0.25, H, -D, D, LIGHT, 0.16, div=2),
             mk.prism([(-W + 0.02, H - 0.05), (W - 0.02, H - 0.05), (0.0, ridge + 0.04)], -D, D, 0.03, mat=LIGHT)]
    length = 2 * D + 0.7
    for s, run in ((-1, W + 0.5), (1, W + 2.0)):                              # voor: dak loopt door over de arcade
        d = 0.015 * s
        parts.append(slab_on_slope(s, run, pitch, ridge, 0.0, length + d, 0.14, CLAY, 0.03, extra=0.12, soft=True))
        parts += slope_ribs(s, run + 0.05, pitch, ridge, length, 0.14, 0.085, 0.2, CLAY)
        for z in (-length / 2 + 0.08, length / 2 - 0.08):
            parts.append(slab_on_slope(s, run - 0.05, pitch, ridge, 0.0, 0.1, 0.18, TIMBER_DARK, 0.02, lift=-0.13, extra=0.1)
                         .transform(t=(0, 0, z + s * 0.008)))
    parts.append(mk.cylinder(0.12, length + 0.04, 8, 0.03, mat=CLAY, axis="z").transform(t=(0.0, ridge + 0.17, 0.0)))
    # arcade: vier pijlers, drie bogen (zwikken als prisma in het Z-Y-vlak), houten balk erboven
    xa = W + 1.7
    piers = (-3.0, -1.0, 1.0, 3.0)
    for z in piers:
        parts.append(box(xa - 0.2, xa + 0.2, -0.25, 2.0, z - 0.2, z + 0.2, LIGHT, 0.06, soft=True))
        parts.append(box(xa - 0.25, xa + 0.25, -0.25, 0.25, z - 0.25, z + 0.25, "M_Env_DesertCliffStone", 0.04))
    Rz = mk.rot_y(-math.pi / 2)                                              # profiel-X -> wereld-Z, extrusie -> wereld -X
    for za, zb in zip(piers[:-1], piers[1:]):
        a0, a1 = za + 0.2, zb - 0.2
        prof = [(a0, 2.1)] + [(a0 + (a1 - a0) * (1 - math.cos(math.pi * k / 10)) / 2, 1.4 + 0.42 * math.sin(math.pi * k / 10))
                              for k in range(11)] + [(a1, 2.1)]
        parts.append(mk.prism(prof, -(xa + 0.17), -(xa - 0.17), 0.02, mat=LIGHT).transform(R=Rz))
    parts.append(box(xa - 0.22, xa + 0.22, 1.9, 2.12, -3.3, 3.3, TIMBER_DARK, 0.03))
    under = lambda x: ridge - x * math.tan(pitch)  # noqa: E731  onderkant van het dak
    for z in np.linspace(-2.6, 2.6, 6):                                       # balken van muur naar arcade, onder het dak
        parts.append(desert.beam((W - 0.2, under(W - 0.2) - 0.09, z), (xa, under(xa) - 0.09, z), 0.12, TIMBER_DARK, 0.02))
    parts.append(box(W - 0.1, xa + 0.3, -0.25, 0.1, -3.3, 3.3, "M_Env_DesertCliffStone", 0.04))
    # deur, ramen met tralies, chilislinger
    door = [arch_open(1.1, 2.25, -0.06, 0.04, "M_Env_DoorTeal"), arch_open(1.45, 2.5, -0.05, 0.02, TIMBER_DARK),
            mk.ellipsoid(0.05, 0.05, 0.04, 6, 4, mat="M_Env_Brass").transform(t=(0.32, 1.05, 0.05))]
    for x in (-0.2, 0.2):
        door.append(box(x - 0.012, x + 0.012, 0.15, 1.85, -0.02, 0.05, TIMBER_DARK, 0.005))
    parts.append(on_wall(mk.merge(*door), "+x", 0.0, 0.1, W))

    def grille(w=0.75, h=0.95):
        g = [box(-w / 2, w / 2, -h / 2, h / 2, -0.08, 0.02, HOLE, 0.015),
             mk.frame_ring(-w / 2, w / 2, -h / 2, h / 2, 0.1, -0.06, 0.06, 0.02, mat=TIMBER_DARK),
             box(-w / 2 - 0.15, w / 2 + 0.15, -h / 2 - 0.2, -h / 2 - 0.08, -0.06, 0.14, TIMBER_DARK, 0.02)]
        for x in np.linspace(-w / 2 + 0.12, w / 2 - 0.12, 4):
            g.append(limb((x, -h / 2 - 0.02, 0.09), (x, h / 2 + 0.02, 0.09), 0.016, 0.016, "M_Env_IronBand", 5))
        g.append(limb((-w / 2 - 0.02, h * 0.15, 0.12), (w / 2 + 0.02, h * 0.15, 0.12), 0.016, 0.016, "M_Env_IronBand", 5))
        return mk.merge(*g)
    for side, u, half in (("+x", -1.9, W), ("+x", 1.9, W), ("-x", -1.6, W), ("-x", 1.6, W), ("+z", 0.0, D), ("-z", 0.0, D)):
        parts.append(on_wall(grille(), side, u, 1.55, half))
    for k in range(9):                                                        # chilislinger naast de deur
        y = 2.05 - k * 0.1
        parts.append(mk.ellipsoid(0.05, 0.075, 0.05, 6, 4, mat="M_Env_CactusFlower")
                     .transform(R=mk.rot_z(0.5 if k % 2 else -0.5), t=(W + 0.32, y, 0.95 + (0.03 if k % 2 else -0.03))))
    parts.append(limb((W + 0.32, 1.12, 0.95), (W + 0.32, 2.2, 0.95), 0.012, 0.012, "M_Env_Rope", 4))
    for (x, z) in ((xa, -2.0), (xa, 2.0), (W + 0.3, -1.0)):
        parts += flower_pot(rng, x, z, y=0.08)
    cols = [{"center": [0.0, H / 2, 0.0], "size": [2 * W, H, 2 * D]}]
    cols += [{"center": [xa, 1.0, z], "size": [0.4, 2.0, 0.4]} for z in piers]
    return turned(mk.merge(*parts), cols)


def saloon(rng):
    """Western saloon: houten pand met een hoge, getrapte valse voorgevel, latten op de gevel, een leeg uithangbord
    met een gouden hoefijzer, overdekte plankenstoep op palen met een golfplaat afdak, klapdeurtjes, vaten en een
    paal om paarden aan vast te binden."""
    W, D, H = 2.6, 3.4, 3.2
    WOODW, TRIM, TIN = TIMBER, TIMBER_DARK, "M_Env_RustBlade"
    pitch = math.radians(25)
    parts = [box(-W, W, -0.25, H, -D, D, WOODW, 0.05, soft=True)]
    roof, ridge = snow_roof(rng, W, D, H, pitch, eave=0.3, gable=0.15, snow=0, roof=TIN, trim=TRIM,
                            ribs=(0.035, 0.22, TIN), ridge_cap=TIN)
    parts += roof
    parts.append(mk.prism([(-W + 0.02, H - 0.05), (W - 0.02, H - 0.05), (0.0, ridge + 0.04)], -D, D, 0.03, mat=WOODW))
    # valse voorgevel (getrapt) met kroonlijst
    zf0, zf1 = D, D + 0.2
    step = [(-2.8, -0.25), (2.8, -0.25), (2.8, 4.7), (2.25, 4.7), (2.25, 5.15), (1.25, 5.15), (1.25, 5.55), (-1.25, 5.55),
            (-1.25, 5.15), (-2.25, 5.15), (-2.25, 4.7), (-2.8, 4.7)]
    parts.append(mk.prism(step, zf0 - 0.05, zf1, 0.03, mat=WOODW))
    for (x0, x1, y) in ((-2.88, -2.17, 4.7), (2.17, 2.88, 4.7), (-2.33, -1.17, 5.15), (1.17, 2.33, 5.15), (-1.33, 1.33, 5.55)):
        parts.append(box(x0, x1, y - 0.04, y + 0.12, zf0 - 0.04, zf1 + 0.08, TRIM, 0.03))
    for x in (-2.86, 2.86):
        parts.append(box(x - 0.08, x + 0.08, -0.25, 4.68, zf0 - 0.04, zf1 + 0.06, TRIM, 0.03))
    parts.append(box(-1.7, 1.7, 3.7, 4.5, zf1 - 0.02, zf1 + 0.06, TRIM, 0.03))                # uithangbord
    parts.append(box(-1.58, 1.58, 3.8, 4.4, zf1 + 0.02, zf1 + 0.09, "M_Env_SignBlack", 0.02))
    arc = [math.radians(-40 + k * 26) for k in range(11)]                    # hoefijzer, open naar boven
    shoe = [(0.27 * math.sin(a), -0.27 * math.cos(a)) for a in arc] + [(0.16 * math.sin(a), -0.16 * math.cos(a)) for a in reversed(arc)]
    parts.append(mk.prism(shoe, zf1 + 0.07, zf1 + 0.13, 0.015, mat="M_Env_Gold").transform(t=(0, 4.12, 0)))
    # openingen in de gevel: deuropening met klapdeurtjes, twee ramen
    win = lambda: window(0.85, 1.1, lit="M_Env_WindowPane", frame=TRIM)  # noqa: E731
    openings = [(0.0, 0.75, 0.0, 2.6), (-1.75, 0.65, 0.85, 2.3), (1.75, 0.65, 0.85, 2.3)]
    parts += clapboard("+z", zf1, 2.7, 0.35, 3.6, openings, TRIM)
    front = [box(-0.65, 0.65, 0.0, 2.45, -0.12, 0.02, HOLE, 0.02),
             mk.frame_ring(-0.65, 0.65, 0.0, 2.45, 0.1, -0.06, 0.08, 0.02, mat=TRIM, open_bottom=True)]
    for sx in (-1, 1):
        leaf = [box(0.03, 0.6, 0.55, 1.75, -0.02, 0.03, WOODW, 0.02)]
        for y in (0.75, 1.15, 1.55):
            leaf.append(box(0.06, 0.57, y - 0.04, y + 0.04, 0.02, 0.05, TRIM, 0.01))
        front += [m.transform(s=(sx, 1, 1)).transform(t=(0, 0, 0.0)) for m in leaf]
    parts.append(on_wall(mk.merge(*front), "+z", 0.0, 0.0, zf1))
    for u in (-1.75, 1.75):
        parts.append(on_wall(win(), "+z", u, 1.55, zf1))
    for side in ("+x", "-x"):
        for u in (-1.6, 1.6):
            parts.append(on_wall(window(0.7, 0.95, lit="M_Env_WindowPane", frame=TRIM), side, u, 1.7, W))
        parts += clapboard(side, W, D - 0.08, 0.35, H - 0.1, [(-1.6, 0.55, 1.0, 2.3), (1.6, 0.55, 1.0, 2.3)], TRIM)
    parts += clapboard("-z", D, W - 0.08, 0.35, H - 0.1, [(0.0, 0.55, 1.0, 2.3)], TRIM)
    parts.append(on_wall(window(0.7, 0.95, lit="M_Env_WindowPane", frame=TRIM), "-z", 0.0, 1.7, D))
    # plankenstoep met golfplaat afdak op palen
    zs0, zs1 = zf1, zf1 + 2.1
    parts.append(box(-2.95, 2.95, -0.25, 0.28, zs0 - 0.05, zs1, TRIM, 0.03))
    for z in np.arange(zs0 + 0.12, zs1 - 0.05, 0.3):
        parts.append(box(-2.9, 2.9, 0.27, 0.3, z - 0.13, z + 0.13, WOODW, 0.008))
    parts.append(box(-0.8, 0.8, -0.25, 0.14, zs1 - 0.05, zs1 + 0.35, TRIM, 0.02))
    posts = (-2.75, -0.95, 0.95, 2.75)
    for x in posts:
        parts.append(box(x - 0.08, x + 0.08, 0.25, 3.3, zs1 - 0.25, zs1 - 0.09, TRIM, 0.02))
    a = math.atan2(0.3, zs1 - zs0)
    awn = box(-3.05, 3.05, 0.0, 0.08, -0.05, zs1 - zs0 + 0.25, TIN, 0.02).transform(R=mk.rot_x(a), t=(0, 3.6, zs0))
    parts.append(awn)
    parts.append(box(-3.0, 3.0, 3.26, 3.4, zs1 - 0.27, zs1 - 0.07, TRIM, 0.02))
    # vaten, paal om vast te binden
    parts += barrel(-2.3, zs0 + 0.5, mat=WOODW)
    parts += [m.transform(t=(0, 0.28, 0)) for m in barrel(-1.65, zs0 + 0.45, mat=WOODW, h=0.75, r=0.3)]
    for x in (-2.0, 2.0):
        parts.append(box(x - 0.08, x + 0.08, -0.25, 1.05, zs1 + 1.05, zs1 + 1.21, TRIM, 0.02))
    parts.append(box(-2.25, 2.25, 0.88, 1.0, zs1 + 1.07, zs1 + 1.19, WOODW, 0.02))
    cols = [{"center": [0.0, (ridge - 0.25) / 2, 0.15], "size": [2 * W + 0.4, ridge + 0.25, 2 * D + 0.4]},
            {"center": [0.0, 0.0, (zs0 + zs1) / 2], "size": [5.9, 0.56, zs1 - zs0]}]
    cols += [{"center": [x, 1.75, zs1 - 0.17], "size": [0.2, 3.0, 0.2]} for x in posts]
    return mk.merge(*parts), cols


def ranch_house(rng):
    """Country ranchhuis: gewitte planken, golfplaat dak, lange veranda met reling en schommelstoel, stenen schoorsteen
    tegen de zijgevel, blauwe luiken en een wagenwiel. Gebouwd met de voorkant naar +X."""
    W, D, H = 2.4, 4.0, 2.7
    WALL, TRIM, TIN = "M_Env_Plaster", TIMBER_DARK, "M_Env_RustBlade"
    pitch = math.radians(28)
    parts = [box(-W, W, -0.25, H, -D, D, WALL, 0.05, soft=True),
             box(-W - 0.08, W + 0.08, -0.25, 0.4, -D - 0.08, D + 0.08, STONE, 0.05, soft=True)]
    roof, ridge = snow_roof(rng, W, D, H, pitch, eave=0.45, gable=0.35, snow=0, roof=TIN, trim=TRIM,
                            ribs=(0.035, 0.22, TIN), ridge_cap=TIN)
    parts += roof
    parts.append(mk.prism([(-W + 0.02, H - 0.05), (W - 0.02, H - 0.05), (0.0, ridge + 0.04)], -D, D, 0.03, mat=WALL))
    blue = "M_Env_ShutterBlue"
    win = lambda: window(0.75, 0.95, lit="M_Env_WindowPane", frame=TRIM, shutters=blue)  # noqa: E731
    fronts = {"+x": ((-2.6, 0.5, 0.95, 2.35), (2.6, 0.5, 0.95, 2.35), (0.0, 0.7, 0.3, 2.45)),
              "-x": ((-2.0, 0.5, 0.95, 2.35), (2.0, 0.5, 0.95, 2.35)),
              "+z": ((0.0, 0.5, 0.95, 2.35),), "-z": ()}
    for side, ops in fronts.items():
        half, span = (W, D) if side[1] == "x" else (D, W)
        parts += clapboard(side, half, span - 0.06, 0.55, H - 0.1, [(u, hw + 0.45 if hw < 0.6 else hw, a, b) for (u, hw, a, b) in ops], TRIM)
        for (u, hw, a, b) in ops:
            if hw < 0.6:
                parts.append(on_wall(win(), side, u, 1.65, half))
    parts.append(on_wall(plank_door(0.95, 2.0, mat=TIMBER, frame=TRIM, pane="M_Env_WindowPane"), "+x", 0.0, 0.45, W))
    # stenen schoorsteen tegen de zijgevel (-Z)
    parts.append(box(-0.55, 0.55, -0.25, 2.2, -D - 0.6, -D + 0.05, STONE, 0.06, soft=True))
    parts.append(box(-0.4, 0.4, 2.0, ridge + 0.9, -D - 0.5, -D - 0.05, STONE, 0.05, soft=True))
    parts.append(box(-0.47, 0.47, ridge + 0.85, ridge + 1.0, -D - 0.57, -D + 0.02, STONE_DARK, 0.03))
    # veranda: vloer, palen, afdak, reling met opening voor het trapje
    xv0, xv1 = W, W + 1.9
    parts.append(box(xv0 - 0.1, xv1, -0.25, 0.42, -D - 0.1, D + 0.1, TRIM, 0.03))
    for z in np.arange(-D + 0.05, D, 0.28):
        parts.append(box(xv0 + 0.02, xv1 - 0.03, 0.41, 0.45, z - 0.12, z + 0.12, TIMBER, 0.008))
    posts = np.linspace(-D + 0.15, D - 0.15, 5)
    for z in posts:
        parts.append(box(xv1 - 0.24, xv1 - 0.08, 0.43, 2.55, z - 0.08, z + 0.08, TRIM, 0.02))
    a = math.atan2(0.35, xv1 - xv0 + 0.3)
    porch = box(-0.3, xv1 - xv0 + 0.25, 0.0, 0.08, -D - 0.2, D + 0.2, TIN, 0.02).transform(R=mk.rot_z(-a), t=(xv0, 2.9, 0))
    parts.append(porch)
    parts.append(box(xv1 - 0.27, xv1 - 0.05, 2.5, 2.64, -D - 0.15, D + 0.15, TRIM, 0.02))
    rail = 1.35
    for z0, z1 in ((-D + 0.15, -0.75), (0.75, D - 0.15)):
        parts.append(box(xv1 - 0.22, xv1 - 0.1, rail - 0.05, rail + 0.05, z0 + 0.06, z1 - 0.06 if z1 > 0 else z1, TRIM, 0.015))
        for z in np.arange(z0 + 0.25, z1 - 0.1, 0.25):
            if min(abs(z - p) for p in posts) > 0.15:
                parts.append(box(xv1 - 0.19, xv1 - 0.13, 0.45, rail - 0.04, z - 0.03, z + 0.03, TIMBER, 0.01))
    for k in range(2):
        parts.append(box(xv1 - 0.05 + k * 0.32, xv1 + 0.3 + k * 0.32, -0.25, 0.27 - k * 0.15, -0.7, 0.7, TRIM, 0.02))
    # schommelstoel op de veranda
    cx, cz = W + 0.75, -1.6
    chair = [box(-0.25, 0.25, 0.45, 0.5, -0.24, 0.24, TIMBER, 0.01)]
    for zz in (-0.22, 0.22):
        chair.append(mk.prism([(-0.4, 0.06), (-0.25, 0.0), (0.25, 0.0), (0.4, 0.06), (0.25, 0.04), (-0.25, 0.04)], zz - 0.036, zz + 0.036, 0.005,
                              mat=TRIM).transform(t=(0, 0.42, 0)))
        for xx in (-0.2, 0.2):
            chair.append(box(xx - 0.025, xx + 0.025, 0.44, 0.49 if xx > 0 else 1.25, zz - 0.025, zz + 0.025, TRIM, 0.008))
        chair.append(box(-0.24, 0.26, 0.74, 0.78, zz - 0.035, zz + 0.035, TRIM, 0.01))
    for zz in np.linspace(-0.16, 0.16, 4):
        chair.append(box(-0.215, -0.185, 0.52, 1.2, zz - 0.035, zz + 0.035, TIMBER, 0.008))
    parts.append(mk.merge(*chair).transform(R=mk.rot_y(math.pi + 0.3), t=(cx, 0.02, cz)))
    # wagenwiel tegen de zijgevel (+Z)
    wheel = [mk.torus(0.62, 0.05, 20, 5, mat=TRIM), mk.cylinder(0.11, 0.16, 10, 0.02, mat=TRIM, axis="y")]
    for k in range(10):
        a = math.pi * k / 5
        wheel.append(limb((0.08 * math.cos(a), 0, 0.08 * math.sin(a)), (0.6 * math.cos(a), 0, 0.6 * math.sin(a)), 0.025, 0.022, TIMBER, 5))
    parts.append(mk.merge(*wheel).transform(R=mk.rot_x(math.pi / 2 - 0.2)).transform(t=(0.9, 0.62, D + 0.2)))
    cols = [{"center": [0.0, ridge / 2, 0.0], "size": [2 * W, ridge, 2 * D]},
            {"center": [xv0 + 0.95, 0.1, 0.0], "size": [1.9, 0.7, 2 * D + 0.2]}]
    cols += [{"center": [xv1 - 0.16, 1.5, z], "size": [0.16, 2.1, 0.16]} for z in posts]
    return turned(mk.merge(*parts), cols)


# ------------------------------------------------------------------ export
def build(rng_for):
    return {"House_Snow_Chalet_01": (chalet(rng_for(81)), 200, 0.30),
            "House_Snow_MountainHut_01": (mountain_hut(rng_for(82)), 200, 0.30),
            "House_Alpine_MountainHut_01": (mountain_hut(rng_for(84), snow=False), 200, 0.30),
            "House_Snow_AFrame_01": (a_frame(rng_for(83)), 200, 0.30),
            "House_Desert_Adobe_01": (adobe_house(rng_for(91)), 200, 0.30),
            "House_Desert_Dome_01": (dome_house(rng_for(92)), 200, 0.30),
            "House_Desert_Awning_01": (awning_house(rng_for(93)), 200, 0.30),
            "House_Desert_Cantina_01": (cantina(rng_for(94)), 200, 0.30),
            "House_Desert_Saloon_01": (saloon(rng_for(95)), 200, 0.30),
            "House_Desert_Ranch_01": (ranch_house(rng_for(96)), 200, 0.30)}


def main(only=None):
    sys.stdout.reconfigure(encoding="utf-8")
    env.MATERIALS.update(desert.MATERIALS)
    env.MATERIALS.update(MATERIALS)
    os.makedirs(EXP_DIR, exist_ok=True)
    os.makedirs(os.path.join(ROOT, HOUSE_DIR), exist_ok=True)
    unity_assets.folder_meta(ROOT, HOUSE_DIR)
    guids = {n: unity_assets.material(ROOT, f"{MAT_DIR}/{n}.mat", n, b, sm, None, op.get("opacity"), ramp, sh, op)
             for n, (b, ramp, sm, sh, op) in MATERIALS.items()}
    A = build(lambda k: np.random.default_rng([2026, k]))
    if only:
        A = {k: v for k, v in A.items() if any(o in k for o in only)}
    manifest_path = os.path.join(EXP_DIR, "HousesKit.json")
    manifest = json.load(open(manifest_path, encoding="utf-8"))["assets"] if os.path.exists(manifest_path) else {}
    for name, ((mesh, cols), dens, rad) in A.items():
        o, d = watertight(mesh)
        assert o == 0 and d == 0, f"{name}: {o} open en {d} dubbele randen"
        sc = env.make_scene(name, mesh, dens, rad, gradient=0.25)
        fbx_rel = f"{HOUSE_DIR}/{name}.fbx"
        sc.write_fbx_ascii(os.path.join(ROOT, fbx_rel))
        sc.write_glb(os.path.join(EXP_DIR, name + ".glb"))
        mats = {m: guids.get(m) or unity_assets.guid_for(f"{MAT_DIR}/{m}.mat") for m in sc.materials}
        for m in mats:
            assert os.path.exists(os.path.join(ROOT, MAT_DIR, m + ".mat")), f"materiaal ontbreekt: {m}"
        unity_assets.model_meta(ROOT, fbx_rel, mats)
        V = mesh.V
        manifest[name] = {"fbx": fbx_rel, "tris": sc.stats()["tris"], "min": np.round(V.min(0), 3).tolist(),
                          "max": np.round(V.max(0), 3).tolist(), "materials": sorted(sc.materials),
                          "colliders": [{k: np.round(v, 3).tolist() for k, v in c.items()} for c in cols]}
        print(f"{name:26s} {sc.stats()['tris']:6d} tris  {np.round(V.min(0), 2)} .. {np.round(V.max(0), 2)}  watertight")
    # prefabs: lijst (JsonUtility leest geen woordenboeken) met de botsboxen per huis
    prefabs = [{"name": n, "fbx": a["fbx"], "colliders": a["colliders"]} for n, a in sorted(manifest.items())]
    json.dump({"assets": dict(sorted(manifest.items())), "prefabs": prefabs}, open(manifest_path, "w", encoding="utf-8"), indent=2)


if __name__ == "__main__":
    main(sys.argv[1:] or None)
