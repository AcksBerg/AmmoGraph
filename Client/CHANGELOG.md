# Changelog

> Historical changes from the earlier client-only candidates. See the [unified product changelog](../CHANGELOG.md) for public releases.

## 0.4.24

- Show the Simulator's equipment-conflict confirmation when importing protective equipment from a native item context menu. Confirming replaces the conflicting virtual equipment and preserves the imported item's configuration and condition.
- Shorten template search placeholders. Align cartridge tooltip attributes, values and comparison deltas in columns, and display the explicit firing order as a table.

## 0.4.23

- Add native out-of-raid context actions for reference ammunition, ammunition packages, loaded magazines and supported protective equipment.
- Preserve the source item and import the physical magazine order or configured protection as detached workspace data.

## 0.4.22

- Size the Ammo Graph tab to its localized caption. The graph tooltip grows to fit the full ammunition name on one line and reduces the heading font only when the plot limits its width.
- Give the Simulator chart more vertical space and put trial selection next to the death statistics. Identical aggregate death shots share one marker. The compact hover tooltip includes reference PEN and DMG and replaces the cartridge detail popup.
- Show Ammo Graph metrics in aligned rows. The ammunition table uses a continuous header and right-aligned values with deltas against the pinned ammunition.
- Remove hover explanations from magazine count and reorder buttons.

## 0.4.21

- Show each contacted armor component on one hover row with remaining durability, original maximum and percentage. Cartridge details retain repair limits, projectile misses, fragment counts and contacts.
- Set the right HP axis from the visible damage bars and cumulative damage across the selected trials, with 10% headroom rounded up in 50 HP increments.

## 0.4.20

- Show only natively contacted armor in the combined plot, permanent interactive legend and cartridge observations. Historical results preserve their equipment and require a fresh run for verified armor contacts.
- Use the greatest actual fired position, separate earliest, average and latest lethal markers, and a tabular tooltip. The trial selector leaves the background undimmed.
- Close and disable Results after an actual input edit until the matching draft completes a successful run. Retain the previous immutable result locally.

## 0.4.19

- Admit the verified Rupture 1.5.4 and ORBIT 3.4.0 health layouts for detached native flight. ORBIT Performance logging must be off.
- Keep Rupture's injury tracking outside the detached health contact while preserving native health, armor, redistribution and death processing. Unknown health layouts still report Unsupported.

## 0.4.18

- Run and cancel the existing ten-trial native simulation from Character.
- Inspect immutable results in a combined interactive chart with per-cartridge and individual trial details.
- Keep the latest complete result and independent chart preferences in the local workspace.
- Verify native flight ownership with a private-scene probe in the lobby and local Hideout.

## 0.4.17

- Show the installed item beneath interchangeable slots in geometric coverage and keep native contact order.
- Expand the coverage list to use the space above the fixed pellet hit chance controls.
- Make AmmoGraph available from Character inside the local Hideout. Native flight retains its world-free requirement.

## 0.4.16

- Use effective native item creation and slot rules for the detached coverage preview while retaining strict checks on collider and contact methods.
- Remove the inline coverage disclaimer and offer 50%, 75% and 100% as pellet presets. The numeric field still accepts 0%.

## 0.4.15

- Check geometric coverage on detached native equipment independently of flight-only damage patches.
- Blend the coverage list into the Simulator and align the pellet controls with the bottom of the Reference Target viewer.

## 0.4.14

- Show configured Protection items while the picker catalog loads and prioritize their native artwork.
- Use a compact Reference Target viewer with the selected location inside it. Display native geometric coverage beside it and keep pellet controls below the coverage list.

## 0.4.13

- Start AmmoGraph only from the authenticated native lobby Character screen. Close the app on departure and restore its detached workspace on Character return.
- Coalesce workspace saves within Character and process disk-backed icons during the active menu tick. Queued workspace edits remain in memory across raids.
- Preserve optional Fika compatibility through the verified effective native ballistic methods and scoped flight hooks. The tested layout is Fika Client 2.4.6 and Server 2.4.2 with SPT 4.1.6.
- Retire Preview and icon resources by ownership. Cancel reference HTTP and JSON work for the Character generation that started it.
