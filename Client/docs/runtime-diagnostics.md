# Native AmmoGraph runtime diagnostics

The unified archive supports opt-in diagnostics in BepInEx. Exit EFT before replacing the DLL and keep earlier DLLs outside the plugins directory. The workspace path stays `BepInEx/config/AmmoGraph.Client`. The unified GUID is `com.acksberg.ammograph`. The first Character visit copies legacy diagnostic values when the new config file is absent. Diagnostic modes use the config file and apply after a full restart.

The main plugin initializes only in the authorized native Character context. The first generation can log `workspace load completed` and each coalesced synchronous menu save can log `workspace save completed`, with elapsed milliseconds. Character departure retires that generation. The next Character visit can produce a new diagnostics session. A pending edit remains detached during loading and play, so the workspace log records its save only after a new authorized menu generation. Production diagnostics are disabled by default.

Open AcksBerg-AmmoGraph in BepInEx Configuration Manager, or edit `BepInEx/config/com.acksberg.ammograph.cfg` with EFT closed. All diagnostic settings apply on the next full game restart. The production build defaults to Full with all four logging switches off. The opt-in diagnostic build defaults those switches to true. Existing saved values take precedence. The legacy `-ammograph-lifecycle` flag still enables lifecycle logging.

```ini
[Diagnostics]
EnableLifecycleLogging = true
EnablePerformanceLogging = false
PerformanceSampleIntervalSeconds = 5
EnableResourceTracking = false
EnableIconDiagnostics = false
DiagnosticStartupMode = BootstrapOnly
```

## Character transitions

Lifecycle logging includes bounded Character samples at AmmoGraph selection and hide. The counts cover native `ItemView` wrappers found under the sampled Character hierarchy, their active state and invalid Unity wrappers. They can be aligned with timestamps from another plugin’s stack trace. Identifying a specific foreign stale reference still requires its method, object ownership and reproduction sequence.

For Hideout reports, record whether Character was opened from the overhead view or the first-person HUD and whether a previous Hideout visit preceded the lobby session. EFT can retain the Hideout world behind the lobby. The authorized Character controller can run flight in the lobby and local Hideout. Flight preflights the effective patch layout and verifies the native linecast against a temporary collider in its own physics scene. Include the displayed method and patch owner in reports about compatibility refusals.

## Coverage and flight compatibility

With `DiagnosticStartupMode = Full` and `EnableLifecycleLogging = true`, search for `native compatibility`. Each entry identifies the affected capability, exact original method, patch kind, owner, patch method, assembly and module identity, Harmony priority, before/after constraints and order within its kind. A `refused` entry identifies the incompatible layout or effective context. An `effective-equipment` entry describes a native construction or slot patch whose detached result is checked. Identical records appear once per diagnostic session, subject to the 16-record limit. Report the exact entry and the action that produced it.

The verified Rupture 1.5.4 and ORBIT 3.4.0 health layouts work in admitted Character. ORBIT must have its **Performance logging** setting off because the installed wrappers count native calls in shared diagnostics even outside a Ghost Mode victim scope. The simulator displays that setting requirement separately in the refusal detail. Other ORBIT settings and the native raid lifecycle keep their normal behavior.

## Thumbnail acquisition

`EnableIconDiagnostics` records acquisition latency, pending requests, owned textures and sprites, native model checkouts and EasyAssets leases. `Hit` counts ready EFT memory sprites. `DiskMemoryHit` counts reuse of thumbnails decoded by AmmoGraph from native disk files. `NativeMemoryHit` counts reuse of an authored or scoped-capture result in the current view. With performance logging enabled, `IconCapture` measures synchronous rendering and readback separately from bundle and model acquisition.

## Historical D1 shutdown comparison

Leave the server, profile, graphics, menu flow and other installed plugins fixed. In each row, reach the main menu without opening Character or AmmoGraph, choose normal Exit, then record whether the EFT process disappears and whether Unity prints final Memory Statistics. Start a fresh EFT process for every row. Use lifecycle logging alone for the initial diagnostic rows. Repeat any divergent result.

| Run | Configuration | Expected startup activity |
| --- | --- | --- |
| DLL-absent control | Move the client DLL outside `BepInEx/plugins` | No AmmoGraph.Client session markers |
| BootstrapOnly | Diagnostic DLL installed | Plugin, config and journal |
| ApplicationOnly | Same diagnostic DLL | Bootstrap plus application and workspace load. Game observation, reference transport and Character patches are off. |
| ReferenceOnly | Same diagnostic DLL | Application, game state and the reference request. Character patches are off. |
| CharacterOnly | Same diagnostic DLL | Application, game state and Character patches. Reference transport is off. |
| Full | Same diagnostic DLL | Application, reference transport and Character integration |
| Full, logging off | Same diagnostic DLL, all four logging switches false | Measures the diagnostic observer baseline with the same assembly |

Wait for the reference request to finish in the ReferenceOnly and Full rows. Save the matching per-session journal under `BepInEx/config/AmmoGraph.Diagnostics/`, `BepInEx/LogOutput.log`, and the Unity `Player.log` referenced by EFT's runtime environment. When a crash report is produced, retain its module list or dump, any exception and crash-handler lines, and the final diagnostic marker. The journal includes UTC, elapsed monotonic time, the process ID where available and the actual UnityPlayer load base if the runtime exposes it. Collect the original crash report locally and share only relevant excerpts with private identifiers removed.

If the window disappears while the process remains, record the EFT PID or process state and whether a Unity crash-handler process remains. A log with a native crash entry and a lingering crash handler is a distinct outcome from EFT waiting during managed cleanup. Normal termination requires process exit.

## Performance pass

Select Full. Turn on performance, resource and icon logging. Keep the sample interval at five seconds unless you need another consistent interval. Reuse the same graphics settings, resolution and frame cap in every comparison. Hold these states for several intervals each.

1. Fresh Main Menu, then real Gear.
2. Ammo Graph, then Protection overview.
3. Equipment picker, then parent and nested Inspect.
4. Back to Gear, then Main Menu with the addon closed. Leave it idle for several minutes.
5. Repeat with warm caches, then repeat in Full with logging off using the external sampler for comparable process metrics.

Use steady samples with `mixed_states=False`. Each work category reports count/total ms/max ms, and nested entries are inclusive. For simulator runs, compare `NativeFlightSlice` with `NativeFlightOperation`. The maximum slice can exceed the nominal scheduling budget when a native operation is indivisible. CPU percent is relative to one logical CPU. Check `frames_seen` against `frames_sampled` for ring-buffer wrap. Unity main-thread and GPU values are single frame timing snapshots when supported. A missing counter reports `unavailable`. Resource counts cover addon-owned hierarchy and coverage-preview leases. Icon outcomes are interval counts. Configured hash comparisons use the same detached tree as the configured cache lookup and are sampled only when icon logging is enabled.

`icon_Hit` is a completed EFT memory sprite. `icon_DiskHit` records a successful first decode of a verified native cache PNG, and `icon_DiskMemoryHit` records reuse of an already decoded addon copy. `icon_DiskMiss`, `icon_DiskFailure`, `icon_Cancelled`, `icon_Eviction` and `icon_CapacityLimited` report acquisition outcomes. `addon_icon_pending` counts waiting disk entries and `addon_icon_reads` counts background I/O still in flight. The owned sprite and texture counters exclude borrowed native resources and count Unity destruction requests at release. A cancelled disk read can finish after the view closes. No new Unity art is published from that read. `ProtectionArtwork` and `ProtectionCards` identify costs within the inclusive `ProtectionRebuild` sample.

For a Linux-side cross-check, run `python3 tools/sample-eft-linux.py <linux-pid>` from the client source checkout. Add `--gpu-counter /sys/class/drm/cardN/device/gpu_busy_percent` only if that device exposes a readable counter for the GPU in use. The counter measures the entire GPU. Compare identical test conditions and align the UTC columns with the journal header. Use the same sampler for the DLL-absent control and Full with logging off.

## Reference Target resources

Resource samples report owned preview instances, scenes, pending scene unloads, cameras, lights, render textures, geometry proxies and baked meshes. Pending model work and the tracked root model dependency lease are counted separately. Slot pool checkout and return totals come from handoff and return boundaries already scoped to addon-owned bodies. Render attempts, completed renders and their cumulative and peak synchronous durations are measured independently of model loading.

The logical close and completed drain are separate lifecycle records. A successful drain has no scene or tracked dependency lease. Transitive native leases and foreign plugin resources report `unavailable`. Pending graphics destruction is counted as a release request. An isolated coverage-only scene contributes to the scene and unload counters without creating a camera or a texture.

With lifecycle logging enabled, deliberate Reference Target selection failures record the rejection boundary and available surface, material and native contact details. Equivalent failures are rate-limited. No hover or idle-frame records are emitted for this purpose. Resource samples report synchronous optical depth checks separately from published renders. A depth check uses scoped working resources which are relinquished before it returns. Owned rigid query meshes contribute to the existing owned mesh count.
