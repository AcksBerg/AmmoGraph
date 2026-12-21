# AmmoGraph 1.1.0 – Nutzerabnahme der Character-Tab-Korrektur

Voraussetzung ist das lokale Testpaket unter SPT 4.1.6. Öffne einmal **Character → AmmoGraph**. Nutze für die Direktwechsel jeweils **Character** in der unteren Menüleiste. Der Test ist bestanden, wenn sich Character öffnet und der AmmoGraph-Reiter genau einmal erscheint und sich öffnen lässt. [Lokales Testpaket](../../../artifacts/local-taskbar-fix/AmmoGraph-1.1.0-taskbar-fix.zip)

Geprüft: 6/7 | Bestanden: 6 | Beanstandet: 0 | Übersprungen: 1

Der Nutzer bestätigte die Abnahme am 16. Dezember 2026.

## 1. T – Direktwechsel aus der unteren Menüleiste

- [BESTANDEN] T01 – Erscheint der AmmoGraph-Reiter beim direkten Wechsel von **Builds** zu **Character** und lässt er sich öffnen?
- [BESTANDEN] T02 – Erscheint der AmmoGraph-Reiter beim direkten Wechsel von **Settings** zu **Character** und lässt er sich öffnen?
- [BESTANDEN] T03 – Erscheint der AmmoGraph-Reiter beim direkten Wechsel von **Handbook** zu **Character** und lässt er sich öffnen?
- [ÜBERSPRUNGEN] T04 – Erscheint der AmmoGraph-Reiter beim direkten Wechsel von **NewsHub** zu **Character** und lässt er sich öffnen?
  Antwort: NewsHub war laut Nutzer in seiner Installation nicht sichtbar.

## 2. R – Regression

- [BESTANDEN] R01 – Funktioniert der direkte Wechsel vom **Flohmarkt** zu **Character** mit genau einem bedienbaren AmmoGraph-Reiter?
- [BESTANDEN] R02 – Erscheint AmmoGraph bei drei Wechseln von **Settings** zu **Character** jedes Mal genau einmal? Lassen sich danach **Gear** und **AmmoGraph** abwechselnd öffnen?
- [BESTANDEN] R03 – Bleibt AmmoGraph inaktiv, wenn du über **Play** die Seitenauswahl öffnest? Ist der Reiter nach **Zurück → Hauptmenü → Character** wieder verfügbar?
