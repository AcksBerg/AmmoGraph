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
