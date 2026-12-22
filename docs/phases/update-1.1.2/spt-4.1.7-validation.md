# AmmoGraph 1.1.2 compatibility candidate for SPT 4.1.7

Date 2026-12-22. Local acceptance build from the published 1.1.2 source. The candidate retains product version 1.1.2 pending user approval.

## Compatibility decisions

The installed server DLL in the user's primary installation declares 1.1.0, while the client DLL declares 1.1.1. The released 1.1.2 server also declared the exact SPT 4.1.6 constraint. The new server metadata accepts `>=4.1.6 <=4.1.7`, preserving the two verified versions. The reference contract retains minimum SPT 4.1.6.

The EFT 40743 game assembly is byte-identical across the installed 4.1.7 client and the validated 4.1.6 fixture. Its SHA-256 is `ee25cee1259777b38ed8b3e7841fdc2db3c98540b1469fa539b1ff183476e436`. Existing native assembly and patch guards remain applicable. The SPT client modules and server libraries changed, so the candidate was rebuilt and run with the actual updated components.

The server builds with the official 4.1.7 NuGet packages. The lockfile records their resolved versions and dependency hashes. The client feed returned HTTP 403, so the established local Mono client build uses the 4.1.7 installation's real references. The production ZIP contains only the two AmmoGraph DLLs and its existing distribution assets.

SPT 4.1.7 introduces sign-in defaults for mod web pages. The initial candidate followed those defaults after the automatic approval review rejected the public-page exception. The user subsequently explicitly requested public website access. The updated candidate declares `AllowAnonymous` on the read-only `/AmmoGraph` Razor page. The authenticated reference API retains its session checks, and SPT administrative pages retain their sign-in requirements.

References
- [SPT 4.1.7 release notes](https://github.com/SP-Tushonka/build/releases/tag/4.1.7)
- [SPT 4.1.7 mod changes](https://github.com/SP-Tushonka/wiki/blob/main/modding/SPT_41_Modding/417_Changes.md)
- [Official build-reference packages](https://github.com/SP-Tushonka/wiki/blob/main/modding/NuGet_Packages.md)

## Validation

| Check | Result |
| --- | --- |
| Server .NET 10 build from locked 4.1.7 packages | PASS, no warnings or errors |
| Server core tests with 4.1.7 runtime/data | PASS, 363 checks including the page-scoped anonymous-access regression |
| Client checks with real 4.1.7 references | PASS, 695 combined checks using production assembly checks |
| Production package metadata and contents | PASS, matching 1.1.2 versions and original GUID, 12 files, no diagnostic plugin |
| Stock SPT 4.1.7 and 4.1.6 | PASS, initial compatibility pair completed native checks on both. The public-page amendment retains the exact client DLL. |
| Read-only reference HTTP contract on both | PASS, 215 ammunition variants and 31 languages, localization, ETag, wrong method and version, missing and invalid session |
| Interactive browser on both | PASS, selected calibers, graph tooltip, FMJ search and reference Shots to Kill table |
| Character entry and native Reference Target on both | PASS, precise point, independently measured impact angle, vertical rotation |
| Native simulation on both | PASS, 11 configured trials, manual start, result view and workspace publication |
| Inventory and profile audit | PASS, live item quantity, conditions, ammunition, native presets, skills, health and persisted inventory/skills/health values matched. Persisted Health.UpdateTime advanced ordinarily. |
| Retirement and shutdown | PASS, ordinary Main Menu return and native Exit, supervised processes ended and fixture ports released |
| Third-party combinations on 4.1.7 | OPEN, previous combined modset validation applies to 4.1.6 |
| User acceptance and publication | OPEN |

The initial paired build was tested in the disposable installations with evidence under workspace `.spt417/smoke-417-20261222-114603`, `.spt417/smoke-416-20261222-114656`, `.spt417/browser-417` and `.spt417/browser-416`. Runtime captures and detailed logs are retained there. The primary installation was inspected read-only.

## Public browser access amendment

The original 4.1.7 candidate redirected a signed-out browser to login when the disposable server explicitly required credentials on localhost. Under the identical strict configuration, the updated page returned HTTP 200 without cookies or a login. The fresh Chromium session selected calibers, displayed a tooltip and filtered the comparison table. Requests to `/profiles`, `/configs` and `/database` still redirected to login. The unauthenticated reference API still returned HTTP 401. The authenticated reference API passed all existing contract checks.

The negative-control evidence is in workspace `.spt417/public-web/check-20261222-120116/before`. The updated candidate passed the complete HTTP, interactive browser and process-cleanup run under `.spt417/public-web/check-20261222-120227/after`. The earlier browser capture also succeeded, although temporary Chromium profile deletion raced with shutdown. The updated supervision completed normally. The actual SPT configuration of the fixture was restored after the test. The updated candidate also passed the real SPT 4.1.6 HTTP and interactive browser checks under `.spt417/public-web/check416-20261222-120258`.

The client DLL is byte-identical to the initial 4.1.7 compatibility candidate. The earlier native simulation observations continue to apply. The server source change is limited to the public page attribute, while the reference listener and calculations retain their existing implementation. The initial tested ZIP is preserved in `.spt417/package/AmmoGraph-1.1.2.zip` with SHA-256 `8b64eac16774fb3af2e6374b4f6333e2930c630a840a5e13d878f309ea4d2826`.

## Local package

`artifacts/local-1.1.2-spt4.1.7/AmmoGraph-1.1.2-SPT4.1.7.zip`

- ZIP SHA-256 `413a893166c711c4d3f216e013ba3d6f1d7b36ed638e4587ab1421ad811117bf`
- Server DLL SHA-256 `db473594e26efb1f16c072d23448a03e7a487a154016b67ff8d91dd7509e0b29`
- Client DLL SHA-256 `f8e5c9d4116ae5064327c4f7050d3d99dc5a87861f0cf496956f978dec1c467a`
- Published 1.1.2 archive SHA-256 verified as `e3983dec581e104cf8594c5bde9f82bbf160375c980a7a09e3cf1fa58d98babb`

The new local package replaces both installed AmmoGraph DLLs. The user can retain their existing app configuration and workspace. The public release remains the previously approved build, and the next release version is subject to user acceptance.
