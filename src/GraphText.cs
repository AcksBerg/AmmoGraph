using System.Collections.Generic;

namespace AmmoGraph.Client
{
    internal static class GraphText
    {
        static readonly Dictionary<string,string[]> Labels = new Dictionary<string,string[]>
        {
            ["Graph.Title"] = new[] { "Ammo Graph", "Munitionsdiagramm" },
            ["Graph.Simulator"] = new[] { "Ballistics Simulator", "Ballistik-Simulator" },
            ["Graph.SimulatorPending"] = new[] { "The native simulator interface is in development.", "Die Oberfläche des nativen Simulators ist in Entwicklung." },
            ["Graph.Settings"] = new[] { "Settings", "Einstellungen" },
            ["Graph.Retry"] = new[] { "Retry reference data", "Referenzdaten neu laden" },
            ["Graph.Columns"] = new[] { "Table columns", "Tabellenspalten" },
            ["Graph.ResetView"] = new[] { "Reset view", "Ansicht zurücksetzen" },
            ["Graph.All"] = new[] { "Select all", "Alle auswählen" },
            ["Graph.Clear"] = new[] { "Clear", "Auswahl leeren" },
            ["Graph.SearchAmmo"] = new[] { "Search ammunition", "Munition suchen" },
            ["Graph.SearchCaliber"] = new[] { "Search calibers", "Kaliber suchen" },
            ["Graph.Calibers"] = new[] { "Calibers", "Kaliber" },
            ["Graph.Pellets"] = new[] { "Show individual pellets", "Einzelne Schrotkugeln" },
            ["Graph.Labels"] = new[] { "Ammunition labels", "Munitionsnamen" },
            ["Graph.Table"] = new[] { "Ammunition table", "Munitionstabelle" },
            ["Graph.Saving"] = new[] { "Saving settings…", "Einstellungen werden gespeichert…" },
            ["Graph.ReferenceExplanation"] = new[] { "Reference Shots to Kill are server statistics. Scroll to zoom, drag to pan, and click a point to select ammunition.", "Referenzwerte für Schüsse bis zum Tod stammen vom Server. Scrollen zoomt, Ziehen verschiebt und ein Klick wählt Munition." },
            ["Graph.ReferenceShort"] = new[] { "Comparison uses AmmoGraph server data.", "Der Vergleich verwendet AmmoGraph-Serverdaten." },
            ["Graph.XAxis"] = new[] { "Horizontal axis", "Horizontale Achse" },
            ["Graph.YAxis"] = new[] { "Vertical axis", "Vertikale Achse" },
            ["Graph.Only"] = new[] { "Only", "Nur" },
            ["Graph.NoMetrics"] = new[] { "No matching ammunition has both selected metric values.", "Keine passende Munition hat Werte für beide ausgewählten Achsen." },
            ["Graph.NoCalibers"] = new[] { "Select at least one caliber to show ammunition.", "Wähle mindestens ein Kaliber, um Munition anzuzeigen." },
            ["Graph.Hidden"] = new[] { "The selected calibers are hidden by exclusions or pellet visibility.", "Die ausgewählten Kaliber sind durch Ausschlüsse oder die Schrotanzeige ausgeblendet." },
            ["Graph.NoMatches"] = new[] { "No matching ammunition or options.", "Keine passende Munition oder Optionen gefunden." },
            ["Graph.Overlap"] = new[] { "Choose ammunition at this point", "Munition an diesem Punkt auswählen" },
            ["Graph.NavigationMissing"] = new[] { "The requested ammunition is missing from this reference dataset.", "Die angeforderte Munition fehlt in diesem Referenzdatensatz." },
            ["Graph.TemporaryReveal"] = new[] { "Temporarily showing requested ammunition. Your exclusions are preserved.", "Die angeforderte Munition wird vorübergehend angezeigt. Deine Ausschlüsse bleiben erhalten." },
            ["Graph.GroupHint"] = new[] { "{0} overlapping points", "{0} überlappende Punkte" },
            ["Graph.SelectAmmo"] = new[] { "Select ammunition", "Munition auswählen" },
            ["Graph.ProjectileCount"] = new[] { "{0} projectiles", "{0} Projektile" },
            ["Graph.Unpin"] = new[] { "Unpin comparison", "Vergleich lösen" },
            ["Graph.Pin"] = new[] { "Pin for comparison", "Zum Vergleich anheften" },
            ["Graph.Pinned"] = new[] { "Comparing with", "Vergleich mit" },
            ["Graph.Local.Unavailable"] = new[] { "Effective client values unavailable.", "Effektive Clientwerte sind nicht verfügbar." },
            ["Graph.Local.Missing"] = new[] { "Template missing in this client.", "Die Vorlage fehlt in diesem Client." },
            ["Graph.Local.Compatible"] = new[] { "The checked client properties agree.", "Die geprüften Clientwerte stimmen überein." },
            ["Graph.Local.Different"] = new[] { "Effective client values differ for", "Effektive Clientwerte weichen ab bei" },
            ["Graph.EffectiveValues"] = new[] { "Effective EFT client values", "Effektive Werte im EFT-Client" },
            ["Graph.PerProjectile"] = new[] { "per projectile", "pro Projektil" },
            ["Graph.FailedStk"] = new[] { "Failed", "Fehlgeschlagen" },
            ["Graph.Close"] = new[] { "Close", "Schließen" },
            ["Graph.General"] = new[] { "Graph view", "Diagrammansicht" },
            ["Graph.AxisAttributes"] = new[] { "Graph axes", "Diagrammachsen" },
            ["Graph.Attributes"] = new[] { "Tooltip and details", "Tooltip und Details" },
            ["Graph.CaliberNames"] = new[] { "Personal caliber names", "Eigene Kalibernamen" },
            ["Graph.ExcludedCalibers"] = new[] { "Excluded calibers", "Ausgeschlossene Kaliber" },
            ["Graph.ExcludedAmmunition"] = new[] { "Excluded ammunition", "Ausgeschlossene Munition" },
            ["Graph.ExcludedMagazines"] = new[] { "Magazine exclusions", "Magazinausschlüsse" },
            ["Graph.ShowAll"] = new[] { "Show all", "Alle anzeigen" },
            ["Graph.ResetName"] = new[] { "Reset", "Zurücksetzen" },
            ["Graph.Exclusions"] = new[] { "Exclusions", "Ausschlüsse" },
            ["Graph.FilterOptions"] = new[] { "Filter options", "Optionen filtern" },
            ["Graph.RestoreCategory"] = new[] { "Restore selected category defaults", "Ausgewählte Kategorie zurücksetzen" },
            ["Graph.RestoreDefaults"] = new[] { "Restore defaults", "Alles zurücksetzen" },
            ["Graph.ConfirmRestoreDefaults"] = new[] { "Restore defaults for all settings categories?", "Alle Einstellungskategorien zurücksetzen?" },
            ["Graph.AutoScale"] = new[] { "Scale to visible ammunition", "Auf sichtbare Munition skalieren" },
            ["Graph.Tooltip"] = new[] { "Tooltip", "Tooltip" },
            ["Graph.Details"] = new[] { "Details", "Details" },
            ["Graph.Default"] = new[] { "Default", "Standard" }
        };

        internal static bool Get(string key, string language, out string value)
        {
            if (Labels.TryGetValue(key, out var pair))
            {
                value = pair[language == "de" ? 1 : 0];
                return true;
            }
            value = null;
            return false;
        }
    }
}
