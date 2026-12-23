#!/usr/bin/env bash
set -euo pipefail

project=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
spt_root=${SPT_ROOT:-"$project/../.."}
managed="$spt_root/EscapeFromTarkov_Data/Managed"
addon=${1:?Pass the production AmmoGraph.Client.dll extracted from the package}
output=${2:?Pass the output path in a disposable test directory}
libraries=(mscorlib System System.Core netstandard Assembly-CSharp Comfort Newtonsoft.Json
    ItemComponent.Types ItemTemplate.Types Sirenix.Serialization DissonanceVoip UnityEngine UnityEngine.CoreModule
    UnityEngine.UI UnityEngine.UIModule UnityEngine.PhysicsModule Unity.TextMeshPro)
references=()
for library in "${libraries[@]}"; do references+=("-r:$managed/$library.dll"); done
mcs -nostdlib -langversion:7.2 -warnaserror -target:library -out:"$output" "${references[@]}" \
    -r:"$spt_root/BepInEx/core/BepInEx.dll" -r:"$spt_root/BepInEx/core/0Harmony.dll" -r:"$addon" \
    "$project/tests/NativeCompatibility/NativeCompatibilityProbe.cs"
