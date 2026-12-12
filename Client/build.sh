#!/usr/bin/env bash
set -euo pipefail

project=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
spt_root=${SPT_ROOT:-"$project/../.."}
output=${1:-"$project/artifacts"}
managed="$spt_root/EscapeFromTarkov_Data/Managed"
bep="$spt_root/BepInEx/core"
source "$project/build-version.sh"
assembly_info=$(mktemp)
trap 'rm -f -- "$assembly_info"' EXIT
{
    printf '[assembly: System.Reflection.AssemblyVersion("%s.0")]\n' "${product_version%%-*}"
    printf '[assembly: System.Reflection.AssemblyInformationalVersion("%s")]\n' "$product_version"
    write_product_version
} > "$assembly_info"

mkdir -p -- "$output"
sources=("$assembly_info")
defines=()
if [[ ${AMMOGRAPH_RUNTIME_DIAGNOSTICS:-0} == 1 ]]; then
    defines+=(-define:AMMOGRAPH_RUNTIME_DIAGNOSTICS)
fi
if [[ ${AMMOGRAPH_BUILD_DIAGNOSTICS:-1} != 0 ]]; then
    defines+=(-define:AMMOGRAPH_DIAGNOSTICS)
fi
for source in "$project"/src/*.cs; do
    case "${source##*/}" in
        DiagnosticPlugin.cs|DiagnosticFlightGeometry.cs|TrajectoryDiagnostic.cs|ProductionDiagnostic.cs|InfrastructureDiagnostic.cs|CharacterUiDiagnostic.cs|EditorUiDiagnostic.cs|UsabilityDiagnostic.cs)
            if [[ ${AMMOGRAPH_BUILD_DIAGNOSTICS:-1} == 0 ]]; then
                continue
            fi
            ;;
    esac
    sources+=("$source")
done
mcs -nostdlib -langversion:7.2 -target:library -optimize+ -warnaserror \
    -r:"$managed/mscorlib.dll" -r:"$managed/System.dll" -r:"$managed/System.Core.dll" -r:"$managed/System.Net.Http.dll" \
    -r:"$managed/netstandard.dll" -r:"$managed/DissonanceVoip.dll" -r:"$managed/ItemComponent.Types.dll" -r:"$managed/ItemTemplate.Types.dll" \
    -r:"$managed/Assembly-CSharp.dll" \
    -r:"$managed/Comfort.dll" -r:"$managed/DOTween.dll" \
    -r:"$managed/Newtonsoft.Json.dll" \
    -r:"$managed/UnityEngine.dll" -r:"$managed/Sirenix.Serialization.dll" \
    -r:"$managed/UnityEngine.CoreModule.dll" -r:"$managed/UnityEngine.UI.dll" -r:"$managed/Unity.TextMeshPro.dll" -r:"$managed/UnityEngine.TextRenderingModule.dll" -r:"$managed/UnityEngine.UIModule.dll" \
    -r:"$managed/UnityEngine.InputLegacyModule.dll" -r:"$managed/UnityEngine.ScreenCaptureModule.dll" \
    -r:"$managed/UnityEngine.PhysicsModule.dll" -r:"$managed/UnityEngine.AssetBundleModule.dll" -r:"$managed/UnityEngine.ImageConversionModule.dll" \
    -r:"$managed/UnityEngine.AnimationModule.dll" \
    -r:"$spt_root/BepInEx/plugins/spt/spt-common.dll" -r:"$bep/BepInEx.dll" -r:"$bep/0Harmony.dll" \
    -resource:"$project/assets/brightness.png,AmmoGraph.Client.BrightnessIcon.png" \
    -resource:"$project/assets/camera-reset-objektiv.png,AmmoGraph.Client.CameraResetIcon.png" \
    -out:"$output/AmmoGraph.Client.dll" "${defines[@]}" "${sources[@]}"
