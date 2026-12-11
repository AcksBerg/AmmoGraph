# AmmoGraph 1.0.0 release record

The user accepted the unified release candidate on 2026-12-11. The accepted source is `05d9caee16c278286adb719829fbab188e141a96`. The promotion to 1.0.0 updates the shared product version and release documentation. Both BepInEx discovery and the two assembly versions remain at the numeric versions verified for the RC. The server and its reference API now report the stable product version `1.0.0`. [Candidate evidence](phases/phase-8/delivery.md) · [Build guide](../BUILD.md)

## Final package

| File | SHA-256 |
|---|---|
| `AmmoGraph-1.0.0.zip` | `94843e38c54db0f43b33a3adc740f8353168b538a608a56b478df64c6055a76f` |
| `SPT_Runtime/user/mods/AmmoGraph/AmmoGraph.dll` | `40827587e3f66ec1983b52a1e57c35d29f91251cb3d48aed719dd23d25226969` |
| `BepInEx/plugins/AmmoGraph.Client/AmmoGraph.Client.dll` | `0c2565c585c06eab663351a3142096914d6acb7dcb6519b9406718ba8a1f1c2f` |

The final ZIP is under `artifacts/release-1.0.0/` with `SHA256SUMS`. ZIP integrity and the twelve-file manifest were verified. The two DLLs and the packaged README differ from the accepted RC. All browser assets are byte-identical. Both earlier RC archives still match their recorded checksums.

## Exact-package validation

- The server core passed 361 checks. The extracted production client passed 376 assembly checks, including the production fixture exclusion. Client source checks also passed 19 simulation contracts, 116 infrastructure checks and 15 diagnostic settings checks each for the production and development flavors.
- Six Chromium suites passed against the packaged server in SPT 4.1.6. The expanded detail panel kept the Attributes caption on one line with a visible scrollbar in six locales. The reference route passed authentication, field whitelisting and conditional request checks. The 31 localized responses contained 215 variants each and matched 39,990 reference Shots to Kill outcomes from 0.25.7. The comparator allowed version and revision changes.
- The packaged stock client loaded through BepInEx 5.4.23.5 and retrieved German reference data. Read-only context imports, conflict cancellation, Trader, Flea, stash and local Hideout navigation passed. The imported nine-round mixed magazine completed ten native trials and returned all 58 projectile leases. EFT exited normally.
- The stock profile audit preserved both character inventories, including stack counts and item condition, as well as skills, health values and saved presets. Native health and Hideout timestamps changed, and trader tracking initialized an empty bucket. No inventory movement request was observed. [RC control and audit](phases/phase-8/validation.md#clean-installation-and-first-upgrade-check)
- With Fika, the packaged server and both packaged clients reached an actual playable raid with two distinct connected profiles. Both clients exercised Escape and raid Gear. The independent observer found zero AmmoGraph periodic callbacks, owned scenes, native flight leases or simulation hooks in play. Both clients returned to Character, retrieved reference data again and exited normally. The four reference requests occurred outside play.
- The build completed using the local SDK and SPT references. Its initial NuGet advisory-source warning was followed by a successful online audit with no vulnerable packages reported by the configured source.

The complete compatibility matrix, endurance tests and stock raid round trip remain recorded against the accepted RC. The stable rebuild is a distinct binary artifact. [RC validation](phases/phase-8/validation.md)

## Publication

The user authorized the 1.0.0 release. The Forge rules checked on 2026-12-11 require a public report for each exact executable and buildable public source. The initial VirusTotal lookup found no report for either final DLL. The GitHub connection provides access to publish source. Publishing the downloadable archive requires authenticated GitHub release access, and updating the existing Forge listing requires its authenticated maintainer interface. [Forge executable content requirements](https://sp-mod.com/content-guidelines) · [Community standards](https://sp-mod.com/community-standards) · [Forge API scope](https://sp-mod.com/docs/)
