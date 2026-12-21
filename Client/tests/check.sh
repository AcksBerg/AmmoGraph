#!/usr/bin/env bash
set -euo pipefail

project=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
spt_root=${SPT_ROOT:-"$project/../.."}
output=${1:-"$project/artifacts"}
cecil="$spt_root/BepInEx/core"
source "$project/build-version.sh"

bash "$project/build.sh" "$output"
mcs -sdk:4.7.2 -warnaserror -r:"$cecil/Mono.Cecil.dll" \
    -out:"$output/AssemblyChecks.exe" "$project/tests/AssemblyChecks.cs"
MONO_PATH="$cecil" mono "$output/AssemblyChecks.exe" \
    "$spt_root/EscapeFromTarkov_Data/Managed/Assembly-CSharp.dll" "$output/AmmoGraph.Client.dll"
json="$spt_root/EscapeFromTarkov_Data/Managed/Newtonsoft.Json.dll"
mcs -sdk:4.7.2 -langversion:7.2 -warnaserror -r:"${MONO_REFERENCE_ROOT:-/usr/lib/mono}/4.7.2-api/Facades/netstandard.dll" -r:"$json" -out:"$output/SimulationChecks.exe" \
    "$project/src/SimulationContracts.cs" "$project/src/EquipmentSpec.cs" "$project/src/EditorDraft.cs" "$project/tests/SimulationChecks.cs"
managed_test_refs=$(mktemp -d)
trap 'rm -rf -- "$managed_test_refs"' EXIT
cp -- "$json" "$managed_test_refs/"
MONO_PATH="$managed_test_refs" mono "$output/SimulationChecks.exe"
mcs -sdk:4.7.2 -langversion:7.2 -warnaserror \
    -r:"${MONO_REFERENCE_ROOT:-/usr/lib/mono}/4.7.2-api/Facades/netstandard.dll" -r:"$json" -r:System.Net.Http \
    -out:"$output/InfrastructureChecks.exe" \
    "$project/src/SimulationContracts.cs" "$project/src/EquipmentSpec.cs" "$project/src/EditorDraft.cs" "$project/src/ReferenceContracts.cs" \
    "$project/src/ReferenceDatasetService.cs" "$project/src/ClientText.cs" "$project/src/GraphText.cs" "$project/src/EditorText.cs" "$project/src/ApplicationState.cs" \
    "$project/src/SimulationApplicationService.cs" "$project/src/SimulationChartData.cs" "$project/src/GraphCatalog.cs" "$project/src/GraphNumbers.cs" "$project/src/WorkspaceStore.cs" "$project/src/ClientJson.cs" "$project/tests/InfrastructureChecks.cs"
MONO_PATH="$managed_test_refs" mono "$output/InfrastructureChecks.exe"
write_product_version > "$managed_test_refs/ProductVersion.g.cs"
for flavor in production runtime-diagnostic; do
    flags=()
    if [[ $flavor == runtime-diagnostic ]]; then flags+=(-define:AMMOGRAPH_RUNTIME_DIAGNOSTICS); fi
    mcs -sdk:4.7.2 -langversion:7.2 -warnaserror "${flags[@]}" -r:"$cecil/BepInEx.dll" -r:"$json" -r:"${MONO_REFERENCE_ROOT:-/usr/lib/mono}/4.7.2-api/Facades/netstandard.dll" \
        -out:"$output/DiagnosticSettingsChecks.exe" "$managed_test_refs/ProductVersion.g.cs" \
        "$project/src/DiagnosticSettings.cs" "$project/src/ReferenceTargetSettings.cs" "$project/src/SimulationSettings.cs" "$project/src/ContextMenuSettings.cs" \
        "$project/src/SimulationContracts.cs" "$project/src/EquipmentSpec.cs" "$project/src/EditorDraft.cs" "$project/tests/DiagnosticSettingsChecks.cs"
    MONO_PATH="$cecil:$managed_test_refs" mono "$output/DiagnosticSettingsChecks.exe" "$managed_test_refs/client.cfg"
done
