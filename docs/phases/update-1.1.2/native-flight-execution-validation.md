# Native flight compatibility – execution-based admission

Date 2026-12-22. Local AmmoGraph 1.1.2 candidate for SPT 4.1.6 and 4.1.7. The user approved attempting effective installed native calculations without the earlier version-dependent calculation allowlist. The production version remains 1.1.2 pending acceptance. The [method-fingerprint research](native-compatibility-method-contract-research.md) remains historical evidence and its proposed admission policy has been superseded.

A later local candidate permits foreign postfixes on the durability-event redirect after the Checkmarks conflict was reported. Its dedicated [validation report](checkmarks-postfix-compatibility.md) describes the narrower compatibility change. This report retains the original execution-based candidate and its evidence.

## Implementation

- `EffectiveNativeLayout` initializes the detached player's native armor cache through `Inventory.GetPutOnArmorsNonAlloc` for every production target. It verifies component identity, inventory ownership and native order at cartridge admission. Stock EFT can clear its scratch list, so an empty cache is refreshed from the owned inventory when armor is configured. Fika's cache-dependent patched methods receive the same effective components without a Fika DLL, MVID or method fingerprint requirement.
- `FlightHooks` allows effective native projectile ticks and `Player.ApplyShot` to run with installed patches. The former blanket ownership checks on ordinary armor, penetration, contact, deflection, health and related calculation methods are removed. Hooks that actually substitute native shared pools, collision resources, equipment refresh and global durability events retain their existing narrow registration and call-site guards. The owned post-damage recalculation still refreshes the owned plate mask at the verified call site, avoiding the native movement and animation dependencies of `Player.RecalculateEquipmentParams`. A conflict at one of these resource hooks reports its method and patch owners.
- `VerifiedDamageLayout` uses the actual health patch registrations to retain the required Rupture and ORBIT isolation accommodations without an exact third-party DLL identity. The owned Rupture target's health backlink is temporarily hidden during the native bullet damage call and restored in `finally`. The native method and all registered foreign patches execute. ORBIT's diagnostic registration on damage or death requires a resolvable inactive performance-logging setting and exclusion of the owned profile from its dormant registry. The normal health path also verifies the detached controller and its owner.
- `NativeCoverageLayout` permits effective native armor enumeration, matching, filtering and plate-mask calculation. Its named EFT signature checks and native initialization boundary remain. Existing detached equipment and collider ownership assertions still apply.
- Plates Overhaul diagnostic logging remains unsupported during private flight. The separate shape importer retains its exact inspected private geometry-provider contract because it reproduces shape data rather than invoking the mod's global-reference-retaining builder.
- Native execution exceptions preserve their underlying message in the existing multiline simulation status. Unexpected adapter startup exceptions also become a failed application status. A failed native execution releases the owned flight resources before publishing its terminal result and preserves the previous completed result.

The implementation remains bound to the verified EFT 40743 game assembly, the existing menu admission and private physics scene. Other mod DLLs are never changed by production code. Ordinary patched native methods can still contain arbitrary code with access to shared game objects. A private scene and managed exception handling cannot establish universal isolation against all possible foreign patches. The code continues to check the particular prerequisites it owns. There is no analytical fallback or general compatibility guarantee for untested mods.

## Candidate identity

Local package `artifacts/local-1.1.2-native-compatibility/AmmoGraph-1.1.2-native-compatibility.zip`.

- ZIP SHA-256 `f1f241fadf9c8e34ca016a4a1d400224dc0808d51d5a461dc1f0c5e134759a92`
- Client DLL SHA-256 `70abae0b6774d3d5cbff0a7ebe6f128f0252ede12f99fe1541389255d969dc00`
- Server DLL SHA-256 `db473594e26efb1f16c072d23448a03e7a487a154016b67ff8d91dd7509e0b29`, identical to the validated public-web 4.1.7 candidate.

Both DLLs retain the embedded 1.1.2 product/loader metadata and unified GUID. The server supports the verified 4.1.6–4.1.7 range. Archive integrity and all eight metadata checks passed. The archive excludes development probes and diagnostic plugins. The package build succeeded with the previously locked official server dependencies. NuGet vulnerability-data lookup emitted NU1900 because the feed was inaccessible in the build environment. The build used the verified local EFT client references. The public release and previous 4.1.7 candidate archives remain preserved.

## Automated and runtime checks

The development build passed 486 assembly, 26 simulation contract, 140 infrastructure and two sets of 26 configuration checks (704 total). The actual packaged production DLL passed 487 assembly checks. The new infrastructure regression verifies that an unexpected adapter startup failure presents its underlying cause and permits a successful retry. Existing source and assembly tests verify the native calculation paths, private hooks, detached ownership and excluded transaction calls. The earlier web and authenticated reference-interface results remain applicable to the byte-identical server DLL. They were not rerun for the flight-only change.

The fixture probes and supervisor scripts are retained in workspace `.nativeflight-relaxed`. They use the existing independent Wine prefixes and loopback servers with explicit startup, progress, process lifetime and shutdown deadlines. All probe patches are test-only, including the unknown damage modifier and negative conflict. They are excluded from the package.

| Exact packaged candidate environment | Runtime result |
| --- | --- |
| Stock SPT 4.1.7 | PASS. Eleven mixed M855/M855A1 magazine trials against the detached 6B13 target, 11 kills, 99 fired cartridges, 165 wear observations and 11 depletion events. |
| SPT 4.1.7, Fika Client 2.4.7.0 and Server 2.4.3, revival enabled | PASS. Exact same request and native measurements as stock. The serialized complete per-trial observations have the same SHA-256 `f3ca7c93e085249a1593d5f140e7c84b6526d607f744dc621dc96181894a3d98`. Fika's registered patches were unchanged. |
| Unknown native health modifier, stock SPT 4.1.7 | PASS. A development-only Harmony prefix on `ActiveHealthController.ApplyDamage` halves the incoming damage exclusively for `DiagnosticTarget`. The installed, previously unknown patch was invoked 188 times. All 11 targets died after 121 rounds, instead of the 99 in the control. |
| Exception and recovery with the registered unknown patch | PASS. An injected managed exception produced a Failed terminal result with `Injected native health failure for private target` visible in the cause. The completed result remained available. The private flight hook lease, scenes and detached target were released. A subsequent unmodified execution completed all 11 trials and its observations exactly matched the independent unmodified warm control. The development patch registration remained intact until the probe removed its own registration. |
| Combined existing SPT 4.1.6 modset | PASS. Fika 2.4.6, Rupture 1.7.0, ORBIT 3.4.0, Plates Overhaul 0.1.0, EngineFixes 0.33.3 and the existing compatible UI/equipment mods, excluding Dynamic Maps as requested. Reference preview ready. Armored, leg and head scenarios each completed ten trials, with 10, 0 and 10 kills respectively. All 167 observed foreign patch registrations were identical before and after the executions. The audited Rupture and ORBIT registry state was identical across all three runs. |
| Combined modset negative controls | PASS. Enabling Plates Overhaul Diagnostic Logging or ORBIT Performance logging produced their respective Unsupported status. An independently installed development-only prefix on the private trajectory history withdrawal hook also caused a specific resource-hook Unsupported status. The test confirmed the conflicting registration remained present and AmmoGraph's flight hooks and scenes were released. Original settings were restored. Long and multiline status layout remained readable. |

The first stock probe used the initial cold execution as the expected byte-identical result after an injected fault. That assertion failed in two bounded runs, with differences confined to the first of eleven trials. The unchanged repeated control was then measured independently before the injection. It exhibited the same cold-to-warm observation difference. The post-failure retry matched all eleven warm trials exactly. This establishes that the initial exact-equality assertion tested a stronger property than supported by the native runtime. The cause of the cold first-trial difference was not isolated. The original failed checks and their recorded observations remain in `stock-run-20261222-123533` and `stock-run-20261222-123648`.

## Isolation and final evidence

All three final fixtures passed live inventory, item durability, ammunition, native magazine preset, skill and health comparisons. The persisted profiles for the authenticated fixture sessions matched their baseline PMC and scav inventories, skills, health values and in-raid state. The ordinary PMC health update timestamp advanced. No item-moving, profile-save or magazine mutation requests were observed in the fixture request logs. In an earlier Fika run an auxiliary headless profile received an extra Pockets entry. The matching profile-specific `InvalidPocketFix` startup migration in the server log establishes the server migration responsible for that difference. The authenticated simulation profile was unchanged, and the final Fika replay also retained the auxiliary profile's migrated inventory.

Final runtime evidence directories, relative to the workspace root:

- `.nativeflight-relaxed/fika-run-20261222-124143`
- `.nativeflight-relaxed/stock-run-20261222-124222`
- `.nativeflight-relaxed/full-20261222-124301`

The three exact-package supervisors returned status 0. Each client exited through the normal native Exit workflow. The final port audit found no listeners on 17027, 17028, 16997, 16998 or 16999, and the process audit found no remaining SPT server, EFT or Wine server processes. The previous test fixture binaries were restored. The production archive and earlier SPT 4.1.7 candidate hashes remain `e3983dec581e104cf8594c5bde9f82bbf160375c980a7a09e3cf1fa58d98babb` and `413a893166c711c4d3f216e013ba3d6f1d7b36ed638e4587ab1421ad811117bf` respectively. The primary installation was untouched.

## Remaining validation

This work covers the specific menu simulation compatibility change. The earlier connected multiplayer and playable-raid validation remains documented in the release reports. The current combined full modset was evaluated on 4.1.6, while the actual Fika 2.4.7 and stock fixtures were evaluated on 4.1.7. Other patch combinations, future private geometry-provider changes and arbitrary third-party side effects still have their stated compatibility boundaries. The [manual acceptance checklist](native-flight-execution-user-acceptance.md) is open. The local package is ready for that review.
