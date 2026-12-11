# Phase 8 delivery report

## Source and archive

The accepted starting server was `ebea8b116091f50dc12f5f8b5f62c822270368b1` and the accepted client source was `f36b34b6bceb38b058528402fac3972a9a2ac7db`. The local branch `phase-8/unified` preserves both histories in merge `380de4ef2d751ccd5f9ced67c5e161ef88dfe68c`. The production source is `d7381f8616e2b5d7f8f96ed933058d99ec26aa99`. The server stays at the repository root and the native .NET Standard 2.1 client lives under `Client/`. The public package uses both original installation paths. [Migration and rollback](repository-migration.md) · [Build guide](../../../BUILD.md)

| Local artifact | SHA-256 |
|---|---|
| `artifacts/release-1.0.0-rc.1-browser-fix/AmmoGraph-1.0.0-rc.1.zip` | `faf20abd1465f27168891ac935695243a06a658deb1b27e02b1a07ab4e5bda3f` |
| `SPT_Runtime/user/mods/AmmoGraph/AmmoGraph.dll` | `1914ff7b78071912bb21103842ba99e3ccd37fb138bc4ecd79e2e6bea86f4f3f` |
| `BepInEx/plugins/AmmoGraph.Client/AmmoGraph.Client.dll` | `c19909bc75f38da05bfb5c69bfdd60ff35f0da5a80f8e7def36ea063cb9f566b` |

The browser acceptance correction keeps the details-panel Attributes label on one line when all values are expanded. The server DLL embeds the corrected stylesheet. The client DLL is bit-identical to the initial RC. The original archive is retained in `artifacts/release-1.0.0-rc.1` with SHA-256 `07dcc3fc577567eff7690cfef752babe325b6c4fd5097be1f9c8b6dd93ffc09e`. [Focused validation](validation.md#browser-acceptance-follow-up)

## Production changes

The shared version declarations, client startup settings migration and BepInEx metadata coordinate the two assemblies. BepInEx rejected prerelease text as a plugin discovery version. Its numeric version is now `1.0.0` and the informational version, server metadata and package name use `1.0.0-rc.1`. The supported server metadata range matches the verified unified SPT `4.1.6` target. The build references remain local.

The browser change removes `BallisticsSimulator`, `SimulationChart`, `MagazineBlockEditor`, `ArmorFilters`, `simulation-navigation.js`, the old graph/simulator switch, simulator form state and styles, browser event wiring and unused localization entries. Legacy simulator fields are ignored while the graph preferences continue to load. `ShotsToKill`, the shared reference shot calculation in `BallisticsEngine`, `SimulationCatalog`, `AmmoCatalog` and whitelisted localized metrics remain in use. The v1 endpoint preserves SPT authentication, DTO semantics, locale selection, readiness and ETag handling. [Source audit](source-audit.md) · [Server and browser validation](validation.md#server-and-browser)

All 31 exact-server locale payloads and 39,990 localized reference outcomes matched 0.25.7 apart from the two permitted version/revision fields. Fresh automated checks and Chromium suites verify the graph, reference states, browser migration, authentication and payload shape.

## Native and compatibility evidence

Stock, local Hideout and retained Hideout native flight completed with ten trials, expected early termination, root and child accounting, armor contacts and balanced resources. The mixed request reproduced a same-seed physical difference within one trial while keeping identical death shots. The release controls trial seeds and remains subject to native random consumption. [Native validation](validation.md#native-correctness-and-reproducibility)

The genuinely connected Fika test reached play in all three addon placement cases, and the stock Scav test exercised a cancelled preparation, actual raid, Escape, raid Gear, return and normal Exit. The independent observers recorded product inactivity and the expected menu restoration. The Fika traces identify their actual peer and server activity separately from client-originated reference reads. [Compatibility and measurements](validation.md) · [Gate status](release-gates.md)

## Review material

- [Unified README](../../../README.md) · [Compatibility](../../../COMPATIBILITY.md) · [Troubleshooting](../../../TROUBLESHOOTING.md)
- [English and German changelog](../../../CHANGELOG.md) · [Forge description draft](../../../MOD_DESCRIPTION.md)
- [Runtime images and captions](../../../FEATURE_OVERVIEW.md)
- [German offline acceptance](user-acceptance.md)

The final process and port audit, validation counts, measured performance and remaining platform or mod limitations are recorded in the [validation log](validation.md). Manual acceptance, public submission and any authorized external executable scan are tracked independently from local validation. [Release gates](release-gates.md)
