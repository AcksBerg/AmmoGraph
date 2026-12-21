# Geplantes AmmoGraph-Update 1.1.2 – Nutzerabnahme des lokalen Kandidaten

Voraussetzungen: SPT 4.1.6 mit AmmoGraph 1.1.1. Das [Client-Testpaket](../../../artifacts/local-1.1.2-candidate/AmmoGraph.Client-1.1.2-candidate.zip) enthält die aktualisierte Client-DLL. Für K04 zusätzlich UIFixes mit dem Kontextmenü für leere Slots. Der Versionsbump erfolgt nach der Abnahme.

**Gesamtfreigabe erteilt am 21.12.2026.** Die einzelne Abnahmeliste wurde nicht übermittelt.

Geprüft: 0/19 | Bestanden: 0 | Beanstandet: 0 | Übersprungen: 0

## 1. S – Simulationsläufe

- [OFFEN] S01 – In F12 unter Ballistics Simulator lässt sich Simulation runs zwischen 10 und 100 einstellen. Bei einer frischen Konfiguration ist der Standardwert 10.
  Antwort:
- [OFFEN] S02 – Mit 10, einer beliebigen Zwischenzahl (z. B. 37) und 100 Versuchen stimmen der Fortschritt, die Ergebnisübersicht und die Anzahl wählbarer Einzelversuche mit dem gewählten Wert überein.
  Antwort:
- [OFFEN] S03 – Eine Änderung der Laufzahl während einer Simulation wirkt beim nächsten Start. Das laufende Ergebnis behält seine ursprünglich gewählte Anzahl und eine abgebrochene Simulation zeigt kein abgeschlossenes Ergebnis für die neue Anzahl.
  Antwort:
- [OFFEN] S04 – F12 behält die gewählte Laufzahl nach einem Neustart. Nach Anzeige der Speicherbestätigung bleibt das letzte abgeschlossene Ergebnis mit seiner ursprünglichen Laufzahl gespeichert.
  Antwort:

## 2. K – Kontextmenü im Spiel

- [OFFEN] K01 – Ein leeres Magazin im Gear/Stash besitzt die Aktion AmmoGraph. Sie öffnet das Munitionsdiagramm mit den kompatiblen Kalibern. Eine zuvor gesetzte Suche schränkt die neue Auswahl nicht ein.
  Antwort:
- [OFFEN] K02 – Bei einem geladenen Magazin erscheint weiterhin die bisherige Import-Aktion für den Ballistik-Simulator. Ein teilgeladenes Magazin behält dabei seine tatsächliche Schussfolge und Anzahl.
  Antwort:
- [OFFEN] K03 – Der neue Kontextmenü-Schalter ShowEmptyMagazineCalibers unter F12 Context Menu lässt sich unabhängig von den vorhandenen Import-Schaltern ein- und ausschalten.
  Antwort:
- [OFFEN] K04 – Rechtsklick auf einen leeren Gear-Slot (z. B. Eyewear mit UIFixes) zeigt die vorhandene Linked-Search-Funktion. Die AmmoGraph-Importaktion fehlt. Bei einem tatsächlich ausgerüsteten Schutzitem erscheint der Import weiterhin.
  Antwort:

- [OFFEN] K05 – Die AmmoGraph-Einträge im nativen Kontextmenü besitzen kurze Beschriftungen. Das Menü behält eine kompakte Breite, auch bei der deutschen Spielsprache.
  Antwort:

## 3. U – Kontextmenü im Simulator

- [OFFEN] U01 – Das Kontextmenü virtueller Ausrüstung besitzt einen transparenten schwarzen Hintergrund, links Icons, linksbündige Beschriftungen und abgeschrägte obere linke und untere rechte Ecken.
  Antwort:
- [OFFEN] U02 – Inspect öffnet weiterhin das passende virtuelle Inspektionsfenster. Remove entfernt das ausgewählte virtuelle Item. Gesperrte integrierte Komponenten bieten keinen unzulässigen Remove-Befehl.
  Antwort:

## 4. Z – Trefferwinkel

- [OFFEN] Z01 – Oben links im Referenzziel erscheint das Winkelsymbol mit dem Trefferwinkel des gesetzten Punkts in Grad. Ohne gültigen Trefferpunkt erscheint ein Strich. Ein senkrechter Treffer entspricht 0°.
  Antwort:
- [OFFEN] Z02 – Drehen, Zoomen und Verschieben der Kamera behalten den Winkel des gesetzten Treffers bei. Ein neu gesetzter Punkt aus einem anderen Blickwinkel zeigt den neu berechneten Wert. Nach Änderung der wirksamen Geometrie erscheint der Winkel erst wieder, wenn der Trefferpunkt bestätigt ist.
  Antwort:
- [OFFEN] Z03 – Hover über dem Winkelsymbol zeigt den Hinweis zum Einfluss des Trefferwinkels auf die Ricochet-Chance. Beim Verlassen verschwindet der Tooltip.
  Antwort:
- [OFFEN] Z04 – Linke Maustaste mit horizontaler, vertikaler oder diagonaler Bewegung dreht das Referenzziel in alle Richtungen. Auch die Ansicht von oben und unten ist erreichbar.
  Antwort:
- [OFFEN] Z05 – Bei Standardzoom bleibt die Figur vollständig sichtbar. Beim Zoomen und Verschieben in geneigter Ansicht bleibt ein Teil der Figur sichtbar. Der gespeicherte Trefferwinkel bleibt beim bloßen Drehen erhalten.
  Antwort:
- [OFFEN] Z06 – Die horizontale und vertikale Drehung bleiben beim Ansichtswechsel erhalten. Der Kamera-Reset stellt die ursprüngliche Ausrichtung und Vergrößerung wieder her. Ein neu gesetzter Punkt in einer geneigten Ansicht besitzt eine gültige geometrische Deckung.
  Antwort:

## 5. R – Regression

- [OFFEN] R01 – Live-Ausrüstung, Haltbarkeit, Patronenzahlen und native Magazinvorlagen bleiben nach den Kontextaktionen und Simulationen unverändert.
  Antwort:
- [OFFEN] R02 – Menüwechsel, erneutes Öffnen von Character und Reference Target sowie normales Beenden funktionieren mit dem bisherigen Modset.
  Antwort:
