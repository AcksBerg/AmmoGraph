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
archive="$output/AmmoGraph.Client-$version.zip"
python3 - "$area" "$archive" <<'PY'
from pathlib import Path
import sys
import zipfile

root, output = map(Path, sys.argv[1:])
temporary = output.with_suffix(".tmp")
with zipfile.ZipFile(temporary, "w", compression=zipfile.ZIP_DEFLATED) as package:
    for name in ("AmmoGraph.Client.dll", "README.md", "LICENSE", "NOTICE"):
        relative = Path("BepInEx/plugins/AmmoGraph.Client") / name
        package.write(root / relative, relative.as_posix())
temporary.replace(output)
print(output)
PY
