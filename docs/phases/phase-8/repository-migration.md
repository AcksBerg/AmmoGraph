# Repository migration

| Source | Accepted local source identity |
|---|---|
| `AcksBerg/AmmoGraph` | `ebea8b116091f50dc12f5f8b5f62c822270368b1` · 0.25.7 |
| `AcksBerg/AmmoGraph.Client` | `f36b34b6bceb38b058528402fac3972a9a2ac7db` · metadata 0.4.24, commit subject 0.4.22 |
| Client Phase 6 introduction | `2f4cea495ef3bd61ad9d575948197de5a8fd1e42` · 0.4.23 |
| Local history-preserving integration | `380de4ef2d751ccd5f9ced67c5e161ef88dfe68c` |

Both source working trees were clean before the integration. The original server `master` and separate client repository remain at their previous commits. The new server branch `phase-8/unified` uses a local fetch of the client `master` into `phase-8/client-baseline`. Its two-parent integration commit contains the exact client tree under `Client/`, confirmed by comparing Git tree IDs. Git history retains both original timelines. Generated artifacts, ignored test data, runtime files, proprietary decompilation and nested Git metadata were never imported into the union.

Build the unified branch from the `AmmoGraph` checkout. Recover the old source with the original local branches or a new Git worktree at the recorded commit. Recover the old runtime from the separately retained packages. Remote state stays unchanged. [Baseline binary evidence](validation.md#baseline)

The local production source commit after the integration merge is `d7381f8616e2b5d7f8f96ed933058d99ec26aa99`. It introduces the unified packaging command and the browser graph-only product. The package excludes the independent old packaging route, development-only native types and fixture material. The original source heads and rollback archives remain available. The retained BepInEx assembly filename, install path, workspace and Harmony ownership names preserve compatibility. The BepInEx discovery GUID follows the existing Forge listing and server identity, with a compatibility copy for the previous diagnostic configuration.
