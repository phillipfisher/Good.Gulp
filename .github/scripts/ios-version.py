"""Read the marketing version from the Godot project and derive unique Apple build numbers."""
import os
from pathlib import Path
import re

version = re.search(r'^config/version="([^"]*)"', Path("project.godot").read_text(encoding="utf-8"), re.M)
version = version and version[1]
presets = Path("export_presets.cfg").read_text(encoding="utf-8")
ios = presets[presets.index('name="iOS"'):]
if f'application/bundle_identifier="{os.environ["APP_BUNDLE_ID"]}"' not in ios:
    raise SystemExit("The iOS preset's bundle ID does not match the registered App Store ID.")
if not version or not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version):
    raise SystemExit("config/version must be three numeric components.")
if f'application/short_version="{version}"' not in ios:
    raise SystemExit("The iOS preset and project.godot have different versions.")
run = int(os.environ["GITHUB_RUN_NUMBER"])
attempt = int(os.environ["GITHUB_RUN_ATTEMPT"])
if not (1 <= run <= 9999 and 1 <= attempt <= 99):
    raise SystemExit("Build-number range exhausted; update versioning deliberately.")
build = f"{run}.{attempt}"
with Path(os.environ["GITHUB_ENV"]).open("a", encoding="utf-8") as env:
    env.write(f"APP_VERSION={version}\nAPP_BUILD_NUMBER={build}\n")
print(f"Good Gulp {version} ({build})")
