# AmmoGraph

Compare ammunition loaded by your SPT installation in the browser or from the native **AmmoGraph** Character tab. Configure a virtual target in the in-game **Ballistics Simulator**, then compare damage, penetration and protection wear across 10–100 independent native trials (ten by default).

## Install on SPT 4.1.6 or 4.1.7

1. Close EFT and stop the SPT server.
2. Extract the AmmoGraph ZIP into the SPT root containing `SPT_Runtime` and `BepInEx`. Check for `SPT_Runtime/user/mods/AmmoGraph/AmmoGraph.dll` and `BepInEx/plugins/AmmoGraph.Client/AmmoGraph.Client.dll`.
3. Start the server and EFT. Open the **AmmoGraph** link from SPT's web panel, or choose **AmmoGraph** in the out-of-raid Character screen.

The ZIP contains both production components. SPT supplies their runtime dependencies. The read-only AmmoGraph browser page is accessible without signing in on SPT 4.1.6 and 4.1.7. [Compatibility and optional mods](COMPATIBILITY.md)

### Upgrade from separate installations

Back up the two mod directories and `BepInEx/config/AmmoGraph.Client` before replacing DLLs. Extract the unified ZIP into the same SPT root and allow it to overwrite the previous AmmoGraph DLLs and matching assets. Remove the obsolete `SPT_Runtime/user/mods/AmmoGraph/wwwroot/simulation-navigation.js` if it remains, and remove any extra copies of the previous DLLs in different plugin directories. Keep the existing server `config` folder, local client workspace and browser cookies. When the unified client first opens Character, it copies the older diagnostic settings file to `BepInEx/config/com.acksberg.ammograph.cfg` if the new file does not exist.

## Use AmmoGraph

- **Browser graph.** Open `/AmmoGraph` on your SPT server. Filter calibers, inspect tooltips, compare ammunition, configure chart axes and table columns, and select whole buckshot cartridges or individual pellets. Browser preferences, personal caliber names and exclusions are saved per visitor. Old browser simulator preferences open the graph and retain its settings.
- **In-game graph.** Open the AmmoGraph Character tab or right-click supported ammunition or a filled ammunition box. Compare the server's reference data alongside ordinary game item information.
- **In-game simulator.** Configure virtual protection, select a precise hit on the static Reference Target and choose the magazine or native loading pattern. Import a supported physical magazine or protection item through its context menu, then run manually. The source equipment stays in the inventory. The editor supports the authorized local Hideout Character screen. Configurations, chart preferences and the latest completed native result are stored on the client.
- **Reference Shots to Kill.** Both graphs show standardized server comparisons against representative armor classes. These use fixed reference inputs. Native results use the selected hit, magazine, effective client configuration and observed outcomes from the configured number of runs. Native flight measures immediate damage and uses a static pose. See [reference assumptions](docs/shots-to-kill.md).

The native addon retires its work before playable raid gameplay. The read-only browser graph remains available from the SPT server. The client requests reference data only from the active SPT backend using the existing authenticated session. AmmoGraph provides no analytics or external runtime services.

The F12 **Context Menu** section can independently hide ammunition, ammunition box, loaded-magazine import, empty-magazine caliber navigation and protection shortcuts. Right-click an empty magazine and select **AmmoGraph** to show its compatible calibers. Select **Simulator import** on a supported loaded magazine or protection item to import its configuration. In the F12 **Ballistics Simulator** section, set **Simulation runs** to any integer from 10 to 100. Changes apply to the next simulation. The F12 **Reference Target** section sets preview brightness from 35% to 300%, with a default of 210%, and optionally shows the pink insert outline checkbox above the blue plate outline checkbox. F12 settings are stored in `BepInEx/config/com.acksberg.ammograph.cfg`. Scroll inside the viewer to zoom, drag with the right mouse button to pan, and drag horizontally or vertically with the left mouse button to rotate through a full turn on either axis. The viewer keeps the whole character visible at standard zoom. The camera icon at the upper right restores the original framing and both rotation angles. The red marker stays on the confirmed impact point.

## Remove AmmoGraph

With EFT and the server stopped, remove the two mod directories named above. Keep their configuration backups if you want to reinstall. Saved workspaces and diagnostic settings are under `BepInEx/config`; browser preferences are stored for the SPT website's origin.

[Changelog](CHANGELOG.md) · [Compatibility](COMPATIBILITY.md) · [Troubleshooting](TROUBLESHOOTING.md) · [Build guide](BUILD.md) · [MIT license](LICENSE)
