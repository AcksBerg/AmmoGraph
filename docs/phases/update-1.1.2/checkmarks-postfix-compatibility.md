# Native durability postfix compatibility

Date 2026-12-22. Local AmmoGraph 1.1.2 candidate following the [execution-based compatibility candidate](native-flight-execution-validation.md).

## Findings and correction

The user's installed Checkmarks 0.1.1 registers `Checkmarks.Plugin.ArmorChanged` as a Harmony postfix on `ArmorComponent.ApplyDurabilityDamage(float,List<ArmorComponent>)`. The workspace Checkmarks 0.2.0 has the same registration. Inspection of the actual installed DLL confirms that the callback only calls `Touch` when the `Ledger.Tracks` predicate recognizes the exact item instance. The native armor method changes durability and calls `Item.RaiseRefreshEvent(false,false)` before its static durability notification. Checkmarks also observes this native refresh path through `ItemController.RaiseEvent(RefreshItemEventArgs)`.

The previous AmmoGraph guard refused every foreign registration on its required resource hook. The durability method's own transpiler redirects its static notification to the existing owned-event guard and observes the actual armor contact. The external Checkmarks postfix can run after that native body. `FlightHooks.Setup` now explicitly admits foreign postfixes at this call site. The guard checks foreign prefixes, transpilers, finalizers and HarmonyX IL manipulators on that method. Other resource hooks retain their existing strict admission. The rule uses the patch kind and the actual hook contract independently of the owning mod's identity or version.

No foreign patch registrations are changed. The native durability-event redirect, its exact call-site check, armor contact observation, private inventory ownership checks and the ephemeral Harmony lease remain in place. A foreign postfix can independently perform arbitrary work, so these checks establish the native resource boundary rather than a universal guarantee of third-party behavior.

The separate proposal for Checkmarks is recorded in workspace `Checkmarks/docs/native-inventory-events-prompt.md`. No Checkmarks production source was changed. That prompt describes the real `IItemOwner.RefreshItemEvent` / `ItemController.RefreshItemEvent` subscription contract, the required real-controller lifecycle, and tests for event parity and mod interoperability. The native signatures were verified against the installed EFT 40743 assembly with MVID `cc2d80b0-6d5b-4cb1-a581-6d2cc901d4c7`.

## Verified package

Local package `artifacts/local-1.1.2-checkmarks-compatibility/AmmoGraph-1.1.2-checkmarks-compatibility.zip`.

- ZIP SHA-256 `33c51371594ec5b3857e17a51ee3c99fb11c5addf31053dd8f330c978c80648a`
- Client SHA-256 `8d2c2eb5419f89588cf17025103a2ebdb5ac944515154f63f0e04a6392a828d9`
- Server SHA-256 `db473594e26efb1f16c072d23448a03e7a487a154016b67ff8d91dd7509e0b29`, identical to the already validated preceding candidate.

The development build passed 490 assembly checks, 26 simulation contracts, 140 client infrastructure checks and two sets of 26 configuration checks (708 total). The packaged production client passed 491 assembly checks and all eight product metadata checks. The new IL assertions verify that postfix composition is confined to the durability redirect and that body- or execution-changing patch kinds are guarded. The server build succeeded with the locked dependencies; its vulnerability-data query emitted the existing NU1900 warning because the feed was inaccessible. The archive retains product version 1.1.2 and excludes development probes.

## Actual game execution

The exact package was executed in the existing disposable SPT 4.1.7 fixture with Fika Client 2.4.7.0 / Server 2.4.3, the user's actual installed Checkmarks client SHA-256 `74d725ede076f789d9129ac2fc68b8d447c4d8e98caf3d358eacce800a34907a`, and matching installed Checkmarks Server SHA-256 `2620842fe2508aa7357086070a53b6a25ba20257acb94b158e1f513a495480d2`.

| Check | Result |
| --- | --- |
| Actual Checkmarks postfix registered | PASS, the installed 0.1.1 callback was present on the native durability method. |
| Normal Checkmarks refresh | PASS, a native refresh of a tracked real item queued its exact item instance through Checkmarks' existing path. |
| Eleven native trials, matched 6B13 / alternating M855 and M855A1 request | PASS, 11 kills, 99 fired rounds, 165 wear observations and 11 depletion events. Complete serialized run observations match the previous Fika candidate byte for byte, SHA-256 `f3ca7c93e085249a1593d5f140e7c84b6526d607f744dc621dc96181894a3d98`. |
| Additional test-only unknown postfix | PASS, called 165 times on owned armor. Zero simulated items matched Checkmarks' exact-instance predicate. Checkmarks' real inventory ledger snapshot was identical before and after the execution. |
| Test-only global native event subscriber | PASS, zero private-flight durability notifications. |
| Prefix conflict on durability method | PASS, precise Unsupported status, foreign prefix retained, private resources released. |
| Postfix conflict on trajectory history withdrawal resource hook | PASS, precise Unsupported status, foreign postfix retained, private resources released. |
| Retry with original Checkmarks postfix still installed | PASS, eleven completed trials; both the Fika and Checkmarks foreign patch registrations and the real Checkmarks ledger remained unchanged. |
| Isolation and retirement | PASS, private flight hooks, scenes and detached targets gone following successes and refusals. Native Exit finished normally. |

Live inventory identities, condition, ammunition, magazine presets, skills and health were equal before and after the checks. The authenticated fixture profile's persisted PMC and scav inventory, skill and health data and in-raid state matched the baseline, excluding the ordinary PMC health-update timestamp. The supervisor returned status 0 and the loopback port 17027 was released. The temporary fixture DLLs were retired and the pre-existing fixture client was restored. Evidence is under workspace `.checkmarks-compat/checkmarks-run-20261222-130612`. The fixture code and bounded test supervisor are under `.checkmarks-compat` and excluded from the package.

The existing native lifecycle and other modset evidence remains in the preceding report. This focused follow-up tests the actual reported combination on 4.1.7. Checkmarks 0.2.0's matching callback was inspected in its assembly; a runtime with 0.2.0 and the future event-subscription redesign is a separate validation. The primary game installation and previously generated local/public release packages retain their original binaries. Product version and release are pending user acceptance.
