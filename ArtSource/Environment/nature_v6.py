"""Achtergrondkit, deel 2: landmerken in dezelfde stijl als nature_v5 (chunky, facetten, matte kleuren uit palette.json,
pivot midden-onder, Y omhoog, 1 unit = 1 m, voorkant +Z). Gesloten volumes die in elkaar steken, geen dubbele vlakken.

  Landmarks/ Aqueduct_01 (Romeins aquaduct, twee rijen bogen, één kant ingestort), Abbey_Ruin_01 (abdijruïne: puntgevel
             met groot spitsboograam, zijmuren met bogen, grafstenen), Stone_Circle_01 (steencirkel met een poort),
             Castle_01 (heel kasteel: donjon met torentjes en vaandels, ringmuur met poort en vier hoektorens)
  Farm/      Watermill_01 (stenen watermolen met bovenslagrad, houten goot en afvoer), Haystacks_01 (drie hooimijten)
  Sky/       Balloon_01/02 (luchtballon, rood-crème en blauw-geel)
"""
import math

import numpy as np

import meshkit as mk
from nature_v3 import blob, lathe
from nature_v5 import (arch, box, faces, frame, gable_block, ivy, old_door, old_window, place, rubble, wall_profile)


def materials(R):
    return {
        "M_Env_BalloonYellow": (R["accent_yellow"][2], R["accent_yellow"], 0.05, 0.0, {"cells": 0.0, "rim": 0.25}),
    }


# ------------------------------------------------------------------ hulpjes
def arch_points(x, w, top, pointed):
    """Boogrand van links naar rechts (rond of spits) voor een opening met breedte w en top op hoogte top."""
    half = w / 2
    if not pointed:
        ys = top - half
        return [(x + half * math.cos(a), ys + half * math.sin(a)) for a in np.linspace(math.pi, 0, 9)]
    ys = top - w * math.sqrt(3) / 2                                 # gelijkzijdige spitsboog
    left = [(x + half + w * math.cos(a), ys + w * math.sin(a)) for a in np.linspace(math.pi, 2 * math.pi / 3, 5)]
    right = [(x - half + w * math.cos(a), ys + w * math.sin(a)) for a in np.linspace(math.pi / 3, 0, 5)]
    return left + right[1:]


def notched_profile(x0, x1, top_pts, notches, pointed=False, base=-0.3):
    """Muurdoorsnede (x, y) van x0 tot x1 met bogen die tot de grond doorlopen. top_pts: bovenrand van rechts naar links."""
    pts = [(x0, base)]
    for (x, w, top) in sorted(notches):
        pts += [(x - w / 2, base)] + arch_points(x, w, top, pointed) + [(x + w / 2, base)]
    return pts + [(x1, base)] + list(top_pts)


def jagged(rng, x0, x1, y0, y1, step=(0.5, 0.9), amp=0.5):
    """Afgebrokkelde bovenrand van x0 naar x1 (dalend van y0 naar y1)."""
    pts, x = [], x0
    while (x - x1) * (1 if x0 > x1 else -1) > 0.2:
        f = (x - x0) / (x1 - x0)
        pts.append((x, y0 + (y1 - y0) * f - rng.uniform(0, amp)))
        x -= rng.uniform(*step) * (1 if x0 > x1 else -1)
    return pts + [(x1, y1)]


def moss_on(rng, pts, mat="M_Env_Moss"):
    return [blob(rng.uniform(0.35, 0.6), 0.2, rng.uniform(0.35, 0.5), rng, 0.1, seg=6, rings=3, mat=mat).transform(t=p)
            for p in pts]


def cone_roof(r, y0, h, mat="M_Env_RoofSlate", seg=8):
    """Puntdak voor een rond torentje met een kleine overstek."""
    return lathe([(0.0, y0 - 0.05), (r, y0 - 0.05), (r, y0 + 0.12), (r * 0.45, y0 + h * 0.55), (0.0, y0 + h)], seg, mat)


def pennant(y, mat="M_Env_ShutterRed", flip=1):
    """Vlaggenmast met een driehoekig vaandel, voet op hoogte y."""
    flag = mk.prism([(0.0, 0.0), (1.3 * flip, 0.28), (0.0, 0.6)], -0.03, 0.03, 0.01, mat=mat)
    return [box(0.08, 1.9, 0.08, "M_Env_HouseTimber", t=(0, y + 0.95, 0)),
            mk.ellipsoid(0.08, 0.08, 0.08, 6, 4, mat="M_Env_Brass").transform(t=(0, y + 1.95, 0)),
            flag.transform(t=(0.04 * flip, y + 1.15, 0))]


# ------------------------------------------------------------------ oudheid
def aqueduct(rng):
    """Aquaduct van 40 m: onderste rij van vijf grote rondbogen, bovenrij van acht kleine; rechts ingestort."""
    L, h1, t1 = 40.0, 9.5, 2.2
    low = [(-L / 2 + 4.8 + i * 7.6, 5.6, 7.6) for i in range(5)]
    top = [(L / 2, 5.5), (L / 2 - 1.2, 6.8), (L / 2 - 2.0, 6.2), (L / 2 - 3.2, 8.4), (L / 2 - 4.0, h1), (-L / 2, h1)]
    parts = [mk.prism(notched_profile(-L / 2, L / 2, top, low), -t1 / 2, t1 / 2, 0.08, mat="M_Env_ChurchStone")]
    parts.append(box(L - 4.2, 0.45, t1 + 0.4, "M_Env_RuinStoneDark", t=(-2.1 - 0.15, h1 + 0.05, 0)))
    for (x, _, _) in low:                                                   # lijst onder het begin van elke boog
        for s in (-1, 1):
            parts.append(box(0.5, 0.3, t1 + 0.16, "M_Env_RuinStoneDark", t=(x + s * 2.8, 4.8, 0)))
    x0, x1, h2, t2 = -L / 2 + 0.2, 13.0, 4.2, 1.8
    up = [(x0 + 2.6 + i * 3.8, 2.4, 3.0) for i in range(8)]
    rim = [(x1, 1.4), (12.3, 2.5), (11.6, 2.1), (10.9, 3.6), (10.2, 3.8), (9.4, h2), (x0, h2)]
    parts.append(mk.prism(notched_profile(x0, x1, rim, up), -t2 / 2, t2 / 2, 0.06, mat="M_Env_ChurchStone").transform(t=(0, h1 + 0.2, 0)))
    parts.append(box(x1 - x0 - 3.45, 0.3, t2 + 0.3, "M_Env_RuinStoneDark", t=((x0 - 0.15 + x1 - 3.6) / 2, h1 + h2 + 0.2, 0)))
    parts += moss_on(rng, [(x, h1 + h2 + 0.38, rng.uniform(-0.4, 0.4)) for x in rng.uniform(x0 + 1, 8.0, 7)])
    parts += moss_on(rng, [(L / 2 - 2.6, 6.6, 0.3), (L / 2 - 0.8, 5.6, -0.2), (11.2, h1 + 2.0, 0.0)])
    for x in (low[1][0] + 3.8, low[3][0] + 3.8):
        parts += ivy(rng, x, t1 / 2, (0, 0, 1), 0.3, 6.5, 1.1)
    parts += rubble(rng, (L / 2 + 1.5, 0, 0.5), 4.5, 11, (0.4, 1.0))
    return mk.merge(*parts)


def abbey_ruin(rng):
    """Abdijruïne: puntgevel (8 m breed) met een groot spitsboograam, twee zijmuren met spitsbogen die naar achteren
    afbrokkelen, klimop, puin en grafstenen. Voorkant (gevel) naar +Z."""
    W, Hw, Hg, t = 8.0, 6.5, 10.0, 1.0
    win = (0.0, 2.6, 8.4)
    top = [(W / 2, Hw), (1.0, Hg - 0.9), (0.35, Hg - 0.5), (-0.3, Hg - 0.75), (-1.0, Hg - 1.4), (-2.2, Hw + 1.6),
           (-W / 2, Hw - 0.5)]
    parts = [mk.prism(notched_profile(-W / 2, W / 2, top, [win], pointed=True), -t / 2, t / 2, 0.06, mat="M_Env_ChurchStone")]
    parts.append(box(3.0, 2.6, 0.7, "M_Env_ChurchStone", t=(0, 1.15, 0)))              # borstwering onder het raam
    parts.append(box(3.2, 0.22, 0.95, "M_Env_RuinStoneDark", t=(0, 2.48, 0.05)))      # dorpel
    parts.append(box(0.22, 4.4, 0.5, "M_Env_ChurchStone", t=(0, 4.7, 0)))               # middenstijl
    for s in (-1, 1):                                                                  # gevorkt maaswerk
        parts.append(box(0.2, 1.25, 0.47 + 0.02 * s, "M_Env_ChurchStone", R=mk.rot_z(-s * 0.87), t=(s * 0.43, 7.27, 0)))
    for s in (-1, 1):                                                                  # steunberen op de hoeken
        parts.append(mk.prism([(-0.6, -0.3), (0.6, -0.3), (0.35, 4.6), (-0.35, 5.2)], -0.45, 0.85, 0.05,
                              mat="M_Env_RuinStoneDark").transform(t=(s * (W / 2 - 0.15), 0, 0)))
    Ls = 13.0
    for s in (-1, 1):                                                                  # zijmuren naar achteren (-Z)
        top_s = jagged(rng, Ls / 2, -Ls / 2, 3.6, 6.0, amp=0.4)
        side = mk.prism(notched_profile(-Ls / 2, Ls / 2, top_s, [(-3.5, 1.8, 3.0), (0.5, 1.8, 2.8), (4.3, 1.6, 2.4)],
                                        pointed=True),
                        -0.45, 0.45, 0.05, mat="M_Env_ChurchStone")
        parts.append(side.transform(R=mk.rot_y(math.pi / 2), t=(s * (W / 2 - 0.55), 0, -Ls / 2)))
    parts.append(lathe([(0.0, -0.3), (0.55, -0.3), (0.55, 0.25), (0.42, 0.4), (0.42, 2.6), (0.0, 2.7)], 8,
                       "M_Env_RuinStone").transform(t=(-1.4, 0, -6.0)))                 # zuilstomp in het schip
    parts += ivy(rng, -2.6, t / 2, (0, 0, 1), 0.4, 7.0, 1.2)
    parts += ivy(rng, W / 2 - 0.1, -3.0, (1, 0, 0), 0.3, 3.8, 1.0)
    parts += moss_on(rng, [(W / 2 - 0.6, Hw - 0.25, 0), (-W / 2 + 0.6, Hw - 0.75, 0), (W / 2 - 0.55, 3.4, -9.0)])
    parts += rubble(rng, (0, 0, -7.0), 4.5, 10)
    parts += rubble(rng, (0, 0, -14.5), 2.5, 5)
    for k in range(6):                                                                 # kerkhofje naast de abdij
        x = W / 2 + 2.0 + (k % 3) * 1.3 + rng.uniform(-0.2, 0.2)
        z = -1.5 - (k // 3) * 1.6
        stone = mk.prism(arch_poly_stone(0.55, 0.85), -0.08, 0.08, 0.03, mat="M_Env_RuinStone")
        parts.append(stone.transform(R=mk.rot_x(rng.uniform(-0.15, 0.1)) @ mk.rot_y(rng.uniform(-0.2, 0.2)), t=(x, -0.05, z)))
    return mk.merge(*parts)


def arch_poly_stone(w, h):
    r = w / 2
    return [(-r, 0.0), (r, 0.0)] + [(r * math.cos(a), h - r + r * math.sin(a)) for a in np.linspace(0, math.pi, 5)]


def stone_circle(rng, R=6.5, n=11):
    """Steencirkel: rechtopstaande stenen (één omgevallen), achteraan een poort met deksteen."""
    parts = []
    for k in range(n):
        a = 2 * math.pi * k / n + rng.uniform(-0.08, 0.08)
        o = np.array([math.cos(a), 0.0, math.sin(a)])
        if abs(math.sin(a) + 1) < 0.15:                                                # achteraan: de poort
            continue
        h = rng.uniform(1.9, 3.0)
        if k == 3:                                                                     # omgevallen steen
            m = blob(0.55, 0.35, h / 2, rng, 0.08, seg=6, rings=4, mat="M_Env_RidgeRock")
            parts.append(m.transform(R=frame(o) @ mk.rot_y(1.2), t=o * (R + 0.9) + np.array([0, 0.45, 0])))
            continue
        m = blob(0.6, h / 2, 0.38, rng, 0.08, seg=6, rings=4, mat="M_Env_RidgeRock", flat_bottom=-h / 2 * 0.9)
        lean = mk.rot_x(rng.uniform(-0.08, 0.08)) @ mk.rot_z(rng.uniform(-0.06, 0.06))
        parts.append(m.transform(R=frame(o) @ lean, t=o * R + np.array([0, h / 2 * 0.85, 0])))
        if rng.uniform() < 0.45:
            parts.append(blob(0.4, 0.14, 0.3, rng, 0.1, seg=6, rings=3, mat="M_Env_Moss").transform(t=o * R + np.array([0, h * 0.88, 0])))
    for s in (-1, 1):
        parts.append(box(0.95, 3.6, 0.7, "M_Env_RidgeRock", t=(s * 1.05, 1.6, -R), r=0.12))
    parts.append(box(3.3, 0.7, 0.85, "M_Env_RidgeRock", t=(0, 3.62, -R), R=mk.rot_z(0.03), r=0.12))
    parts.append(blob(0.5, 0.16, 0.35, rng, 0.1, seg=6, rings=3, mat="M_Env_Moss").transform(t=(0.6, 4.02, -R)))
    parts.append(blob(0.8, 0.45, 0.6, rng, 0.1, seg=7, rings=4, mat="M_Env_RidgeRock", flat_bottom=-0.2)
                 .transform(t=(0.2, 0.2, -0.4)))                                        # altaarsteen in het midden
    return mk.merge(*parts)


# ------------------------------------------------------------------ kasteel
def round_tower(r, H, seg=10, roof_h=None, mat="M_Env_RuinStone"):
    parts = [lathe([(0.0, -0.3), (r * 1.12, -0.3), (r * 1.08, 0.7), (r, 1.1), (r, H), (0.0, H)], seg, mat),
             lathe([(0.0, H - 0.6), (r + 0.25, H - 0.6), (r + 0.3, H - 0.1), (0.0, H - 0.1)], seg, "M_Env_RuinStoneDark")]
    parts.append(cone_roof(r + 0.45, H - 0.15, roof_h or r * 2.6))
    for a in np.linspace(0.3, 2 * math.pi + 0.3, 4, endpoint=False):
        o = np.array([math.cos(a), 0.0, math.sin(a)])
        parts.append(box(0.2, 1.0, 0.4, "M_Env_Opening", t=o * (r - 0.12) + np.array([0, H * 0.55, 0]), R=frame(o)))
    return parts


def castle(rng):
    """Heel kasteel: ringmuur (17 x 12 m) met poort en vier ronde hoektorens, achterin een vierkante donjon met
    hoektorentjes en vaandels. Poort naar +Z."""
    parts = []
    X, Zf, Zb, h = 7.0, 5.0, -5.0, 5.0
    walls = [((0, 0, Zf), 0.0, 2 * X, (1.4, 3.8)), ((0, 0, Zb), math.pi, 2 * X, None),
             ((X, 0, 0), math.pi / 2, Zf - Zb, None), ((-X, 0, 0), -math.pi / 2, Zf - Zb, None)]
    for (p, yaw, L, gate) in walls:
        prof = wall_profile(rng, L, h, gate=gate, intact=True)
        parts.append(mk.prism(prof, -0.6, 0.6, 0.05, mat="M_Env_RuinStone").transform(R=mk.rot_y(yaw), t=p))
    parts.append(arch(2.9, 3.85, -0.3, 0.3, "M_Env_HouseTimber").transform(t=(0, -0.05, Zf)))
    ring = arch_points(0.0, 3.6, 4.6, False) + arch_points(0.0, 2.7, 3.75, False)[::-1]
    parts.append(mk.prism(ring, -0.7, 0.75, 0.04, mat="M_Env_RuinStoneDark").transform(t=(0, 0, Zf)))   # poortboog
    for (x, z) in ((X, Zf), (-X, Zf), (X, Zb), (-X, Zb)):
        parts += [m.transform(t=(x, 0, z)) for m in round_tower(1.7, 7.2)]
    # donjon
    s, Hk = 6.4, 12.5
    kc = np.array([0.0, 0.0, -2.0])
    parts += [box(s + 0.5, 0.9, s + 0.5, "M_Env_RuinStoneDark", t=kc + (0, 0.25, 0)),
              box(s, Hk, s, "M_Env_RuinStone", t=kc + (0, Hk / 2, 0), r=0.08),
              box(s + 0.5, 0.35, s + 0.5, "M_Env_RuinStoneDark", t=kc + (0, Hk - 0.1, 0))]
    rr = (s / 2 + 0.2) / math.cos(math.pi / 4)
    parts.append(lathe([(0.0, Hk - 0.05), (rr, Hk - 0.05), (rr * 0.5, Hk + 2.35), (0.0, Hk + 4.15)], 4, "M_Env_RoofSlate", phase=math.pi / 4)
                 .transform(t=kc))
    for i, (c, R, half) in enumerate(faces(s, s)):
        c = c + kc
        for u in (-1.6, 0.0, 1.6):
            parts.append(place(box(0.7, 0.7, 0.5, "M_Env_RuinStone"), c, R, u, Hk + 0.4).transform(t=R @ (0, 0, -0.1)))
        parts.append(place(arch(0.9, 1.7, -0.08, 0.08, "M_Env_Opening"), c, R, 0.0, Hk * 0.62))
        for u in (-1.5, 1.5):
            parts.append(place(arch(0.35, 1.0, -0.08, 0.08, "M_Env_Opening"), c, R, u, Hk * 0.35))
    for k, (x, z) in enumerate(((1, 1), (-1, 1), (1, -1), (-1, -1))):
        p = kc + np.array([x * s / 2, 0, z * s / 2])
        parts += [m.transform(t=p) for m in round_tower(1.15, Hk + 2.4, 8, 3.2)]
        if k < 2:
            parts += [m.transform(t=p) for m in pennant(Hk + 2.4 + 2.7, "M_Env_ShutterRed" if k == 0 else "M_Env_BalloonYellow",
                                                         1 if x > 0 else -1)]
    parts += [m.transform(t=kc) for m in pennant(Hk + 3.95)]                           # vaandel op de spits
    for x in (-3.4, 3.4):                                                              # banieren naast de poort
        parts.append(box(1.0, 1.8, 0.05, "M_Env_ShutterRed", t=(x, 3.0, Zf + 0.63)))
        parts.append(box(0.45, 0.45, 0.06, "M_Env_BalloonYellow", t=(x, 3.1, Zf + 0.64)))
        parts.append(box(1.2, 0.1, 0.1, "M_Env_HouseTimber", t=(x, 3.95, Zf + 0.66)))
    return mk.merge(*parts)


# ------------------------------------------------------------------ platteland
def mill_wheel(R=2.5, Wd=1.0, n=16):
    parts = []
    for side in (-1, 1):
        x = side * Wd / 2
        for k in range(n):
            a = 2 * math.pi * k / n
            seg = box(0.12 + 0.01 * (k % 2), 0.2, 2 * math.pi * R / n * 1.08, "M_Env_HouseTimber")
            parts.append(seg.transform(R=mk.rot_x(a), t=(x, R * math.cos(a), R * math.sin(a))))
        for k in range(8):
            a = 2 * math.pi * k / 8 + 0.2
            sp = box(0.1, R - 0.2, 0.12, "M_Env_HouseTimber", t=(0, (R + 0.2) / 2 - 0.05, 0))
            parts.append(sp.transform(R=mk.rot_x(a), t=(x, 0, 0)))
    for k in range(n):
        a = 2 * math.pi * (k + 0.5) / n
        pad = box(Wd + 0.06, 0.5, 0.07, "M_Env_Plank", t=(0, R - 0.22, 0))
        parts.append(pad.transform(R=mk.rot_x(a)))
    parts.append(mk.cylinder(0.42, Wd + 0.3, 10, 0.05, mat="M_Env_PlankDark", axis="x"))
    return parts


def watermill(rng):
    """Stenen watermolen met leien dak; aan de +X-kant een bovenslagrad onder een houten goot op palen, eronder een
    afvoer met water tussen lage muurtjes. Meelzakken bij de deur."""
    W, D, H = 6.0, 5.0, 4.0
    parts, top = gable_block(W, D, H, 45, "M_Env_ChurchStone", "M_Env_RoofSlate", overhang=0.4)
    F = faces(W, D)
    c, R, _ = F[0]
    parts.append(place(old_door(1.1, 2.1), c, R, -1.3, 0.38))
    parts.append(place(old_window(), c, R, 1.1, 1.6))
    parts.append(place(old_window(0.5, 0.6), c, R, 0.2, 3.2))
    parts.append(place(old_window(), F[1][0], F[1][1], 0.0, 1.6))
    for c, R, _ in F[2:]:
        parts.append(place(old_window(0.45, 0.55), c, R, 0.0, H + 0.9))
    parts.append(box(0.8, 2.4, 0.8, "M_Env_RuinStoneDark", t=(-W * 0.28, top - 0.1, -D * 0.15)))
    # rad
    R_, Wd, cx, cy = 2.5, 1.0, W / 2 + 1.0, 2.35
    parts += [m.transform(t=(cx, cy, 0.0)) for m in mill_wheel(R_, Wd)]
    parts.append(mk.cylinder(0.16, cx - W / 2 + 0.4, 8, 0.02, mat="M_Env_PlankDark", axis="x").transform(t=((cx + W / 2 - 0.4) / 2, cy, 0)))
    # afvoer onder het rad
    for x in (W / 2 + 0.05, cx + Wd / 2 + 0.45):
        parts.append(box(0.32, 0.75, 7.0, "M_Env_RuinStone", t=(x, 0.1, 0.8)))
    parts.append(box(cx + Wd / 2 + 0.45 - W / 2 - 0.05, 0.3, 6.9, "M_Env_Water", t=((cx + Wd / 2 + 0.45 + W / 2 + 0.05) / 2, 0.02, 0.8)))
    # goot op palen, van achteren (-Z) tot boven het rad
    yb, z0, z1, gw = cy + R_ + 0.3, -5.2, 0.35, 0.8
    zc, L = (z0 + z1) / 2, z1 - z0
    parts += [box(gw + 0.12, 0.12, L, "M_Env_Plank", t=(cx, yb, zc)),
              box(0.08, 0.42, L + 0.02, "M_Env_Plank", t=(cx - gw / 2 - 0.04, yb + 0.2, zc)),
              box(0.08, 0.42, L + 0.02, "M_Env_Plank", t=(cx + gw / 2 + 0.04, yb + 0.2, zc)),
              box(gw + 0.04, 0.22, L + 0.15, "M_Env_Water", t=(cx, yb + 0.12, zc + 0.08)),
              box(gw - 0.1, 1.1, 0.12, "M_Env_WaterLight", t=(cx, yb - 0.45, z1 + 0.2))]
    for z in (-1.6, -3.8):
        for dx in (-1, 1):
            parts.append(box(0.18, yb, 0.18, "M_Env_PlankDark", t=(cx + dx * (gw / 2 + 0.1), yb / 2 - 0.1, z)))
        parts.append(box(gw + 0.5, 0.14, 0.2, "M_Env_PlankDark", t=(cx, yb - 0.1, z)))
    parts.append(box(1.6, yb + 0.25, 1.3, "M_Env_RuinStone", t=(cx, (yb + 0.25) / 2 - 0.15, z0 - 0.3)))
    parts += moss_on(rng, [(cx - 0.3, yb + 0.15, z0 - 0.5), (W / 2 + 0.05, 0.5, 3.6)])
    for k in range(4):                                                                 # meelzakken bij de deur
        x = -2.5 + (k % 3) * 0.55 + (0.27 if k == 3 else 0.0)
        y = 0.38 if k < 3 else 0.85
        parts.append(blob(0.3, 0.38, 0.26, rng, 0.06, seg=7, rings=4, mat="M_Env_Plaster", flat_bottom=-0.3)
                     .transform(t=(x, y, D / 2 + 0.7)))
    return mk.merge(*parts)


def haystack(rng, r, h):
    prof = [(0.0, -0.25), (r * 0.9, -0.25), (r, h * 0.25), (r * 0.93, h * 0.5), (r * 0.6, h * 0.78), (r * 0.18, h * 0.96),
            (0.0, h)]
    rk = rng.uniform(0.94, 1.06, 10)
    m = lathe(prof, 10, "M_Env_Thatch", phase=rng.uniform(0, 1), rmod=lambda i, j: rk[j % 10])
    return [m, box(0.09, h * 0.4, 0.09, "M_Env_HouseTimber", t=(0, h + 0.05, 0))]


def haystacks(rng):
    parts = []
    for (x, z, r, h) in ((0.0, 0.0, 1.6, 3.4), (3.6, -1.2, 1.3, 2.8), (-2.6, -2.4, 1.1, 2.4)):
        parts += [m.transform(R=mk.rot_z(rng.uniform(-0.04, 0.04)), t=(x, 0, z)) for m in haystack(rng, r, h)]
    return mk.merge(*parts)


# ------------------------------------------------------------------ lucht
def balloon(rng, a="M_Env_ShutterRed", b="M_Env_Plaster", band="M_Env_BalloonYellow", seg=16):
    """Heteluchtballon (10 m), mand op y=0: banen in twee kleuren, een band rond de evenaar."""
    prof = [(0.0, 2.75), (0.6, 2.6), (0.8, 3.0), (1.7, 3.9), (2.65, 5.2), (3.05, 6.6), (2.95, 7.8), (2.4, 8.8), (1.4, 9.6),
            (0.0, 9.95)]
    env = lathe(prof, seg, a)
    mats = []
    for f in env.F:
        P = env.V[list(f)]
        cen = P.mean(0)
        k = int((math.atan2(cen[2], cen[0]) % (2 * math.pi)) / (2 * math.pi / seg))
        if cen[1] < 2.9:
            mats.append("M_Env_Opening")
        elif 5.6 < cen[1] < 6.2:
            mats.append(band)
        else:
            mats.append(a if k % 2 == 0 else b)
    env.M = mats
    parts = [env,
             box(1.1, 0.8, 1.1, "M_Env_Thatch", t=(0, 0.4, 0), r=0.08),
             box(1.22, 0.12, 1.22, "M_Env_HouseTimber", t=(0, 0.8, 0)),
             box(0.45, 0.35, 0.45, "M_Env_Opening", t=(0, 2.05, 0))]
    for (x, z) in ((1, 1), (1, -1), (-1, 1), (-1, -1)):
        p0, p1 = np.array([x * 0.52, 0.82, z * 0.52]), np.array([x * 0.45, 2.68, z * 0.45])
        d = p1 - p0
        parts.append(box(0.035, 0.035, np.linalg.norm(d) + 0.05, "M_Env_HouseTimber", t=(p0 + p1) / 2, R=frame(d)))
    return mk.merge(*parts)


# ------------------------------------------------------------------ registratie
def build(rng_for):
    A = {}
    r = rng_for(30)
    A["Landmarks/Aqueduct_01"] = (aqueduct(r), 12, 0.8)
    A["Landmarks/Abbey_Ruin_01"] = (abbey_ruin(r), 40, 0.5)
    A["Landmarks/Stone_Circle_01"] = (stone_circle(r), 60, 0.45)
    A["Landmarks/Castle_01"] = (castle(r), 20, 0.7)
    r = rng_for(31)
    A["Farm/Watermill_01"] = (watermill(r), 80, 0.4)
    A["Farm/Haystacks_01"] = (haystacks(r), 150, 0.35)
    r = rng_for(32)
    A["Sky/Balloon_01"] = (balloon(r), 60, 0.4)
    A["Sky/Balloon_02"] = (balloon(r, "M_Env_ShutterBlue", "M_Env_BalloonYellow", "M_Env_Plaster"), 60, 0.4)
    return A
