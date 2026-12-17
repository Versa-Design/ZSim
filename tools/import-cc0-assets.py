"""Copies the CC0 packs from builds/downloads/ into UnityProject/Assets/ZSim/ThirdParty/<pack>/ with their licences.

Only data files pass (models, textures, HDRIs, licence text); nothing in the downloads is executed. Re-runnable: files
are overwritten, nothing else is deleted. Usage: python -I tools/import-cc0-assets.py [--models light|all|none]
"""
import argparse
import pathlib
import shutil
import sys
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
DOWNLOADS = ROOT / "builds" / "downloads"
THIRD_PARTY = ROOT / "UnityProject" / "Assets" / "ZSim" / "ThirdParty"
DATA_EXTENSIONS = {".fbx", ".png", ".jpg", ".jpeg", ".hdr", ".txt"}  # .exr maps are left out: Unity would import them as float textures
LIGHT_MODELS = ["quiver_tree_01", "island_tree_02", "boulder_01", "rock_moss_set_01", "namaqualand_boulder_02", "nettle_plant"]
HEAVY_MODELS = ["island_tree_01", "jacaranda_tree", "coast_rocks_01", "pine_sapling_medium", "fir_tree_01", "pine_tree_01"]
TEXTURE_MAPS = ("Diffuse", "nor_gl", "Rough", "AO")  # Displacement is unused (no tessellation) and left out


def copy_file(source: pathlib.Path, target: pathlib.Path) -> int:
    if source.suffix.lower() not in DATA_EXTENSIONS:
        return 0
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, target)
    return source.stat().st_size


def extract_kenney(zip_path: pathlib.Path, target: pathlib.Path, fbx_prefix: str, texture_prefix: str | None) -> tuple[int, int]:
    count = 0
    size = 0
    with zipfile.ZipFile(zip_path) as archive:
        for info in archive.infolist():
            name = info.filename
            if info.is_dir():
                continue
            lower = name.lower()
            if lower == "license.txt":
                out = target / "License.txt"
            elif name.startswith(fbx_prefix) and lower.endswith(".fbx"):
                out = target / "Models" / pathlib.Path(name).name
            elif texture_prefix and name.startswith(texture_prefix) and lower.endswith(".png"):
                out = target / "Models" / "Textures" / pathlib.Path(name).name
            else:
                continue
            if out.suffix.lower() not in DATA_EXTENSIONS:
                continue
            out.parent.mkdir(parents=True, exist_ok=True)
            with archive.open(info) as src, open(out, "wb") as dst:
                shutil.copyfileobj(src, dst)
            count += 1
            size += info.file_size
    return count, size


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--models", choices=["light", "all", "none"], default="none", help="which Poly Haven hero models to copy")
    args = parser.parse_args()
    if not DOWNLOADS.exists():
        print("no downloads at", DOWNLOADS)
        return 1

    total = 0
    nature = DOWNLOADS / "kenney" / "kenney_nature-kit.zip"
    if nature.exists():
        n, s = extract_kenney(nature, THIRD_PARTY / "Kenney" / "NatureKit", "Models/FBX format/", None)
        print(f"Kenney nature kit: {n} files, {s / 1e6:.1f} MB")
        total += s
    city = DOWNLOADS / "kenney" / "kenney_city-kit-suburban_20.zip"
    if city.exists():
        n, s = extract_kenney(city, THIRD_PARTY / "Kenney" / "CitySuburban", "Models/FBX format/", "Models/FBX format/Textures/")
        print(f"Kenney city kit suburban: {n} files, {s / 1e6:.1f} MB")
        total += s

    polyhaven = DOWNLOADS / "polyhaven"
    licence = polyhaven / "LICENSE.txt"
    if licence.exists():
        copy_file(licence, THIRD_PARTY / "PolyHaven" / "LICENSE.txt")
    for texture_set in sorted((polyhaven / "textures").glob("*/")):
        n = 0
        s = 0
        for file in texture_set.iterdir():
            if any(("_" + m + "_") in file.name for m in TEXTURE_MAPS):
                s += copy_file(file, THIRD_PARTY / "PolyHaven" / "Textures" / texture_set.name / file.name)
                n += 1
        print(f"Poly Haven texture set {texture_set.name}: {n} maps, {s / 1e6:.1f} MB")
        total += s
    for hdri in sorted((polyhaven / "hdri").glob("*.hdr")):
        total += copy_file(hdri, THIRD_PARTY / "PolyHaven" / "HDRI" / hdri.name)
        print(f"Poly Haven HDRI {hdri.name}: {hdri.stat().st_size / 1e6:.1f} MB")
    wanted = LIGHT_MODELS if args.models == "light" else LIGHT_MODELS + HEAVY_MODELS if args.models == "all" else []
    for model in wanted:
        folder = polyhaven / "models" / model
        if not folder.exists():
            print(f"Poly Haven model {model}: not downloaded")
            continue
        s = 0
        n = 0
        for file in folder.rglob("*"):
            if file.is_file():
                s += copy_file(file, THIRD_PARTY / "PolyHaven" / "Models" / model / file.relative_to(folder))
                n += 1
        print(f"Poly Haven model {model}: {n} files, {s / 1e6:.1f} MB")
        total += s
    print(f"total {total / 1e6:.1f} MB under {THIRD_PARTY}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
