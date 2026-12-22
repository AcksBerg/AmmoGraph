# Native compatibility research — method-based verification

Date 2026-12-22. Focused investigation of the reported Fika flight preflight refusal on SPT 4.1.7. Based on the local AmmoGraph 1.1.2 compatibility candidate. The existing production code and candidate archive are preserved. The experiment is maintained outside the production source tree.

The user subsequently approved execution-based compatibility instead of the proposed method-fingerprint admission. The historical experiment and evidence below remain valid for that candidate. The [native flight execution validation](native-flight-execution-validation.md) records the current implementation and its results.

## Findings

The installed Fika client is 2.4.7.0 (MVID `0b0607f6-c618-4b35-bdd2-6087d40d3161`, SHA-256 `04168f7ecae09c29ab016d7e3f63ae770a50291b6b4013c63c3e8500ea8e9782`). The previous flight contract recognizes the entire Fika 2.4.6 binary (MVID `0abfaddb-eac4-4afd-8bdc-b488fa218726`, SHA-256 `5e62bc9c0adebd26e738dc9fd429ae24e8ecdf6f8b4ad65a2ad4ee323246395a`).

[EffectiveNativeLayout.cs](../../../Client/src/EffectiveNativeLayout.cs) checks the expected Fika patch registrations, signatures, kinds and order. The `VerifiedAssembly` predicate additionally matches the MVID and hash of the complete Fika DLL. `Player.RecalculateEquipmentParams` is the first checked entry, so the assembly-wide mismatch is reported on that method even when its patch code has not changed. The user's log shows this exact refusal.

The local flight call site in [FlightServices.cs](../../../Client/src/FlightServices.cs) already substitutes equipment recalculation with an owned plate-mask refresh for the active private flight target. All other targets retain the effective native method. The established [R3 hook audit](../../../../docs/phases/phase-4-5/native-hook-necessity.md) describes the movement/animation dependencies and independent native armor cache. The guard set can be reviewed using actual reachable call paths when implementing the production redesign.

The updated game assembly is the same verified EFT 40743 binary. The Fika patch methods below were inspected directly in both installed Fika assemblies using Mono.Cecil. The normalized comparison includes instruction opcodes, symbolic member references, branch targets, parameters, local variables, exception handlers, local method dependencies and accessed local field/type metadata. Assembly version, MVID and metadata-token numbering are intentionally excluded from the method fingerprints.

| Relevant patch | Equivalent normalized code and local dependencies |
| --- | --- |
| RecalculateEquipmentParams transpiler | Yes |
| CheckArmorHitByDirection transpiler | Yes |
| IsBleedingBlockedByLightArmor transpiler | Yes |
| IsShotDeflectedByHeavyArmor transpiler | Yes |
| TryGetArmorResistData transpiler | Yes |
| ProceedDamageThroughArmor prefix | Yes |
| BodyPartCollider.SetUpPlayer prefix | Yes |
| Optional ClientHealthController.Kill prefix | Yes |

This is a demonstrated false rejection caused by the binary identity of the complete mod. The same issue can arise in the whole-assembly contracts for Rupture, ORBIT and Plates Overhaul. Those three mods retain their existing compatibility rules in this experiment.

## Feasible improvement

Retain the isolated native flight, native item construction, effective armor and health behavior, private physics resources and scoped AmmoGraph adaptations. Evaluate compatibility at the relevant native call sites and capabilities. The existing Fika ownership and armor-cache checks provide a starting point.

For an already audited foreign patch, verify the normalized code of the method and its relevant dependencies, together with the existing method signature, Harmony registration, argument binding and ordering. An unrelated edit elsewhere in the foreign binary then does not invalidate the accepted method. Use verified shared/native assembly dependencies and the actual loaded method body in the production implementation. Check the installed patch landscape at existing bounded admission and cartridge boundaries. Memoize stable code verification within the session.

A pure, verified transformation of native armor-cache instructions can have a narrower contract than a method that can send a network message or change shared health state. A path that the owned flight provably never traverses can be excluded from a flight guard. A genuinely modified method on a relevant path requires a new compatibility determination. Changes to ordinary effective equipment data continue through the existing native data path.

The Unity physics scene isolates simulation objects and collision work. All Mono method dispatch and Harmony patches still belong to the game process. A scene alone therefore cannot isolate executable code. A second complete game runtime would introduce substantial initialization and synchronization requirements for effective modded data, and reverse-patching every native method would interfere with effective modded armor calculations. The existing owned native execution with more precise compatibility contracts is the practical approach for this project.

## Proof of concept

The private experiment in workspace `.compat-next/experiment` changes the Fika check from whole-assembly identity to canonical method/dependency fingerprints generated from the previously audited 2.4.6 methods. Eight accepted fingerprints also match the actual 2.4.7 methods. It keeps the original Harmony registration/signature checks, armor-cache assertions and all unrelated compatibility guards. The verifier rejects a noncontracted Fika method. The prototype uses the existing BepInEx Mono.Cecil dependency to inspect the module file whose MVID matches the loaded module. It checks for Harmony registrations on its verified local dependencies. The experiment operates entirely through AmmoGraph-owned code.

Prototype client SHA-256 `92895453ed940424e36fedba3d47256dec8c29588ff6c12e7cf7bacb37f795ed`.

The same experimental DLL completed two disposable SPT 4.1.7 sessions. The first uses the actual Fika 2.4.7 client and Fika 2.4.3 server, with revival enabled. The second uses stock SPT. Both use the same detached 6B13 armor, a native 30-round STANAG pattern alternating M855 and M855A1, the identical native upper-rib-cage point and seed, and eleven requested magazine trials.

| Result | Fika 2.4.7 | Stock SPT |
| --- | ---: | ---: |
| Completed trials | 11 | 11 |
| Targets killed | 11 | 11 |
| Cartridges fired | 99 | 99 |
| Armor wear observations | 165 | 165 |
| Components depleted in observed shots | 11 | 11 |

The serialized simulation requests, sampled-data provenance and complete per-run observations are equal. Canonical run SHA-256 for both `8c85c6833627f0906f693e927c01200ec275407db9c1c21fb7e09f74c13e2068`. This comparison covers the recorded health, armor, projectile and impact observations. Both normal Exit operations completed, with the owned fixture ports released.

The Fika run also verifies the native impact-angle indicator, unchanged Fika Harmony registrations, live inventory identities, durability, ammunition, magazine presets, skills and health. Saved profile inventory, skills and health excluding its ordinary update timestamp matched. The actual candidate release ZIP remains unchanged.

Evidence
- `.compat-next/research/fika-patch-comparison.txt` and `.compat-next/research/fika-contracts.txt` — assembly and method identity comparisons.
- `.compat-next/run-20261222-122117` — updated Fika runtime logs, result screenshot, and workspace result.
- `.compat-next/stock-run-20261222-122258` — matched stock runtime control.
- `.compat-next/experiment` — private prototype source and binary.

## Remaining production work

Promote the method-scoped verification only after reviewing the dependency and dispatch boundaries. The experimental fingerprint checks the identified module file and local dependencies. A production verifier should derive or corroborate the canonical code from the loaded method bodies, account for relevant external dependencies and dynamic dispatch, and enforce the known target branch and state invariants. It should retain the existing failure handling and optional-mod behavior, with a precise diagnostic identifying the actual changed method.

The result supports accepting unrelated mod updates without additional AmmoGraph changes. Unseen IL requires verification, and compiler transformations may change a fingerprint even when the behavior is equivalent. Extend the approach separately to the Rupture, ORBIT and Plates Overhaul contracts with their specific ownership and side-effect requirements. Revalidate relevant combinations, cancellation and raid retirement after that production integration. The present successful fixture is limited to the tested Fika and stock configurations.
