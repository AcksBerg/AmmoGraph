#!/usr/bin/env bash
set -euo pipefail

project=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
spt_root=${SPT_ROOT:-"$project/../../SPT4.1"}
managed="$spt_root/EscapeFromTarkov_Data/Managed"
output=${1:?Pass the output path for the disposable probe DLL}
references=()
for assembly in mscorlib System System.Core netstandard Assembly-CSharp Comfort ItemComponent.Types Sirenix.Serialization Unity.TextMeshPro DOTween UnityEngine UnityEngine.CoreModule UnityEngine.PhysicsModule UnityEngine.UI UnityEngine.UIModule UnityEngine.ImageConversionModule; do
    references+=(-r:"$managed/$assembly.dll")
done
mcs -nostdlib -langversion:7.2 -warnaserror -target:library -out:"$output" "${references[@]}" \
    -r:"$spt_root/BepInEx/core/BepInEx.dll" -r:"$spt_root/BepInEx/core/0Harmony.dll" "$project/tests/RenderProbe/OwnedRenderProbe.cs" "$project/tests/RenderProbe/NativeIconProbe.cs"
