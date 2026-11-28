"""Zoekt doorsnijdingen en losse stukjes in een personage-GLB (aanvulling op zfight.py).

  * doorsnijding: een onderdeel steekt in een ander onderdeel (bv. hoedrand door de rugzak). Per paar knopen:
    hoeveel vertices van A binnen B liggen en hoe diep (gegeneraliseerd windingsgetal, werkt ook voor samengevoegde,
    overlappende vormen).
  * los: een klein stukje (ring, bloemetje, knoop) raakt niets: kleinste afstand tot de rest > GAP.

    python ArtSource/Tools/clip_check.py ArtSource/Exports/Looks/Tourist_Straw.glb [--only Look_] [--ignore Body,Hair]

Bedoelde overlap (haar in het hoofd, hoed om het hoofd, hand om een hengsel) staat er ook in: lees de lijst, het is
geen automatische afkeuring. Gebruik --pairs A:B om alleen bepaalde knopen te vergelijken.
"""
import math
import sys
from collections import defaultdict

import numpy as np

import zfight

GAP = 0.002


def winding(P, T, chunk=1500):
    """Gegeneraliseerd windingsgetal van punten P (N,3) t.o.v. driehoeken T (M,3,3): ~1 binnen, ~0 buiten."""
    out = np.zeros(len(P))
    for s in range(0, len(P), chunk):
        p = P[s:s + chunk, None, None, :]
        a, b, c = (T[None, :, k, :] - p[:, :, 0, :] for k in range(3))
        la, lb, lc = (np.linalg.norm(v, axis=2) for v in (a, b, c))
        det = np.einsum("nmi,nmi->nm", a, np.cross(b, c))
        den = la * lb * lc + np.einsum("nmi,nmi->nm", a, b) * lc + np.einsum("nmi,nmi->nm", a, c) * lb + \
            np.einsum("nmi,nmi->nm", b, c) * la
        out[s:s + chunk] = (2 * np.arctan2(det, den)).sum(1) / (4 * math.pi)
    return out


def components(T):
    """Splits driehoeken in samenhangende stukken (gedeelde posities)."""
    P = np.round(T.reshape(-1, 3), 5)
    _, inv = np.unique(P, axis=0, return_inverse=True)
    inv = inv.reshape(-1, 3)
    parent = list(range(inv.max() + 1))

    def find(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x
    for a, b, c in inv:
        ra, rb, rc = find(a), find(b), find(c)
        parent[rb] = ra
        parent[find(rc)] = ra
    roots = np.array([find(v) for v in inv[:, 0]])
    return [T[roots == r] for r in np.unique(roots)]


def surface_points(T):
    pts = [T.reshape(-1, 3), T.mean(1)]
    for w in ((0.5, 0.5, 0), (0.5, 0, 0.5), (0, 0.5, 0.5)):
        pts.append(np.einsum("k,mkj->mj", np.array(w), T))
    return np.vstack(pts)


def tri_distance(P, T, chunk=300):
    """Exacte kleinste afstand van elk punt P (N,3) tot driehoeken T (M,3,3)."""
    out = np.full(len(P), np.inf)
    if not len(T):
        return out
    A, B, C = T[:, 0], T[:, 1], T[:, 2]
    AB, AC = B - A, C - A
    N = np.cross(AB, AC)
    N2 = np.maximum((N * N).sum(-1), 1e-18)

    def seg(p, X, Y):
        XY = Y - X
        t = np.clip(((p - X) * XY).sum(-1) / np.maximum((XY * XY).sum(-1), 1e-18), 0, 1)
        return np.linalg.norm(X + XY * t[..., None] - p, axis=-1)
    for s in range(0, len(P), chunk):
        p = P[s:s + chunk, None, :]
        AP = p - A
        h = (AP * N).sum(-1) / N2                              # projectie op het vlak
        Q = p - N * h[..., None]
        # barycentrisch: binnen de driehoek -> afstand tot het vlak, anders tot de dichtstbijzijnde rand
        e0 = (np.cross(B - A, Q - A) * N).sum(-1) >= 0
        e1 = (np.cross(C - B, Q - B) * N).sum(-1) >= 0
        e2 = (np.cross(A - C, Q - C) * N).sum(-1) >= 0
        plane = np.abs(h) * np.sqrt(N2)
        edge = np.minimum(np.minimum(seg(p, A, B), seg(p, B, C)), seg(p, C, A))
        out[s:s + chunk] = np.where(e0 & e1 & e2, plane, edge).min(1)
    return out


def nearest(A, B, cap=0.06):
    """Afstand van elk punt in A tot het dichtstbijzijnde punt in B (inf boven cap)."""
    try:
        from scipy.spatial import cKDTree
        return cKDTree(B).query(A, distance_upper_bound=cap)[0]
    except ImportError:
        from spatial_fallback import cKDTree
        return cKDTree(B).query(A, 1, cap)[0][:, 0]


def main():
    args = sys.argv[1:]
    path = args[0]
    only = args[args.index("--only") + 1] if "--only" in args else ""
    ignore = set(args[args.index("--ignore") + 1].split(",")) if "--ignore" in args else set()
    nodes = defaultdict(list)
    for name, T in zfight.glb_triangles(path):
        nodes[name.split("/")[0]].append(T)
    nodes = {k: np.concatenate(v) for k, v in nodes.items()}
    box = {k: (v.reshape(-1, 3).min(0), v.reshape(-1, 3).max(0)) for k, v in nodes.items()}
    names = sorted(nodes)
    found = 0
    for a in names:
        if only and not a.startswith(only):
            continue
        for b in names:
            if a == b or b in ignore:
                continue
            (la, ha), (lb, hb) = box[a], box[b]
            if (la > hb + 0.01).any() or (lb > ha + 0.01).any():
                continue
            P = np.unique(nodes[a].reshape(-1, 3), axis=0)
            inside = winding(P, nodes[b]) > 0.5
            if inside.sum() < 3:
                continue
            depth = nearest(P[inside], surface_points(nodes[b])).max()
            c = P[inside].mean(0)
            print(f"  doorsnijding {a} in {b}: {inside.sum()} vertices, tot {depth * 100:.1f} cm diep, rond "
                  f"({c[0]:.2f}, {c[1]:.2f}, {c[2]:.2f})")
            found += 1
    # losse stukjes
    for a in names:
        if only and not a.startswith(only):
            continue
        comps = components(nodes[a])
        if len(comps) < 2 and len(names) < 2:
            continue
        for i, C in enumerate(comps):
            lo, hi = C.reshape(-1, 3).min(0), C.reshape(-1, 3).max(0)
            if np.linalg.norm(hi - lo) > 0.30:
                continue
            others = np.concatenate([D for j, D in enumerate(comps) if j != i] + [nodes[k] for k in names if k != a])
            near = ((others.min(1) <= hi + 0.02) & (others.max(1) >= lo - 0.02)).all(1)
            S = surface_points(C)
            dist = tri_distance(S, others[near])
            c = (lo + hi) / 2
            if dist.min() > GAP:
                print(f"  los stukje in {a}: {len(C)} driehoeken, {dist.min() * 1000:.1f} mm van de rest, rond "
                      f"({c[0]:.2f}, {c[1]:.2f}, {c[2]:.2f})")
                found += 1
                continue
            # half los: in hoeveel van 16 sectoren rond het stukje raakt het niets (ringen die deels zweven)
            X = S - S.mean(0)
            _, sv, Vt = np.linalg.svd(X[::max(1, len(X) // 2000)], full_matrices=False)
            if sv[2] > 0.35 * sv[0]:                       # bolletjes/klodders hangen terecht aan één kant vast
                continue
            ang = np.arctan2(X @ Vt[1], X @ Vt[0])
            sector = ((ang + math.pi) / (2 * math.pi) * 16).astype(int) % 16
            touch = np.zeros(16, bool)
            present = np.zeros(16, bool)
            for s_ in range(16):
                m = sector == s_
                if m.any():
                    present[s_] = True
                    touch[s_] = dist[m].min() <= GAP
            loose = present & ~touch
            if loose.sum() >= 3:
                print(f"  deels los in {a}: {loose.sum()}/{present.sum()} sectoren raken niets "
                      f"(max {dist.max() * 1000:.0f} mm), {len(C)} driehoeken rond ({c[0]:.2f}, {c[1]:.2f}, {c[2]:.2f})")
                found += 1
    print(f"{path}: {found} meldingen")


if __name__ == "__main__":
    main()
