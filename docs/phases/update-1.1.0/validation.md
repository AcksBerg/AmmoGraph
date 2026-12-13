# Private candidate validation

## Artifact identity

The unified `AmmoGraph-1.0.0-dev.3.zip` is the candidate for user acceptance. The archive contains 12 production files under `BepInEx` and `SPT_Runtime`. Both DLLs declare product version `1.0.0`. The ZIP passed `unzip -t`. Each candidate below retains its own archive under `artifacts/release-1.0.0-dev.N/`.

| Candidate | Source commit | Archive SHA-256 | Server DLL SHA-256 | Client DLL SHA-256 |
| --- | --- | --- | --- | --- |
| dev.1 | `3b54d21a4a3b275a3cecd04b0ea53a75bfcde1fc` | `96415a211e6c57554c1c4cfb0f72d62edb7014318d617d0d2043252d7b90de02` | `640fe1a08dd8e5b7bafe4f01ff321a343ef378de5dc467c71289878636d1682b` | `7f32c01634c260b69ec4ff3828a4ab884ed62d2110e0d981d9f4549bc7f4569d` |
| dev.2 | `a1da72e0819bea37b54355a7c3c9e8de10e10b8e` | `b0dd597b9600fa5080a3a6563ecbdb4dd8e736d8543d72adf8d6505f11489783` | `8ac62c696c155f6831f1c1a713641b365b6025cdff7b50153a93a948fff2c764` | `2b154cf77ca85fff3584e6d5495b5590bfc438a078a4828b2b8ce3699c9a556c` |
| **dev.3** | `6e8f46973c1704d34a5a41f438f5eba9adad46ec` | `38f08c8a4af2f887e9c0173826be33bacf52491405cbd079618e617b4b2d6ac1` | `80e53175f13fafd8974fdd574e9834e90e44e19b6d3ec13b6fd265050fa92de2` | `7f355777b6bbdcab06892bd0ec2f002fa415563a610ceb3a0cbd93de4c32e8a1` |

The accepted 1.0.0 ZIP still has SHA-256 `94843e38c54db0f43b33a3adc740f8353168b538a608a56b478df64c6055a76f`. The published 1.0.1 metadata-only fix archive also retains SHA-256 `a7462ef88ae73d5f310a5754e19315cfdf668797f83d67d09fa2034d4635a528`.

## Executed on the exact dev.3 package

Fixture paths below are relative to the SPT modding workspace. Disposable SPT 4.1.6 clients ran under Wine with separate fixtures and a loopback server. Development probes ran separately from the packaged DLLs.

| Fixture | Observed result | Evidence |
| --- | --- | --- |
| Stock Character, Gear and Stash | Four native context actions independently toggled on the next menu open. Stale callbacks honored the new setting. A disabled action reappeared in the same context after re-enabling it with all actions previously off. | `.phase8/clean/dev11-stock-dev3/client.log` |
| Stock first Trader after restart, Flea and local Hideout | First Trader menu honored the persisted disabled value before Character had opened. Re-enabling the action worked in the existing Trader screen. Flea and local Hideout checks completed. | `.phase8/clean/dev11-shops-dev3/client.log` |
| Stock Reference Target | The front plate has three authored box children plus its main shape. The live native Hideout setup independently exposed the same constituent dimensions and transforms. The union tests covered touching, overlapping and contained boxes and a rotated exterior edge. Identical pixels before and after the overlays returned the same body shape, body-local contact and visible anchor. Coverage identified configured protection, native flight completed ten trials, and the depleted back plate ceased to be outlined. Material and command buffer ownership both returned to zero on close. | `.phase8/clean/dev11-stock-dev3/client.log` |
| Stock spatial marker | Captured front, oblique and occluded rear views. A genuine selectable ear anchor stayed visible at 90° and showed the T shape. The original chest point was naturally occluded in the side sample. | `.phase8/clean/dev11-grazing-dev3/client.log` and [screenshots](screenshots.md) |
| Supplied Common Lib and Plates Overhaul bundle | The loaded test release activated nine sub-boxes across the two equipped plates, including seven for custom native plate `8192`. The corresponding native Hideout plate used the same dimensions, transforms and rotations while its original main collider was disabled. The preview drew the compound contour, the selected chest ray resolved to the mounted front protection in coverage, and the native simulator completed ten trials. The exercised Plates Overhaul configuration had diagnostic logging off. | `.phase11/realism/dev11-realism-dev3/client.log` and [assembly identities](implementation.md#installed-realism-release) |
| Plates Overhaul shape-change witness | The same client DLL tracked a fixture-only increase of one box width from `0.36197` to `0.37697`. Both the owned target and the independently inspected native Hideout collider reported the wider shape. The geometry digest changed from `324478d2624acf9d6fb62c65316b5da989327fc950aed4e7c22d2693ef5b8aae` to `2969165fef205630f793864705ff90d0d430e16c2275cf9db7b6640cfb2b962b`. The original definition was restored. | `.phase11/realism/dev11-realism-witness/client.log` |
| WTT and UIFixes | Native ammunition and equipment menus imported read-only selections, including a mixed magazine and a WTT carrier and plate. Integrated front protection appeared in coverage and native flight. Cancelling the native conflict flow preserved the prior configuration. | `.phase8/wtt-extended/dev11-wtt-dev3/client.log` |
| Connected Fika host and joining peer | Distinct connected profiles reached a playable raid and independently observed remote movement. Samples during play, including the Escape and raid inventory transitions, showed zero AmmoGraph periodic callbacks, owned hooks, addon scenes, pending preview work, writes, reference requests and native flight work. Both processes exited normally after returning from the raid. | `.phase8/fika/dev11-dev3-both/host.log`, `peer.log` and `.phase11/dev3-fika-check.log` |
| Persisted profile and request audit | The stock overlay, stock shops, Realism and WTT fixtures preserved persisted inventories, item condition, counts, skills, health and native builds. Audit exempted the health timestamp. The relevant request logs showed no `/client/items/moving` operation. | `.phase11/dev3-profile-audit.log` |

## Automated and web regression

- The archived production DLL passed 389 assembly checks. The freshly built development client passed 388 assembly checks, 19 simulation contract checks, 118 infrastructure checks and 15 diagnostic settings checks per configuration. An obsolete assertion expected `PrepareOverlays` to call `PlateVisible` directly. The updated assertion verifies the predicate on each native constituent and the union edge calls in the actual production assembly. Evidence is in `.phase11/dev3-production-assembly.log` and `.phase11/client-checks-dev3.log`.
- The server core suite passed 361 checks. Six browser suites passed against the archived dev.3 server, covering core browser behavior, usability, attribute menus, navigation, tables and themes. A previous concurrent dev.2 browser run timed out in navigation. The sequential dev.3 run included navigation and passed. Evidence is in `.phase11/dev3-server-core.log` and `.phase11/dev3-browser-summary.log`.
- The authenticated reference interface reported `1.0.0`. All 31 supported locales matched the accepted 1.0.0 dataset across 215 variants and 39,990 reference Shots-to-Kill values. The interface checks verified authentication, response fields and readiness behavior. Evidence is in `.phase8/evidence/dev11-dev3-reference` and `.phase11/dev3-reference-parity.log`.
- The supplied offline `TARKOV_USERTEST.html` opened and round-tripped the 14 acceptance IDs with optional empty answers. The final candidate retains those IDs and starts with all 14 checks open. [German acceptance](user-acceptance.md)

## Open observations and cleanup

- ConfigurationManager text was unreadable in the F12 capture under Wine. Direct settings changes and real native context menus provided behavior evidence. A readable F12 settings screenshot and manual F12 interaction remain open.
- The scripted return from the native Hideout inspection logged an EFT `ScreenManager.CloseCurrentScreen` `NullReferenceException` after the probe requested the main menu. The overlays had already retired and the game accepted normal Exit. The root cause and whether this also occurs with manual navigation remain open.
- The shape witness establishes matching native collider dimensions and effective preview data. The tests did not isolate a world-space ray lying only inside the added width or repeat the exact same contact witness in both layouts. This stronger boundary-specific comparison remains open.
- Common Lib alone, concurrent Plates Overhaul with WTT or Fika, the complete equipment and transparency matrix, in-raid physical F12 input and native Windows were outside the executed exact-package matrix.
- Bounded fixture supervisors collected the client and server processes after native Exit. The final audit found no remaining disposable test process or listeners on ports 16982, 16983, 16984, 16986, 16987, 16988 and 16989. Disposable test settings were restored. The primary installation was outside test ownership.

## dev.3 user acceptance

On 2026-12-12 the user passed all 14 checks on dev.3, including the actual F12 interaction and the Plates Overhaul diagnostic message. Their follow-up requested pink integrated protection outlines alongside the existing blue plate outlines, and a message that names the exact F12 setting. [User acceptance](user-acceptance.md)

## dev.4 follow-up

The private follow-up archive is `artifacts/release-1.0.0-dev.4/AmmoGraph-1.0.0-dev.4.zip`. Both production components retain version `1.0.0`.

| File | SHA-256 |
| --- | --- |
| Unified archive | `f4a151fcf63ae3d4484a42a88e3c650950dcc26f800c3533e397dc2a1c0d920b` |
| Server DLL | `56593a81969cd3d2f55c04577c0cc49898b0a72c1bdf229f279add36977992c1` |
| Client DLL | `3c3aad60c9f98e7a922fb7a3ad0d55e4a925abf54958e81480666e4d20d6f219` |

- The exact packaged client passed 394 assembly checks. The development build passed 393 assembly checks, 19 simulation contract checks, 119 infrastructure checks and 15 diagnostic settings checks per configuration. The server core suite passed all 361 checks. The build used locally available dependencies. NuGet vulnerability metadata was unreachable and emitted `NU1900` warnings. Evidence is in `.phase11/dev4-production-assembly.log`, `.phase11/client-checks-dev4.log`, `.phase11/dev4-server-core.log` and `.phase11/package-build-4.log`.
- The exact package ran in stock SPT and with the supplied Plates Overhaul release. In both tests the mounted carrier contributed nine integrated outline groups. The front and rear views showed four and five groups respectively. Fully depleting the integrated parts removed their pink outlines and left the blue plates active. Picking the same pixel still returned the same native contact, both simulations completed ten trials, and the overlay material and command buffer counts returned to zero on close. [Screenshots](screenshots.md#dev4-follow-up)
- With Plates Overhaul diagnostic logging on, the native guard returned `Unsupported` and the German game displayed the specific F12 path with no generic unsupported prefix. Turning the setting off let the same draft complete all ten trials. The fixture restored its original settings. The English message and German localization passed automated checks.
- Both clients exited normally and both local supervisors reported clean ports. The native `ScreenManager.CloseCurrentScreen` exception from the scripted Hideout return recurred after overlay retirement. The profile audits preserved inventory, durability, ammunition, skills, health and builds, with the same health timestamp exception as dev.3. Evidence is in `.phase8/clean/dev11-stock-dev4/client.log`, `.phase11/realism/dev11-realism-dev4/client.log` and `.phase11/dev4-profile-audit.log`.

## dev.5 Reference Target controls

The private follow-up archive is `artifacts/release-1.0.0-dev.5/AmmoGraph-1.0.0-dev.5.zip`. Both production components retain version `1.0.0`.

| File | SHA-256 |
| --- | --- |
| Unified archive | `4b7672ebb5765e1c0b4b0b9b96d6db7954b3f146e96237bec1a3294a2a69e92c` |
| Server DLL | `be9a42bd208c307527329d551fa6edd1fc5162a780554b2d3c3f91020bd05fd8` |
| Client DLL | `eab61e578f0144ce00c860bd69b9f96d7e885ab0f1baa6d96b0315b745688bee` |

- The exact packaged client passed 398 assembly checks. The development build passed 397 assembly checks, 19 simulation contract checks, 122 infrastructure checks and 15 diagnostic settings checks per configuration. The server core suite passed all 361 checks. The workspace tests cover the old combined outline setting, independent choices, brightness persistence and invalid values. Logs are `.phase11/dev5-icon-production-assembly.log`, `.phase11/client-checks-dev5-icon.log` and `.phase11/dev5-server-core.log`.
- Stock and Plates Overhaul fixtures exercised the actual Unity controls through raycast pointer events. Each outline could be toggled on its own and its checkbox reflected the state. The embedded bulb rendered beside the slider, and slider changes affected the copied preview lights. Zoom and right-button pan preserved the corresponding native ray and did not publish a new selection. The reset restored the default framing and rotation while retaining the lighting. Both fixtures completed ten native trials. [Screenshots](screenshots.md#dev5-camera-controls)
- Early probe runs held a checkbox reference across a UI reconstruction or assumed the persisted brightness was lower than the next test gesture. The final probe looks up the current controls and verifies the actual direction of the slider change. The final logs are `.phase8/clean/dev11-stock-dev5-icon/client.log` and `.phase11/realism/dev11-realism-dev5-icon/client.log`.
- Both final supervisors exited normally and released their ports. The known native exception during the scripted Hideout return recurred after overlay retirement. The profile audit preserved inventory, skills, health and builds and found no item movement requests. Evidence is in `.phase11/dev5-profile-audit.log`.

## dev.6 camera reset icon

The private follow-up archive is `artifacts/release-1.0.0-dev.6/AmmoGraph-1.0.0-dev.6.zip`. Both production components retain version `1.0.0`.

| File | SHA-256 |
| --- | --- |
| Unified archive | `ee816d94684375111ffdf7d83482354bbc084a242e2e0f9bb8319c0ddc49f290` |
| Server DLL | `db25c47c618df5be45335a36187eb7bf1aa6e29ef0ae8cb8babc6929703d8d09` |
| Client DLL | `39928139764bcb7689480678b8fc6a43334f518f9bb30e9c7dabac20d8bfe99f` |

- The packaged client passed 399 assembly checks. The development build passed 398 assembly checks, 19 simulation contract checks, 122 infrastructure checks and 15 diagnostic settings checks per configuration.
- The exact package ran in the stock SPT fixture. A raycast click on the camera icon in the upper-right corner restored the original framing and rotation while retaining the selected point and brightness. The probe verified that the button contained the embedded icon and had no caption. Ten native trials completed, visual resources retired and the client exited normally. The known scripted Hideout return exception recurred after overlay retirement. The profile audit preserved inventory, skills, health and builds. Evidence is in `.phase8/clean/dev11-stock-dev6/client.log`. [Runtime screenshot](screenshots/dev.6/camera-reset-icon.png)

## dev.7 Reference Target settings and insert coverage

The private follow-up archive is `artifacts/release-1.0.0-dev.7/AmmoGraph-1.0.0-dev.7.zip`. Both production components retain version `1.0.0`.

| File | SHA-256 |
| --- | --- |
| Unified archive | `86fbc1375ace00195f766a6d4b371ce629f9aaddf74e82f2df1f9d99e2555bc4` |
| Server DLL | `5f889c5d944dc09d81a60e5f48c3891e518d6dd0bef607bfdbdf4a95a5612eef` |
| Client DLL | `26545d2c7efe5fc1b23e9906948ba6a07a35f4f6ef1301c13d8ad7ee806435cd` |

- The packaged client passed 402 assembly checks. The development build passed 401 assembly checks, 19 simulation contract checks, 120 infrastructure checks and 20 configuration checks per configuration. The configuration checks cover the 70% default, the 35–300% range, the default-hidden insert checkbox and persisted overrides. The assembly checks exercise the installed native matching calls.
- Stock and Plates Overhaul fixtures verified live changes to the F12 configuration entries, the bottom plate alignment, insert visibility and order, and the localized tooltip attached to the camera button. The same probe found only a protected body contact for the carrier with its plate slots empty. With plates fitted, plate and insert coverage were both present on the selected trajectory. Both clients completed ten native trials and exited normally. The known scripted Hideout return exception recurred after overlay retirement. The profile audits preserved inventory, skills, health and builds. Evidence is in `.phase8/clean/dev11-stock-dev7/client.log`, `.phase11/realism/dev11-realism-dev7/client.log` and `.phase11/dev7-profile-audit.log`. [Screenshots](screenshots.md#dev7-reference-target-settings)
- The server core suite passed all 361 checks. The installed-assembly branch inspection is in `.phase11/dev7-armor-match-il.log`. [Native insert and plate behavior](implementation.md#native-inserts-and-plates)

## dev.8 brightness default

The private follow-up archive is `artifacts/release-1.0.0-dev.8/AmmoGraph-1.0.0-dev.8.zip`, SHA-256 `36664cb24e19173e40c5ad53467b8836e854490570fa7caf3ba6282c8c459a08`. The configuration tests verify the 210% default and confirm that a saved 70% value still takes precedence. The exact client passed 402 assembly checks, and all client test suites passed. No new Wine run was performed for this default-only adjustment.

## dev.9 reference panning limits

The private follow-up archive is `artifacts/release-1.0.0-dev.9/AmmoGraph-1.0.0-dev.9.zip`. Both production components retain version `1.0.0`.

| File | SHA-256 |
| --- | --- |
| Unified archive | `7349b72b734e1794c3aeac443da5e2ced9abaff060df58f1f0f4f533e4133675` |
| Server DLL | `5e74b355aabca8a7bec1dae049cf15e04f2da29487727a81e2e39847ab51ca0e` |
| Client DLL | `4ca9f34a7d76b251722f47300a75cc80ec0592e0202c4d8e06d77ece13f1b610` |

- The packaged client passed 405 assembly checks. The development build passed 404 assembly checks, 19 simulation contract checks, 120 infrastructure checks and 20 configuration checks per configuration.
- The exact client passed in Stock and Plates Overhaul. At standard zoom the entire equipped figure stayed within the usable viewer after overdragging to all four corners at four rotations, after narrowing the viewport, and after returning from maximum zoom. At 5×, every tested corner still showed part of the figure. Matching screen rays after ordinary pan, the camera origin, and the saved target remained stable. Both fixtures completed ten native trials. Evidence is in `.phase8/clean/dev11-stock-dev9/client.log` and `.phase11/realism/dev11-realism-dev9-retry/client.log`. [Runtime screenshots](screenshots.md#dev9-panning-limits)
- The combined launcher ended with SIGTERM before its first Plates Overhaul run reached the completion marker. The retry used the same package and probe and ran the Plates Overhaul fixture by itself. The known scripted Hideout return exception remained observable after overlay retirement.
- The completed runs exited normally and released their test ports. The profile audits preserved inventory, skills, health and builds. Evidence is in `.phase11/dev9-profile-audit.log`.

## dev.10 reference rotation and marker scale

The private follow-up archive is `artifacts/release-1.0.0-dev.10/AmmoGraph-1.0.0-dev.10.zip`. Its SHA-256 is `258d735f23b13553dcf116c2e2c157eabdfdd21db6f5011b886d3e1f11c01668`.

- The packaged client passed 405 assembly checks. The development build passed 404 assembly checks, 19 simulation contract checks, 120 infrastructure checks and 20 configuration checks per build configuration. The server core suite passed all 361 checks.
- The first Stock probe verified stable rotation and marker size but detected a mismatch when picking the same screen point after resizing and resetting the viewer. Capturing the framing geometry once per equipped pose and reprojecting that same geometry on resize restored the original projection and exact native and visual contacts on the final candidate.
- Stock and Plates Overhaul passed yaw sweeps at standard and 5× zoom after panning to the limit. The full equipped figure stayed in frame at standard zoom, and visible model pixels remained at maximum zoom. In both fixtures the chest marker measured 38 × 38 render pixels at 1× and 2.22×, and 39 × 38 at 5×. The complete probes passed and both clients exited normally. Evidence is in `.phase8/clean/wine-11-dev10-retry-stock-20261213-125525-36310/client.log` and `.phase11/realism/wine-11-dev10-retry-realism-20261213-125525-36310/client.log`.
- Both test ports were released. The profile audits preserved inventory, skills, health and builds. The previously documented native `CloseCurrentScreen` exception recurred during the scripted Hideout return.

## dev.11 live Plates Overhaul shape editor

The private follow-up archive is `artifacts/release-1.0.0-dev.11/AmmoGraph-1.0.0-dev.11.zip`, SHA-256 `9bf5632ba59d42a791fe71e66f029896869e783d056a92f8729903b94f2f1b29`.

- The installed Plates Overhaul DLL and the disposable fixture use the same verified release hash. The user's log shows the preview becoming unavailable with `Sequence contains more than one matching element` after shape reloads. Unity deferred destruction of the old query hierarchy, so rebinding against the same model could match multiple `Root_Joint` transforms.
- The exact-package Plates Overhaul probe drove the same BepInEx configuration entries as the F12 editor. It changed width and rotation while the preview was idle, added and deleted a box, reloaded the file, and checked a disabled editor. Changes appeared in the same Reference Target, with the original camera, render texture and visual mesh queries. The probe checked the replacement collider dimensions, invalidation of prior coverage, a fresh click against the new native catalog and restoration of the original layout on reload. It completed ten native trials. Evidence is in `.phase11/realism/wine-11-dev11-realism-20261213-133532-44942/client.log`.
- The fixture's Plates Overhaul DLL, shape JSON and restored configuration matched their pre-test hashes. The profile audit preserved inventory, skills, health and builds. The packaged client passed 413 assembly checks. The development build passed 412 assembly checks, 19 simulation contract checks, 120 infrastructure checks and 20 configuration checks per configuration.
- The stock regression passed camera framing, marker scaling, native execution and the profile audit without Plates Overhaul installed. Evidence is in `.phase8/clean/wine-11-dev11-stock-20261213-133657-45983/client.log`. Both clients exited normally and released their test ports. The known native `CloseCurrentScreen` exception recurred in the scripted Hideout return.
