# Native compatibility revision of 1.1.3

23 December 2026. This is a local candidate for user acceptance following the [compatibility redesign review](native-compatibility-redesign.md). Both product versions remain 1.1.3. The server and website payloads match the previously published archive byte for byte.

## Implementation

- `ReferenceSlotOwnership` now checks the installed EFT slot signatures and the identity of the owned `PlayerBody`, records each actual model handoff in a checkout ledger, and verifies the published model and its parent. The ledger runs in production independently of diagnostic counters. The native equipment configuration is also checked after loading and replacement. A successful asynchronous task with a missing configured model is a failure.
- Native slot prefix, postfix, transpiler and finalizer registrations can coexist with the ownership observations. The previous EngineFixes assembly MVID whitelist is removed. A failed or skipped handoff returns its unpublished owned model. An incomplete native slot return can recover through the verified original teardown on an addon-owned reverse-patch stub. The native slot's already-pooled model is never returned twice. After recovery the failure is still recorded, and native slot disposal can complete. All native slot hooks are released with their preview lease. The reverse-patch stub belongs solely to AmmoGraph and does not detour a native gameplay method or change another mod's patch registration.
- `PlateOverhaulLayout` reads and validates the loaded shape dictionaries and custom anchor mappings. It checks finite centers, rotations and positive dimensions, the replacement flag, loaded enum identity, unique clone mappings and the actual native reference anchors. The exact third-party DLL name, SHA-256, MVID, three-clone count and exclusive patch-list requirement are removed. A loaded provider must still expose the supported schema and participate in native collider setup. The geometry revision hashes the sampled definitions, and the live shape editor continues to use its existing configuration notifications. The installed native diagnostics setting is resolved by its property or actual F12 configuration entry.
- `NativePatchBoundary` allows read-only-signature observers on private flight, collider initialization, asset token, native icon and reference registration boundaries. This permits ordinary void prefixes and postfixes whose signatures cannot replace the original or redirect its argument references. The durability calculation also accepts a prefix modifying its numerical damage input and retains the previously accepted foreign postfix composition. The private projectile pool, trajectory history, local raycast, native map-write and global durability notification redirects retain their operation-specific safeguards. Native dependency retirement checks the actual release state.
- `CharacterTabs` retries registration when a previously inconsistent dictionary or group changes. The active registration is checked for its own entry, and the native selection indexes follow the current dictionary order when the same tab instances exist. The layout calculation considers the actual mapped elements. Teardown removes only AmmoGraph's own registrations, including from a replaced layout list.

The existing native presentation backend could satisfy the proposed operation-level checks in the tested scenarios. A separate skin-only reference renderer was therefore unnecessary for this revision. Native flight remains the effective patched EFT calculation path. There are no foreign DLL modifications, foreign Harmony unpatch operations, new mandatory mod dependencies or changes to the game installation.

## Focused runtime validation

The exact final packaged client has SHA-256 `1f67b6232ab91440b79b68a03c594813acd42306e49ddcb4d9b442ca25bdc0ae` in both runs. The disposable full environment uses SPT 4.1.6 with Fika 2.4.6, EngineFixes 0.33.3, Plates Overhaul 0.1.0, Rupture, ORBIT, UIFixes and the existing larger fixture modset. The control uses SPT 4.1.7 without the optional mods. Both use the supported named EFT module `cc2d80b0-6d5b-4cb1-a581-6d2cc901d4c7`.

| Scenario | Full modset | Stock |
| --- | --- | --- |
| Temporarily inconsistent foreign Character tab collection and successful retry | Passed | Passed |
| Foreign tab controller preserved and native group/dictionary indexes aligned | Passed | Passed |
| Unfamiliar slot prefix and postfix execute during native model checkout and return | Passed | Passed |
| Equipped reference, actual point selection, and effective native coverage | Passed, live Plates Overhaul geometry | Passed, native prefab geometry |
| Unrelated geometry setup patch coexists with the provider | Passed | Passed |
| Independent shape-schema assembly, changed geometry revision and invalid vector rejection | Passed | Passed |
| Ten native trials through an additional unfamiliar private-resource observer | Passed | Passed |
| Ten further armored trials with a foreign prefix that changes numerical durability damage | Passed, 40 calls | Passed, 40 calls |
| Equipment replacement, checkout ledger, token and scene retirement | Passed | Passed |
| Skipped model handoff, skipped native return, exception after return, and entire slot load completed without publishing a model | Four actual failures diagnosed and retired | Four actual failures diagnosed and retired |
| Prefix capable of replacing the private trajectory history withdrawal | Safely refused before execution | Safely refused before execution |
| Normal native Exit and process termination | Passed | Passed |

The runtime evidence is in the workspace's `.native-compatibility-update/final-20261223-102336/` and `.native-compatibility-update/stock-20261223-102243/`. Both logs contain 50 passing assertions and `AUDIT COMPLETE`. The full probe source is retained under [Client/tests/NativeCompatibility](../../../Client/tests/NativeCompatibility/NativeCompatibilityProbe.cs). Its formatted source rebuild produced the same probe DLL SHA-256 `cb7fe0d1164c1a362776acb00393ac610a6d2313f77821d002714e88aa50c5c3` as the full run. The stock run used the same checks from the preceding local probe source, including the final missing-model and live health/skills checks. Earlier development runs and failed harness attempts are preserved in the workspace. The early failures concerned the test's menu readiness and its attempt to identify a body by its host parent before native `PlayerBody.Init` completed. The final probe waits for native initialization and uses the exact owned body identity.

Both final runs preserved live item identities, item addresses, ammunition counts, durability, skills, health and native magazine presets. Persisted inventory and skills matched for PMC and scav, as did in-raid state. The only changed health member was the active PMC's `UpdateTime`. Its Hideout update timestamp changed as well. Dialogue entries and SPT mod bookkeeping also differed, with the stock fixture recording received gifts. These are reported as observed profile differences, so the complete profile hash is not claimed to be identical. No inventory mutation endpoint was found among the 94 and 53 logged client requests in the respective runs using the focused request audit. Neither run logged collection-modification exceptions. The supervisors restored their disposable client and server payloads, workspace, configuration and probe files. Both reported normal EFT Exit and empty fixture-port listeners. The final process and port audit was clear.

## Remaining compatibility boundaries

- An arbitrary mod can execute code outside the private native calculation contract. A patch capable of replacing an ownership-critical trajectory/resource operation or rewriting a protected native body still requires a safe composition or replacement contract. The candidate reports a specific affected method when that boundary is unavailable. Even a replacement-capable prefix which would happen to return true on a particular invocation can encounter this conservative guard. This is the remaining exception to execution-only admission. Removing it would require private resource recovery guarantees beyond the demonstrated slot lifecycle.
- The Plates Overhaul adapter supports its inspected geometry semantics through the live data schema. A change to those semantics without a corresponding schema change cannot be inferred merely from field types. A different mod that creates collision geometry only while initializing real players still needs a reliable read-only geometry contract for that geometry to be simulated. The native prefab and known provider geometry are the sources covered by the current geometry fingerprint. Unknown ordinary ammunition, armor, damage and compatible presentation patches use their installed effective mechanisms.
- Inventories, health, skills and native presets were audited for the exercised menu paths. The current work does not repeat the historical full raid, multiplayer or Hideout validation matrices. The reported player's exact FUMS / Where's My Body, newer EngineFixes, newer Plates Overhaul and Hj Improved Customization UI binaries were unavailable. Independent patches and a separate schema assembly exercise the relevant contracts, and the real locally available EngineFixes and Plates Overhaul ran in the full fixture. Actual compatibility with those newer binaries and Hj's precise layout still requires user acceptance.

## Package and automated checks

The local candidate is `artifacts/local-1.1.3-native-compatibility/AmmoGraph-1.1.3-native-compatibility.zip` in the AmmoGraph repository.

| Artifact | SHA-256 |
| --- | --- |
| Candidate archive | `9101a7b550b9a994683a1847f3842ede4773a20daf0894fd882a85096448b150` |
| Candidate client DLL | `1f67b6232ab91440b79b68a03c594813acd42306e49ddcb4d9b442ca25bdc0ae` |
| Existing server DLL | `178576d5dea45ec49e4d1546b7ef04389daab535b13729b8b8948b4d67aa6c1c` |
| Unchanged published archive | `1ddd3a2b3730a73fa983d19a3a7ac8cc3cfc9a8bb50fa9c779c018651ca7c94a` |

The archive has the same 12 member paths as the published package. An independent member comparison found only the compiled client DLL changed. ZIP extraction and CRC verification passed. All eight metadata checks passed, including common 1.1.3 version and GUID, the server's SPT 4.1.6–4.1.7 declaration and exclusion of diagnostic fixtures. The freshly built development assembly passed 505 assembly checks, 26 simulation checks, 143 infrastructure checks and two groups of 26 configuration checks. The exact packaged production assembly passed 506 assembly checks. Detailed logs are retained as `.native-compatibility-update/verified-checks.log`, `verified-production-checks.log` and `verified-metadata.log`.

The runtime probe is a disposable-test plugin, excluded from the archive. Build it against the named game assemblies and the extracted production DLL with `Client/tests/NativeCompatibility/build.sh`. The two fixture supervisors in the workspace provide startup, progress and shutdown deadlines and restore test files on exit. The supervisor for the final full run is `.native-compatibility-update/run-verified-fixture.sh`. The test must be run only in a compatible disposable installation with its expected profile and template data. It installs independent synthetic development patches on native EFT methods, including controlled failures, and removes those patches after the checks.

No release, tag, branch or version on GitHub was updated during this work.

A later [focused test with Improved Customization UI 1.1.2](customization-tab-layout.md) reproduced the compressed row and verified the local correction with the installed client and server components.

## GitHub prerelease 1.1.3-hotfix-rc.1

The user authorized publishing the compatibility revision as a separate GitHub hotfix release candidate on 23 December. The release branch uses the shared semantic product version `1.1.3-hotfix-rc.1`. The verified BepInEx 5 runtime requires a numeric plugin discovery version, so the client loader attribute uses `1.1.3` as in the earlier release candidates. The server mod metadata and both assembly informational versions use the full prerelease version. This is a GitHub prerelease with the existing supported SPT range.

| Prerelease artifact | SHA-256 |
| --- | --- |
| `AmmoGraph-1.1.3-hotfix-rc.1.zip` | `d1e8dd6e43f615489a8eb945807eef48103cbe990d943989372ac0393fd452f4` |
| Client DLL | `30d86d87e4dc274905e51ecfeed6f6e5c39fdcfb2fb00050fe3f9714057ca3d7` |
| Server DLL | `0432d8af81304b2ae11a94567318adade9ac92c9af7854221e496abf2212a2ba` |

Two independent package builds produced identical contents for all 12 archive members. Only the two DLLs differ from the locally tested compatibility archive. The production package has the established BepInEx and SPT_Runtime installation paths, original license and notice, compiled DLLs, graph assets and README. Eight metadata checks passed, including the prerelease product version, numeric client loader version, common GUID and supported SPT constraints. The freshly built server core suite passed 363 assertions. The client passed 505 development assembly, 506 packaged production assembly, 26 simulation, 143 infrastructure and two groups of 26 configuration checks. The SDK reported NU1900 because the NuGet vulnerability data endpoint was unavailable, but the locked restore and both builds succeeded.

The runtime probe additionally requires the server's actual reference dataset version to match the client's informational version. Evidence for the exact RC archive is stored in the workspace under `.release-hotfix-rc1/`. The focused stock SPT 4.1.7 run is in `stock-20261223-105055/`.

The full SPT 4.1.6 modded run is in `final-20261223-105148/`. Both RC runs reported 51 passing focused assertions, including the matching prerelease reference dataset version, two completed ten-trial native simulations, all model failure controls and native Exit. Both passed the live inventory, durability, ammunition, skills, health and native preset checks. The persisted PMC and scav inventory, skill and in-raid state audits passed, with only the active PMC health update timestamp differing in health. The disposable supervisors retired their client and server processes and reported no listeners on their fixture ports.

The applicable [Content Guidelines](https://sp-mod.com/content-guidelines) and [Community Standards](https://sp-mod.com/community-standards) were reviewed on 23 December. The release includes the original source attribution and no game assemblies, third-party packages, native probe or profiles. The user supplies any required VirusTotal scan links separately. This candidate is designated as a GitHub prerelease at [v1.1.3-hotfix-rc.1](https://github.com/AcksBerg/AmmoGraph/releases/tag/v1.1.3-hotfix-rc.1).
