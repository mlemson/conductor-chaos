"""Vertrekbel op het perron (dienstregeling): een messing tafelbel op een gietijzeren paal.

Twee losse modellen, omdat de bel in het spel los van de paal omlaag veert als je erop drukt
(ServiceRun.DepressBell verplaatst de knoop 'Vertrekbel' 5,5 cm):

  Service_BellPost   paal met voet, sierringen, belbordje aan twee kanten en een kom waar de bel in veert.
                     Pivot = midden van de paal (0,39 m boven het perron), gelijk aan de oude blokpaal (0,14 x 0,78).
  Service_Bell       bel met drukknop op een veerstift. Pivot = midden van het drukvlak van ServiceRun
                     (BoxCollider 0,28 x 0,20 x 0,28): de bovenkant van de knop ligt op +0,10.

Geen Col_-knopen: de botsvormen staan al op de knopen in de scène (Belpaal / Vertrekbel).
"""
import math

import numpy as np

from station_common import ball, capsule, cyl, disc, mk, rbox

SEG = 20
POST_H = 0.78          # hoogte van de oude blokpaal; de bel hangt 0,52 boven het midden daarvan
BELL_ABOVE_POST = 0.52


def bell():
    """Messing tafelbel: marineblauw voetplaatje met gele rand, gladde koepel, rode drukknop."""
    plate = mk.lathe([(0.0, -0.100), (0.122, -0.100), (0.134, -0.094), (0.136, -0.084), (0.126, -0.076), (0.0, -0.076)],
                     SEG, mat="M_Stn_Navy")
    trim = mk.torus(0.128, 0.007, SEG, 6, mat="M_Stn_YellowDark").transform(t=(0, -0.082, 0))
    dome = mk.lathe([(0.118, -0.080), (0.121, -0.058), (0.114, -0.026), (0.100, 0.004), (0.078, 0.030), (0.050, 0.047),
                     (0.022, 0.056), (0.0, 0.058)], SEG, mat="M_Stn_Yellow")
    lip = mk.torus(0.118, 0.010, SEG, 8, mat="M_Stn_YellowDark").transform(t=(0, -0.074, 0))
    pin = cyl(0.014, 0.05, 10, 0.0, "M_Stn_Metal").transform(t=(0, 0.062, 0))           # 0,037 .. 0,087
    knob = mk.lathe([(0.0, 0.074), (0.034, 0.074), (0.044, 0.080), (0.046, 0.088), (0.040, 0.096), (0.024, 0.100),
                     (0.0, 0.101)], SEG, mat="M_Stn_Red")
    stem = cyl(0.030, 0.16, 10, 0.0, "M_Stn_Metal").transform(t=(0, -0.168, 0))        # veerstift, zakt in de kom
    return mk.merge(plate, trim, dome, lip, pin, knob, stem)


def _badge(z):
    """Rond marineblauw schildje met gele rand en een gedraaid belletje in reliëf; voorvlak naar +Z."""
    plate = disc(0.078, z - 0.028, z, "M_Stn_Navy", seg=SEG, c=0.006)
    rim = mk.torus(0.074, 0.008, SEG, 6, mat="M_Stn_Yellow").transform(t=(0, 0, z), R=mk.rot_x(math.pi / 2))
    bell_icon = mk.merge(
        mk.lathe([(0.0, 0.034), (0.011, 0.033), (0.018, 0.024), (0.021, 0.004), (0.026, -0.016), (0.036, -0.026),
                  (0.034, -0.032), (0.0, -0.032)], SEG, mat="M_Stn_Yellow"),
        ball(0.008, "M_Stn_Yellow", 10, 6).transform(t=(0, 0.040, 0)),
        ball(0.010, "M_Stn_Yellow", 10, 6).transform(t=(0, -0.038, 0)))
    # half verzonken: alleen de voorste helft (platgedrukt) steekt uit het schildje
    return mk.merge(plate, rim, bell_icon.transform(s=(1.0, 1.0, 0.55), t=(0, 0.002, z)))


def bell_post():
    """Zelfde familie als de lantaarnpaal: stenen sokkel, marineblauwe voet en paal, gele kragen, kom voor de bel."""
    y0 = -POST_H / 2
    parts = [
        rbox(-0.15, 0.15, y0, y0 + 0.08, -0.15, 0.15, 0.03, "M_Stn_Stone"),               # stenen sokkel
        mk.lathe([(0.0, y0 + 0.07), (0.108, y0 + 0.07), (0.108, y0 + 0.105), (0.080, y0 + 0.150), (0.058, y0 + 0.195),
                  (0.0, y0 + 0.195)], SEG, mat="M_Stn_Navy"),                              # uitlopende voet
        capsule((0, y0 + 0.18, 0), (0, 0.21, 0), 0.046, 0.040, seg=SEG, rings=1, mat="M_Stn_Navy"),
        mk.torus(0.056, 0.014, SEG, 6, mat="M_Stn_Yellow").transform(t=(0, y0 + 0.215, 0)),  # kraag onder
        mk.torus(0.050, 0.013, SEG, 6, mat="M_Stn_Yellow").transform(t=(0, 0.175, 0)),        # kraag boven
        mk.lathe([(0.040, 0.190), (0.062, 0.212), (0.098, 0.255), (0.122, 0.312), (0.128, 0.340), (0.118, 0.360),
                  (0.0, 0.360)], SEG, mat="M_Stn_Navy"),                                   # kom onder de bel
        mk.torus(0.124, 0.012, SEG, 6, mat="M_Stn_Yellow").transform(t=(0, 0.342, 0)),     # gele rand van de kom
    ]
    for s in (1, -1):                                                                      # schildje aan beide kanten
        badge = _badge(0.070).transform(t=(0, 0.010, 0))
        parts.append(badge if s == 1 else badge.transform(R=mk.rot_y(math.pi)))
    return mk.merge(*parts)


def bell_nodes():
    return [("Mesh", bell(), None, (0, 0, 0), None, True)]


def bell_post_nodes():
    return [("Mesh", bell_post(), None, (0, 0, 0), None, True)]


ASSETS = {"Service_Bell": (bell_nodes, 2600, 0.06), "Service_BellPost": (bell_post_nodes, 1400, 0.10)}
