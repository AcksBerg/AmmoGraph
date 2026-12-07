# AmmoGraph 0.25.7

Configure graph axes, selected ammunition, and hover tooltips directly from the controls they affect.

- **Axis Attributes** sits beside the Y-axis selector and controls the metrics available on both axes, including Shots to Kill. The toolbar controls share a vertical centerline and wrap on narrower screens.
- The selected-ammunition panel and each tooltip have an independent **Attributes** menu. The tooltip keeps the cartridge values visible while you edit its metrics. Press F2 on a focused ammunition point to reach the tooltip controls.
- Attribute menus apply and save changes immediately. Existing browser preferences keep their saved order. Enabling an attribute adds it at the end, and **Default Attributes** restores the defaults for that menu.
- Settings now contains **Display Elements**, **Caliber names**, and **Hide calibers and ammunition**. **Apply filter** explains which calibers it selects.
- The English documentation screenshots show the updated graph, menus, settings, and simulator.

See the [interface tour](ui.md) and [usage guide](usage.md).

## Compatibility

AmmoGraph is a server mod for SPT 4.1.4 and later on .NET 10.

## Installation

Stop the SPT server, extract `AmmoGraph-0.25.7.7z` into the SPT root containing `SPT_Runtime`, then restart the server. The archive installs under `SPT_Runtime/user/mods/AmmoGraph` and preserves existing configuration files.
