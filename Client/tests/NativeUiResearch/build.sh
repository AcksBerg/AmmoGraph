#!/usr/bin/env bash
set -euo pipefail

project=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
spt_root=${SPT_ROOT:-"$project/../../SPT4.1"}
managed="$spt_root/EscapeFromTarkov_Data/Managed"
output=${1:?Pass a DLL path in the disposable test output directory}
libraries=(mscorlib System System.Core netstandard Assembly-CSharp Comfort Newtonsoft.Json
    ItemComponent.Types ItemTemplate.Types Sirenix.Serialization UnityEngine UnityEngine.CoreModule
    UnityEngine.UI UnityEngine.UIModule Unity.TextMeshPro UnityEngine.TextRenderingModule UnityEngine.ScreenCaptureModule)
references=()
for library in "${libraries[@]}"; do references+=("-r:$managed/$library.dll"); done
mcs -nostdlib -langversion:7.2 -warnaserror -target:library -out:"$output" "${references[@]}" \
    -r:"$spt_root/BepInEx/core/BepInEx.dll" "$project/tests/NativeUiResearch/NativeUiResearchProbe.cs"
