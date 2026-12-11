# Phase 4.1 runtime captures

The images were captured from the running SPT 4.1.6 client in the 1274×688 compact view. The German capture changes the addon locale and reference dataset. Surrounding EFT controls retain the separately configured game locale.

| Workflow | Capture |
| --- | --- |
| Anchored tooltip, selected caliber fill and white ring, cartridge Character tab | [Graph](phase411-graph-tooltip.png) |
| Foreign tabs inserted around the effective terminal edge | [Before AmmoGraph](phase411-foreign-tab-before.png) · [After AmmoGraph](phase411-foreign-tab-after.png) |
| Search field focused with actual keyboard input | [Keyboard focus](phase411-input-focus.png) |
| Continuous exclusions and scrollbar | [Excluded ammunition](phase411-exclusions.png) |
| Caliber designation, personal-name control and reset | [Personal names](phase411-personal-names.png) |
| Native frame, item sprite and editable plate slot layout | [Virtual Inspect](phase411-native-inspect.png) |
| Compatible list over the parent Inspect popup | [Plate picker](phase411-plate-picker.png) |
| Inspect after selecting a compatible plate | [Updated Inspect](phase411-inspect-return.png) |
| Explicit conflict consequences and confirmation | [Equipment conflict](phase411-conflict.png) |
| Loaded native preset artwork and editable composition | [Magazine preset editor](phase411-native-magazine.png) |
| Three-round partial load and exact firing order | [Explicit order](phase411-partial-firing-order.png) |
| Persistent magazine exclusions | [Magazine blacklist](phase411-magazine-blacklist.png) |
| Selected native torso zone and disabled pellet controls | [Full Body](phase411-full-body-pellets.png) |
| Eyes selected through the detailed silhouette | [Head Detail](phase411-head-detail.png) |
| Localized settings in German | [German settings](phase411-german-settings.png) |

## Exact packaged DLL

[Packaged Inspect](phase411-packaged-inspect.png) · [Packaged magazine](phase411-packaged-magazine.png)

## Stock EFT comparison

| Stock workflow | Capture |
| --- | --- |
| Gear → Inspect on the disposable profile’s worn PACA | [Stock EFT Inspect](phase411-stock-inspect.png) |
| Magazine → Load From Preset → Create New Preset | [Stock EFT magazine editor](phase411-stock-magazine.png) |

The stock Inspect uses a rendered 3D model and transaction controls. The virtual popup uses the native slot artwork and item sprite. The stock magazine window presents five bounded cells and session-backed actions. The virtual editor retains the native frame, composition symbols, cartridge artwork and selector presentation while showing a separate exact firing-order list and using variable-length detached groups. The stock capture opens an unsaved editor. It performs no load or save action.
