# AmmoGraph 1.1.3 reference-target responsiveness correction

## Reproduction and correction

The reported problem occurs after rapid rotation in the full mod environment. Two independent causes were reproduced using the released 1.1.3 client.

- A camera drag changes the owned model's transform immediately and marks the preview dirty. Its texture still contains the previous successfully rendered pose. Previously `ReferenceTargetPreview.Pick` required `Ready`, which is false while dirty, so a separate click delivered before the next render was silently rejected. The corrected preview records the published request, geometry catalog, world pose, projection and camera transform. It queries the exact published pose and pixel ray, restores the pending rotation in a `finally` block before failure cleanup, and retains the existing native surface, armor, depth and body correspondence checks. A stale equipment draft, geometry revision, unavailable image or changed viewport/projection remains ineligible for selection.
- `ClientApplication.QueueGraphSave` schedules a save 0.65 seconds after a camera movement or draft edit. `WorkspaceStore.Save` previously parsed, reconstructed and validated the entire preceding JSON document and serialized all simulation observations on the Unity thread each time. The primary installation's observed workspace was approximately 9.35 MB and contained a 100-run result. Host-side tests of copies measured 941–969 ms per save. The corrected store retains the bytes of a successfully validated primary document, compares the actual current file against those bytes before using cached validation, and serializes the immutable latest result once per identity. It still validates each outgoing workspace, checks external changes, maintains the 32 MiB limit, preserves damaged files during recovery and atomically replaces the whole original JSON document with its backup. No schema migration, asynchronous persistence worker or separate result file was added.

The immutable JSON representation is prepared during the existing initial workspace load. In a host-side measurement on a copy of the user's workspace, that load took 1,053 ms (previously approximately 753 ms), followed by saves taking 51, 44 and 35 ms. The store is retained as managed data alongside the retained workspace on Character reconstruction. It performs no work outside the admitted Character context. The first serialization of a newly completed result and the synchronous disk flush can still incur latency. The cached document and result JSON consume additional bounded managed memory. No real player or native resources are retained by the store.

The change affects client presentation and persistence only. The native geometry planner, armor and health processing, flight compatibility, mod-owned patches, and server interface are unchanged. The user accepted the correction on December 22, 2026 for replacement of the existing 1.1.3 release.

## Automated checks

- 490 development assembly checks and 491 production assembly checks passed against the installed 4.1.7 named assembly.
- 26 simulation contract checks, 143 infrastructure checks and 26 configuration checks in each of the two build configurations passed. New coverage checks unchanged serialized native observations on a camera-only save and detection of a changed external workspace even when its length and timestamp match the cached file.
- The full fixture's installed named `Assembly-CSharp.dll` has the same SHA-256 as the 4.1.7 and primary installations (`ee25cee1259777b38ed8b3e7841fdc2db3c98540b1469fa539b1ff183476e436`).

## Runtime evidence

A disposable test profile and separate Wine prefix were used. The runtime workspace deliberately repeats an existing valid fixture result to 100 trials for storage timing (approximately 4.69 MB). These are synthetic persistence timing observations, not 100 newly executed native simulations. The probe delivers native Unity pointer-down, drag, end-drag, up and click callbacks. Each timed test includes 12 rapid drag callbacks and a separate click before the next render, with an independently picked known visible point in the preceding published frame. It also exercises multi-frame rotation. No production hotkeys or fixture code are included in the replacement DLL.

| Test | Released 1.1.3 | Initial corrected build |
| --- | --- | --- |
| Clicks accepted after final drag before draw | 0/5 | 5/5 |
| Successful click latency | No selection | 0.88–1.99 ms |
| Workspace save latency | 492–662 ms | 32.65–35.23 ms |
| Pose and ray | Pending model pose retained, click refused | All five retained pending pose and exactly matched the previously published native ray and marker within 0.00001 |
| Native synchronous depth checks | 0 | 0 |
| Inventory / game presets / normal Exit | Unchanged / unchanged / passed | Unchanged / unchanged / passed |

Both runs used the established full SPT 4.1.6 fixture at 3434×1408 with Fika 2.4.6, EngineFixes 0.33.3, Plates Overhaul 0.1.0, UIFixes 6.0.4, Rupture 1.7.0, ORBIT 3.4.0 and the other installed fixture mods. The primary environment has SPT 4.1.7 and Fika 2.4.7 and a slightly different plugin set. The test does not claim that every possible mod combination or the user's exact installation has been reproduced. The tested surface used the fast existing opaque-material path. No timing guarantee for the separate GPU depth-readback path is inferred from this result.

Evidence is in workspace directories `.reference-responsive/baseline-20261222-152846` and `.reference-responsive/candidate-20261222-153025`. Their persisted PMC and scav inventories, skills, health fields other than the ordinary PMC `UpdateTime`, and in-raid state were unchanged. Both supervisors recorded normal native Exit and no remaining fixture port listeners. The final candidate also restores a temporary pose before any failure can retire a native model and handles an optional serialization-cache warm-up failure during load.

The exact final packaged client repeated all five successful immediate selections with 0.97–1.87 ms native selection latency and 26.43–41.03 ms workspace saves. With both plate and insert outlines enabled, selection immediately before a zoom render also retained the published optical ray. A changed equipment draft rejected the old image, and Character reconstruction preserved the managed cache (36.98 ms save). The probe passed live inventory and magazine-preset comparisons, normal Character retirement and native Exit. The persisted PMC and scav inventory, skills and in-raid state passed separate comparisons; only the ordinary PMC health-update timestamp advanced. The successful run is `.reference-responsive/final-20261222-153347`. A preceding attempt at the same final binary (`final-20261222-153222`) was interrupted by an edit to the running shell supervisor while it was waiting for the menu. Its fixture was restored, and the unchanged binary was rerun to normal Exit. The aborted attempt is not counted as a passing runtime test.

## Replacement release artifact

The locally accepted archive is `artifacts/local-1.1.3-reference-responsiveness/AmmoGraph-1.1.3-reference-responsiveness.zip`. Its SHA-256 is `8f992781bb7295e0abd3a227a1495856c3cda3d848ac7748d67e1e9caff4523e`. Production client SHA-256 is `71eeca7f53dd85fba61d1446bb0a516335608b3c73e6ac474c670c463277f715`. All other ZIP members were independently compared byte for byte with the original 1.1.3 archive, including the server DLL, web assets and license files. The preserved original archive has SHA-256 `c45965f34aebed58576a16da6cba87d1a11b6f66f37500dcab2a8f1c7d670039`. The release asset retains the filename `AmmoGraph-1.1.3.zip` and the existing download URL. The primary installation was not modified.

## SPT 4.1.7 compatibility control

The same final packaged client also passed the complete focused probe on the separate SPT 4.1.7 / Fika 2.4.7 fixture without EngineFixes or Plates Overhaul. All five immediate clicks succeeded in 0.48–0.94 ms, saves took 23.39–36.35 ms, and the post-reconstruction save took 30.65 ms. Both outline controls, zoom, stale-frame rejection, managed cache retention, inventory and preset isolation, and normal native Exit passed. Persisted inventory, skills and in-raid state remained equal for both audited profiles, with only the usual PMC health-update timestamp changing. Evidence is `.reference-responsive/fika-final-20261222-153525`. This is a menu-side compatibility control, not an additional multiplayer raid or full ballistic matrix. Both final test supervisors restored their disposable client DLL, probe, config, workspace and server payload, and reported no remaining fixture port listeners.
