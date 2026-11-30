"""Geit — ondeugend, snel en altijd op zoek naar iets om op te eten (Onboard Chaos OC-04, conceptbladen 'ontsnapte geit').

Silhouet eerst: een slank, wat hoekig crème lijf op lange dunne poten met donkere hoefjes, een lange kop met een
lichte snuit, grote ogen van de personages, twee naar achteren gebogen hoorns, hangoren opzij, een sikje en een
staartje dat rechtop staat. In de bek kan een treinkaartje hangen (knoop `Ticket`, standaard verborgen).

Hiërarchie: Goat › Body › Head › (Muzzle, Beard, Horn_L/R, Ear_L/R, Ticket, Eye_L/R › Pupil_L/R, EyeClosed_L/R,
            Blink_L/R, Mouth_Neutral|Surprised|Happy, Fx_Alert), Neck, Leg_FL/FR/BL/BR, Tail.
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

BODY_C = np.array([0.0, 0.46, -0.04])
BODY_R = (0.175, 0.165, 0.32)
NECK = np.array([0.0, 0.60, 0.25])               # draaipunt van de kop (bovenaan de hals)
HEAD_C = np.array([0.0, 0.72, 0.34])
HEAD_R = (0.125, 0.13, 0.155)
MUZZLE_C = np.array([0.0, 0.655, 0.455])
MUZZLE_R = (0.088, 0.078, 0.085)
EYE_X, EYE_Y, EYE_R = 0.072, 0.755, 0.074
MOUTH_Y = 0.625
LEGS = {"FL": (0.095, 0.17), "FR": (-0.095, 0.17), "BL": (0.10, -0.24), "BR": (-0.10, -0.24)}
LEG_TOP = 0.34


def materials(sc):
    ak.face_materials(sc, P)
    ck.material(sc, P + "Coat", "wool", 0.30, 0.22, paint=1.0, cells=0.35)
    ck.material(sc, P + "CoatShade", "wool", -0.05, 0.22, paint=1.0, cells=0.3)
    ck.material(sc, P + "Muzzle", "scarf_cream", 0.15, 0.25, paint=1.0, cells=0.3)
    ck.material(sc, P + "Nostril", "skin", -0.45, 0.25)
    ck.material(sc, P + "EarInner", "skin", 0.10, 0.25)
    ck.material(sc, P + "Horn", "safari_hat", -0.10, 0.30)
    ck.material(sc, P + "Hoof", "hair_brown", -0.15, 0.25)
    ck.material(sc, P + "Ticket", "parchment", 0.30, 0.20)
    ck.material(sc, P + "TicketStub", "station_navy", 0.0, 0.25)
    ck.material(sc, P + "Alert", "accent_yellow", 0.0, 0.30, noShadow=True)


def build_body():
    """Slank, licht hoekig lijf (zacht-vierkante doorsnede), iets hoger aan de schouder dan aan het kruis."""
    body = ak.superellipsoid(*BODY_R, seg=48, rings=26, mat=P + "Coat", nv=2.6, nh=2.8)
    V = body.V.copy()
    V[:, 1] += 0.03 * np.clip(V[:, 2] / BODY_R[2], -1, 1)            # schoft iets hoger
    body.V = V

    def belly(Q):                                                    # lichte buik ín het oppervlak
        return (Q[:, 1] + 0.11) * 8.0
    body = ak.paint_field(body, belly, P + "CoatShade")
    return body.transform(t=BODY_C)


def build_neck():
    """Hals: taps van de borst naar onder de kop (lokaal t.o.v. het lijf)."""
    pts = [(0.0, 0.50, 0.17), (0.0, 0.58, 0.24), (0.0, 0.66, 0.29)]
    return ck.tube(pts, 0.095, P + "Coat", n=12, seg=16, r_end=0.075)


def build_head():
    head = ak.superellipsoid(*HEAD_R, seg=44, rings=24, mat=P + "Coat", nv=2.4, nh=2.4)
    V = head.V.copy()
    V[:, 2] += 0.05 * np.clip(-V[:, 1] / HEAD_R[1], 0, 1)          # kaak schuift naar voren: lange geitenkop
    head.V = V
    return head.transform(t=HEAD_C)


def build_muzzle():
    mz = ak.superellipsoid(*MUZZLE_R, seg=40, rings=22, mat=P + "Muzzle", nv=2.4, nh=2.5).transform(t=MUZZLE_C)

    def nostrils(V):
        d = np.full(len(V), 1e9)
        for s in (1, -1):
            c = MUZZLE_C + np.array([s * 0.032, 0.03, MUZZLE_R[2] - 0.01])
            d = np.minimum(d, np.linalg.norm((V - c) / np.array([0.015, 0.009, 0.03]), axis=1) - 1.0)
        return d
    return ak.paint_field(mz, nostrils, P + "Nostril")


def build_horn(side):
    """Hoorn (lokaal: voet in de oorsprong): stevige voet die naar achteren en iets naar buiten krult, spitse punt."""
    pts = [(0.0, -0.02, 0.0), (side * 0.012, 0.06, -0.03), (side * 0.03, 0.12, -0.1), (side * 0.045, 0.13, -0.18),
           (side * 0.05, 0.1, -0.23)]
    return ck.tube(pts, 0.032, P + "Horn", n=20, seg=12, r_end=0.008)


def build_ear(side):
    """Hangoor: plat en langwerpig, schuin naar beneden opzij; roze binnenkant in het oppervlak."""
    ear = ak.superellipsoid(0.09, 0.034, 0.028, 24, 12, mat=P + "Coat")
    V = ear.V.copy()
    t = np.clip((V[:, 0] + 0.09) / 0.18, 0, 1)
    V[:, 1] *= 0.6 + 0.6 * np.sin(t * math.pi * 0.8)
    V[:, 0] += 0.075
    ear.V = V

    def inner(Q):
        q = (Q - np.array([0.085, 0.0, 0.025])) / np.array([0.06, 0.022, 0.03])
        return np.linalg.norm(q, axis=1) - 1.0
    ear = ak.paint_field(ear, inner, P + "EarInner")
    return ear if side > 0 else ear.transform(s=(-1, 1, 1))


def build_beard():
    """Sikje onder de kin: taps plukje dat iets naar voren wijst."""
    pts = [(0.0, 0.62, 0.40), (0.0, 0.56, 0.42), (0.0, 0.5, 0.405)]
    return ck.tube(pts, 0.03, P + "CoatShade", n=10, seg=10, r_end=0.008)


def build_tail():
    """Staartje (lokaal: aanhechting in de oorsprong) dat rechtop staat."""
    pts = [(0.0, -0.01, 0.02), (0.0, 0.04, -0.02), (0.0, 0.1, -0.03)]
    return ck.tube(pts, 0.03, P + "Coat", n=10, seg=10, r_end=0.012)


def build_ticket():
    """Treinkaartje (zoals Prop_Ticket) dat dwars uit de bek hangt; lokaal: midden van het kaartje."""
    w, h, t = 0.13, 0.07, 0.004
    body = mk.rounded_box(w * 0.66, h, t, 0.0015, 1, mat=P + "Ticket").transform(t=(-w * 0.17, 0, 0))
    stub = mk.rounded_box(w * 0.3, h, t, 0.0015, 1, mat=P + "TicketStub").transform(t=(w * 0.34, 0, 0))
    return mk.merge(body, stub).transform(R=mk.rot_y(math.pi / 2) @ mk.rot_x(-0.25))


def build_scene():
    sc = mk.Scene(ASSET)
    materials(sc)
    sc.add(mk.Part(ASSET, None))
    sc.add(mk.Part("Body", build_body().transform(t=-BODY_C), tuple(BODY_C), ASSET, ao_group="body", gradient=0.14))
    sc.add(mk.Part("Neck", build_neck().transform(t=-BODY_C), (0, 0, 0), "Body", ao_group="body", gradient=0.08))
    head = build_head()
    muzzle = build_muzzle()
    sc.add(mk.Part("Head", head.transform(t=-NECK), tuple(NECK - BODY_C), "Body", ao_group="head",
                   ao_receive=("muzzle",), gradient=0.08))
    sc.add(mk.Part("Muzzle", muzzle.transform(t=-NECK), (0, 0, 0), "Head", ao_group="muzzle", gradient=0.06))
    sc.add(mk.Part("Beard", build_beard().transform(t=-NECK), (0, 0, 0), "Head", ao_group="muzzle", gradient=0.0))
    for side, nm in ((1, "L"), (-1, "R")):
        hroot = np.array([side * 0.055, 0.83, 0.32])
        sc.add(mk.Part("Horn_" + nm, build_horn(side), tuple(hroot - NECK), "Head", mk.rot_x(-12 * DEG),
                       ao_group="horn", gradient=0.0))
        eroot = np.array([side * 0.11, 0.77, 0.28])
        R = mk.rot_y(side * 20 * DEG) @ mk.rot_z(-side * 32 * DEG)
        sc.add(mk.Part("Ear_" + nm, build_ear(side), tuple(eroot - NECK), "Head", R, ao_group="head", gradient=0.0))
    ak.add_face(sc, P, head, "Head", NECK, EYE_X, EYE_Y, EYE_R, (0.0, MOUTH_Y), lid_mat=P + "Coat",
                mouth_mesh=muzzle, mouth_scale=0.85, eye_sink=0.12, eye_fwd=0.45)
    tpos = MUZZLE_C + np.array([0.05, -0.05, 0.06])
    sc.add(mk.Part("Ticket", build_ticket(), tuple(tpos - NECK), "Head", mk.rot_y(0.35), visible=False,
                   ao_group="fx", gradient=0.0))
    marks = ak.alert_marks(P + "Alert", r0=0.05, length=0.08, width=0.024)
    sc.add(mk.Part("Fx_Alert", marks, tuple(np.array([-0.15, 0.95, 0.33]) - NECK), "Head", mk.rot_z(42 * DEG),
                   visible=False, ao_group="fx", gradient=0.0))
    for nm, (x, z) in LEGS.items():
        sc.add(mk.Part("Leg_" + nm, ak.leg(0.034, 0.042, 0.06, LEG_TOP, P + "Coat", P + "Hoof"),
                       tuple(np.array([x, LEG_TOP, z]) - BODY_C), "Body", ao_group="legs", ao_receive=("body",),
                       gradient=0.0))
    troot = BODY_C + np.array([0.0, 0.12, -BODY_R[2] + 0.02])
    sc.add(mk.Part("Tail", build_tail(), tuple(troot - BODY_C), "Body", ao_group="tail", gradient=0.0))
    return sc


def main():
    ak.finish(build_scene(), ASSET)


if __name__ == "__main__":
    main()
