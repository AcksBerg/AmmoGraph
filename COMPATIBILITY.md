# Compatibility

The unified target is SPT 4.1.6 and 4.1.7 with EFT 0.16.9.40743, Unity 2022.3.43f1 Mono and BepInEx 5.4.23.5. The native integration verifies the installed named EFT assembly `cc2d80b0-6d5b-4cb1-a581-6d2cc901d4c7`. The web graph runs on the SPT server and can be used by a browser without the BepInEx client. The third-party mod combinations below were verified on 4.1.6 except where 4.1.7 is identified. The read-only AmmoGraph page remains publicly accessible on SPT 4.1.7 through its page-specific anonymous access declaration.

| Environment | Scope |
|---|---|
| Stock SPT | Reference environment for both components. |
| Fika Client 2.4.6 and Server 2.4.2 | Use one server component on the Fika backend. The candidate reached playable raids with AmmoGraph on the host only, joining client only and both clients. |
| Fika Client 2.4.7 and Server 2.4.3 | AmmoGraph 1.1.3 completed the matched menu simulation on SPT 4.1.7 with revival enabled. The installed Fika patches remain active without a Fika DLL version or hash requirement. [Validation](docs/phases/update-1.1.2/native-flight-execution-validation.md) |
| Checkmarks 0.1.1 and 0.2.0 | AmmoGraph 1.1.3 passed the combined Fika 2.4.7 tests on SPT 4.1.7 with both the earlier durability-postfix version and the installed event-based 0.2.0 build. Foreign postfixes on `ArmorComponent.ApplyDurabilityDamage` can run alongside the scoped native event redirect. Checkmarks' actual inventory ledger and patch registrations were retained. [Validation](docs/phases/update-1.1.3/validation.md) |
| UIFixes 6.0.4 and Improved Tab UI 1.0.0 | Native item navigation passed with UIFixes. The combined WTT fixture also passed native tab switching, magazine interactions and authorized Hideout with Improved Tab UI enabled. |
| Rupture 1.5.4 and ORBIT 3.4.0 | Native flight has previously passed with these builds. ORBIT Performance logging must be disabled for isolated execution. |
| Rupture 1.7.0 | Native armor, leg and head runs previously passed with the installed modset excluding DynamicMaps. AmmoGraph 1.1.3 retains the detached health isolation accommodation without requiring a specific Rupture DLL. [Earlier validation](docs/phases/update-1.1.0/1.1.1-compatibility-hotfix-validation.md) |
| EngineFixes 0.33.3 | Reference Target bundle checkout and return were verified with the installed token-return postfix. The reference viewer and native simulator also passed the full modset tests. [Validation](docs/phases/update-1.1.0/1.1.1-hotfix-validation.md) |
| WTT CommonLib 3.0.8, Content Backport 2.0.7, Armory 2.0.5 and PackNStrap/BeltSlot 2.1.1 | Tested modded ammunition, an equipped Backport carrier with preserved repair state, Armory native flight and a combined Gear/Character/Hideout smoke with BeltSlot loaded. The supplied Armory archive filename says 3.0.0, while the actual metadata reports 2.0.5. |

The native simulator uses a static reference pose and immediate damage. It requires a supported projectile, hit zone and equipment configuration. AmmoGraph 1.1.3 executes installed native calculation patches on the detached target, checks private resource and ownership requirements, and reports execution errors after cleanup. Conflicting patches on the required resource isolation hooks remain unsupported. The durability-event hook admits foreign postfixes while guarding other patch kinds on that method. Known global injury and diagnostic dependencies retain their specific checks. Arbitrary foreign code can access shared game state independently of the private scene. Individual optional combinations still need runtime evidence. A same-seed simulation controls addon inputs and can produce different native observations on a cold and a subsequent warmed run. [Release validation](docs/phases/phase-8/validation.md) [Focused validation](docs/phases/update-1.1.2/native-flight-execution-validation.md)

If the Fika server enforces client mod matching, include `com.acksberg.ammograph` in its existing optional client mods list. The connected fixture used this policy. The client participates only in local out-of-raid presentation and simulation. The server continues to host the browser graph for players without the client component. [Fika and raid evidence](docs/phases/phase-8/validation.md#connected-fika)

## Plates Overhaul

The Realism Common Lib `v1.0.0-test1` bundle with Plates Overhaul 0.1.0 was verified with its prepatcher and matching server modules. These mods are optional. With **Enable Shape Editor** on, the open Reference Target follows changes to the effective geometry. Select a fresh hit point after editing the shape before running a simulation. The isolated native simulator requires **Enable Diagnostic Logging** to be off in Plates Overhaul. [Implementation and dependencies](docs/phases/update-1.1.0/implementation.md)

The 1.1.4 shape importer validates the loaded geometry schema and native anchor mappings. It relies on the live geometry definitions rather than the inspected DLL fingerprint. It recreates modded collider shapes in the owned scene because the native mod builder retains global references. Its compatibility boundary is independent of the effective native damage calculations.

## Native compatibility in 1.1.4

AmmoGraph 1.1.4 verifies equipment model handoff and return during execution and accepts additional compatible native patches. Compatible scalar durability prefixes and non-replacing observers can run alongside scoped resource redirects. The installed EngineFixes assembly no longer needs to match a fixed MVID. Private trajectory and ownership boundaries retain their safeguards. The full local mod fixture and stock SPT passed the focused tests. The reported newer versions of Where’s My Body, EngineFixes and Plates Overhaul remain subject to user testing. [Compatibility validation](docs/phases/update-1.1.3/native-compatibility-validation.md)

### Manually arranged Character tabs

AmmoGraph 1.1.4 preserves the Character row arranged by Hj’s Improved Customization UI 1.1.2. AmmoGraph fits after the last visible tab and uses the same font size as its neighbors in the tested layout. [Runtime measurements and scope](docs/phases/update-1.1.3/customization-tab-layout.md)
