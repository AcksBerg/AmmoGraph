using System;
using System.Collections.Generic;

namespace AmmoGraph.Client
{
    public sealed class ClientText
    {
        static readonly Dictionary<string,string> Aliases = new Dictionary<string,string>
        {
            ["ge"] = "de", ["cz"] = "cs", ["ch"] = "zh-cn", ["cn"] = "zh-cn", ["jp"] = "ja",
            ["kr"] = "ko", ["po"] = "pt-pt", ["pt"] = "pt-pt", ["tu"] = "tr", ["ro"] = "ro-ro",
            ["th"] = "th-th", ["es"] = "es-es", ["sv-se"] = "sv"
        };
        static readonly Dictionary<string,string[]> Labels = new Dictionary<string,string[]>
        {
            ["Reference.Offline"] = new[] { "Reference data is available after signing in.", "Referenzdaten sind nach der Anmeldung verfügbar." },
            ["Reference.Loading"] = new[] { "Loading AmmoGraph reference data…", "AmmoGraph-Referenzdaten werden geladen…" },
            ["Reference.Ready"] = new[] { "Reference data ready.", "Referenzdaten verfügbar." },
            ["Reference.InterfaceMissing"] = new[] { "The server is missing the AmmoGraph client interface. Install or update the base mod.", "Die AmmoGraph-Clientschnittstelle fehlt. Installiere oder aktualisiere die Server-Mod." },
            ["Reference.Incompatible"] = new[] { "The AmmoGraph server interface version is incompatible.", "Die Version der AmmoGraph-Serverschnittstelle ist inkompatibel." },
            ["Reference.ServerStarting"] = new[] { "The AmmoGraph catalog is still starting.", "Der AmmoGraph-Katalog wird noch geladen." },
            ["Reference.SessionUnavailable"] = new[] { "The SPT session is unavailable or expired.", "Die SPT-Sitzung ist nicht verfügbar oder abgelaufen." },
            ["Reference.InvalidData"] = new[] { "The server returned invalid AmmoGraph reference data.", "Der Server hat ungültige AmmoGraph-Referenzdaten geliefert." },
            ["Reference.TransportFailure"] = new[] { "The AmmoGraph server request failed. Try refreshing.", "Die AmmoGraph-Serveranfrage ist fehlgeschlagen. Aktualisiere die Daten erneut." },
            ["Editor.CatalogLoading"] = new[] { "Loading protective equipment…", "Schutzausrüstung wird geladen…" },
            ["Native.Unavailable"] = new[] { "Native simulation is unavailable in this game context.", "Die native Simulation ist in diesem Spielkontext nicht verfügbar." },
            ["Native.UnsupportedAssembly"] = new[] { "This EFT assembly is incompatible with the native adapter.", "Diese EFT-Assembly ist mit dem nativen Adapter inkompatibel." },
            ["Native.InvalidDraft"] = new[] { "Check the firing order, hit zone, equipment and pellet percentage.", "Prüfe Schussfolge, Trefferzone, Ausrüstung und den Schrotanteil." },
            ["Native.MissingTemplate"] = new[] { "A requested item template is unavailable in the loaded game.", "Eine benötigte Gegenstandsvorlage fehlt im geladenen Spiel." },
            ["Native.Completed"] = new[] { "Native simulation completed.", "Native Simulation abgeschlossen." },
            ["Native.Failed"] = new[] { "Native simulation failed.", "Native Simulation fehlgeschlagen." },
            ["Native.Unsupported"] = new[] { "The native adapter does not support this simulation configuration.", "Diese Konfiguration wird vom nativen Adapter nicht unterstützt." },
            ["Native.Cancelled"] = new[] { "Native simulation cancelled.", "Native Simulation abgebrochen." },
            ["Native.ContextLost"] = new[] { "Native simulation stopped because the game context changed.", "Die native Simulation wurde wegen eines Kontextwechsels beendet." },
            ["Native.ShotsToKill"] = new[] { "Observed shots to kill", "Beobachtete Schüsse bis zum Tod" },
            ["Native.PelletsSelected"] = new[] { "Selected pellets", "Ausgewählte Schrotkugeln" },
            ["Native.PelletsHit"] = new[] { "Pellets with observed contact", "Schrotkugeln mit beobachtetem Treffer" },
            ["Results.Run"] = new[] { "Run simulation", "Simulation starten" },
            ["Results.Cancel"] = new[] { "Cancel simulation", "Simulation abbrechen" },
            ["Results.Configuration"] = new[] { "Configuration", "Konfiguration" },
            ["Results.Title"] = new[] { "Results", "Ergebnisse" },
            ["Results.SelectTarget"] = new[] { "Select a precise point on the Reference Target.", "Wähle einen präzisen Zielpunkt am Referenzziel." },
            ["Results.LoadRounds"] = new[] { "Configure at least one cartridge in the firing order.", "Lege mindestens eine Patrone in der Schussfolge fest." },
            ["Results.Ready"] = new[] { "Ready to run the ten native trials.", "Bereit für zehn native Versuche." },
            ["Results.Progress"] = new[] { "{0} / {1} trials completed · draft edits apply to the next run.", "{0} / {1} Versuchen abgeschlossen · Änderungen gelten für den nächsten Lauf." },
            ["Results.Cancelling"] = new[] { "Cancelling and releasing native resources · {0} / {1} trials completed.", "Abbruch und Freigabe nativer Ressourcen · {0} / {1} Versuchen abgeschlossen." },
            ["Results.Summary"] = new[] { "{0} trials · {1} killed · {2} survived · {3} observed kill probability", "{0} Versuche · {1} getötet · {2} überlebt · {3} beobachtete Tötungswahrscheinlichkeit" },
            ["Results.DeathStats"] = new[] { "Shots to kill · mean {0} · min {1} · max {2}", "Schüsse bis zum Tod · Ø {0} · Min. {1} · Max. {2}" },
            ["Results.Attributes"] = new[] { "Graph attributes", "Diagrammattribute" },
            ["Results.PercentAxis"] = new[] { "Penetration / remaining durability (%)", "Durchschlag / verbleibende Haltbarkeit (%)" },
            ["Results.HpAxis"] = new[] { "Damage (HP)", "Schaden (HP)" },
            ["Results.Cartridges"] = new[] { "Cartridges", "Patronen" },
            ["Results.Inputs"] = new[] { "Run configuration", "Konfiguration des Laufs" },
            ["Results.Missing"] = new[] { "—", "—" },
            ["Results.AllTrials"] = new[] { "All trials", "Alle Versuche" },
            ["Results.Trial"] = new[] { "Trial {0}", "Versuch {0}" },
            ["Results.Trials"] = new[] { "Select trial", "Versuch auswählen" },
            ["Results.UntilDeath"] = new[] { "Until Shot to Kill", "Bis zum tödlichen Schuss" },
            ["Results.NoDeathExtent"] = new[] { "Full magazine · no observed death", "Gesamtes Magazin · kein beobachteter Tod" },
            ["Results.Full"] = new[] { "Full magazine", "Gesamtes Magazin" },
            ["Results.DeathMarker"] = new[] { "Shot to kill {0}", "Tödlicher Schuss {0}" },
            ["Results.Shot"] = new[] { "Shot {0} · {1}", "Schuss {0} · {1}" },
            ["Results.Fired"] = new[] { "Fired in {0} of {1} trials", "Abgefeuert in {0} von {1} Versuchen" },
            ["Results.Stack"] = new[] { "Blunt {0} · impact {1} · total {2}", "Stumpf {0} · Aufprall {1} · Gesamt {2}" },
            ["Results.CumulativeSample"] = new[] { "Cumulative {0} · original cohort of {1}", "Kumuliert {0} · ursprüngliche Gruppe mit {1} Versuchen" },
            ["Results.PenetrationSample"] = new[] { "Penetration {0} · {1} of {2} applicable cartridge outcomes", "Durchschlag {0} · {1} von {2} auswertbaren Patronen" },
            ["Results.TrialPenetration"] = new[] { "Observed penetration · {0}", "Beobachteter Durchschlag · {0}" },
            ["Results.UnblockedBody"] = new[] { "unblocked body contact", "ungestoppter Körperkontakt" },
            ["Results.NoUnblockedBody"] = new[] { "no unblocked body contact", "kein ungestoppter Körperkontakt" },
            ["Results.Projectiles"] = new[] { "Roots selected {0}/{1} · root misses {2} · fragments {3} · contacts {4}", "Primärprojektile gewählt {0}/{1} · Fehlschüsse {2} · Fragmente {3} · Kontakte {4}" },
            ["Results.NoArmorSample"] = new[] { "No condition measurement", "Keine Zustandsmessung" },
            ["Results.Condition"] = new[] { "{0} remaining · {1} absolute · {2} repair-limited max. · {3} original max. · {4} samples", "{0} verbleibend · {1} absolut · {2} Reparaturmaximum · {3} ursprüngliches Maximum · {4} Proben" },
            ["Results.Blunt"] = new[] { "Blunt damage", "Stumpfer Schaden" },
            ["Results.Impact"] = new[] { "Impact damage", "Aufprallschaden" },
            ["Results.Cumulative"] = new[] { "Cumulative damage", "Kumulierter Schaden" },
            ["Results.Penetration"] = new[] { "Penetration chance", "Durchschlagswahrscheinlichkeit" },
            ["Results.Death"] = new[] { "Shot to kill marker", "Marke für tödlichen Schuss" },
            ["Results.AmmoLabels"] = new[] { "Ammunition labels", "Munitionsnamen" },
            ["Results.HideAll"] = new[] { "Hide all", "Alle ausblenden" },
            ["Results.KillAt"] = new[] { "Killed at shot {0}", "Getötet bei Schuss {0}" },
            ["Results.Survived"] = new[] { "Survived", "Überlebt" },
            ["Results.TrialSeed"] = new[] { "Seed {0}", "Seed {0}" },
            ["Results.LoadedDamage"] = new[] { "Loaded damage {0} · total health {1} → {2}", "Geladener Schaden {0} · Gesamtgesundheit {1} → {2}" },
            ["Results.Body"] = new[] { "{0} · {1}", "{0} · {1}" },
            ["Results.Destroyed"] = new[] { "destroyed", "zerstört" },
            ["Results.Projectile"] = new[] { "Projectile {0} · root {1} · parent {2} · {3} {4}", "Projektil {0} · Ursprung {1} · Elternprojektil {2} · {3} {4}" },
            ["Results.Unselected"] = new[] { "unselected", "nicht gewählt" },
            ["Results.Miss"] = new[] { "miss", "Fehlschuss" },
            ["Results.Contact"] = new[] { "contact", "Kontakt" },
            ["Results.ContactDetail"] = new[] { "Contact {0} · {1} · incoming {2} HP · applied {3} HP · {4}", "Kontakt {0} · {1} · eingehend {2} HP · angewandt {3} HP · {4}" },
            ["Results.TargetAlreadyDead"] = new[] { "target already dead", "Ziel bereits tot" },
            ["Results.Fragment"] = new[] { "fragment", "Fragment" },
            ["Results.Stopped"] = new[] { "stopped or deflected", "gestoppt oder abgelenkt" },
            ["Results.Forward"] = new[] { "forward contact", "Vorwärtskontakt" },
            ["Results.Continued"] = new[] { "continued to a later observed contact", "bis zu einem weiteren beobachteten Kontakt fortgesetzt" },
            ["Results.Backward"] = new[] { "reverse contact", "Rückwärtskontakt" },
            ["Results.InputSummary"] = new[] { "{0} · {1} configured cartridges · {2} · pellet hit chance {3} · seed {4}", "{0} · {1} konfigurierte Patronen · {2} · Schrot-Trefferchance {3} · Seed {4}" },
            ["Results.PrecisePoint"] = new[] { "Precise point {0} · local position {1}, {2}, {3}", "Präziser Zielpunkt {0} · lokale Position {1}, {2}, {3}" },
            ["Results.Initial"] = new[] { "Initial condition · {0}", "Ausgangszustand · {0}" },
            ["Results.EquipmentOn"] = new[] { "Equipment toggle enabled", "Ausrüstungsfunktion aktiviert" },
            ["Results.EquipmentOff"] = new[] { "Equipment toggle disabled", "Ausrüstungsfunktion deaktiviert" },
            ["Storage.Ready"] = new[] { "Local AmmoGraph data loaded.", "Lokale AmmoGraph-Daten geladen." },
            ["Storage.Saved"] = new[] { "Local AmmoGraph data saved.", "Lokale AmmoGraph-Daten gespeichert." },
            ["Storage.Recovered"] = new[] { "AmmoGraph loaded a backup of your local data.", "AmmoGraph hat eine Sicherung deiner lokalen Daten geladen." },
            ["Storage.Invalid"] = new[] { "Local AmmoGraph data could not be read. The existing files were preserved.", "Lokale AmmoGraph-Daten konnten nicht gelesen werden. Die vorhandenen Dateien wurden beibehalten." },
            ["Storage.Incompatible"] = new[] { "This local data version requires a compatible AmmoGraph.Client build.", "Diese lokalen Daten benötigen eine kompatible AmmoGraph.Client-Version." },
            ["Storage.WriteFailed"] = new[] { "Local AmmoGraph data could not be saved.", "Lokale AmmoGraph-Daten konnten nicht gespeichert werden." },
            ["Storage.CapacityExceeded"] = new[] { "Local storage is full. Existing presets and results were preserved.", "Der lokale Speicher ist voll. Vorhandene Vorlagen und Ergebnisse wurden beibehalten." }
        };

        readonly ReferenceCatalog reference;
        public string Language { get; }

        public ClientText(string language, ReferenceCatalog reference = null)
        {
            Language = LanguageCode(language);
            this.reference = reference;
        }

        public string this[string key]
        {
            get
            {
                if (Labels.TryGetValue(key, out var labels))
                    return labels[Language == "de" ? 1 : 0];
                if (GraphText.Get(key, Language, out var wording) || EditorText.Get(key, Language, out wording))
                    return wording;
                if (reference != null && reference.Data.Text.TryGetValue(key, out var translated))
                    return translated;
                return key;
            }
        }

        public static string LanguageCode(string language)
        {
            var code = (language ?? "en").Trim().Replace('_', '-').ToLowerInvariant();
            if (code.Length == 0 || code.Length > 24)
                return "en";
            return Aliases.TryGetValue(code, out var canonical) ? canonical : code;
        }
    }
}
