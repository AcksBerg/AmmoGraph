using System;
using System.Collections.Generic;

namespace AmmoGraph.Client
{
    public sealed class ClientText
    {
        internal const string PlatesOverhaulDiagnosticsKey = "Native.PlatesOverhaulDiagnostics";
        internal const string PlatesOverhaulDiagnosticsMessage = "AmmoGraph does not support Diagnostic Logging from Plates Overhaul. " +
            "Open the F12 menu and turn off Enable Diagnostic Logging in the Debug section of Plates Overhaul.";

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
            [PlatesOverhaulDiagnosticsKey] = new[] { PlatesOverhaulDiagnosticsMessage,
                "AmmoGraph unterstützt die Diagnoseprotokollierung von Plates Overhaul nicht. Öffne das F12-Menü und deaktiviere Enable Diagnostic Logging unter Plates Overhaul im Abschnitt Debug." },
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
            ["Results.Ready"] = new[] { "Ready to run {0} native trials.", "Bereit für {0} native Versuche." },
            ["Results.Progress"] = new[] { "{0} / {1} trials completed · draft edits apply to the next run.", "{0} / {1} Versuchen abgeschlossen · Änderungen gelten für den nächsten Lauf." },
            ["Results.Cancelling"] = new[] { "Cancelling and releasing native resources · {0} / {1} trials completed.", "Abbruch und Freigabe nativer Ressourcen · {0} / {1} Versuchen abgeschlossen." },
            ["Results.Summary"] = new[] { "{0} trials · {1} killed · {2} survived · {3} observed kill probability", "{0} Versuche · {1} getötet · {2} überlebt · {3} beobachtete Tötungswahrscheinlichkeit" },
            ["Results.DeathStats"] = new[] { "Shots to kill · mean {0} · min {1} · max {2}", "Schüsse bis zum Tod · Ø {0} · Min. {1} · Max. {2}" },
            ["Results.PercentAxis"] = new[] { "Penetration / remaining durability (%)", "Durchschlag / verbleibende Haltbarkeit (%)" },
            ["Results.HpAxis"] = new[] { "Damage (HP)", "Schaden (HP)" },
            ["Results.Missing"] = new[] { "—", "—" },
            ["Results.AllTrials"] = new[] { "All trials", "Alle Versuche" },
            ["Results.Trial"] = new[] { "Trial {0}", "Versuch {0}" },
            ["Results.Trials"] = new[] { "Select trial", "Versuch auswählen" },
            ["Results.Shot"] = new[] { "Shot {0} · {1}", "Schuss {0} · {1}" },
            ["Results.ReferenceAmmoStats"] = new[] { "reference", "Referenz" },
            ["Results.UnblockedBody"] = new[] { "unblocked body contact", "ungestoppter Körperkontakt" },
            ["Results.NoUnblockedBody"] = new[] { "no unblocked body contact", "kein ungestoppter Körperkontakt" },
            ["Results.Blunt"] = new[] { "Blunt damage", "Stumpfer Schaden" },
            ["Results.Impact"] = new[] { "Impact damage", "Aufprallschaden" },
            ["Results.Cumulative"] = new[] { "Cumulative damage", "Kumulierter Schaden" },
            ["Results.Penetration"] = new[] { "Penetration chance", "Durchschlagswahrscheinlichkeit" },
            ["Results.Legend"] = new[] { "Legend", "Legende" },
            ["Results.EarliestLethal"] = new[] { "Earliest lethal shot", "Frühester tödlicher Treffer" },
            ["Results.AverageLethal"] = new[] { "Average lethal shot", "Durchschnittlicher tödlicher Treffer" },
            ["Results.LatestLethal"] = new[] { "Latest lethal shot", "Letzter tödlicher Treffer" },
            ["Results.Lethal"] = new[] { "Lethal shot", "Tödlicher Treffer" },
            ["Results.RerunArmor"] = new[] { "Run the simulation again to display verified armor contacts.", "Starte die Simulation erneut, um die tatsächlich getroffenen Schutzkomponenten anzuzeigen." },
            ["Results.RunRequired"] = new[] { "Configuration changed. Run a new simulation to view results.", "Konfiguration geändert. Starte eine neue Simulation, um Ergebnisse zu sehen." },
            ["Results.FiredTrials"] = new[] { "Trials that fired this cartridge", "Versuche mit diesem Schuss" },
            ["Results.OutOf"] = new[] { "{0} of {1}", "{0} von {1}" },
            ["Results.TotalDamage"] = new[] { "Total immediate damage", "Gesamter Sofortschaden" },
            ["Results.ObservedPenetration"] = new[] { "Observed penetration", "Beobachteter Durchschlag" },
            ["Results.RootsSelected"] = new[] { "Primary projectiles selected", "Ausgewählte Primärprojektile" },
            ["Results.AmmoLabels"] = new[] { "Ammunition labels", "Munitionsnamen" },
            ["Results.HideAll"] = new[] { "Hide all", "Alle ausblenden" },
            ["Results.KillAt"] = new[] { "Killed at shot {0}", "Getötet bei Schuss {0}" },
            ["Results.Survived"] = new[] { "Survived", "Überlebt" },
            ["Import.ShowAmmo"] = new[] { "AmmoGraph", "AmmoGraph" },
            ["Import.ShowMagazineCalibers"] = new[] { "AmmoGraph", "AmmoGraph" },
            ["Import.NoCompatibleCalibers"] = new[] { "No compatible calibers are available in the graph catalog. Check the exclusions.", "Im Diagrammkatalog sind keine kompatiblen Kaliber verfügbar. Prüfe die Ausschlüsse." },
            ["Import.Simulator"] = new[] { "Simulator import", "Simulator-Import" },
            ["Import.SourceChanged"] = new[] { "The source item changed. Open its context menu again.", "Das Quellobjekt hat sich geändert. Öffne sein Kontextmenü erneut." },
            ["Import.EmptyMagazine"] = new[] { "This magazine is empty.", "Dieses Magazin ist leer." },
            ["Import.PhysicalOrder"] = new[] { "Imported firing order. Choose a cartridge or preset to replace it with a pattern.", "Importierte Schussfolge. Wähle eine Patrone oder Vorlage, um sie durch ein Muster zu ersetzen." },
            ["Import.EquipmentUnsupported"] = new[] { "This protection has no supported equipment slot.", "Diese Schutzausrüstung hat keinen unterstützten Ausrüstungsplatz." },
            ["Import.EquipmentAmbiguous"] = new[] { "The equipment slot cannot be identified uniquely.", "Der Ausrüstungsplatz ist nicht eindeutig." },
            ["Import.NavigationUnavailable"] = new[] { "AmmoGraph could not open Character from this menu.", "AmmoGraph konnte den Charakter aus diesem Menü nicht öffnen." },
            ["Import.SimulationRunning"] = new[] { "Wait for the current simulation to finish before importing.", "Warte vor dem Import auf das Ende der laufenden Simulation." },
            ["Import.Unsupported"] = new[] { "This item cannot be imported.", "Dieses Objekt kann nicht übernommen werden." },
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
