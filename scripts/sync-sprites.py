"""Copy supported PNG files without deleting existing assets."""
import argparse
from pathlib import Path
import re
import shutil

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("source", type=Path)
parser.add_argument("--target", type=Path, default=Path(__file__).resolve().parents[1] / "src/PokeSaveManager.Android/Assets/sprites")
parser.add_argument("--apply", action="store_true", help="Copy files. Default is a preview.")
args = parser.parse_args()
source, target = args.source.resolve(), args.target.resolve()
if source == target or target in source.parents or source in target.parents:
    parser.error("Use separate source and target directories.")
files = []
for name in ("a", "bi", "b", "status", "overlay", "t", "badges"):
    folder = source / name
    candidates = list(folder.glob("**/*.png" if name == "t" else "*.png"))
    if not candidates and name not in ("t", "badges"):
        parser.error(f"Missing PNG files in {folder}")
    for file in candidates:
        if name == "a" and file.name not in ("a_unknown.png", "a_egg.png"):
            match = re.fullmatch(r"a_(\d+)(?:f|-[\w-]+)?\.png", file.name)
            if not match or not 1 <= int(match[1]) <= 807:
                continue
        if name == "badges" and not (file.stem.isdecimal() and 1 <= int(file.stem) <= 42):
            continue
        destination = target / file.relative_to(source)
        if source not in file.resolve().parents or target not in destination.resolve().parents:
            parser.error("A sprite path escapes its directory.")
        files.append((file, destination))
print(f"{'Copying' if args.apply else 'Preview only'} {len(files)} PNG files to {target}")
if args.apply:
    for file, destination in files:
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(file, destination)
