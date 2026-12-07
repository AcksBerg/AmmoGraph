#!/usr/bin/env bash
set -euo pipefail

project=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
version=$(sed -n 's/.*<Version>\([^<]*\)<\/Version>.*/\1/p' "$project/AmmoGraph.Client.csproj")
[[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]
output=${1:-"$project/artifacts"}
mkdir -p -- "$output"
output=$(cd -- "$output" && pwd)
area=$(mktemp -d)
trap 'rm -rf -- "$area"' EXIT
destination="$area/BepInEx/plugins/AmmoGraph.Client"
mkdir -p -- "$destination"
AMMOGRAPH_BUILD_DIAGNOSTICS=0 bash "$project/build.sh" "$destination"
cp -- "$project/README.md" "$project/LICENSE" "$project/NOTICE" "$destination/"
suffix=
if [[ ${AMMOGRAPH_RUNTIME_DIAGNOSTICS:-0} == 1 ]]; then
    suffix=-D1
    cp -- "$project/docs/runtime-diagnostics.md" "$destination/DIAGNOSTICS.md"
fi
archive="$output/AmmoGraph.Client-$version$suffix.zip"
python3 - "$area" "$archive" <<'PY'
from pathlib import Path
import sys
import zipfile

root, output = map(Path, sys.argv[1:])
temporary = output.with_suffix(".tmp")
with zipfile.ZipFile(temporary, "w", compression=zipfile.ZIP_DEFLATED) as package:
    names = ("AmmoGraph.Client.dll", "README.md", "LICENSE", "NOTICE")
    if (root / "BepInEx/plugins/AmmoGraph.Client/DIAGNOSTICS.md").is_file():
        names += ("DIAGNOSTICS.md",)
    for name in names:
        relative = Path("BepInEx/plugins/AmmoGraph.Client") / name
        package.write(root / relative, relative.as_posix())
temporary.replace(output)
print(output)
PY
