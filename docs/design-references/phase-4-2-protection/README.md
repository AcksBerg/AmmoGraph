# Phase 4.2 — Protection editor design references

User-provided visual requirements from the Phase 4.1 usability review, 2026-12-06. These are design references, not Phase 4.2 implementation evidence. The first four images show the current AmmoGraph UI; the remaining six show the desired native EFT Gear/Preset and Inspect interaction model. The original images belong alongside this index. If a referenced image is missing, obtain the accompanying image bundle before implementing visual details.

## Image index

| Image | Filename | Purpose |
| --- | --- | --- |
| 1 | [01-current-protection.webp](01-current-protection.webp) | Current AmmoGraph protection overview; row-based slots and separate Select/Inspect/Replace/Remove buttons. |
| 2 | [02-current-armor-inspect.webp](02-current-armor-inspect.webp) | Current body armor Inspect with large attachment tiles. |
| 3 | [03-current-plate-picker.webp](03-current-plate-picker.webp) | Current plate replacement list over the parent Inspect. |
| 4 | [04-current-plate-inspect.webp](04-current-plate-inspect.webp) | Current plate Inspect, including virtual durability controls. |
| 5 | [05-native-gear-overview.webp](05-native-gear-overview.webp) | Red-marked reference areas for Headwear, Face cover, Body Armor, Eyewear and Tactical Rig; use native-style equipment cards rather than the current rows. |
| 6 | [06-native-picker-list.webp](06-native-picker-list.webp) | Clicking the slot-title chevron opens an adjacent Available picker, with a search field and compact list. |
| 7 | [07-native-picker-grid.webp](07-native-picker-grid.webp) | Same picker in tile mode; the marked header control switches between list and tile modes. |
| 8 | [08-native-armor-inspect.webp](08-native-armor-inspect.webp) | Native body armor Inspect: compact item preview, statistics, protection-component slots and description. |
| 9 | [09-native-plate-inspect.webp](09-native-plate-inspect.webp) | Nested plate Inspect with the armor Inspect still visible behind it. |
| 10 | [10-native-attachment-chevron.webp](10-native-attachment-chevron.webp) | Desired attachment-selection interaction: title and chevron above the plate image, analogous to the Gear equipment slots. The chevron opens the available-component list/tile picker. |

## Confirmed interaction requirements

- Replace the Protection root-slot rows with native-style equipment slots for Headwear, Face cover, Body Armor, Eyewear and Tactical Rig, following the marked Gear reference.
- Each selectable equipment slot uses a header/title above its item image and a chevron that opens its own available-item picker. Empty and occupied slots remain selectable.
- The compact picker is associated with its originating slot, searchable, and supports switching between a text list and item tiles. Use continuous scrolling if needed; retain the effective loaded template and compatibility rules, not the ownership/examined limitations of the real Gear screen.
- The armor Inspect should follow the actual native compact Inspect presentation: item preview, relevant statistics and attachment slots, rather than the present large generic tiles.
- Attachment slots use the same title/chevron selection interaction as root slots. Opening a slot's selection list must not itself open a separate plate Inspect.
- A plate Inspect is a separate nested window; its parent armor Inspect stays open behind it. Preserve slot paths and accepted detached configurations.
- Preserve all existing virtual condition, compatibility, conflict confirmation, locked/required slot and isolation guarantees. These screenshots do not authorize actual inventory transactions or global ItemUiContext registration.
- The previous Phase 4.1 passive presentation boundary remains in force. Reuse safe native graphics and independently verified presentation components. Do not initialize real inventory-dependent windows merely to imitate the screenshots.

## Pending design decisions

The exact Inspect/Remove mouse gestures, 3D preview requirement versus a passive sprite, extent of native statistics, and positioning/editing behavior of virtual durability controls are to be confirmed in the Phase 4.2 implementation instructions. Do not assume that decorative stock inventory controls or actual stash integration are required. No implementation is authorized by this index alone.

Use this folder as a targeted visual reference for the Protection changes; do not reread unrelated screenshot galleries.
