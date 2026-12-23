# AmmoGraph 1.1.3 release validation

Date 2026-12-22. The user approved version 1.1.3 for release. This incorporates the accepted SPT 4.1.7 and public-web update, the execution-based native compatibility policy, and the scoped Checkmarks postfix compatibility correction. Their underlying implementation findings remain in the [4.1.7 report](../update-1.1.2/spt-4.1.7-validation.md), [native flight report](../update-1.1.2/native-flight-execution-validation.md) and [Checkmarks report](../update-1.1.2/checkmarks-postfix-compatibility.md).

This report records the original 1.1.3 package. The user subsequently accepted a responsiveness correction for the same version. The [correction report](reference-responsiveness.md) identifies the replacement archive and its focused runtime and regression checks.

The user also accepted a [camera-layer compatibility correction](reference-camera-layer.md) for 1.1.3. Its report identifies the latest replacement archive and validation evidence.

A subsequent [native compatibility revision](native-compatibility-validation.md) was approved for a separate GitHub `1.1.3-hotfix-rc.1` prerelease. The stable release is the accepted camera-layer archive.

## Package

`AmmoGraph-1.1.3.zip` is a unified archive with the compiled server and production client, license/attribution, existing documentation and web assets. The metadata verifier checked both assembly and informational versions, the embedded literal server version, BepInEx version and unified GUID `com.acksberg.ammograph`. Server compatibility is `>=4.1.6 <=4.1.7`.

- ZIP SHA-256 `c45965f34aebed58576a16da6cba87d1a11b6f66f37500dcab2a8f1c7d670039`
- `AmmoGraph.dll` SHA-256 `178576d5dea45ec49e4d1546b7ef04389daab535b13729b8b8948b4d67aa6c1c`
- `AmmoGraph.Client.dll` SHA-256 `1d3c4624708fc518133f409427d6eb702c5a918a9fcd676153dd6a553d5492c7`

The build uses the locked official SPT 4.1.7 server NuGet packages and the verified local EFT client references. The SDK build succeeded; NU1900 reported the unavailable vulnerability-data feed. The package excludes proprietary game assemblies, third-party mods and development probes. The production version is shared through `Directory.Build.props` and generated literal metadata.

## Executed tests

| Check | Result |
| --- | --- |
| Client development checks | PASS, 490 assembly, 26 simulation contracts, 140 infrastructure and two groups of 26 configuration checks (708 checks). |
| Exact packaged client | PASS, 491 production assembly checks and all eight product metadata checks. |
| Freshly built server core | PASS, 363 checks against the SPT 4.1.7 runtime and data. |
| Stock SPT 4.1.7 | PASS, Character graph, reference data reported 1.1.3, precise native target, 11 completed magazine trials, 99 rounds, 165 wear observations, 11 depletion events, native Exit. |
| SPT 4.1.7 with Fika 2.4.7 / Server 2.4.3 and Checkmarks 0.1.1 | PASS, actual historical Checkmarks postfix, 11 trials, same observations as stock, additional postfix invoked 165 times, zero virtual Checkmarks ledger entries or private global durability notifications. Conflicting resource hook checks and retry passed. |
| SPT 4.1.7 with Fika 2.4.7 / Server 2.4.3 and installed Checkmarks 0.2.0 | PASS, the event-based Checkmarks build, real native refresh, 11 trials, same observed results, additional postfix, conflict and retry controls passed. |
| SPT 4.1.6 existing combined modset | PASS, actual package versions 1.1.3, graph, context shortcuts, configured equipment, precise target, compound plate outlines, native 10-trial result and individual-trial display. Native menu and exit confirmation completed. The fixture includes Fika 2.4.6, Rupture 1.7.0, ORBIT 3.4.0, Plates Overhaul and EngineFixes; Dynamic Maps remains excluded as requested. |
| Public web page | PASS, on SPT 4.1.7 with direct localhost automatic login disabled, `/AmmoGraph` returned HTTP 200 without authentication. `/profiles`, `/configs`, and `/database` remained protected (HTTP 302); unauthenticated reference API access returned HTTP 401. Actual authenticated client retrieval worked. |
| Browser screenshots | PASS, current 1.1.3 server, active graph hover and comparison/detail/table workflow in a fresh Chromium session. The first Chromium startup inherited the Wine environment and never exposed its debugger port. A separately launched Chromium retry completed both actual captures. The first combined capture supervisor returned status 1 from this browser startup failure, while the native capture probe completed its audit and native Exit. |
| Inventory and lifecycle | PASS, all four authenticated fixture profiles retained PMC and scav inventory, skill, health and in-raid values. Only the ordinary PMC health-update timestamp advanced. Checkmarks' actual inventory ledger and observed foreign patch registrations stayed identical during its tests. Private simulation scenes/hooks were released. All owned test servers and Wine clients were retired. |

The first 4.1.7 Checkmarks probe expected 0.1.1, but the user's installation had since been updated to the event-based 0.2.0. That probe stopped at its version assertion before native execution. The adjusted probe explicitly verifies each actual event-observation layout and both versions passed in separate supervised runs. All evidence is retained in the workspace.

The same complete eleven-trial observation SHA-256 in the combined Checkmarks runs is `f3ca7c93e085249a1593d5f140e7c84b6526d607f744dc621dc96181894a3d98`, matching the preceding accepted compatibility candidate. The earlier multiplayer/raid lifecycle and native geometry limitations remain documented in the previous release reports; this release test focuses on the changed compatibility behavior and release presentation.

## Screenshots and evidence

The new [release gallery](../../release-1.1.3.md) contains captures from the packaged 1.1.3 server and game, with cropping and the three real context-menu captures assembled as a single composite. The user's historical 1.1.2 impact-angle comparison remains byte-identical. All thirteen new screenshot files are also staged in the workspace `Pictures` directory, with original copies under `.release113/pictures/originals`. The screenshot probe is excluded from production.

Evidence directories in the workspace:

- `.release113/pictures/pictures-full-20261222-142748` (native screenshots and separate Chromium retry)
- `.release113/checkmarks113-run-20261222-143008` (initial version-assertion counterexample)
- `.release113/checkmarks113-run-20261222-143112` (current Checkmarks)
- `.release113/checkmarks113-run-20261222-143153` (archived Checkmarks 0.1.1)
- `.release113/stock113-run-20261222-143320` (stock 4.1.7)

## Publication scope

The [Forge Content Guidelines](https://sp-mod.com/content-guidelines), last updated October 14, 2026, and the [Community Standards](https://sp-mod.com/community-standards), last updated December 2, 2026, were checked on the release date. The exact source and build instructions accompany the public GitHub release. The archive uses the established SPT installation paths, compatible matching GUIDs and literal module versions. The user previously specified that the executable-file scan links will be supplied by them for The Forge. That listing and its scan links are outside this GitHub publication.

## Rebuild comparison

An independent build from the release source commit reproduced all eleven non-server payloads byte for byte. The server DLL was the same length and differed in 70 bytes, confined to its PE timestamp, MVID, CodeView timestamp and GUID, and PDB checksum. Parsing the PE debug directory and module GUID and normalizing only those identity fields confirmed identical remaining executable and resource bytes. The exact runtime-tested archive above is the publication artifact.
