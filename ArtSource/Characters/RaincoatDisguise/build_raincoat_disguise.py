"""Raincoat disguise built with the campaign character kit. Run from the repository root.

The two mesh groups are the passenger and the empty coat. The ticket grip is an
anchor on the raised hand. An optional QA path gets the baked mesh data so an
existing Windows player can render the art without rebuilding its scenes.
"""
import argparse
import json
import pathlib
import sys

import numpy as np

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1]))
import character_kit as ck
from character_kit import mk, bc, DEG, unity_assets

P = "M_Raincoat_"
NAME = "RaincoatDisguise"


def materials(scene):
    ck.face_materials(scene, P)
    ck.material(scene, P + "Canvas", "accent_yellow", -0.19, .25, paint=1.1, edge=.54, spec=.08)
    ck.material(scene, P + "Folds", "accent_yellow", -0.46, .25, paint=.8, spec=.04)
    ck.material(scene, P + "Lining", "station_navy", .02, .25, spec=0.0)
    ck.material(scene, P + "Buttons", "gold_trim", -0.09, .30, spec=.14)
    ck.material(scene, P + "Leather", "boot_brown", -0.09, .23, spec=.06)
    ck.material(scene, P + "Hair", "hair_brown", -.18, .25, spec=.04)


def coat():
    # Round shoulders and a loose, wider skirt. The closed return is the visible inner hem.
    outer = [(1.17, .12), (1.24, .145), (1.23, .178), (1.135, .27), (1.086, .338),
             (1.11, .345), (1.105, .373), (1.065, .380), (1.015, .43), (1.01, .486),
             (.91, .526), (.68, .55), (.61, .557)]
    inner = [(.53, .547), (.59, .526), (.84, .484), (.95, .43), (1.0, .35),
             (1.06, .27), (1.15, .177), (1.16, .147), (1.105, .13)]
    shell = ck.body_band(1.0, outer + inner, P + "Canvas", seg=34, n=2.24)
    shell.M = [P + ("Lining" if min(face) // 34 >= len(outer) - 1 else
                   "Folds" if .343 <= shell.V[list(face), 1].mean() <= .378 else "Canvas")
               for face in shell.F]
    details = [shell]

    for side in [-1, 1]:
        lap = [(side*x, y) for x, y in [(0.065, .55), (.154, .515), (.137, .475),
                (.170, .465), (.079, .409), (.036, .431), (.088, .495)]]
        details.append(ck.front_plate(lap if side < 0 else lap[::-1], .009, P + "Folds", .035, .004))
        panel = ck.plate([(-.07, -.017), (.057, -.018), (.071, .018), (-.060, .025)],
                         .012, P + "Folds", chamfer=.005)
        details.append(ck.wrap(panel.transform(R=mk.rot_z(side * -11 * DEG)), side * 39 * DEG, .29, .064))
        for y in [.445, .403, .303, .260]:
            x = side * .067
            z = shell_front(x, y, outer) + .005
            button = mk.ellipsoid(.018, .017, .009, 14, 8, mat=P + "Buttons", n=2.35)
            details.append(button.transform(t=(x, y, z)))

    buckle = ck.squircle_ring(.076, .037, .0065, P + "Buttons", seg=18, expo=4.0)
    details.append(buckle.transform(t=(.009, .359, shell_front(.009, .359, outer) + .007)))
    return mk.merge(*details)


def shell_front(x, y, outer):
    radial = np.interp(y, [row[1] for row in outer], [row[0] for row in outer])
    width = radial * ck.BODY_R
    return width * ck.BODY_DEPTH * (1 - abs(x / width) ** 2.24) ** (1 / 2.24)


def hat():
    # Waxed sou'wester: short peak above the eyes, longer brim over the back of the neck.
    crown = mk.lathe([(0, -.012), (.84, -.011), (1, .012), (1.005, .040),
        (.96, .078), (.87, .125), (.75, .148), (.65, .162), (.38, .168), (0, .160)],
        36, .236, .212, 2.38, mat=P + "Canvas")
    brim = mk.lathe([(0, -.028), (.60, -.027), (.82, -.040), (.97, -.065),
        (1.0, -.063), (1.014, -.051), (1.0, -.039), (.92, -.030), (.71, -.010), (0, -.011)],
        36, .321, .327, 2.14, mat=P + "Canvas")
    face_centers = np.array([brim.V[list(face)].mean(axis=0) for face in brim.F])
    brim.M = [P + ("Lining" if y < -.035 and np.hypot(x / .321, z / .327) < .94 else
                   "Folds" if np.hypot(x / .321, z / .327) > .94 else "Canvas")
              for x, y, z in face_centers]
    sweep = np.clip(-brim.V[:, 2] / .327, 0, 1)
    brim.V[:, 1] -= .062 * sweep ** 1.7
    brim.V[:, 2] *= np.where(brim.V[:, 2] > 0, .88, 1.14)
    band = mk.lathe([(1.0, .013), (1.026, .020), (1.026, .047), (.975, .053), (.974, .045)],
        36, .236, .212, 2.38, closed=True, mat=P + "Lining")
    stitch = mk.lathe([(.827, .134), (.832, .136), (.830, .141), (.806, .141)],
        36, .236, .212, 2.38, closed=True, mat=P + "Folds")
    studs = [mk.ellipsoid(.010, .009, .011, 10, 6, mat=P + "Buttons")
             .transform(t=(side * .224, .035, .093)) for side in (-1, 1)]
    bow = mk.merge(crown, brim, band, stitch, *studs)
    return bow.transform(R=mk.rot_z(-7 * DEG) @ mk.rot_x(-7 * DEG), t=(.012, 1.043, .005))


def suspicious_brows():
    brows = []
    for side, lift in [(-1, .014), (1, -.003)]:
        arc = [(side * x, y + lift, .008) for x, y in
               [(.041, .951), (.081, .968), (.130, .974), (.175, .954)]]
        brows.append(ck.tube([ck.front_point(*point)[0] for point in arc],
                             .013, P + "Hair", n=12, seg=8))
    return mk.merge(*brows)


def moustache():
    halves = []
    for side in [-1, 1]:
        pts = [ck.front_point(side * x, y, out)[0] for x, y, out in
               [(0, .665, .013), (.042, .663, .029), (.095, .646, .030), (.135, .662, .023)]]
        halves.append(ck.tube(pts, .018, P + "Hair", n=15, seg=9))
    return mk.merge(*halves)


def briefcase():
    body = mk.rounded_box(.27, .23, .092, .025, 3, mat=P + "Leather")
    seam = mk.rounded_box(.247, .105, .017, .008, 2, mat=P + "Hair").transform(t=(0, .049, .049))
    handle = ck.tube([(-.051, .111, 0), (-.043, .152, 0), (.043, .152, 0), (.052, .111, 0)],
                     .010, P + "Lining", n=14)
    latches = [mk.rounded_box(.036, .032, .016, .006, 2, mat=P + "Buttons").transform(t=(x,.024,.065))
               for x in (-.073, .073)]
    return mk.merge(body, seam, handle, *latches)


def camera():
    body = mk.rounded_box(.187, .114, .064, .015, 3, mat=P + "Lining")
    barrel = mk.lathe([(0, .02), (.95, .02), (1, .043), (.94, .089), (.82, .09),
                      (.75, .085), (0, .075)], 20, .044, .044, mat=P + "Hair")
    barrel = barrel.transform(R=mk.rot_x(90 * DEG))
    rim = mk.torus(.035, .004, 20, 6, mat=P + "Buttons").transform(R=mk.rot_x(90 * DEG), t=(0, 0, .089))
    shutter = mk.rounded_box(.040, .019, .022, .005, 2, mat=P + "Buttons").transform(t=(.052, .063, 0))
    return mk.merge(body, barrel, rim, shutter)


def stretch(points):
    """Extend the coat legs and torso. Keep the canonical face proportions."""
    result = points.copy()
    y = np.clip((points[:, 1] - .11) / (.55 - .11), 0, 1)
    result[:, 1] += .348 * y * y * (3 - 2*y)
    return result


def mesh_faces(mesh, selected):
    indices = sorted({index for face_index in selected for index in mesh.F[face_index]})
    index_map = {index: i for i, index in enumerate(indices)}
    return mk.Mesh(
        mesh.V[indices],
        [tuple(index_map[index] for index in mesh.F[i]) for i in selected],
        [mesh.M[i] for i in selected],
        C=mesh.C[indices],
    )


def asset():
    worn = mk.Scene("Worn")
    materials(worn)
    cuff = .235
    ck.add_body(worn, [(None, .09, P + "Leather"), (.09, cuff, P + "Lining"), (cuff, .26, P + "Lining"),
                       (.26, bc.Y_COLLAR, P + "Canvas"), (bc.Y_COLLAR, None, P + "Skin")])
    ck.add_face(worn, P, extra_mouths=("Smile",), default_mouth="Smile")
    ck.add_detail(worn, "SuspiciousBrows", suspicious_brows())
    ck.add_detail(worn, "TailoredCoat", coat())
    ck.add_detail(worn, "Hat", hat())
    ck.add_detail(worn, "FalseMoustache", moustache())
    ck.add_arms(worn, ck.build_arm(P + "Canvas", P + "Skin", sleeve_bulge=1.12),
                {"L": ck.arm_pose(47, 6, side=1), "R": ck.arm_pose(30, 78, side=-1)})
    # Armen schuiven als geheel mee met de schouder: rekken maakt van de handen lange worsten.
    lift = {side: stretch(np.array([worn.world_matrix(worn.get("Arm_" + side))[:3, 3]]))[0] -
            worn.world_matrix(worn.get("Arm_" + side))[:3, 3] for side in "LR"}
    hand_l = worn.world_matrix(worn.get("Hand_L"))[:3, 3] + lift["L"]
    hand_r = worn.world_matrix(worn.get("Hand_R"))[:3, 3] + lift["R"]
    worn.bake_shading(density=2000, radius=.084, noise_freq=4.5, edge_range=(12, 42))
    result = mk.Scene(NAME)
    result.materials = worn.materials
    result.add(mk.Part(NAME, None))
    result.add(mk.Part("WornRaincoat", None, parent=NAME))
    parts = []
    for part in worn.parts:
        if not part.visible or part.mesh is None:
            continue
        matrix = worn.world_matrix(part)
        mesh = part.mesh.transform(R=matrix[:3,:3], t=matrix[:3,3])
        if part.name == "Body":
            centers = np.array([mesh.V[list(face)].mean(axis=0) for face in mesh.F])
            for side, name in ((1, "Foot_L"), (-1, "Foot_R")):
                foot = mesh_faces(mesh, np.flatnonzero((centers[:, 1] < cuff) & (side * centers[:, 0] > 0)))
                pivot = stretch(np.array([(side * .17, cuff, 0)]))[0]
                foot.V = stretch(foot.V) - pivot
                result.add(mk.Part(name, foot, tuple(pivot), "WornRaincoat"))
            mesh = mesh_faces(mesh, np.flatnonzero(centers[:, 1] >= cuff))
        mesh.V = mesh.V + lift[part.name[-1]] if part.name.startswith("Arm_") else stretch(mesh.V)
        mesh.N = None
        parts.append(mesh)
    result.add(mk.Part("TailoredModel", mk.merge(*parts), parent="WornRaincoat"))
    grip = hand_r + np.array([-.011, .009, .088])
    result.add(mk.Part("TicketGrip", None, tuple(grip), "WornRaincoat"))
    case_rotation = mk.rot_z(8 * DEG) @ mk.rot_y(86 * DEG)
    palm = hand_l + np.array([.026, -.064, .012])
    case = palm - case_rotation @ np.array([0, .151, 0])
    result.add(mk.Part("Briefcase", briefcase(), tuple(case), "WornRaincoat", case_rotation))
    result.add(mk.Part("Camera", camera(), (.10, .755, .304), "WornRaincoat", mk.rot_z(-14 * DEG)))

    empty = coat().transform(s=(.93, 1.47, .72), t=(0, -.48, 0))
    sleeves = [ck.build_arm(P + "Canvas", P + "Canvas", sleeve_bulge=1.13).transform(
        R=mk.rot_z(side * 14 * DEG), s=(.91, 1.51, .74), t=(side * .238, .265, -.025))
        for side in [-1, 1]]
    result.add(mk.Part("LooseRaincoat", mk.merge(empty, *sleeves), pivot=(1.36, 0, 0), parent=NAME, gradient=.22))
    used = {material for part in result.parts if part.mesh is not None for material in part.mesh.M}
    result.materials = {name: value for name, value in result.materials.items() if name in used}
    return result


def preview_data(scene, path):
    """Exact geometry, palette and baked channels of the FBX for gameplay screenshot tests."""
    parts = []
    for item in scene.parts:
        part = dict(name=item.name, parent=item.parent or "", pivot=list(item.pivot))
        if item.rotation is not None:
            part["rotation"] = np.round(item.rotation, 6).flatten().tolist()
        if item.mesh is not None:
            part["vertices"] = np.round(item.mesh.V, 5).flatten().tolist()
            part["normals"] = np.round(mk.vertex_normals(item.mesh), 5).flatten().tolist()
            if item.mesh.C is not None:
                part["colors"] = np.round(item.mesh.C, 4).flatten().tolist()
            groups = []
            for name in dict.fromkeys(item.mesh.M):
                triangles = [int(p) for face, mat in zip(item.mesh.F, item.mesh.M) if mat == name
                             for i in range(1, len(face)-1) for p in (face[0], face[i], face[i+1])]
                material = scene.materials[name]
                groups.append(dict(indices=triangles, ramp=material["ramp"], shift=material["ramp_shift"],
                                   spec=material["opts"].get("spec", .12), rim=material["opts"].get("rim", .10)))
            part["groups"] = groups
        parts.append(part)
    path.write_text(json.dumps(dict(parts=parts), separators=(",", ":")), encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--preview-data", type=pathlib.Path)
    args = parser.parse_args()
    scene = asset()
    root = pathlib.Path(ck.ROOT)
    fbx = f"Assets/Resources/{NAME}.fbx"
    scene.write_fbx_ascii(str(root / fbx))
    scene.write_glb(str(root / "ArtSource" / "Exports" / f"{NAME}.glb"))
    materials = root / "Assets" / "Art" / "Materials" / "Characters" / NAME
    unity_assets.export_unity(str(root), scene, fbx, materials.relative_to(root).as_posix())
    generated = [materials.with_suffix(".meta"), root / fbx, (root / fbx).with_suffix(".fbx.meta")]
    for name in scene.materials:
        generated.extend((materials / f"{name}.mat", materials / f"{name}.mat.meta"))
    for asset_file in generated:
        contents = asset_file.read_text(encoding="utf-8")
        asset_file.write_text("\n".join(line.rstrip() for line in contents.splitlines()) + "\n", encoding="utf-8", newline="\n")
    if args.preview_data:
        preview_data(scene, args.preview_data)
    print(scene.stats())


if __name__ == "__main__":
    main()
