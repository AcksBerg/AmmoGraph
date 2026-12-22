# AmmoGraph.Client

> Historical documentation for the separately distributed client 0.4.24. The [unified AmmoGraph README](../README.md) and [build guide](../BUILD.md) apply to the release candidate.

An independent BepInEx addon for [AmmoGraph](https://github.com/AcksBerg/AmmoGraph) and SPT. The client activates from the native out-of-raid Character tab in the lobby and local Hideout. Run and cancel 10–100 native ballistic trials from the Ballistics Simulator, then inspect the combined results chart. The private flight scene supports lobby Character and authorized local Hideout Character, including a retained local Hideout world. The addon suspends its app when you leave Character and restores your workspace when you return. Diagnostics ship with logging disabled. [Runtime diagnostics](docs/runtime-diagnostics.md)

Native flight supports the verified Rupture 1.5.4 and ORBIT 3.4.0 health registrations. ORBIT's **Performance logging** setting must be off for isolated flight. Unknown layouts identify the affected native method and patch owners in the simulator.

Open **Ballistics Simulator** to configure virtual protection, review the firing order, and choose a precise target point. Select **Run simulation** to start the configured number of native trials. Set **Simulation runs** in F12 under **Ballistics Simulator** (10–100, default 10). **Results** shows damage, penetration, condition of contacted armor, lethal-shot markers and individual trials up to the last actual fired cartridge. Use the permanent legend to toggle series and hover a chart position to inspect its observations. Input edits disable Results until the current configuration completes a successful run. The workspace keeps the last complete result and visibility preferences. Older results require a fresh simulation to display verified armor contacts.

The cartridge tooltip shows remaining durability out of the original maximum for each contacted component. The heading shows the cartridge reference penetration and damage. The right HP axis adds 10% headroom to the visible HP series and rounds up in 50 HP increments.

## Reference Target

Open **Character → AmmoGraph → Ballistics Simulator**. Click the character to select an impact point or drag horizontally to rotate. Rotation is saved as a display preference and preserves the confirmed ray. The simulator shows an unavailable state if the preview cannot initialize safely. Older zone-based drafts require a new point selection. The workspace keeps backward compatibility with existing saved records.

The Magazine editor shows Repeating rows in the same order as the native EFT preset window. Existing patterns and imported presets retain their native cell values and actual feed order.

Workspace edits save together after a short pause while Character is open. If you leave immediately after editing, the pending changes stay in memory and save after you return to Character. Return to Character before exiting EFT if those recent changes need to reach disk.

## Item context actions

Right-click a supported cartridge or filled ammunition box and choose **Show in Ammo Graph**. For a box with several cartridge types, choose the entry for the cartridge and count you want. Graph navigation uses the server reference catalog and can temporarily reveal a cartridge hidden by your exclusions.

Choose **Import into Ballistics Simulator** on a loaded magazine or supported protective item. A magazine keeps its exact firing order and loaded count. Protective equipment replaces its matching virtual root and keeps its installed components, condition and supported toggles. If the equipment conflicts with another virtual item, the Simulator asks before removing that item. Cancel keeps the current equipment. Run the simulation manually from the existing Simulator controls.

AmmoGraph uses EFT's native Character tab layout. [Hj’s Improved Tab UI](https://sp-mod.com/mod/3412/hjs-improved-tab-ui) is an optional recommendation for tab ordering, visibility, navigation and overflow. Install it separately if you want those features.

Pin an ammunition variant to compare the other rounds in the Ammo Graph tooltip, sidebar and ammunition table. The AmmoGraph server mod still runs its website independently. Install a server build that exposes the v1 reference endpoint for Ammo Graph ammunition comparisons. The current simulator workspace, latest complete result and supported native execution remain available without that endpoint.

## Build and install

Use SPT 4.1.6 or 4.1.7 with the named EFT assembly MVID `cc2d80b0-6d5b-4cb1-a581-6d2cc901d4c7`, Unity 2022.3.43f1 Mono and BepInEx 5.4.23.5. Both build flavors target .NET Standard 2.1 using assemblies from the local installation. Building with the shell scripts requires Mono 6.x with its 4.7.2 reference API. Packaging also uses Python 3. The SDK project accepts the same dependencies through `SptRoot`.

Run from the client repository root.

```bash
SPT_ROOT=/path/to/SPT bash tests/check.sh
SPT_ROOT=/path/to/SPT bash package.sh
dotnet build AmmoGraph.Client.csproj -c Release -p:SptRoot=/path/to/SPT -p:BuildDiagnostics=false
```

Extract the zip over the SPT client root. It places the plugin and its attribution files in `BepInEx/plugins/AmmoGraph.Client/`. Launch SPT and open Character → AmmoGraph. Reference data uses the existing v1 interface and was tested with AmmoGraph server 0.25.7. The plugin GUID is `com.acksberg.ammograph.client`. Remove that plugin directory to uninstall. The local workspace is stored separately under `BepInEx/config/AmmoGraph.Client/` and can be kept for reinstalling. The zip contains only the client binary, README, LICENSE and NOTICE.

Fika is optional. The verified native layout is Fika Client 2.4.6 with Server 2.4.2 on the SPT version above. A Fika server using an explicit client mod list must permit `com.acksberg.ammograph.client` as optional for hosts and peers to install it independently. Normal Fika mod and CRC checks apply. The native adapter refuses an unverified effective patch layout.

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
