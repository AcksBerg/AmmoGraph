# AmmoGraph 1.1.3

This update supports SPT 4.1.6 and 4.1.7, makes the read-only browser graph accessible without signing in, and improves the native simulator's compatibility with installed client mods.

The December 22 release correction fixes missed Reference Target clicks after rapid rotation and reduces workspace-saving delays with large simulation results. See the [focused validation report](phases/update-1.1.3/reference-responsiveness.md).

A second accepted correction restores Reference Target availability when active cameras cover every available rendering layer. See the [camera-layer validation report](phases/update-1.1.3/reference-camera-layer.md).

Download the unified archive and extract it directly into the SPT installation root while EFT and the server are stopped. The archive contains the compiled client and server components. Use the existing [installation and usage instructions](../README.md), [compatibility information](../COMPATIBILITY.md) and [build guide](../BUILD.md). The release validation is documented [here](phases/update-1.1.3/validation.md).

## Screenshots

The images below were captured from the actual 1.1.3 package in a disposable SPT instance. The game captures use the supported SPT 4.1.6 modded fixture with Fika and Plates Overhaul, which supplies the compound plate geometry shown. A separate SPT 4.1.7 release test confirms functionality with the current runtime.

[Browser ammunition graph](01_Browser_Graph.png) · [Browser comparison table](02_Browser_Table.png)

![In-game Ammo Graph](03_Ingame_Graph.png)

![Comparison and search](04_Ingame_GraphWithCompAndSearch.png)

![Native item shortcuts](05_Ingame_Context.png)

![Ballistics Simulator configuration](06_Ingame_BallisticSimulator.png)

![Aggregated native results](07_Ingame_BallisticSimulator_Result.png)

![Individual native trial](08_Ingame_BallisticSimulator_Result2.png)

[Front plate outline](09_Ingame_Plates_1.png) · [Oblique plate outline](09_Ingame_Plates_2.png)

The original [impact-angle comparison from version 1.1.2](10_angleCompare.png) remains available as historical evidence of the impact-angle feature.
