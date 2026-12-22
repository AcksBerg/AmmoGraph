# AmmoGraph – Nutzerabnahme des privaten Kompatibilitätskandidaten 1.1.2

Voraussetzungen: SPT 4.1.7, AmmoGraph-1.1.2-native-compatibility.zip. Beide AmmoGraph-DLLs bei beendetem Spiel und Server ersetzen. Für K02 und K03 das übliche Modset verwenden. ORBIT Performance logging und Plates Overhaul Diagnostic Logging müssen für die isolierte Simulation ausgeschaltet sein.

Geprüft: 0/5 | Bestanden: 0 | Beanstandet: 0 | Übersprungen: 0

## 1. K – Native Modkompatibilität

- [OFFEN] K01 – Ein Referenzziel mit Rüstung lässt sich bei ausgewählter Munition vollständig simulieren. Die eingestellte Anzahl an Versuchen wird erreicht.
  Antwort:
- [OFFEN] K02 – Mit Fika 2.4.7 erscheint die bisherige Kompatibilitätsmeldung zu Player.RecalculateEquipmentParams nicht mehr. Eine Simulation gegen geschützte Ausrüstung liefert Treffer-, Schadens- und Haltbarkeitsergebnisse.
  Antwort:
- [OFFEN] K03 – Im üblichen Modset können verschiedene Rüstungen, Trefferpunkte und Patronen simuliert werden. Falls eine Simulation fehlschlägt, wird ihre Fehlermeldung vollständig angezeigt und nach Beheben der Ursache ist ein erneuter Simulationsstart möglich.
  Antwort:

## 2. R – Regression

- [OFFEN] R01 – Ein Wechsel aus AmmoGraph heraus und zurück sowie ein erneuter Simulationsstart funktionieren. Die eingestellte Munition und Ausrüstung bleiben erhalten.
  Antwort:
- [OFFEN] R02 – Die Simulation verändert keine echten Gegenstände, Munition oder Haltbarkeit. Im spielbaren Raid sind die AmmoGraph-Menüfunktionen inaktiv. Nach Rückkehr ins Menü ist der Simulator wieder zugänglich und das Spiel lässt sich normal beenden.
  Antwort:
