"""Export English variants for the four signs with text baked into their meshes."""
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "GrandStation"))

import gs_interior
import service_markers as markers
from station_common import MATERIALS, ROOT, mk, unity_assets

OUTPUT = "Assets/Resources/EnglishSigns"


def export(name, mesh, density, radius):
    scene = mk.Scene(name)
    materials = {}
    for material in sorted(set(mesh.M)):
        ramp, smoothness, shift, options = MATERIALS[material]
        scene.material(material, ramp[2], ramp, smoothness, ramp_shift=shift, opts=dict(options))
        # Reuse the material binding of the base model instead of duplicating materials.
        meta = Path(ROOT, f"Assets/Art/Materials/Environment/Station/{material}.mat.meta")
        materials[material] = next(line.split()[1] for line in meta.read_text().splitlines() if line.startswith("guid:"))
    scene.add(mk.Part(name, None))
    scene.add(mk.Part("Mesh", mesh, (0, 0, 0), name))
    scene.parts[-1].gradient = 0.2
    scene.facet_all()
    scene.bake_shading(density=density, radius=radius, noise_freq=0.9, edge_range=(3.0, 12.0), max_samples=60000)
    relative = f"{OUTPUT}/{name}.fbx"
    model = Path(ROOT, relative)
    scene.write_fbx_ascii(model)
    trim_lines(model)
    unity_assets.model_meta(ROOT, relative, materials)
    trim_lines(model.with_suffix(".fbx.meta"))


def trim_lines(path):
    path.write_text("".join(f"{line.rstrip()}\n" for line in path.read_text().splitlines()), newline="\n")


def main():
    Path(ROOT, OUTPUT).mkdir(parents=True, exist_ok=True)
    unity_assets.folder_meta(ROOT, OUTPUT)
    trim_lines(Path(ROOT, f"{OUTPUT}.meta"))
    export("Service_ZoneMark_Cargo", markers.zone_mark(3.2, 1.7, "M_Stn_Yellow", markers._crate_icon, "CARGO"), 700, 0.06)
    export("Service_ZoneMark_Luggage", markers.zone_mark(2.5, 1.7, "M_Stn_Leaf", markers._suitcase_icon, "LUGGAGE"), 700, 0.06)
    export("Service_ZoneMark_Practice", markers.zone_mark(1.75, 1.25, "M_Stn_Yellow", markers._suitcase_icon, "PRACTICE", 0.115), 700, 0.06)
    export("GS_DepartureBoard", gs_interior.departure_board(title_text="DEPARTURES")[0], 160, 0.30)


if __name__ == "__main__":
    main()
