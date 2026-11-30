"""Geit — ondeugend, snel en altijd op zoek naar iets om op te eten (Onboard Chaos OC-04, conceptbladen 'ontsnapte geit').

Silhouet eerst: een slank, wat hoekig crème lijf op lange dunne poten met donkere hoefjes, een lange kop met een
lichte snuit, grote ogen van de personages, twee naar achteren gebogen hoorns, hangoren opzij, een sikje en een
staartje dat rechtop staat. In de bek kan een treinkaartje hangen (knoop `Ticket`, standaard verborgen).

Hiërarchie: Goat › Body › Head › (Beard, Horn_L/R, Ear_L/R, Ticket, Eye_L/R › Pupil_L/R, EyeClosed_L/R,
            Blink_L/R, Mouth_Neutral|Surprised|Happy, Fx_Alert), Leg_FL/FR/BL/BR, Tail. Hals en dijen zitten in het lijf.
Standaard verborgen: EyeClosed_*, Blink_*, Mouth_Surprised, Mouth_Happy, Fx_Alert, Ticket.
Dezelfde knoopnamen als schaap en koe, dus PlaygroundAnimal en CharacterFace werken ongewijzigd.

Kleuren: ramps wool (vacht), scarf_cream (snuit), safari_hat (hoorns), hair_brown (hoeven), parchment/station_navy
(kaartje), accent_yellow (alert).
Uitvoer: Assets/Art/Models/Animals/Goat/Goat.fbx (+ ArtSource/Exports/Animals/Goat.glb)
Gebruik:  python ArtSource/Animals/Goat/build_goat.py
"""
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import animal_kit as ak  # noqa: E402
from animal_kit import ck, mk, DEG  # noqa: E402

ASSET = "Goat"
P = "M_Goat_"

BODY_C = np.array([0.0, 0.48, 0.0])             # draaipunt van het lijf
NECK = np.array([0.0, 0.70, 0.29])              # draaipunt van de kop (bovenaan de hals)
EYE_X, EYE_Y, EYE_R = 0.064, 0.855, 0.07
MOUTH_Y = 0.715
LEGS = {"FL": (0.085, 0.17, 0.37), "FR": (-0.085, 0.17, 0.37), "BL": (0.09, -0.25, 0.39), "BR": (-0.09, -0.25, 0.39)}


def materials(sc):
    ak.face_materials(sc, P)
    ck.material(sc, P + "Coat", "wool", 0.32, 0.22, paint=1.0, cells=0.35)
    ck.material(sc, P + "CoatShade", "scarf_cream", 0.30, 0.22, paint=1.0, cells=0.3)
    ck.material(sc, P + "Muzzle", "scarf_cream", 0.10, 0.25, paint=1.0, cells=0.3)
    ck.material(sc, P + "Nostril", "skin", -0.45, 0.25)
    ck.material(sc, P + "EarInner", "skin", 0.10, 0.25)
    ck.material(sc, P + "Horn", "safari_hat", -0.10, 0.30)
    ck.material(sc, P + "Hoof", "hair_brown", -0.15, 0.25)
    ck.material(sc, P + "Ticket", "parchment", 0.30, 0.20)
    ck.material(sc, P + "TicketStub", "station_navy", 0.0, 0.25)
    ck.material(sc, P + "Alert", "accent_yellow", 0.0, 0.30, noShadow=True)


def build_body():
    """Eén organisch lijf (wereldcoördinaten): diepe borst, schoft, ingetrokken buik, ronde billen, dijen waar de
    poten in verdwijnen en de hals tot onder de kop, allemaal in elkaar overlopend. Lichte buik ingesneden."""
    sph = [((0, 0.50, 0.15), 0.15), ((0, 0.43, 0.15), 0.12), ((0, 0.56, 0.11), 0.11),
           ((0, 0.50, -0.03), 0.14), ((0, 0.45, -0.05), 0.12),
           ((0, 0.52, -0.20), 0.15), ((0.06, 0.53, -0.23), 0.12), ((-0.06, 0.53, -0.23), 0.12),
           ((0.085, 0.43, -0.25), 0.10), ((-0.085, 0.43, -0.25), 0.10),
           ((0.06, 0.47, 0.17), 0.085), ((-0.06, 0.47, 0.17), 0.085),
           ((0.085, 0.37, 0.17), 0.058), ((-0.085, 0.37, 0.17), 0.058),
           ((0, 0.60, 0.20), 0.09), ((0, 0.67, 0.25), 0.075), ((0, 0.74, 0.29), 0.068)]
    body = ck.blob([(np.array(c, float), r) for c, r in sph], P + "Coat", spacing=0.024, k=0.035, margin=0.08)

    def belly(Q):
        return (Q[:, 1] - 0.355) * 12.0
    return ak.paint_field(body, belly, P + "CoatShade")


def build_head():
    """Langwerpige geitenkop (wereldcoördinaten): bolle schedel met voorhoofd, wangen, een snuit die naar voren en
    iets omlaag loopt en een kin; de snuit is crème met neusgaten (ingesneden)."""
    sph = [((0, 0.84, 0.34), 0.105), ((0, 0.865, 0.39), 0.085), ((0.045, 0.80, 0.38), 0.08),
           ((-0.045, 0.80, 0.38), 0.08), ((0, 0.785, 0.45), 0.074), ((0, 0.755, 0.505), 0.066),
           ((0, 0.738, 0.545), 0.056), ((0, 0.712, 0.47), 0.05)]
    head = ck.blob([(np.array(c, float), r) for c, r in sph], P + "Coat", spacing=0.014, k=0.03, margin=0.06)

    def snout(Q):
        return (0.515 - Q[:, 2]) * 40.0 + np.maximum(0.0, Q[:, 1] - 0.79) * 80.0
    head = ak.paint_field(head, snout, P + "Muzzle")

    def nostrils(V):
        d = np.full(len(V), 1e9)
        for s in (1, -1):
            c = np.array([s * 0.024, 0.758, 0.6])
            d = np.minimum(d, np.linalg.norm((V - c) / np.array([0.013, 0.008, 0.03]), axis=1) - 1.0)
        return d
    return ak.paint_field(head, nostrils, P + "Nostril", only=P + "Muzzle")


def build_leg(h, back):
    """Poot (lokaal: oorsprong = bovenkant, in de dij): stevig bovenbeen, knie, dunne pijp, koot en hoef.
    Achterpoten knikken bij de hak naar achteren, voorpoten bij de knie heel licht naar voren."""
    fr = [0.0, 0.12, 0.3, 0.46, 0.52, 0.6, 0.8, 0.85, 0.87, 0.93, 0.985, 1.0]
    rr = [0.0, 0.046, 0.038, 0.033, 0.035, 0.026, 0.025, 0.029, 0.033, 0.036, 0.034, 0.0]
    prof = [(r, -f * h) for r, f in zip(rr, fr)]
    prof[0] = (0.0, 0.0)
    leg = mk.lathe(prof, 14, mat=P + "Coat")
    hoof_y = -(1.0 - 0.06 / h) * h
    leg.M = [P + "Hoof" if leg.V[list(f), 1].mean() < hoof_y else P + "Coat" for f in leg.F]
    V = leg.V.copy()
    f = np.clip(-V[:, 1] / h, 0, 1)
    if back:
        V[:, 2] += np.interp(f, [0.0, 0.25, 0.55, 1.0], [0.0, 0.015, -0.055, -0.005])
    else:
        V[:, 2] += np.interp(f, [0.0, 0.48, 1.0], [0.0, 0.012, 0.0])
    leg.V = V
    return leg


def build_horn(side):
    """Hoorn (lokaal: voet in de oorsprong): stevige voet die naar achteren en iets naar buiten krult, spitse punt."""
    pts = [(0.0, -0.02, 0.0), (side * 0.012, 0.06, -0.03), (side * 0.03, 0.12, -0.1), (side * 0.045, 0.13, -0.18),
           (side * 0.05, 0.1, -0.23)]
    return ck.tube(pts, 0.03, P + "Horn", n=20, seg=12, r_end=0.007)


def build_ear(side):
    """Hangoor: lang en plat, schuin omlaag opzij; roze binnenkant in het oppervlak."""
    ear = ak.superellipsoid(0.085, 0.03, 0.026, 24, 12, mat=P + "Coat")
    V = ear.V.copy()
    t = np.clip((V[:, 0] + 0.085) / 0.17, 0, 1)
    V[:, 1] *= 0.6 + 0.7 * np.sin(t * math.pi * 0.8)
    V[:, 0] += 0.07
    ear.V = V

    def inner(Q):
        q = (Q - np.array([0.08, 0.0, 0.022])) / np.array([0.055, 0.02, 0.028])
        return np.linalg.norm(q, axis=1) - 1.0
    ear = ak.paint_field(ear, inner, P + "EarInner")
    return ear if side > 0 else ear.transform(s=(-1, 1, 1))


def build_beard():
    """Sik onder de kin: een vol wit plukje dat naar een punt toeloopt (wereldcoördinaten)."""
    sph = [((0, 0.68, 0.47), 0.036), ((0, 0.64, 0.478), 0.03), ((0, 0.60, 0.482), 0.021), ((0, 0.57, 0.484), 0.012)]
    return ck.blob([(np.array(c, float), r) for c, r in sph], P + "Coat", spacing=0.006, k=0.012)


def build_tail():
    """Staartje (lokaal: aanhechting in de oorsprong) dat parmantig omhoog wipt."""
    pts = [(0.0, -0.01, 0.02), (0.0, 0.04, -0.02), (0.0, 0.1, -0.035)]
    return ck.tube(pts, 0.028, P + "Coat", n=10, seg=10, r_end=0.012)


def build_ticket():
    """Treinkaartje (zoals Prop_Ticket) dat dwars uit de bek hangt; lokaal: midden van het kaartje."""
    w, h, t = 0.13, 0.07, 0.004
    body = mk.rounded_box(w * 0.66, h, t, 0.0015, 1, mat=P + "Ticket").transform(t=(-w * 0.17, 0, 0))
    stub = mk.rounded_box(w * 0.3, h, t, 0.0015, 1, mat=P + "TicketStub").transform(t=(w * 0.34, 0, 0))
    return mk.merge(body, stub).transform(R=mk.rot_z(-0.12) @ mk.rot_x(-0.25))           # dwars in de bek, hangt iets


def build_scene():
    sc = mk.Scene(ASSET)
    materials(sc)
    sc.add(mk.Part(ASSET, None))
    sc.add(mk.Part("Body", build_body().transform(t=-BODY_C), tuple(BODY_C), ASSET, ao_group="body", gradient=0.14))
    head = build_head()
    sc.add(mk.Part("Head", head.transform(t=-NECK), tuple(NECK - BODY_C), "Body", ao_group="head", gradient=0.08))
    sc.add(mk.Part("Beard", build_beard().transform(t=-NECK), (0, 0, 0), "Head", ao_group="beard", gradient=0.0))
    for side, nm in ((1, "L"), (-1, "R")):
        hroot = np.array([side * 0.045, 0.925, 0.335])
        sc.add(mk.Part("Horn_" + nm, build_horn(side), tuple(hroot - NECK), "Head", mk.rot_x(-12 * DEG),
                       ao_group="horn", gradient=0.0))
        eroot = np.array([side * 0.09, 0.85, 0.31])
        R = mk.rot_y(side * 25 * DEG) @ mk.rot_z(-side * 55 * DEG)
        sc.add(mk.Part("Ear_" + nm, build_ear(side), tuple(eroot - NECK), "Head", R, ao_group="head", gradient=0.0))
    ak.add_face(sc, P, head, "Head", NECK, EYE_X, EYE_Y, EYE_R, (0.0, MOUTH_Y), lid_mat=P + "Coat",
                mouth_scale=0.75, eye_sink=0.30, eye_fwd=0.3)
    tpos = np.array([0.0, 0.705, 0.6])                                 # dwars in de bek: steekt aan beide kanten uit
    sc.add(mk.Part("Ticket", build_ticket(), tuple(tpos - NECK), "Head", mk.rot_y(0.15), visible=False,
                   ao_group="fx", gradient=0.0))
    marks = ak.alert_marks(P + "Alert", r0=0.05, length=0.08, width=0.024)
    sc.add(mk.Part("Fx_Alert", marks, tuple(np.array([-0.13, 1.02, 0.34]) - NECK), "Head", mk.rot_z(42 * DEG),
                   visible=False, ao_group="fx", gradient=0.0))
    for nm, (x, z, top) in LEGS.items():
        sc.add(mk.Part("Leg_" + nm, build_leg(top, nm[0] == "B"), tuple(np.array([x, top, z]) - BODY_C), "Body",
                       ao_group="legs", ao_receive=("body",), gradient=0.0))
    troot = np.array([0.0, 0.6, -0.33])
    sc.add(mk.Part("Tail", build_tail(), tuple(troot - BODY_C), "Body", ao_group="tail", gradient=0.0))
    return sc


def main():
    ak.finish(build_scene(), ASSET)


if __name__ == "__main__":
    main()
