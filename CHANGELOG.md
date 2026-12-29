# Changelog

## 1.1.4

- Fixed overlapping Character tabs with Improved Customization UI. The AmmoGraph label keeps its full height in the compact layout, and the Back button remains accessible.
- Restored the AmmoGraph tab when another UI mod temporarily rebuilds the Character tab list.
- Improved Reference Target compatibility by checking whether equipment models load and return correctly. Failures now identify the operation that failed.
- Plate geometry now uses the loaded shape definitions and their attachment points, so compatible mod updates can work without a new DLL fingerprint.
- The Ballistics Simulator accepts additional compatible calculation and observer patches while retaining its private resource safeguards.

## 1.1.3-hotfix-rc.2

- Fixed overlapping Character tabs when using Improved Customization UI with its Customization tab enabled.
- The AmmoGraph tab now matches the neighboring tabs’ font size in both its selected and inactive states, while keeping the Back button accessible.

## 1.1.3-hotfix-rc.1

- Improved compatibility with other mods that customize native equipment previews. Model ownership and cleanup are checked during execution.
- Plates Overhaul compatibility now uses its effective geometry data instead of a fixed DLL fingerprint.
- Allows more compatible native calculation and observer patches while preserving private simulation resources.
- Improved Character tab recovery when another UI mod rebuilds the native tab collection.
- More precise error messages when a required model-loading or cleanup operation fails.

## 1.1.3

- Added compatibility with SPT 4.1.7 while retaining support for SPT 4.1.6.
- The read-only AmmoGraph website can be opened without signing in.
- Reduced unnecessary Ballistics Simulator compatibility restrictions. Native calculations use the currently installed mod patches, with the simulator's private resource safeguards retained.
- Verified native simulation with Fika 2.4.7 and improved compatibility with mods that patch armor durability, including Checkmarks.
- Unexpected native simulation errors now report their underlying cause and allow another attempt after cleanup.
- Fixed missed Reference Target clicks after rapid rotation and reduced workspace-saving delays when large simulation results are retained.
- Fixed Reference Target initialization when active cameras cover every available rendering layer.

## 1.1.2

- The number of Ballistics Simulator trials can now be configured from 10 to 100 in the F12 menu. The default is 10.
- Right-click an empty magazine and select AmmoGraph to display its compatible calibers in the ammunition graph.
- Shortened native context menu entries, removed the simulator import action from empty equipment slots, and refined the simulator's equipment context menu to better match Tarkov's style.
- The Reference Target can now rotate in any direction. Both rotation angles are saved and restored, and the camera reset returns to the original view.
- Added an impact angle indicator to the Reference Target, with a tooltip explaining its effect on ricochet chance.
- Fixed an issue where the AmmoGraph tab could occasionally disappear when returning to the Character menu.
- Fixed Reference Target compatibility with EngineFixes 0.33.3 and added native simulation compatibility with the verified Rupture 1.7.0 build.
- Improved the readability of longer simulation error messages by wrapping them across multiple lines.

## 1.1.1

- Fixed an issue where the AmmoGraph tab could be missing when opening the Character screen directly from Builds, Settings, or Handbook.
- Refined the in-game interface to better match Tarkov’s native menus, with cleaner spacing and more consistent buttons, search fields, dropdowns, and tooltips.

## 1.1.0

- The four native item shortcuts can be toggled independently in the F12 Context Menu section. Changes apply at the next menu opening.
- The Reference Target can show armor plates in blue and integrated inserts in pink. Insert outlines follow the body hit zones they protect. They are hidden by default and can be enabled in the F12 Reference Target settings. Compound plates show their outer contours, including angled edges.
- Scroll to zoom and drag with the right mouse button to pan the Reference Target. The camera icon in the upper-right corner resets the view. F12 controls preview brightness, which defaults to 210%.
- A red 3D hit marker makes the selected point easier to see. It stays the same size on screen when zooming and disappears when its anchor is obscured.
- With the verified Plates Overhaul release and its Shape Editor enabled, live geometry edits update the open Reference Target. The updated geometry is also used for coverage and native simulations after selecting a fresh hit point.
- If Plates Overhaul diagnostic logging prevents a simulation, AmmoGraph points to the exact setting in the F12 menu.

## 1.0.1

- The server DLL declares its mod version as a compile-time literal so The Forge can verify the archive. Both components derive their version from the shared build configuration.
- Die Server-DLL enthält die Mod-Version als Compilezeit-Konstante, damit The Forge das Archiv verifizieren kann. Beide Komponenten beziehen ihre Version aus der gemeinsamen Build-Konfiguration.

## 1.0.0

### English

- AmmoGraph now ships its SPT server mod and native Character tab in one archive. The browser keeps its ammunition graph, comparisons and saved graph preferences. The interactive Ballistics Simulator has moved to the game. Both graphs still show standardized reference Shots to Kill by armor class.
- The in-game Ammo Graph provides caliber filters, ammunition search, configurable chart attributes and table columns, and pinned comparisons. The catalog reflects ammunition loaded by the SPT server, including supported modded templates.
- The native simulator runs ten independent trials with virtual equipment, mixed magazines, native magazine presets and a precise hit on the Reference Target. The results chart shows observed damage, penetration, armor wear, kills and lethal-shot markers. Hover a shot for its observations or select a trial to inspect it separately.
- Supported cartridges and ammunition boxes open directly in Ammo Graph. Loaded magazines import their exact firing order and loaded count. Compatible protection imports its installed parts and condition. These actions read the source items and apply edits to the virtual setup.
- The workspace retains the current configuration, chart preferences and latest completed result. AmmoGraph is available in supported out-of-raid menus, including local Hideout Character. See the verified environments and ORBIT logging requirement before using optional mods.
- Upgrading from two separate installations requires replacing both DLLs and removing the obsolete browser simulator script. Keep the existing graph settings and client workspace. [Upgrade instructions](README.md#upgrade-from-separate-installations) · [Compatibility](COMPATIBILITY.md)

### Deutsch

- Servermod und nativer Character-Reiter kommen zusammen in einem Archiv. Das Munitionsdiagramm im Browser bleibt verfügbar. Der interaktive Ballistik-Simulator befindet sich im Spiel. Standardisierte Referenzwerte zu Schüssen bis zum Kill bleiben in beiden Diagrammen erhalten.
- Das native Munitionsdiagramm bietet Kaliberfilter, Suche, konfigurierbare Attribute und Tabellen sowie einen angehefteten Vergleich.
- Der Simulator führt zehn unabhängige Versuche mit virtueller Ausrüstung, gemischten Magazinen und einem präzisen Trefferpunkt durch. Das Ergebnisdiagramm zeigt beobachteten Schaden, Durchschlag, Verschleiß und tödliche Treffer.
- Das native Kontextmenü öffnet Patronen und unterstützte Munitionspackungen im Diagramm. Geladene Magazine übernehmen die tatsächliche Schussfolge. Schutzausrüstung übernimmt Teile und Zustand. Die Originalgegenstände bleiben im Inventar.
- Der Arbeitsbereich speichert die aktuelle Konfiguration und das letzte vollständige Ergebnis. Die [Upgrade-Anleitung](README.md#upgrade-from-separate-installations) beschreibt den Wechsel von den bisher getrennten Installationen.

## Previous public releases

The comparison baseline for 1.0.0 is the public GitHub release 0.25.7. The preceding version listed on The Forge was 0.25.5. [Repository releases](https://github.com/AcksBerg/AmmoGraph/releases) · [Forge release history](https://sp-mod.com/mod/3393/ammo-graph)

- [0.25.7](docs/release-0.25.7.md)
- [0.25.6](docs/release-0.25.6.md)
- [0.25.5](docs/release-0.25.5.md)
- [0.25.4](docs/release-0.25.4.md)
- [0.25.3](docs/release-0.25.3.md)
- [0.25.2](docs/release-0.25.2.md)
- [0.25.1](docs/release-0.25.1.md)
- [0.25.0](docs/release-0.25.0.md)
- [Cumulative changes since 0.23.6](docs/release-notes-since-0.23.6.md)
