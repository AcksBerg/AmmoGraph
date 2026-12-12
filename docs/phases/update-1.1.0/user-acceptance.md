# Geplantes AmmoGraph-Update 1.1.0 – Nutzerabnahme des privaten Kandidaten
Voraussetzungen: AmmoGraph-1.0.0-dev.3.zip unter SPT 4.1.6. Für M01–M03 zusätzlich Realism Common Lib 1.0.0 mit Prepatcher und Server 0.1.0 sowie Plates Overhaul 0.1.0 mit Server 0.1.0 aus dem v1.0.0-test1-Paket. Für den isolierten Schusstest die optionale Plates-Overhaul-Einstellung Enable Diagnostic Logging ausschalten.
Geprüft: 14/14 | Bestanden: 14 | Beanstandet: 0 | Übersprungen: 0

## 1. F – Kontextmenü
- [BESTANDEN] F01 – Die vier F12-Schalter im Abschnitt Context Menu sind einzeln bedienbar und ihre Änderung ist beim nächsten passenden Kontextmenü sichtbar.
- [BESTANDEN] F02 – Nach Abschalten aller vier Aktionen erscheint eine erneut eingeschaltete Aktion noch im selben Bildschirm.
- [BESTANDEN] F03 – Die Schalter bleiben nach einem Neustart gespeichert und gelten auch beim ersten Trader-Besuch ohne vorheriges Öffnen von Character.

## 2. Z – Referenzziel
- [BESTANDEN] Z01 – Plattenumrisse anzeigen sitzt rechts unten, die Trefferzone bleibt links unten lesbar und die Einstellung bleibt nach Ansichtswechsel und Neustart erhalten.
- [BESTANDEN] Z02 – Nur installierte wirksame Platten werden angezeigt. Herausnehmen und vollständiger Verschleiß entfernen die zugehörigen Umrisse.
- [BESTANDEN] Z03 – Beim Drehen der Figur erscheinen Front-, Rücken- und Seitenplatten nur von der passenden Seite.
- [BESTANDEN] Z04 – Der rote Marker zeigt von vorn Ring und Punkt, schräg Ring und Stift und seitlich die T-Form, sofern der Anker sichtbar ist.
- [BESTANDEN] Z05 – Bei Verdeckung verschwindet der gesamte Marker und kehrt beim Zurückdrehen am ursprünglichen Punkt wieder.
- [BESTANDEN] Z06 – Mit und ohne Umriss oder bereits gesetzten Marker wählt derselbe sichtbare Punkt dieselbe Zone und zeigt dieselbe geometrische Deckung.

## 3. M – Plates Overhaul
- [BESTANDEN] M01 – Zusammengesetzte Platten zeigen eine gemeinsame Außenkontur mit den tatsächlichen schrägen Kanten. Innere Boxkanten und ersetzte Originalumrisse sind ausgeblendet.
- [BESTANDEN] M02 – Der Deckungsbaum und die nativen Schussbeobachtungen verwenden die aktive zusammengesetzte Geometrie, auch bei einem zusätzlichen Plattentyp.
- [BESTANDEN] M03 – Ein gespeicherter Stock-Treffer wird nach Wechsel auf die modifizierte Geometrie erst nach neuer Auswahl wieder simulierbar.

## 4. R – Regression
- [BESTANDEN] R01 – Ein Wechsel von Character in das eigene Hideout und zurück erhält die Darstellungseinstellung und räumt die vorherige Vorschau auf.
- [BESTANDEN] R02 – Im spielbaren Raid fehlen AmmoGraph-Reiter und AmmoGraph-Kontextaktionen. Nach Rückkehr stehen die gespeicherten Menüfunktionen wieder bereit.
