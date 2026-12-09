# AmmoGraph.Client

An independent BepInEx addon for [AmmoGraph](https://github.com/AcksBerg/AmmoGraph) and SPT. Version 0.4.10 is a local user-acceptance candidate with an opt-in experimental Reference Target. The simulator retains the five-cell native magazine pattern with adjustable Top, Repeating and Bottom sections. It selects a compatible magazine automatically, expands valid patterns to its effective capacity, and imports the editable pattern from saved game presets. Existing partial firing orders remain available until explicitly replaced. Equipment pickers open beside their owning cards, and condition edits retain their artwork. Diagnostics ship with logging disabled. [Runtime diagnostics](docs/runtime-diagnostics.md)

Open **Ballistics Simulator** to configure virtual protection, review the expanded firing order, and choose a native hit zone and approach. The same tab also includes the ammunition graph, comparison table, and saved preferences. Running simulations and inspecting results from the player-facing UI are planned for Phase 5.

## Experimental Reference Target

The legacy target is the default. To try the interactive character, launch EFT once to generate the configuration, then exit. In `BepInEx/config/com.acksberg.ammograph.client.cfg`, set the following entry and restart EFT.

```ini
[Experimental]
EnableNativeReferenceTarget = true
```

Open **Character → AmmoGraph → Ballistics Simulator**. Click the character to select a point, or drag horizontally to rotate. Rotation preserves your confirmed point. An Inspect window blocks picking over its own area, and a modal picker blocks the preview until it closes. Use **Legacy target** if you prefer the zone and approach controls. Set the option to `false` and restart to return to the original panel.

The candidate was tested with Unity pointer events in the mounted simulator. Stable OS-level click and drag remain part of local user acceptance because the disposable Wine environment moved the pointer outside the viewport during a press. Unverified surfaces remain unavailable, and a preview that cannot initialize returns to the legacy panel.

AmmoGraph uses EFT's native Character tab layout. [Hj’s Improved Tab UI](https://sp-mod.com/mod/3412/hjs-improved-tab-ui) is an optional recommendation for tab ordering, visibility, navigation and overflow. Install it separately if you want those features.

The AmmoGraph server mod still runs its website independently. Install a server build that exposes the v1 reference endpoint for server-sourced comparisons. Local presets, saved results, and supported native simulation calls can work without that endpoint.

## Build and install

Use SPT 4.1.6 with the named EFT assembly MVID `cc2d80b0-6d5b-4cb1-a581-6d2cc901d4c7`, Unity 2022.3.43f1 Mono and BepInEx 5.4.23.5. Both build flavors target .NET Standard 2.1 using assemblies from the local installation. Building with the shell scripts requires Mono 6.x with its 4.7.2 reference API. Packaging also uses Python 3. The SDK project accepts the same dependencies through `SptRoot`.

Run from the client repository root.

```bash
SPT_ROOT=/path/to/SPT bash tests/check.sh
SPT_ROOT=/path/to/SPT bash package.sh
dotnet build AmmoGraph.Client.csproj -c Release -p:SptRoot=/path/to/SPT -p:BuildDiagnostics=false
```

Extract the zip over the SPT client root. It places the plugin and its attribution files in `BepInEx/plugins/AmmoGraph.Client/`. Launch SPT and open Character → AmmoGraph. For reference data, use the v1 endpoint supplied by the paired server build. The matching server development version is 0.25.6. The plugin GUID is `com.acksberg.ammograph.client`. Remove that plugin directory to uninstall. Settings and saved results are stored separately under `BepInEx/config/AmmoGraph.Client/` and can be kept for reinstalling. The zip contains only the client binary, README, LICENSE and NOTICE.

## Development diagnostics

`SPT_ROOT=/path/to/SPT bash build.sh /path/to/output` builds the development flavor. Install its DLL in a disposable SPT instance in place of the production DLL. The engineering build also loads a development diagnostics plugin to preserve F8–F11 automation. Install either the development DLL or the packaged DLL.

| Key | Check | Automatic launch argument |
| --- | --- | --- |
| F8 | Direct-contact native damage and isolation | `-ammograph-phase1` |
| F9 | Native trajectories, continuation, buckshot and controlled fragments | `-ammograph-phase11` |
| F10 | Generalized native adapter and result contracts | `-ammograph-phase12` |
| F11 | Authenticated reference data, native application service and local restoration | `-ammograph-phase2` |

For a reproducible Phase 3 Character probe, launch a disposable SPT instance with `-ammograph-phase3`. Use `-ammograph-phase3-order-before` or `-ammograph-phase3-order-after` to add seven development tabs before or after AmmoGraph, or `-ammograph-phase3-missing` with a server missing the v1 route. The optional argument `-ammograph-display=1920x1080` changes the disposable client's render resolution for capture. The packaged-production probe is built separately from [tests/PackageProbe](tests/PackageProbe/). [Runtime screenshots](docs/screenshots/README.md) show the tested game interface.

The detached numerical parity probe uses the source from both projects and runs with `dotnet run --project tests/Parity/GraphParity.csproj`. Set `AmmoGraphServer` to the server checkout path if the repositories are not adjacent.

The native diagnostic log checkers are in [tests](tests/). F8 also supports `-ammograph-phase1-cancel`. F9 has `-repeat`, `-cancel` and `-fail` variants. F10 additionally supports `-transition`. `-ammograph-phase2-missing` exercises the service against an older base mod without the reference interface. The optional [server fixture](tests/ServerFixture/) is for disposable modded-data tests. It uses .NET 10 and accepts the `SptRuntime` property.

Launch the development build with `-ammograph-phase4` to exercise the editor, its detached magazine import, real Gear transitions, and ten native runs. The `-ammograph-phase4-changed` variant requires the optional server fixture with `AMMOGRAPH_EDITOR_FIXTURE=1` in the server process. Phase 4 uses a separate temporary workspace for development runs. Launch with `-ammograph-phase411` for the usability probe, including the scheduled reference refresh and native preset import. Use `-ammograph-phase411-input-only` for an operating-system keyboard check. The preset fixture requires a disposable profile with the arrangements recorded in Phase 4.1. Launch with `-ammograph-phase42` for the graph and Protection diagnostic, or `-ammograph-phase42-delete` to require an external OS Delete input. The separate package probe accepts `-ammograph-phase42-package` for the plugin-disable regression and `-ammograph-phase43-package` for repeated Gear, selector, and nested Inspect transitions before normal game exit.

The Unity-facing entry is `ClientPlugin.Application`. Use `Application.State.Simulation` for draft validation, start, progress, cancellation and terminal observations. Use `Application.Reference` for comparison data and `LocalTemplateData` for explicit effective-client checks. Native calls belong on the registered Unity main thread.

The paired workspace documents the [native UI](../docs/native-ui.md), [Character integration](../docs/character-tab-integration.md), [server interface](../docs/server-client-interface.md), [persistence](../docs/client-persistence.md) and [Phase 4.2 validation](../docs/phase-4-2-validation.md).

Licensed under MIT. See [LICENSE](LICENSE) and [NOTICE](NOTICE) for attribution.
