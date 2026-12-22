# AmmoGraph – Nutzerabnahme des Checkmarks-Kompatibilitätskandidaten 1.1.2

Voraussetzungen: SPT 4.1.7, AmmoGraph-1.1.2-checkmarks-compatibility.zip, das bisherige Checkmarks 0.1.1 und das übliche Modset. Beide AmmoGraph-DLLs bei beendetem Spiel und Server ersetzen. Die Schutzanforderungen der vorherigen Kompatibilitätsversion gelten weiterhin.

Geprüft: 0/3 | Bestanden: 0 | Beanstandet: 0 | Übersprungen: 0

## 1. K – Checkmarks-Kompatibilität

- [OFFEN] K01 – Mit aktiviertem Checkmarks lässt sich eine ausgerüstete Rüstung im Ballistik-Simulator angreifen. Die bisherige Meldung zu `ArmorComponent.ApplyDurabilityDamage [com.acksberg.checkmarks]` entfällt und alle eingestellten Versuche werden abgeschlossen.
  Antwort:
- [OFFEN] K02 – Nach einer Simulation zeigen die Checkmarks-Einblendungen und gegebenenfalls der Live-Bestand weiterhin den tatsächlichen Inventarbestand. Die simulierten Rüstungsgegenstände verändern weder die echten Bestände noch die Quest- oder Hideout-Auswertung.
  Antwort:
- [OFFEN] K03 – Nach Rückkehr zu Gear und erneutem Öffnen von AmmoGraph ist ein weiterer Simulationslauf möglich. Beim normalen Beenden bleibt die gespeicherte Konfiguration erhalten.
  Antwort:
