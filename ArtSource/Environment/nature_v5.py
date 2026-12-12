"""Achtergrondkit: meer bergen, heuvels en wolken, een middeleeuwse ruïne en een dorpje (huisjes, kerk, kerktoren).
Zelfde stijl als de rest van de natuurkit: chunky, facetten, matte kleuren alleen uit palette.json, pivot midden-onder,
Y omhoog, 1 unit = 1 m. Alles bestaat uit gesloten volumes die in elkaar steken; dunne onderdelen (kozijnen, luiken,
vakwerk) steken minstens 1 cm uit het vlak eronder, zodat er geen dubbele vlakken zijn.

  Mountains/ Mountain_Peak_01 (scheve spitse top), Mountain_Range_Far_01/02 (verre, lichtere ketens met sneeuw),
             Mountain_Ridge_Rock_01 (rotsige kam zonder sneeuw, middenplan), Mountain_Green_01 (groene bergrug met
             dennen), Hill_Rolling_01/02 (lage glooiende heuvels met boomklonten)
  Sky/       Cloud_Cumulus_01/02 (hoge stapelwolken), Cloud_Bank_01 (lange lage wolkenbank), Cloud_Wisp_01 (sliert)
  Ruins/     Ruin_Tower_01 (ronde toren met afgebrokkelde kroon, klimop, puin), Ruin_Wall_01 (muur met kantelen en
             vensters), Ruin_Gate_01 (poort tussen twee torenstompen), Ruin_Castle_Hill_01 (kasteelruïne op een heuvel,
             voor ver in de achtergrond)
  Village/   House_Cottage_01 (oud stenen huisje met rieten dak), House_Cottage_02 (vakwerkhuis, twee lagen, oude raampjes),
             House_Town_01 (middeleeuwse herberg: stenen benedenverdieping, overstekend vakwerk, uithangbord),
             Church_01 (dorpskerk met toren, klok en kerkhofje),
             Church_Tower_01 (losse kerktoren)
Voorkant van gebouwen is +Z (deur), behalve waar vermeld.
"""
import math

import numpy as np

import meshkit as mk
from nature_v3 import blob, lathe


def materials(R):
    plain = {"cells": 0.0, "rim": 0.2}
    return {
        "M_Env_MountainFar": (R["mountain"][3], R["mountain"], 0.05, 0.14, {"cells": 0.6, "cellSize": 8.0, "rim": 0.10, "edge": 0.5}),
        "M_Env_SnowFar": (R["cloud_snow"][2], R["cloud_snow"], 0.05, 0.02, {"cells": 0.3, "cellSize": 6.0, "rim": 0.08}),
        "M_Env_RidgeRock": (R["plinth_stone"][2], R["plinth_stone"], 0.05, -0.04, {"cells": 0.7, "cellSize": 3.0, "rim": 0.15, "edge": 0.6}),
        "M_Env_HillFar": (R["chalk_green"][3], R["chalk_green"], 0.05, 0.10, {"cells": 0.6, "cellSize": 4.0, "rim": 0.12}),
        "M_Env_HillMid": (R["grass"][1], R["grass"], 0.05, -0.02, {"cells": 0.7, "cellSize": 2.5, "rim": 0.15}),
        "M_Env_RuinStone": (R["plinth_stone"][3], R["plinth_stone"], 0.05, 0.04, {"cells": 0.8, "cellSize": 0.7, "rim": 0.22}),
        "M_Env_RuinStoneDark": (R["plinth_stone"][1], R["plinth_stone"], 0.05, -0.12, {"cells": 0.6, "cellSize": 0.6, "rim": 0.18}),
        "M_Env_Opening": (R["master_navy"][1], R["master_navy"], 0.05, 0.0, {"cells": 0.0, "rim": 0.05}),
        "M_Env_Plaster": (R["parchment"][3], R["parchment"], 0.05, 0.04, {"cells": 0.5, "cellSize": 0.9, "rim": 0.22}),
        "M_Env_HouseTimber": (R["gs_wood"][1], R["gs_wood"], 0.05, -0.10, {"cells": 0.4, "cellSize": 0.5}),
        "M_Env_RoofTile": (R["roof_terracotta"][2], R["roof_terracotta"], 0.05, 0.02, {"cells": 0.6, "cellSize": 0.6, "rim": 0.2}),
        "M_Env_RoofSlate": (R["gs_roof"][2], R["gs_roof"], 0.05, 0.0, {"cells": 0.6, "cellSize": 0.6, "rim": 0.2}),
        "M_Env_WindowPane": (R["gs_roof"][1], R["gs_roof"], 0.30, 0.10, {"cells": 0.0, "rim": 0.35}),
        "M_Env_ShutterBlue": (R["station_navy"][3], R["station_navy"], 0.05, 0.05, {"cells": 0.2}),
        "M_Env_ShutterRed": (R["train_red"][1], R["train_red"], 0.05, 0.0, {"cells": 0.2}),
        "M_Env_ChurchStone": (R["gs_sandstone"][2], R["gs_sandstone"], 0.05, -0.04, {"cells": 0.7, "cellSize": 0.8, "rim": 0.2}),
        "M_Env_Brass": (R["gs_brass"][2], R["gs_brass"], 0.25, 0.05, dict(plain)),
        "M_Env_ClockFace": (R["parchment"][4], R["parchment"], 0.05, 0.0, {"cells": 0.0}),
        "M_Env_Thatch": (R["safari_hat"][1], R["safari_hat"], 0.05, -0.08, {"cells": 0.7, "cellSize": 0.35, "rim": 0.2}),
    }


# ------------------------------------------------------------------ helpers
def box(sx, sy, sz, mat, t=(0, 0, 0), R=None, r=0.05):
    """Blok met afgeschuinde voor- en achterranden (prisma): veel goedkoper dan rounded_box voor kleine onderdelen."""
    r = min(r, sx * 0.3, sy * 0.3, sz * 0.3)
    hx, hy = sx / 2, sy / 2
    return mk.prism([(-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy)], -sz / 2, sz / 2, r, mat=mat).transform(R=R, t=t)


def frame(z_dir):
    """Rotatie waarvan de lokale Z-as langs z_dir wijst (X blijft zo horizontaal mogelijk)."""
    z = np.asarray(z_dir, float)
    z /= np.linalg.norm(z)
    x = np.cross([0.0, 1.0, 0.0], z)
    if np.linalg.norm(x) < 1e-6:
        x = np.array([1.0, 0.0, 0.0])
    x /= np.linalg.norm(x)
    y = np.cross(z, x)
    return np.stack([x, y, z], axis=1)


def arch_poly(w, h, seg=6):
    """Rondboog met rechte zijkanten, onderkant op y=0."""
    r = w / 2
    pts = [(-r, 0.0), (r, 0.0)]
    for k in range(seg + 1):
        a = math.pi * k / seg
        pts.append((r * math.cos(a), h - r + r * math.sin(a)))
    return pts


def arch(w, h, z0, z1, mat, seg=6):
    return mk.prism(arch_poly(w, h, seg), z0, z1, 0.02, mat=mat)


def faces(W, D):
    """Gevels van een blok W (x) bij D (z): (middelpunt op y=0, rotatie lokaal->wereld, halve breedte)."""
    out = []
    for o, t, half in (((0, 0, 1), (1, 0, 0), W / 2), ((0, 0, -1), (-1, 0, 0), W / 2),
                       ((1, 0, 0), (0, 0, -1), D / 2), ((-1, 0, 0), (0, 0, 1), D / 2)):
        o, t = np.array(o, float), np.array(t, float)
        R = np.stack([t, [0.0, 1.0, 0.0], o], axis=1)
        out.append((o * (D / 2 if o[2] else W / 2), R, half))
    return out


def place(m, centre, R, u, y):
    """Onderdeel dat in lokale ruimte naar +Z kijkt op gevelpositie (u langs de gevel, hoogte y)."""
    return m.transform(R=R, t=centre + R @ np.array([u, y, 0.0]))


def old_window(w=0.6, h=0.75, frame_mat="M_Env_HouseTimber", sill="M_Env_RuinStone"):
    """Klein oud raampje: dik houten kozijn met kruisroede, zware latei erboven en een stenen dorpel, geen luiken
    (lokaal naar +Z, middelpunt van het glas in de oorsprong, gevelvlak op z=0)."""
    fw = 0.08
    return mk.merge(box(w, h, 0.14, "M_Env_WindowPane", t=(0, 0, -0.05)),
                    *[box(w + 2 * fw, fw, 0.16, frame_mat, t=(0, s * (h / 2 + fw / 2 - 0.02), 0)) for s in (-1, 1)],
                    *[box(fw, h + 0.02, 0.15, frame_mat, t=(s * (w / 2 + fw / 2 - 0.02), 0, -0.005)) for s in (-1, 1)],
                    box(0.045, h, 0.1, frame_mat, t=(0, 0, -0.01)),
                    box(w, 0.045, 0.095, frame_mat, t=(0, 0, -0.012)),
                    box(w + 0.42, 0.2, 0.24, frame_mat, t=(0, h / 2 + fw + 0.05, 0.02)),
                    box(w + 0.3, 0.1, 0.26, sill, t=(0, -h / 2 - fw - 0.01, 0.04)))


def old_door(w=0.95, h=1.95, surround="M_Env_RuinStoneDark"):
    """Planken deur met rondboog, stenen omlijsting, ijzeren hengsels en een stoepsteen (lokaal naar +Z, onderkant y=0)."""
    parts = [arch(w + 0.34, h + 0.17, -0.05, 0.1, surround).transform(t=(0, -0.01, 0)),
             arch(w, h, -0.03, 0.14, "M_Env_HouseTimber")]
    for y in (h * 0.25, h * 0.62):
        parts.append(box(w * 0.6, 0.07, 0.04, "M_Env_Opening", t=(-w * 0.17, y, 0.15)))
    parts.append(mk.ellipsoid(0.05, 0.05, 0.04, 6, 4, mat="M_Env_Opening").transform(t=(w * 0.3, h * 0.45, 0.16)))
    parts.append(box(w + 0.6, 0.16, 0.55, "M_Env_RuinStone", t=(0, 0.06, 0.22)))
    return mk.merge(*parts)


def thatch_roof(L, D, H, pitch, ov=0.55, T=0.5, mat="M_Env_Thatch"):
    """Dik rieten dak met ronde nok en bolle dakrand; nok langs X, lengte L, onderkant raakt de muren (diepte D) op hoogte H."""
    k = math.tan(math.radians(pitch))
    rise, e = D / 2 * k, D / 2 + ov
    yi = lambda z: H + rise - abs(z) * k                                       # noqa: E731  onderkant
    yo = lambda z: yi(z) + T / math.cos(math.radians(pitch))                   # noqa: E731  bovenkant
    top = yo(0.4) + 0.25 * k * 0.7
    half = [(e + 0.06, yi(e) + 0.25), (e - 0.02, yo(e) - 0.02), (0.4, yo(0.4)), (0.15, top)]
    prof = [(-e, yi(e)), (0.0, yi(0)), (e, yi(e))] + half + [(-x, y) for (x, y) in reversed(half)]
    m = mk.prism(prof, -L / 2, L / 2, 0.1, mat=mat).transform(R=frame((1, 0, 0)))
    roll = mk.cylinder(0.26, L - 0.1, 8, 0.05, mat=mat, axis="x").transform(t=(0, top - 0.06, 0))
    return [m, roll], top


def gable_block(W, D, H, pitch, wall, roof, plinth="M_Env_RuinStoneDark", overhang=0.35, ridge_mat=None):
    """Huisromp: muren, zolder (driehoek) en een zadeldak met de nok langs X (roof=None: zonder dak). Geeft (onderdelen,
    nokhoogte)."""
    rise = D / 2 * math.tan(math.radians(pitch))
    parts = [box(W + 0.24, 0.45, D + 0.24, plinth, t=(0, 0.17, 0)),
             box(W, H, D, wall, t=(0, H / 2 + 0.05, 0), r=0.06)]
    attic = mk.prism([(-(D / 2 - 0.03), H - 0.1), (D / 2 - 0.03, H - 0.1), (0.0, H + rise - 0.05)], -(W / 2 - 0.03), W / 2 - 0.03, 0.03,
                     mat=wall)
    parts.append(attic.transform(R=frame((1, 0, 0))))
    if roof is None:
        return parts, H + rise
    th = 0.2
    slope = math.hypot(D / 2, rise)
    for s in (-1, 1):
        d = np.array([0.0, -rise, s * D / 2]) / slope                  # van de nok naar de goot
        n = np.array([0.0, D / 2, s * rise]) / slope                    # naar buiten
        L = slope + overhang + 0.12
        centre = np.array([0.0, H + rise + 0.03, 0.0]) + d * (L / 2 - 0.12) + n * (th / 2)
        R = np.stack([[1.0, 0, 0], np.cross(d, [1.0, 0, 0]), d], axis=1)
        if np.dot(R[:, 1], n) < 0:
            R[:, 1] *= -1
            R[:, 0] *= -1
        parts.append(box(W + 2 * overhang * 0.8, th, L, roof, t=centre, R=R, r=0.04))
    parts.append(mk.cylinder(0.15, W + 2 * overhang * 0.8 + 0.1, 8, 0.03, mat=ridge_mat or roof, axis="x")
                 .transform(t=(0, H + rise + 0.03 + th * 0.75, 0)))
    return parts, H + rise


# ------------------------------------------------------------------ bergen en heuvels
def far(m):
    m = m.copy()
    m.M = ["M_Env_MountainFar" if x == "M_Env_Mountain" else "M_Env_SnowFar" if x == "M_Env_Snow" else x for x in m.M]
    return m


def peak(rng, mountain, width=40, height=38):
    """Spitse, scheve top: de standaardberg met een kromme helling naar één kant."""
    m = mountain(width, height, rng, seg=9)
    y = np.clip(m.V[:, 1], 0, None) / height
    m.V[:, 0] += width * 0.16 * y * y
    return m


def round_profile(H, rings=(0.93, 0.8, 0.62, 0.4, 0.18), base=-1.0, p=0.75):
    """Bolle heuvelvorm: straal 1 aan de voet, y = H * (1 - r^2)^p."""
    return [(1.0, base)] + [(r, H * (1 - r * r) ** p) for r in rings] + [(0.0, H)]


def ridge(rng, lathe_mod, L=64.0, H=17.0, n=7):
    """Rotsige kam zonder sneeuw voor het middenplan: ongelijke toppen voor en achter elkaar, grazige voet met dennen."""
    parts = []
    xs = np.sort(rng.uniform(-L * 0.42, L * 0.42, n))
    for k, x in enumerate(xs):
        mid = 1.0 - abs(x) / (L / 2)
        h = H * rng.uniform(0.45, 1.0) * (0.6 + 0.5 * mid)
        w = h * rng.uniform(1.0, 1.6)
        rk = rng.uniform(0.75, 1.25, 7)
        lean = rng.uniform(-0.25, 0.25)
        cone = lathe_mod([(w / 2, -2.0), (w * 0.42, h * 0.3), (w * 0.24, h * 0.66), (w * 0.08, h * 0.92), (0.0, h)], 7,
                         rmod=lambda i, j, rk=rk: rk[j], phase=rng.uniform(0, 6.3), mat="M_Env_RidgeRock")
        cone.V[:, 2] *= 0.6
        cone.V[:, 0] += lean * np.clip(cone.V[:, 1], 0, None)
        parts.append(cone.transform(t=(x, 0, rng.uniform(-3.0, 2.0) - (2.0 if h > H * 0.8 else 0.0))))
    skirt = lathe_mod([(1.0, -2.0), (0.93, H * 0.16), (0.62, H * 0.27), (0.0, H * 0.30)], 14,
                      rmod=lambda i, j: 1.0 + 0.05 * math.sin(j * 2.3), mat="M_Env_HillMid")
    skirt.V[:, 0] *= L * 0.56
    skirt.V[:, 2] *= 9.0
    parts.append(skirt)
    for _ in range(16):
        rr, a = rng.uniform(0.64, 0.86), rng.uniform(0.25, math.pi - 0.25)
        y = H * (0.27 - (rr - 0.62) / 0.31 * 0.11)                          # hoogte van de voet bij straal rr
        parts.append(far_pine(rng.uniform(2.6, 4.0)).transform(t=(math.cos(a) * rr * L * 0.56, y - 0.3, math.sin(a) * rr * 9.0)))
    return mk.merge(*parts)


def far_pine(h, mat="M_Env_PineFar"):
    return lathe([(0.0, -0.4), (h * 0.33, -0.4), (h * 0.30, h * 0.18), (h * 0.15, h * 0.62), (0.0, h)], 6, mat)


def surface_points(rng, profile, n, sx, sz, t_range=(0.15, 0.75), front_only=False):
    """Punten op een draaivlak (r, y)-profiel, geschaald in x en z."""
    pts = []
    for _ in range(n):
        t = rng.uniform(*t_range) * (len(profile) - 1)
        i = min(int(t), len(profile) - 2)
        f = t - i
        r = profile[i][0] * (1 - f) + profile[i + 1][0] * f
        y = profile[i][1] * (1 - f) + profile[i + 1][1] * f
        a = rng.uniform(0.15, math.pi - 0.15) if front_only else rng.uniform(0, 2 * math.pi)
        pts.append((r * math.cos(a) * sx * 0.97, y, r * math.sin(a) * sz * 0.97))
    return pts


def green_mountain(rng, lathe_mod, W=50.0, H=24.0):
    """Ronde groene bergrug met verspreide dennen (koel, voor de verre bergen)."""
    prof = [(1.0, -2.0), (0.86, H * 0.28), (0.58, H * 0.66), (0.26, H * 0.92), (0.0, H)]
    body = lathe_mod(prof, 11, rmod=lambda i, j: 1.0 + 0.06 * math.sin(j * 1.9 + i), mat="M_Env_HillFar")
    body.V[:, 0] *= W / 2
    body.V[:, 2] *= W * 0.32
    parts = [body]
    for (x, y, z) in surface_points(rng, prof, 34, W / 2, W * 0.32, (0.05, 0.7)):
        parts.append(far_pine(rng.uniform(2.4, 3.8)).transform(t=(x, y - 0.2, z)))
    return mk.merge(*parts)


def rolling_hill(rng, lathe_mod, W=44.0, D=16.0, H=7.0, clumps=9):
    """Lage glooiende heuvel met ronde boomklonten (middenplan, warmer groen)."""
    prof = round_profile(H)
    body = lathe_mod(prof, 14, rmod=lambda i, j: 1.0 + 0.05 * math.sin(j * 2.7), mat="M_Env_HillMid")
    body.V[:, 0] *= W / 2
    body.V[:, 2] *= D / 2
    parts = [body]
    for (x, y, z) in surface_points(rng, prof, clumps, W / 2, D / 2, (0.15, 0.85)):
        r = rng.uniform(1.1, 1.9)
        mat = "M_Env_LeafBeech" if rng.uniform() < 0.6 else "M_Env_LeafOak"
        parts.append(blob(r, r * 0.9, r, rng, 0.08, seg=8, rings=5, mat=mat).transform(t=(x, y + r * 0.6, z)))
        if rng.uniform() < 0.6:
            r2 = r * 0.7
            parts.append(blob(r2, r2 * 0.9, r2, rng, 0.08, seg=7, rings=4, mat=mat).transform(t=(x + r * 0.9, y + r2 * 0.5, z + 0.3)))
    return mk.merge(*parts)


# ------------------------------------------------------------------ wolken
def smooth(m):
    m.sharp = False
    m.FS = None
    return m


def cumulus(rng, cloud, w=10.0, tiers=2):
    parts = [cloud(rng, 5, w)]
    y = 0.0
    for k in range(1, tiers + 1):
        y += w * 0.15
        ww = w * (0.7 if k == 1 else 0.45)
        parts.append(cloud(rng, 3 if k == 1 else 2, ww).transform(t=(rng.uniform(-w * 0.1, w * 0.1), y, -0.3 * k)))
    return smooth(mk.merge(*parts))


def cloud_bank(rng, cloud, w=26.0):
    return smooth(cloud(rng, 9, w).transform(s=(1.0, 0.55, 0.7)))


def cloud_wisp(rng, cloud, w=7.0):
    return smooth(cloud(rng, 4, w).transform(s=(1.4, 0.45, 0.6)))


# ------------------------------------------------------------------ ruïnes
def rubble(rng, centre, spread, n, size=(0.3, 0.8)):
    parts = []
    for _ in range(n):
        a = rng.uniform(0, 2 * math.pi)
        d = rng.uniform(0.3, 1.0) * spread
        r = rng.uniform(*size)
        mat = "M_Env_RuinStone" if rng.uniform() < 0.7 else "M_Env_RuinStoneDark"
        parts.append(blob(r, r * 0.7, r * 0.9, rng, 0.14, seg=6, rings=3, mat=mat, flat_bottom=-r * 0.35)
                     .transform(t=(centre[0] + math.cos(a) * d, r * 0.25, centre[2] + math.sin(a) * d)))
    return parts


def ivy(rng, x, z, out, y0, y1, w=0.7):
    """Klimop: kolom van platte klonten tegen een muur (out = richting van de muur naar buiten)."""
    parts = []
    y = y0
    while y < y1:
        r = rng.uniform(0.35, 0.55) * w
        px = x + out[0] * 0.05 + rng.uniform(-0.25, 0.25) * (1 - abs(out[0]))
        pz = z + out[2] * 0.05 + rng.uniform(-0.25, 0.25) * (1 - abs(out[2]))
        m = blob(r, r, r, rng, 0.12, seg=6, rings=4, mat="M_Env_Moss")
        m.V -= np.outer(np.clip(m.V @ np.asarray(out, float), 0, None), out) * 0.6     # plat tegen de muur
        parts.append(m.transform(t=(px, y, pz)))
        y += r * rng.uniform(1.0, 1.4)
    return parts


def ruin_tower(rng, lathe_mod, r=2.4, H=10.0, seg=10):
    """Ronde verdedigingstoren met afgebrokkelde, holle kroon, schietgaten, een boogvenster, klimop en puin."""
    drops = np.array([rng.uniform(0.0, 0.9) for _ in range(seg)])
    broken = rng.integers(seg)
    for k in range(seg):                                                    # één ingestorte kant
        dk = min((k - broken) % seg, (broken - k) % seg)
        if dk <= 2:
            drops[k] += (3 - dk) * 1.1
    prof = [(0.0, -0.3), (r * 1.18, -0.3), (r * 1.14, 0.8), (r, 1.3), (r * 0.97, H * 0.55), (r * 0.95, H), (r * 0.70, H),
            (0.0, H - 4.6)]
    rk = rng.uniform(0.97, 1.03, seg)
    tower = lathe_mod(prof, seg, rmod=lambda i, k: rk[k] if 0 < i < 7 else 1.0,
                      ymod=lambda i, k: -drops[k] if i in (5, 6) else 0.0, mat="M_Env_RuinStone")
    parts = [tower]
    parts.append(lathe_mod([(0.0, H * 0.52), (r * 1.04, H * 0.52), (r * 1.06, H * 0.53), (r * 1.06, H * 0.57),
                            (r * 1.04, H * 0.58), (0.0, H * 0.58)], seg, mat="M_Env_RuinStoneDark"))
    # merlons op de hoogste stukken van de kroon
    for k in range(seg):
        if drops[k] < 0.35 and k % 2 == 0:
            a = 2 * math.pi * (k + 0.5) / seg
            o = np.array([math.cos(a), 0.0, math.sin(a)])
            parts.append(box(0.9, 0.8, 0.55, "M_Env_RuinStone", t=o * r * 0.83 + np.array([0, H - 0.1, 0]), R=frame(o)))
    for (a, y, kind) in ((0.4, 2.8, "slit"), (2.3, 4.2, "slit"), (4.4, 3.4, "slit"), (1.5, H * 0.66, "window"),
                         (math.pi / 2, 0.0, "door")):
        o = np.array([math.cos(a), 0.0, math.sin(a)])
        if kind == "slit":
            m = box(0.22, 1.1, 0.5, "M_Env_Opening")
        elif kind == "window":
            m = arch(0.85, 1.5, -0.3, 0.3, "M_Env_Opening").transform(t=(0, -0.75, 0))
        else:
            m = arch(1.2, 2.3, -0.4, 0.4, "M_Env_Opening").transform(t=(0, 0.25, 0))
        parts.append(m.transform(R=frame(o), t=o * (r * 0.97 - 0.1) + np.array([0, y, 0])))
    a = rng.uniform(0, 2 * math.pi)
    o = np.array([math.cos(a), 0.0, math.sin(a)])
    parts += ivy(rng, o[0] * r * 0.98, o[2] * r * 0.98, o, 0.8, H * 0.7, 1.1)
    for k in range(seg):                                                     # mos op de kroon
        if rng.uniform() < 0.5:
            b = 2 * math.pi * (k + 0.5) / seg
            parts.append(blob(0.45, 0.22, 0.45, rng, 0.1, seg=6, rings=3, mat="M_Env_Moss")
                         .transform(t=(math.cos(b) * r * 0.86, H - drops[k] - 0.02, math.sin(b) * r * 0.86)))
    parts += rubble(rng, (0, 0, 0), r * 1.9, 9)
    return mk.merge(*parts)


def wall_profile(rng, L, h, battlements=(0.3, 0.7), gate=None, intact=False):
    """Muurdoorsnede (x, y): ingestorte stukken, kantelen in het middendeel, optioneel een poortboog.
    intact=True: kantelen over de hele lengte en geen afgebrokkeld eind (heel kasteel)."""
    if intact:
        battlements = (-1.0, 2.0)
    bottom = [(-L / 2, -0.3)]
    if gate:
        g, hg = gate
        bottom.append((-g, -0.3))
        for k in range(9):
            a = math.pi * (1 - k / 8)
            bottom.append((g * math.cos(a), hg - g + g * math.sin(a)))
        bottom.append((g, -0.3))
    bottom.append((L / 2, -0.3))
    top = []
    x = L / 2
    while x > -L / 2 + 0.1:
        f = (x + L / 2) / L
        if battlements[0] < f < battlements[1] and x - 1.25 > -L / 2 + 0.1:
            top += [(x, h), (x - 0.7, h), (x - 0.7, h - 0.65), (x - 1.25, h - 0.65)]
            x -= 1.25
        elif intact:
            break
        else:
            edge = min(f, 1 - f) * 2                               # aan de uiteinden lager en brokkelig
            top.append((x, h * (0.45 + 0.5 * edge) - rng.uniform(0, 0.8)))
            x -= rng.uniform(0.6, 1.1)
    top.append((-L / 2, h if intact else h * 0.4 - rng.uniform(0, 0.5)))
    return bottom + top


def ruin_wall(rng, L=10.0, h=4.6, t=1.0, gate=None, windows=(-2.6, 2.6)):
    prof = wall_profile(rng, L, h, gate=gate)
    parts = [mk.prism(prof, -t / 2, t / 2, 0.06, mat="M_Env_RuinStone")]
    for x in windows:
        parts.append(arch(0.75, 1.4, -t / 2 - 0.05, t / 2 + 0.05, "M_Env_Opening").transform(t=(x, h * 0.42, 0)))
    for x in (-L / 2 + 0.3, L / 2 - 0.3):                                  # steunberen
        parts.append(mk.prism([(-0.5, -0.25), (0.5, -0.25), (0.35, h * 0.5), (-0.35, h * 0.55)], t / 2 - 0.2, t / 2 + 0.6, 0.05,
                               mat="M_Env_RuinStoneDark").transform(t=(x + (0.6 if x < 0 else -0.6), 0, 0)))
    for _ in range(4):
        x = rng.uniform(-L / 2 + 1, L / 2 - 1)
        parts.append(blob(0.5, 0.2, 0.55, rng, 0.1, seg=6, rings=3, mat="M_Env_Moss").transform(t=(x, rng.uniform(0.1, 0.4), t / 2 + 0.05)))
    parts += ivy(rng, -L * 0.18, t / 2, (0, 0, 1), 0.3, h * 0.75, 1.0)
    parts += rubble(rng, (0, 0, 1.4), L * 0.45, 7)
    return mk.merge(*parts)


def tower_stump(rng, s=2.6, H=6.0):
    """Vierkante torenstomp met schuin afgebroken top."""
    tilt = rng.uniform(1.2, 2.0)
    prof = [(-s / 2, -0.28), (s / 2, -0.28), (s / 2, H - tilt), (s * 0.15, H - tilt * 0.2), (-s * 0.1, H), (-s / 2, H - 0.5)]
    parts = [mk.prism(prof, -s / 2, s / 2, 0.06, mat="M_Env_RuinStone"),
             box(s + 0.3, 0.9, s + 0.3, "M_Env_RuinStoneDark", t=(0, 0.3, 0))]
    parts.append(box(0.22, 1.0, 0.4, "M_Env_Opening", t=(0, H * 0.55, s / 2 - 0.1)))
    parts.append(blob(0.6, 0.25, 0.6, rng, 0.1, seg=6, rings=3, mat="M_Env_Moss").transform(t=(-s * 0.2, H - 0.45, 0)))
    return parts


def ruin_gate(rng, L=8.0, h=5.2):
    parts = [ruin_wall(rng, L, h, 1.2, gate=(1.3, 3.6), windows=())]
    for s in (-1, 1):
        parts += [m.transform(t=(s * (L / 2 + 0.9), 0, 0)) for m in tower_stump(rng, 2.6, h + rng.uniform(1.0, 2.2))]
    return mk.merge(*parts)


def castle_hill(rng, lathe_mod):
    """Kasteelruïne op een heuvel, voor ver weg: heuvel 34 m breed, ruïne bovenop (alles iets grover)."""
    Hh = 7.0
    prof = round_profile(Hh, rings=(0.93, 0.8, 0.62, 0.42), base=-1.5, p=0.45)
    hill = lathe_mod(prof, 12, rmod=lambda i, j: 1.0 + 0.06 * math.sin(j * 2.1), mat="M_Env_HillMid")
    hill.V[:, 0] *= 17.0
    hill.V[:, 2] *= 12.0
    parts = [hill]
    top = Hh - 0.45
    parts.append(ruin_tower(rng, lathe_mod, 2.2, 11.0).transform(t=(-3.5, top, -1.0)))
    parts.append(ruin_wall(rng, 9.0, 4.2, 1.0, windows=(1.5,)).transform(R=mk.rot_y(-0.25), t=(2.0, top, 1.2)))
    parts.append(ruin_wall(rng, 6.0, 3.4, 1.0, windows=()).transform(R=mk.rot_y(1.35), t=(6.4, top - 0.3, -1.6)))
    for (x, y, z) in surface_points(rng, prof, 12, 17.0, 12.0, (0.2, 0.75)):
        r = rng.uniform(0.9, 1.6)
        parts.append(blob(r, r * 0.9, r, rng, 0.08, seg=7, rings=4, mat="M_Env_LeafBeech").transform(t=(x, y + r * 0.6, z)))
    return mk.merge(*parts)


# ------------------------------------------------------------------ dorp
def cottage(rng, W=6.0, D=4.4, H=2.8):
    """Oud stenen huisje van één laag onder een dik rieten dak: lage muren, kleine raampjes, rondboogdeur,
    schoorsteen tegen de zijgevel, houtstapel en een rozenstruik."""
    parts, _ = gable_block(W, D, H, 50, "M_Env_ChurchStone", None)
    roof, top = thatch_roof(W + 0.9, D, H, 50)
    parts += roof
    F = faces(W, D)
    c, R, _ = F[0]
    parts.append(place(old_door(), c, R, -1.3, 0.38))
    parts.append(place(old_window(), c, R, 0.4, 1.5))
    parts.append(place(old_window(), c, R, 1.9, 1.5))
    for u in (-1.4, 1.2):
        parts.append(place(old_window(), F[1][0], F[1][1], u, 1.5))
    for c, R, _ in F[2:]:
        parts.append(place(old_window(0.5, 0.55), c, R, 0.9, 1.45))
        parts.append(place(old_window(0.4, 0.45), c, R, 0, H + 0.85))               # zolderraampje in de gevel
    parts.append(box(1.0, top + 0.5, 0.9, "M_Env_RuinStoneDark", t=(W / 2 + 0.3, (top + 0.5) / 2 - 0.1, -0.6)))
    parts.append(box(0.66, 0.5, 0.56, "M_Env_ChurchStone", t=(W / 2 + 0.3, top + 0.55, -0.6)))
    for k, (x, y) in enumerate(((0, 0), (0.31, 0), (0.62, 0), (0.155, 0.28), (0.465, 0.28), (0.31, 0.56))):   # houtstapel
        L = 0.9 + 0.06 * (k % 3)
        parts.append(mk.cylinder(0.14, L, 7, 0.02, mat="M_Env_Log", axis="x")
                     .transform(R=mk.rot_x(k * 0.37), t=(-W / 2 - 0.05 - L / 2, 0.16 + y, -0.4 + x)))
    parts.append(blob(0.45, 0.4, 0.35, rng, 0.1, seg=7, rings=4, mat="M_Env_Bush").transform(t=(-2.35, 0.35, D / 2 + 0.35)))
    for k in range(4):
        parts.append(blob(0.07, 0.06, 0.06, rng, 0.05, seg=5, rings=3, mat="M_Env_FlowerPink")
                     .transform(t=(-2.35 + (k - 1.5) * 0.18, 0.55 + (k % 2) * 0.12, D / 2 + 0.62)))
    return mk.merge(*parts)


def timber_lines(R, c, half, y0, y1, posts, ext=0.12, braces=True):
    """Vakwerk op één gevel: regels onder en boven, stijlen op de gegeven posities, schoren in de buitenste vakken."""
    parts = []
    for y, dz in ((y0, 0.10), (y1, 0.10)):
        parts.append(place(box(2 * half + ext, 0.16, dz + 0.02, "M_Env_HouseTimber"), c, R, 0, y))
    for u in posts:
        parts.append(place(box(0.16, y1 - y0, 0.09, "M_Env_HouseTimber"), c, R, u, (y0 + y1) / 2))
    for (ua, ub) in ((posts[0], posts[1]), (posts[-1], posts[-2])) if braces else ():
        du, dy = ub - ua, y1 - y0
        L = math.hypot(du, dy) - 0.3
        a = math.atan2(dy, du)
        brace = box(L, 0.13, 0.065, "M_Env_HouseTimber").transform(R=mk.rot_z(a))
        parts.append(place(brace, c, R, (ua + ub) / 2, (y0 + y1) / 2))
    return parts


def timber_house(rng, W=5.2, D=4.6, H=5.0):
    """Vakwerkhuis van twee lagen met leien dak, kleine oude raampjes en een rondboogdeur."""
    parts, top = gable_block(W, D, H, 48, "M_Env_Plaster", "M_Env_RoofSlate", overhang=0.45)
    F = faces(W, D)
    c, R, half = F[0]
    parts.append(place(old_door(), c, R, 0.0, 0.38))
    parts.append(place(old_window(0.7, 0.85), c, R, -1.5, 1.55))
    parts.append(place(old_window(0.7, 0.85), c, R, 1.5, 1.55))
    for u in (-1.5, 0.0, 1.5):
        parts.append(place(old_window(0.6, 0.75), c, R, u, 3.75))
    parts += timber_lines(R, c, half, 2.75, H - 0.02, [-half + 0.08, -2.0, -1.0, -0.5, 0.5, 1.0, 2.0, half - 0.08], braces=False)
    c, R, half = F[1]
    for u in (-1.4, 1.4):
        parts.append(place(old_window(0.7, 0.85), c, R, u, 1.6))
        parts.append(place(old_window(0.6, 0.75), c, R, u, 3.75))
    parts += timber_lines(R, c, half, 2.75, H - 0.02, [-half + 0.08, -1.9, -0.9, 0.9, 1.9, half - 0.08], braces=False)
    for c, R, half in F[2:]:
        parts.append(place(old_window(0.5, 0.65), c, R, 0, 1.65))
        parts.append(place(old_window(0.5, 0.65), c, R, 0, 3.75))
        parts += timber_lines(R, c, half, 2.79, H - 0.06, [-half + 0.22, -0.65, 0.65, half - 0.22], ext=-0.02)
        parts.append(place(box(0.16, top - H - 0.35, 0.11, "M_Env_HouseTimber"), c, R, 0, (H + top - 0.35) / 2 + 0.02))
    parts.append(box(0.65, 2.6, 0.65, "M_Env_RuinStoneDark", t=(-W * 0.3, top - 0.2, D * 0.12)))
    parts.append(box(0.78, 0.16, 0.78, "M_Env_RuinStone", t=(-W * 0.3, top + 1.15, D * 0.12)))
    return mk.merge(*parts)


def town_house(rng, W=6.4, D=4.8, Hg=2.8, H=5.4):
    """Middeleeuws huis (herberg): stenen benedenverdieping, overstekende vakwerkverdieping erboven, steil leien dak,
    rondboogdeur en een uithangbord. Nok langs X, voorkant +Z."""
    Wu, Du = W + 0.1, D + 0.8                                                     # bovenverdieping steekt 40 cm over
    parts = gable_block(Wu, Du, H, 56, "M_Env_Plaster", "M_Env_RoofSlate", overhang=0.4)[0][2:]   # dak + zolder
    top = H + Du / 2 * math.tan(math.radians(56))
    parts += [box(W + 0.24, 0.45, D + 0.24, "M_Env_RuinStoneDark", t=(0, 0.17, 0)),
              box(W, Hg + 0.1, D, "M_Env_RuinStone", t=(0, (Hg + 0.1) / 2 + 0.05, 0), r=0.06),
              box(Wu, H - Hg + 0.05, Du, "M_Env_Plaster", t=(0, Hg + (H - Hg + 0.05) / 2, 0), r=0.06)]
    for s in (-1, 1):                                                              # balkkoppen onder de overstek
        for u in np.linspace(-W / 2 + 0.3, W / 2 - 0.3, 9):
            parts.append(box(0.15, 0.16, 0.5, "M_Env_HouseTimber", t=(u, Hg - 0.03, s * (D / 2 + 0.2))))
    G, U = faces(W, D), faces(Wu, Du)
    c, R, _ = G[0]                                                                 # beneden voor
    parts.append(place(old_door(1.0, 2.05), c, R, -1.7, 0.38))
    parts.append(place(old_window(0.7, 0.8), c, R, 0.4, 1.5))
    parts.append(place(old_window(0.7, 0.8), c, R, 2.0, 1.5))
    c, R, _ = G[1]
    for u in (-1.6, 1.4):
        parts.append(place(old_window(0.6, 0.7), c, R, u, 1.5))
    for c, R, _ in G[2:]:
        parts.append(place(old_window(0.5, 0.6), c, R, 0.6, 1.5))
    posts = [-Wu / 2 + 0.08, -2.0, -0.9, 0.9, 2.0, Wu / 2 - 0.08]
    for c, R, half in U[:2]:                                                       # vakwerk boven, voor en achter
        parts += timber_lines(R, c, half, Hg + 0.08, H - 0.02, posts)
        for u in (-1.45, 0.0, 1.45):
            parts.append(place(old_window(0.55 if u else 0.75, 0.7), c, R, u, 4.15))
    for c, R, half in U[2:]:
        parts += timber_lines(R, c, half, Hg + 0.12, H - 0.06, [-half + 0.22, -0.7, 0.7, half - 0.22], ext=-0.02)
        parts.append(place(old_window(0.5, 0.65), c, R, 0, 4.15))
        parts.append(place(box(0.16, top - H - 0.35, 0.11, "M_Env_HouseTimber"), c, R, 0, (H + top - 0.35) / 2 + 0.02))
        parts.append(place(old_window(0.38, 0.45), c, R, -0.75, H + 0.9))
    parts.append(box(0.8, 3.2, 0.8, "M_Env_RuinStoneDark", t=(W * 0.3, top - 0.6, -D * 0.15)))
    parts.append(box(0.95, 0.18, 0.95, "M_Env_RuinStone", t=(W * 0.3, top + 1.05, -D * 0.15)))
    # uithangbord aan een smeedijzeren arm onder de overstek, haaks op de gevel
    x, z = -0.6, D / 2
    parts.append(box(0.08, 0.08, 1.05, "M_Env_Opening", t=(x, 2.35, z + 0.5)))
    parts.append(box(0.06, 0.45, 0.06, "M_Env_Opening", t=(x, 2.15, z + 0.05)))
    for dz in (0.55, 0.95):
        parts.append(box(0.03, 0.2, 0.03, "M_Env_Opening", t=(x, 2.22, z + dz)))
    parts.append(box(0.07, 0.6, 0.62, "M_Env_HouseTimber", t=(x, 1.83, z + 0.75)))
    parts.append(box(0.09, 0.44, 0.46, "M_Env_ShutterRed", t=(x, 1.83, z + 0.75)))
    parts.append(mk.ellipsoid(0.08, 0.12, 0.1, 6, 4, mat="M_Env_Brass").transform(t=(x, 1.83, z + 0.75)))
    return mk.merge(*parts)


def church_tower(rng, s=3.6, H=14.0, hidden=()):
    """Vierkante kerktoren: lijsten, galmgaten, klokken, leien spits met bol en haan."""
    parts = [box(s + 0.4, 0.8, s + 0.4, "M_Env_RuinStoneDark", t=(0, 0.3, 0)),
             box(s, H, s, "M_Env_ChurchStone", t=(0, H / 2, 0), r=0.08)]
    for y in (H * 0.45, H - 0.25):
        parts.append(box(s + 0.24, 0.3, s + 0.24, "M_Env_RuinStoneDark", t=(0, y, 0)))
    F = faces(s, s)
    for i, (c, R, _) in enumerate(F):
        parts.append(place(arch(0.75, 1.9, -0.06, 0.08, "M_Env_Opening"), c, R, -0.55, H - 2.6))
        parts.append(place(arch(0.75, 1.9, -0.06, 0.08, "M_Env_Opening"), c, R, 0.55, H - 2.6))
        parts.append(place(arch(0.5, 1.2, -0.06, 0.08, "M_Env_Opening"), c, R, 0.0, H * 0.3))
        if i not in hidden:
            face = mk.cylinder(0.72, 0.12, 16, 0.03, mat="M_Env_ClockFace", axis="z")
            ring = mk.cylinder(0.82, 0.08, 16, 0.02, mat="M_Env_Brass", axis="z")
            hands = mk.merge(box(0.08, 0.5, 0.05, "M_Env_Opening", t=(0, 0.2, 0.135)),
                             box(0.36, 0.07, 0.045, "M_Env_Opening", t=(0.15, 0.0, 0.15)).transform(R=mk.rot_z(0.4 + i * 0.3)))
            parts.append(place(mk.merge(face.transform(t=(0, 0, 0.05)), ring.transform(t=(0, 0, 0.02)), hands), c, R, 0, H * 0.62))
    r = (s / 2 + 0.25) / math.cos(math.pi / 4)
    spire = lathe([(0.0, H - 0.1), (r, H - 0.1), (r, H + 0.2), (r * 0.42, H + 2.2), (r * 0.16, H + 6.4), (0.0, H + 7.6)], 4,
                  "M_Env_RoofSlate", phase=math.pi / 4)
    parts.append(spire)
    tip = H + 7.4
    parts.append(mk.ellipsoid(0.22, 0.22, 0.22, 8, 5, mat="M_Env_Brass").transform(t=(0, tip + 0.15, 0)))
    parts.append(box(0.07, 1.1, 0.07, "M_Env_Brass", t=(0, tip + 0.75, 0)))
    parts.append(box(0.55, 0.07, 0.1, "M_Env_Brass", t=(0, tip + 0.95, 0)))
    parts.append(lathe([(0.0, -0.12), (0.12, -0.08), (0.12, 0.08), (0.0, 0.14)], 6, "M_Env_Brass")
                 .transform(s=(2.2, 1.0, 0.5), t=(0, tip + 1.4, 0)))
    parts.append(box(0.05, 0.35, 0.3, "M_Env_Brass", t=(-0.24, tip + 1.55, 0)))
    return parts


def church(rng):
    """Dorpskerk: schip met leien dak en hoge boogramen, toren aan de westkant (-X), halfronde apsis (+X),
    een paar grafstenen. Voorkant (portaal) in de toren aan de -X kant."""
    W, D, H = 11.0, 6.6, 5.4
    parts, top = gable_block(W, D, H, 50, "M_Env_ChurchStone", "M_Env_RoofSlate", plinth="M_Env_RuinStoneDark", overhang=0.4)
    F = faces(W, D)
    for c, R, half in F[:2]:
        for u in (-3.0, 0.0, 3.0):
            parts.append(place(arch(1.25, 3.0, -0.08, 0.06, "M_Env_ChurchStone"), c, R, u, 1.25))
            parts.append(place(arch(1.0, 2.75, -0.1, 0.1, "M_Env_WindowPane"), c, R, u, 1.35))
            parts.append(place(box(0.06, 2.6, 0.24, "M_Env_RuinStoneDark"), c, R, u, 2.65))
        for u in (-4.5, -1.5, 1.5, 4.5):                                          # steunberen
            wedge = mk.prism([(-0.1, 0.0), (0.65, 0.0), (0.3, H * 0.72), (-0.1, H * 0.8)], -0.3, 0.3, 0.04, mat="M_Env_ChurchStone")
            parts.append(place(wedge.transform(R=frame((-1, 0, 0))), c, R, u, 0.0))      # profiel-X wordt 'naar buiten'
    s, Ht = 3.8, 14.0
    parts += [m.transform(t=(-W / 2 - s / 2 + 0.3, 0, 0)) for m in church_tower(rng, s, Ht, hidden=(2,))]
    c, R, _ = faces(s, s)[3]
    parts.append(place(arch(1.6, 2.9, -0.02, 0.18, "M_Env_ChurchStone"), c + np.array([-W / 2 - s / 2 + 0.3, 0, 0]), R, 0, 0.35))
    parts.append(place(arch(1.25, 2.6, -0.02, 0.22, "M_Env_HouseTimber"), c + np.array([-W / 2 - s / 2 + 0.3, 0, 0]), R, 0, 0.36))
    ra = D / 2 - 0.5
    apse = lathe([(0.0, 0.0), (ra, 0.0), (ra, H - 0.5), (ra + 0.3, H - 0.4), (0.0, H + 2.4)], 12, "M_Env_ChurchStone")
    apse.M = ["M_Env_RoofSlate" if apse.V[list(f)][:, 1].mean() > H - 0.45 else "M_Env_ChurchStone" for f in apse.F]
    parts.append(apse.transform(t=(W / 2, 0, 0)))
    for k in range(5):                                                             # kerkhofje aan de voorkant
        x = -2.5 + k * 1.4 + rng.uniform(-0.2, 0.2)
        z = D / 2 + 1.6 + (k % 2) * 1.1
        stone = mk.prism(arch_poly(0.55, 0.85, 4), -0.08, 0.08, 0.03, mat="M_Env_RuinStone")
        parts.append(stone.transform(R=mk.rot_x(rng.uniform(-0.12, 0.08)), t=(x, -0.05, z)))
    return mk.merge(*parts)


def lone_tower(rng):
    parts = church_tower(rng, 3.6, 13.0)
    c, R, _ = faces(3.6, 3.6)[0]
    parts.append(place(arch(1.25, 2.6, -0.02, 0.18, "M_Env_HouseTimber"), c, R, 0, 0.36))
    return mk.merge(*parts)


# ------------------------------------------------------------------ registratie
def build(rng_for, mountain, cloud, lathe_mod):
    A = {}
    r = rng_for(20)
    A["Mountains/Mountain_Peak_01"] = (peak(r, mountain), 0.6, 4.0)
    A["Mountains/Mountain_Range_Far_01"] = (far(mountain(90, 26, r, peaks=3, seg=8)), 0.3, 5.0)
    A["Mountains/Mountain_Range_Far_02"] = (far(mountain(72, 32, r, peaks=2)), 0.3, 5.0)
    A["Mountains/Mountain_Ridge_Rock_01"] = (ridge(r, lathe_mod), 0.6, 3.0)
    A["Mountains/Mountain_Green_01"] = (green_mountain(r, lathe_mod), 0.6, 3.0)
    A["Mountains/Hill_Rolling_01"] = (rolling_hill(r, lathe_mod), 2.0, 1.5)
    A["Mountains/Hill_Rolling_02"] = (rolling_hill(r, lathe_mod, 30.0, 12.0, 5.0, 6), 2.0, 1.5)
    r = rng_for(21)
    A["Sky/Cloud_Cumulus_01"] = (cumulus(r, cloud, 10.0, 1), 20, 0.8)
    A["Sky/Cloud_Cumulus_02"] = (cumulus(r, cloud, 14.0, 2), 12, 1.0)
    A["Sky/Cloud_Bank_01"] = (cloud_bank(r, cloud), 12, 1.0)
    A["Sky/Cloud_Wisp_01"] = (cloud_wisp(r, cloud), 30, 0.6)
    r = rng_for(22)
    A["Ruins/Ruin_Tower_01"] = (ruin_tower(r, lathe_mod), 60, 0.45)
    A["Ruins/Ruin_Wall_01"] = (ruin_wall(r), 60, 0.45)
    A["Ruins/Ruin_Gate_01"] = (ruin_gate(r), 60, 0.45)
    A["Ruins/Ruin_Castle_Hill_01"] = (castle_hill(r, lathe_mod), 6, 1.2)
    r = rng_for(23)
    A["Village/House_Cottage_01"] = (cottage(r), 150, 0.35)
    A["Village/House_Cottage_02"] = (timber_house(r), 150, 0.35)
    A["Village/House_Town_01"] = (town_house(r), 150, 0.35)
    A["Village/Church_01"] = (church(r), 60, 0.5)
    A["Village/Church_Tower_01"] = (lone_tower(r), 80, 0.45)
    return A
