#!/usr/bin/env bash
set -euo pipefail

product=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
project="$product/Client"
source "$project/build-version.sh"
spt_root=${SPT_ROOT:-"$(dirname -- "$product")"}
server_references=("-p:RestoreLockedMode=true")
if [[ -n ${SPT_RUNTIME:-} ]]; then
    server_references=("-p:SptRuntime=$SPT_RUNTIME")
fi
output=${1:-"$product/artifacts"}
mkdir -p -- "$output"
output=$(cd -- "$output" && pwd)
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT
server="$stage/SPT_Runtime/user/mods/AmmoGraph"
client="$stage/BepInEx/plugins/AmmoGraph.Client"
mkdir -p -- "$server/wwwroot" "$client"

"${DOTNET:-dotnet}" build "$product/AmmoGraph.csproj" -c Release "${server_references[@]}"
SPT_ROOT="$spt_root" AMMOGRAPH_BUILD_DIAGNOSTICS=0 AMMOGRAPH_RUNTIME_DIAGNOSTICS=0 bash "$project/build.sh" "$client"
cp -- "$product/bin/Release/net10.0/AmmoGraph.dll" "$server/"
for asset in AmmoGraph.png graph.css navigation.js preferences.js presentation.js spiderfy.js usability.js; do
    cp -- "$product/wwwroot/$asset" "$server/wwwroot/"
done
cp -- "$product/README.md" "$product/LICENSE" "$product/NOTICE" "$server/"

python3 - "$stage" "$output/AmmoGraph-$product_version.zip" <<'PY'
from pathlib import Path
import sys
from tempfile import NamedTemporaryFile
from zipfile import ZIP_DEFLATED, ZipFile

stage, output = map(Path, sys.argv[1:])
with NamedTemporaryFile(prefix=output.stem + '-', suffix='.tmp', dir=output.parent, delete=False) as pending:
    temporary = Path(pending.name)
try:
    with ZipFile(temporary, 'w', compression=ZIP_DEFLATED) as archive:
        for path in sorted(stage.rglob('*')):
            if path.is_file():
                archive.write(path, path.relative_to(stage).as_posix())
    with ZipFile(temporary) as archive:
        first_error = archive.testzip()
        if first_error is not None:
            raise RuntimeError(f'Invalid archive member {first_error}')
    temporary.replace(output)
finally:
    temporary.unlink(missing_ok=True)
print(output)
PY
