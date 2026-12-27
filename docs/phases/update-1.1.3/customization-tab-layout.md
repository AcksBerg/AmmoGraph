# Character tab layout with Improved Customization UI 1.1.2

27 December 2026. Local test build based on the 1.1.3 hotfix RC 1 source. The reported installation loaded Hj’s Improved Customization UI 1.1.2, with its Character tab enabled. Improved Tab UI is a separate plugin. Only its older configuration file was present in the reported installation.

## Reproduction

The installed AmmoGraph DLL and the original RC 1 DLL have identical registration and return instructions for the Character row. The original RC 1 reproduced the reported compression under SPT 4.1.7 with the installed Customization UI 1.1.2 client, its configuration and its matching server component in a disposable copy. The test client and the reported installation have identical named game DLLs. The menu and tab controllers initialized correctly and accepted programmatic selections despite the collapsed display.

The installed Customization UI implementation of `CustomizationTab.FitTabRow` manually lays out the row, disables each active `TabElement`, and fits the text to its assigned rectangle. A manually positioned tab’s visible rectangle and its native cached measurement are different properties. AmmoGraph previously added its clone to the native sizing list and invoked `TabSizeController.UpdateLayout`. This applied the maximum cached measurement to every registered tab. The measured value in that run was zero. All ten tabs acquired a zero-width rectangle. Native order numbers were also shared between Customization and Skills, so simply skipping the forced sizing call and using the next order number would have placed AmmoGraph too far left.

## Correction

The disabled sizing component on the cloned tab identifies a manually positioned template. AmmoGraph leaves that clone out of the native measurement list and derives its advance from the two rightmost visible mapped siblings. The clone inherits its template’s label fitting, and its right edge is limited by the actual Back button rectangle in the clone's coordinate system. Selection still uses EFT's mapping and native controller. Removing the clone leaves the manual layout intact. The ordinary enabled native sizing path retains automatic measurement and layout updates. This is a one-time registration adjustment without a plugin identifier check, third-party patch, extra tab controller or frame-by-frame position overrides.

## Evidence

- Original RC with the installed Hj mod in `.customization-row/baseline-20261227-180708` reproduced zero-width tabs on first entry and after reconstruction. The baseline screenshot at 1274 × 688 and the later 3434 × 1408 observation both show the same collapse.
- The corrected client with the same Hj mod in `.customization-row/candidate-20261227-181120` retained nine 200-unit native and Customization tabs at 174-unit intervals. AmmoGraph starts at 1566 and occupies the last 130.5 units up to the native Back hit area. The label was a single line and readable in the actual capture. Gear, Customization, AmmoGraph and Gear again passed on two successive Character openings.
- The repository's native compatibility probe in `.customization-row/regression-candidate-20261227-181323` passed 54 assertions including positive manual tab widths, distinct click centers, Back button separation, temporary foreign collection replacement, two ten-trial native simulations, recovery checks, real inventory and preset isolation and normal game exit.
- The final click probe in `.customization-row/candidate-20261227-181434` sent Unity pointer events to the hit-tested tab centers and verified the selected content on two successive Character openings. All eight header observations passed at 3434 × 1408. The matching stock control in `.customization-row/vanilla-20261227-181526` passed both openings and six header observations with native sizing enabled. The pointer runs recorded 38 passing checks with Customization and 30 without. The persisted PMC and scav inventories and in-raid state were unchanged in the disposable profiles.
- With Customization active the native client logged `CameraLightSwitcher.TurnLights` and `PlayerIcons.PlayerIconImage.OnIconChange` exceptions in both the original and corrected layout runs. The tab geometry and selection assertions passed on the candidate. The preview-related messages are outside this row correction.
- 505 development assembly, 506 production assembly, 26 simulation contract, 143 infrastructure and two groups of 26 configuration checks passed. The local archive differs from the RC 1 package only in `BepInEx/plugins/AmmoGraph.Client/AmmoGraph.Client.dll`. The user’s complete modset, all language and display combinations and multiplayer were outside this focused check.

Initial layout ZIP SHA-256 `5b76795008806debe9f5092762d4f8ff6d779265793d23bd5596f79db3b291bc`. Tested client SHA-256 `f895745fe5ccccadd9157be576c4e35d160f21b52581ea009cde777055ba7713`.

## Caption size follow-up

The initial layout fixed the overlap but inherited 75 units of horizontal padding from the 200-unit template. The 130.5-unit clone had only 55.5 units left for a 90.9-unit caption. TextMesh Pro reduced both states to size 11 while adjacent tabs used 16. The compact clone now centers its cartridge closer to the leading edge and reserves 80.5 units for the name. TextMesh Pro can condense glyphs by up to 18% before shrinking their height. The clickable rectangle ends at the same Back boundary.

At 3434 × 1408 with Improved Customization UI 1.1.2, the visible normal and bold captions measured 16 with a single untruncated line. The pointer probe passed 38 checks across two openings in `.customization-row/candidate-20261227-193814`. The updated native compatibility probe passed 56 checks in `.customization-row/regression-candidate-20261227-193936`, including both caption states. The development and production assembly checks passed again (505 and 506 respectively).

The same DLL without Customization UI passed 30 pointer and layout checks in `.customization-row/vanilla-20261227-194023`. All six stock observations retained the automatically sized 198.86-unit rectangle and size 16. The captures used the English menu.

Local font test ZIP SHA-256 `6dae36e0adc5777ac83f6edba3f919f34b0ca0d32b43a93043fa86f879e8c6db`. Tested client SHA-256 `58507d4d741d818cfa84e1f46a6c2cdece83ec2902524dccb364abe0e2b10521`.

## GitHub prerelease 1.1.3-hotfix-rc.2

The production archive uses the shared hotfix RC 2 version in both informational versions and the server metadata. The BepInEx discovery version is 1.1.3. All 12 member paths match RC 1. Only the two DLLs differ. ZIP verification and all eight metadata checks passed.

| Component | SHA-256 |
| --- | --- |
| `AmmoGraph-1.1.3-hotfix-rc.2.zip` | `797095424718553716d0dc611cbd0e9aeb71cd35f7179e9132857301aecd51be` |
| `AmmoGraph.Client.dll` | `0d92ec88f3d436c5a409cf463df7fe5492dc89da239d73f1921cab2ef9b3356b` |
| `AmmoGraph.dll` | `b2e41c0331c509f06c9651c21239a6b390650703ed2032387efdfbbb5f6081a9` |

The packaged DLLs passed 38 tab checks and 56 native compatibility checks with Improved Customization UI 1.1.2 on SPT 4.1.7. The ten-tab run included two Character openings and verified Gear, Customization, AmmoGraph and the return to Gear. The caption stayed at size 16 on one line across eight observations. The same preview exceptions documented above also appeared in this modded tab run.

The build passed 363 server checks, 505 development assembly and 506 production assembly checks, 26 simulation contract checks, 143 infrastructure checks and two sets of 26 configuration checks. The build used locked dependencies from the local cache. NuGet reported NU1900 because its online vulnerability feed was unavailable.

The stock control using the packaged client passed all 30 pointer and geometry checks. All six observations reported size 16, one line and no truncation. All three disposable clients exited normally. A second production build reproduced all 12 extracted files byte for byte.
