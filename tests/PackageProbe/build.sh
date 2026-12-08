#!/usr/bin/env bash
set -euo pipefail

project=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
spt_root=${SPT_ROOT:-"$project/../../SPT4.1"}
managed="$spt_root/EscapeFromTarkov_Data/Managed"
addon=${1:?Pass the production AmmoGraph.Client.dll extracted from the package}
output=${2:?Pass the output path for the disposable probe DLL}
probe=${3:-PackagedCharacterProbe}
[[ -f $addon && ( $probe == PackagedCharacterProbe || $probe == NativeMagazineProbe ) ]]

mcs -nostdlib -langversion:7.2 -warnaserror -target:library -out:"$output" \
    -r:"$managed/mscorlib.dll" -r:"$managed/System.dll" -r:"$managed/System.Core.dll" -r:"$managed/netstandard.dll" \
    -r:"$spt_root/BepInEx/core/BepInEx.dll" -r:"$managed/Assembly-CSharp.dll" \
    -r:"$managed/Sirenix.Serialization.dll" -r:"$managed/ItemComponent.Types.dll" -r:"$managed/UnityEngine.dll" -r:"$managed/UnityEngine.CoreModule.dll" \
    -r:"$managed/UnityEngine.InputLegacyModule.dll" -r:"$managed/UnityEngine.UI.dll" -r:"$managed/UnityEngine.UIModule.dll" -r:"$managed/UnityEngine.ScreenCaptureModule.dll" -r:"$managed/Unity.TextMeshPro.dll" "$project/tests/PackageProbe/$probe.cs"
