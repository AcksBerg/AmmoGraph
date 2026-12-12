# AmmoGraph for SPT

## English

AmmoGraph lets you compare the ammunition loaded by your SPT installation in your browser and in the native Character menu. Configure a virtual target in the in-game Ballistics Simulator to see how your actual loading pattern performs against its protection.

**Compare ammunition.** Search and filter calibers, choose graph axes and table columns, or pin a cartridge and compare alternatives against it. Both graphs include standardized Shots to Kill against representative armor classes. Those values use fixed server reference profiles and inputs. The ammunition catalog includes compatible modded entries loaded by your server.

**Run native ballistic trials.** Select protective equipment and its condition, load a mixed magazine or read a native EFT magazine preset, and click the desired impact point on the Reference Target. Ten independent trials use the effective client ballistics. The results show immediate damage, penetration, wear and kills, with a chart, per-shot tooltips and individual trial selection. The simulator uses a static pose and models immediate damage. Inclusion in the reference catalog does not establish support for every native projectile or mod combination.

**Start from game items.** In supported out-of-raid menus, open a cartridge or ammunition box in Ammo Graph. Import a loaded magazine with its actual firing order or copy supported armor with installed parts and condition. Imports read the source item and update the addon workspace. Local Hideout Character is supported. AmmoGraph suspends native functionality for playable raids.

**Install.** Use SPT 4.1.6. Extract the unified ZIP into the SPT root with `SPT_Runtime` and `BepInEx`. Open `/AmmoGraph` through your SPT web panel or choose AmmoGraph in the Character menu. Keep the server component on the Fika backend if you use Fika. Consult the compatibility guide for tested versions, optional-client policy and the ORBIT Performance logging requirement. [Installation and upgrade](README.md#install-on-spt-416) · [Compatibility](COMPATIBILITY.md)

The interactive browser simulator was retired. The browser ammunition graph and reference Shots to Kill remain available. Your existing graph preferences and native workspace can be carried forward. [Troubleshooting](TROUBLESHOOTING.md) · [Source and MIT license](https://github.com/AcksBerg/AmmoGraph) · [Attribution](NOTICE)

## Deutsch

AmmoGraph vergleicht die Munition deiner SPT-Installation im Browser und im nativen Character-Menü. Suche nach Patronen, wähle Kaliber, Achsen und Spalten oder hefte eine Patrone als Vergleich an. Beide Diagramme zeigen weiterhin standardisierte Referenzwerte für Schüsse bis zum Kill je Rüstungsklasse.

Im nativen **Ballistik-Simulator** stellst du Ausrüstung und Zustand, Magazin und Trefferpunkt ein. Zehn unabhängige Versuche zeigen beobachteten Schaden, Durchschlag, Verschleiß und tödliche Treffer. Das statische Referenzziel bildet unmittelbaren Schaden ab. Unterstützte Patronen und Packungen lassen sich im Diagramm öffnen. Magazine und Schutzgegenstände kannst du aus dem Kontextmenü als virtuelle Konfiguration übernehmen.

Das ZIP enthält beide Komponenten für **SPT 4.1.6**. Der interaktive Simulator im Browser entfällt. Das Browser-Diagramm und seine Einstellungen bleiben erhalten. Die Upgrade-Anleitung beschreibt, welche Altdatei entfernt werden muss. Für Fika, ORBIT und weitere optionale Mods gelten die dokumentierten Voraussetzungen. [Installation](README.md#install-on-spt-416) · [Kompatibilität](COMPATIBILITY.md) · [Fehlersuche](TROUBLESHOOTING.md)

## Suggested Forge images

Use **Browser Ammo Graph** after the introduction, **Native Ammo Graph** after ammunition comparison, **Reference Target** and **Simulation results** after native trials, and **Native item context menu** after game item imports. [Captions and screenshot status](FEATURE_OVERVIEW.md)

## Unreleased feature copy

Switch the four AmmoGraph item shortcuts independently in the F12 **Context Menu** section. Enable protection outlines in the Reference Target to see armor plates in blue and integrated protection in pink. The red ring and stem turn with the character and remain fixed to the selected point. [Development screenshots](docs/phases/update-1.1.0/screenshots.md)
