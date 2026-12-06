using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AmmoGraph.Client
{
    internal sealed class GraphSettings
    {
        const int General = 0, Axes = 1, Tooltips = 2, Details = 3, Names = 5, Calibers = 6, Ammunition = 7;
        internal const int Columns = 4, MagazineExclusions = 8;
        static readonly string[] Categories =
        {
            "Graph.General", "Graph.AxisAttributes", "Graph.Tooltip", "Graph.Details", "Graph.Columns",
            "Graph.CaliberNames", "Graph.ExcludedCalibers", "Graph.ExcludedAmmunition", "Graph.ExcludedMagazines"
        };
        readonly GraphUi ui;
        readonly ClientApplication application;
        readonly GraphPreferences preferences;
        readonly Action changed;
        readonly ContinuousRows rows;
        readonly CanvasGroup optionsRegion;
        readonly TMP_InputField search;
        readonly TMP_Text unavailable;
        readonly Button[] choices;
        readonly Button reset, resetAll, showAll;
        readonly RectTransform frame;
        RectTransform confirmation;
        readonly string[] queries = new string[Categories.Length];
        readonly float[] offsets = new float[Categories.Length];
        GraphCatalog catalog;
        ClientText text;
        int category;

        internal GraphSettings(RectTransform frame, GraphUi ui, ClientApplication application, GraphCatalog catalog,
            GraphPreferences preferences, ClientText text, Action changed, int category)
        {
            this.frame = frame;
            this.ui = ui;
            this.application = application;
            this.catalog = catalog;
            this.preferences = preferences;
            this.text = text;
            this.changed = changed;
            this.category = category;
            choices = Categories.Select((key, index) =>
            {
                var button = ui.Button(frame, text[key], () => Open(index), 18, false);
                GraphUi.Top(Rect(button), 12, 64 + index * 45, 237, 40);
                return button;
            }).ToArray();
            search = ui.Input(frame, text["Graph.FilterOptions"], value => { queries[this.category] = value; Render(false); });
            GraphUi.Anchor(Rect(search), 0, 1, 1, 1, 263, -99, -13, -62);
            var content = GraphUi.Scroll(frame, "Settings options", false, true);
            GraphUi.Anchor(Rect(content), 0, 0, 1, 1, 263, 45, -13, -105);
            optionsRegion = content.gameObject.AddComponent<CanvasGroup>();
            rows = ContinuousRows.Attach(content, 43);
            unavailable = ui.Label(frame, size: 18);
            unavailable.enableWordWrapping = true;
            GraphUi.Anchor(unavailable.rectTransform, 0, 1, 1, 1, 271, -182, -21, -115);
            reset = ui.Button(frame, text["Graph.RestoreCategory"], () => Apply(() => Reset(category)), 15);
            GraphUi.Anchor(Rect(reset), 0, 0, .39f, 0, 12, 6, -7, 37);
            resetAll = ui.Button(frame, text["Graph.RestoreDefaults"], ConfirmReset, 15);
            GraphUi.Anchor(Rect(resetAll), .39f, 0, .64f, 0, 0, 6, -7, 37);
            showAll = ui.Button(frame, text["Graph.ShowAll"], ShowAll, 15);
            GraphUi.Anchor(Rect(showAll), .64f, 0, .87f, 0, 0, 6, -7, 37);
            Render(false);
        }

        static RectTransform Rect(Component component) => (RectTransform)component.transform;
        static void Caption(Button button, string value) => button.GetComponentInChildren<TMP_Text>().text = value;

        internal void UpdateSources(GraphCatalog source, ClientText locale)
        {
            if (source == catalog && locale.Language == text.Language) return;
            bool previouslyAvailable = Available;
            if (previouslyAvailable) offsets[category] = rows.Offset;
            catalog = source;
            text = locale;
            for (int i = 0; i < choices.Length; i++) Caption(choices[i], text[Categories[i]]);
            Caption(reset, text["Graph.RestoreCategory"]);
            Caption(resetAll, text["Graph.RestoreDefaults"]);
            Caption(showAll, text["Graph.ShowAll"]);
            ((TMP_Text)search.placeholder).text = text["Graph.FilterOptions"];
            Render(previouslyAvailable, previouslyAvailable ? (float?)null : offsets[category]);
        }

        void Open(int index)
        {
            if (category == index) return;
            if (Available) offsets[category] = rows.Offset;
            category = index;
            search.SetTextWithoutNotify(queries[index] ?? "");
            Render(false, offsets[index]);
        }

        void Apply(Action edit)
        {
            edit();
            changed();
            Render();
        }

        void ConfirmReset()
        {
            if (confirmation != null) return;
            confirmation = GraphUi.Rect("Confirm settings reset", frame);
            GraphUi.Anchor(confirmation, 0, 0, 1, 1);
            GraphUi.Glass(confirmation);
            var panel = GraphUi.Rect("Restore defaults dialog", confirmation);
            GraphUi.Anchor(panel, .22f, .34f, .78f, .66f);
            GraphUi.Paint(panel, GraphUi.Panel, true);
            var message = ui.Label(panel, text["Graph.ConfirmRestoreDefaults"], 18, TextAlignmentOptions.Center);
            message.enableWordWrapping = true;
            GraphUi.Anchor(message.rectTransform, 0, .28f, 1, 1, 16, 5, -16, -5);
            var cancel = ui.Button(panel, text["Editor.Cancel"], CloseConfirmation);
            var confirm = ui.Button(panel, text["Graph.RestoreDefaults"], () =>
            {
                CloseConfirmation();
                Apply(() =>
                {
                    for (int i = 0; i < Categories.Length; i++) Reset(i);
                });
            });
            GraphUi.Anchor(Rect(cancel), 0, 0, .5f, .28f, 8, 8, -4, 0);
            GraphUi.Anchor(Rect(confirm), .5f, 0, 1, .28f, 4, 8, -8, 0);
        }

        void CloseConfirmation()
        {
            confirmation.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(confirmation.gameObject);
            confirmation = null;
        }

        void Reset(int index)
        {
            var defaults = new GraphPreferences();
            switch (index)
            {
                case General:
                    preferences.LabelsVisible = defaults.LabelsVisible;
                    preferences.DynamicAxes = defaults.DynamicAxes;
                    preferences.ShowPellets = defaults.ShowPellets;
                    preferences.TableHeight = defaults.TableHeight;
                    preferences.TableWidth = defaults.TableWidth;
                    preferences.Viewport = new GraphViewport();
                    break;
                case Axes:
                    preferences.AxisAttributes = defaults.AxisAttributes;
                    preferences.XAxis = defaults.XAxis;
                    preferences.YAxis = defaults.YAxis;
                    preferences.Viewport = new GraphViewport();
                    break;
                case Tooltips: preferences.TooltipAttributes = defaults.TooltipAttributes; break;
                case Details: preferences.DetailAttributes = defaults.DetailAttributes; break;
                case Columns:
                    preferences.Columns = defaults.Columns;
                    preferences.SortKey = defaults.SortKey;
                    preferences.Descending = defaults.Descending;
                    break;
                case Names: preferences.PersonalCaliberNames.Clear(); break;
                case Calibers:
                    preferences.ExcludedCalibers = defaults.ExcludedCalibers;
                    preferences.IncludedDefaultCalibers = defaults.IncludedDefaultCalibers;
                    break;
                case Ammunition:
                    preferences.ExcludedTemplates = defaults.ExcludedTemplates;
                    preferences.IncludedDefaultTemplates = defaults.IncludedDefaultTemplates;
                    break;
                case MagazineExclusions: preferences.ExcludedMagazines = defaults.ExcludedMagazines; break;
            }
        }

        void ShowAll()
        {
            Apply(() =>
            {
                if (category == MagazineExclusions) preferences.ExcludedMagazines = Array.Empty<string>();
                if (category == Calibers)
                {
                    preferences.ExcludedCalibers = Array.Empty<string>();
                    preferences.IncludedDefaultCalibers = catalog.Reference.Data.Ammunition
                        .Where(entry => entry.DefaultCaliberExcluded).Select(entry => entry.CaliberId).Distinct(StringComparer.Ordinal).ToArray();
                }
                if (category == Ammunition)
                {
                    preferences.ExcludedTemplates = Array.Empty<string>();
                    preferences.IncludedDefaultTemplates = catalog.Reference.Data.Ammunition
                        .Where(entry => entry.DefaultExclusionReason != null).Select(entry => entry.TemplateId).Distinct(StringComparer.Ordinal).ToArray();
                }
            });
        }

        bool Available => category == MagazineExclusions ? application.NativeAvailabilityIssue == null :
            category == General || catalog != null;

        void Render(bool preserve = true, float? offset = null)
        {
            for (int i = 0; i < choices.Length; i++)
                choices[i].GetComponent<Image>().color = i == category ? GraphUi.Selected : GraphUi.Field;
            bool available = Available;
            optionsRegion.alpha = available ? 1 : 0;
            optionsRegion.blocksRaycasts = available;
            optionsRegion.interactable = available;
            var options = available ? Options().Where(option =>
                GraphNumbers.Matches(queries[category] ?? "", option.Search)).Select(option => option.Row).ToArray() : Array.Empty<ContinuousRows.Entry>();
            rows.Set(options, preserve, offset);
            unavailable.text = available ? (options.Length == 0 ? text["Graph.NoMatches"] : "") :
                category == MagazineExclusions ? text[application.NativeAvailabilityIssue] : text["Reference." + application.Reference.Status];
            reset.interactable = available;
            showAll.gameObject.SetActive(category >= Calibers);
            showAll.interactable = available;
        }

        IEnumerable<Option> Options()
        {
            if (category == General)
            {
                yield return Toggle("labels", text["Graph.Labels"], preferences.LabelsVisible, () => preferences.LabelsVisible = !preferences.LabelsVisible);
                yield return Toggle("scale", text["Graph.AutoScale"], preferences.DynamicAxes, () =>
                {
                    preferences.DynamicAxes = !preferences.DynamicAxes;
                    preferences.Viewport = new GraphViewport();
                });
                yield return Toggle("pellets", text["Graph.Pellets"], preferences.ShowPellets, () => preferences.ShowPellets = !preferences.ShowPellets);
            }
            else if (category == Axes)
            {
                var axes = catalog.Axes.Select(metric => metric.Id).ToArray();
                var stored = preferences.AxisAttributes.Intersect(axes).ToArray();
                var enabled = stored.Length > 0 ? stored : axes;
                foreach (var key in axes)
                    yield return Toggle(key, catalog.MetricLabel(key, text), enabled.Contains(key), () =>
                    {
                        var next = Switch(enabled, key);
                        preferences.AxisAttributes = next.Length == axes.Length ? Array.Empty<string>() : next;
                        if (!next.Contains(preferences.XAxis)) preferences.XAxis = next[0];
                        if (!next.Contains(preferences.YAxis)) preferences.YAxis = next[0];
                        preferences.Viewport = new GraphViewport();
                    }, enabled.Length > 1 || !enabled.Contains(key));
            }
            else if (category == Tooltips || category == Details)
            {
                bool tooltip = category == Tooltips;
                var keys = catalog.Reference.Data.Metrics.Select(metric => metric.Id).ToArray();
                string[] configured = tooltip ? preferences.TooltipAttributes : preferences.DetailAttributes;
                var defaults = tooltip ? new[] { preferences.XAxis, preferences.YAxis } : GraphCatalog.DefaultDetails.Concat(
                    catalog.Reference.Data.Metrics.Where(metric => metric.Representation == "referenceStk").Select(metric => metric.Id));
                var enabled = (configured.Length == 0 ? defaults : configured).Intersect(keys).Distinct().ToArray();
                foreach (var key in keys)
                    yield return Toggle(key, catalog.MetricLabel(key, text), enabled.Contains(key), () =>
                    {
                        if (tooltip) preferences.TooltipAttributes = Switch(enabled, key);
                        else preferences.DetailAttributes = Switch(enabled, key);
                    }, enabled.Length > 1 || !enabled.Contains(key));
            }
            else if (category == Columns)
            {
                foreach (var key in catalog.Columns)
                    yield return Toggle(key, catalog.MetricLabel(key, text), preferences.Columns.Contains(key), () =>
                    {
                        preferences.Columns = Switch(preferences.Columns.Where(catalog.Columns.Contains), key);
                        if (!preferences.Columns.Contains(preferences.SortKey))
                        {
                            preferences.SortKey = preferences.Columns[0];
                            preferences.Descending = false;
                        }
                    }, preferences.Columns.Length > 1 || !preferences.Columns.Contains(key));
            }
            else if (category == Names)
            {
                foreach (var caliber in catalog.Calibers.GroupBy(group => GraphCatalog.NameKey(group.Id))
                    .Select(group => group.OrderBy(item => item.Ammunition[0].Variant == "cartridge" ? 0 :
                        item.Ammunition[0].Variant == "load" ? 1 : 2).First()))
                    yield return NameRow(caliber);
            }
            else if (category == MagazineExclusions)
            {
                var excluded = new HashSet<string>(preferences.ExcludedMagazines, StringComparer.Ordinal);
                foreach (var magazine in application.GetEditorData().Magazines().OrderByDescending(item => excluded.Contains(item.Id)))
                    yield return Toggle(magazine.Id, magazine.Name, excluded.Contains(magazine.Id),
                        () => preferences.ExcludedMagazines = With(preferences.ExcludedMagazines, magazine.Id, !excluded.Contains(magazine.Id)));
            }
            else
            {
                var selection = catalog.Selector(preferences);
                if (category == Calibers)
                {
                    foreach (var caliber in catalog.Calibers.OrderByDescending(item => selection.CaliberExcluded(item.Ammunition[0])))
                    {
                        var item = caliber.Ammunition[0];
                        bool hidden = selection.CaliberExcluded(item);
                        yield return Toggle(caliber.Id, catalog.CaliberName(caliber, preferences, text), hidden,
                            () => Exclude(caliber.Id, hidden, item.DefaultCaliberExcluded, true));
                    }
                }
                else
                {
                    var items = catalog.Reference.Data.Ammunition.GroupBy(item => item.TemplateId)
                        .Select(group => group.FirstOrDefault(item => item.Variant != "pellet") ?? group.First());
                    foreach (var item in items.OrderByDescending(selection.AmmoExcluded).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
                    {
                        bool hidden = selection.AmmoExcluded(item);
                        yield return Toggle(item.TemplateId, item.Name + " · " + catalog.CaliberName(item, preferences, text),
                            hidden, () => Exclude(item.TemplateId, hidden, item.DefaultExclusionReason != null, false));
                    }
                }
            }
        }

        static string[] Switch(IEnumerable<string> source, string key)
        {
            var current = source.Distinct().ToArray();
            if (!current.Contains(key)) return current.Concat(new[] { key }).ToArray();
            return current.Length == 1 ? current : current.Where(value => value != key).ToArray();
        }

        void Exclude(string key, bool hidden, bool byDefault, bool caliber)
        {
            var exclusions = caliber ? preferences.ExcludedCalibers : preferences.ExcludedTemplates;
            var inclusions = caliber ? preferences.IncludedDefaultCalibers : preferences.IncludedDefaultTemplates;
            exclusions = With(exclusions, key, !hidden && !byDefault);
            inclusions = With(inclusions, key, hidden && byDefault);
            if (caliber)
            {
                preferences.ExcludedCalibers = exclusions;
                preferences.IncludedDefaultCalibers = inclusions;
            }
            else
            {
                preferences.ExcludedTemplates = exclusions;
                preferences.IncludedDefaultTemplates = inclusions;
            }
        }

        static string[] With(string[] values, string id, bool included) => included
            ? values.Concat(new[] { id }).Distinct(StringComparer.Ordinal).ToArray()
            : values.Where(value => value != id).ToArray();

        Option NameRow(GraphCaliber caliber)
        {
            string key = GraphCatalog.NameKey(caliber.Id);
            string standard = catalog.CaliberName(caliber, new GraphPreferences(), text);
            preferences.PersonalCaliberNames.TryGetValue(key, out var alias);
            return new Option(key, standard + " " + key + " " + alias, parent =>
            {
                GraphUi.Anchor(ui.Label(parent, key, 17).rectTransform, 0, 0, .28f, 1, 8, 0, -6, 0);
                var input = ui.Input(parent, standard, _ => { }, 80);
                GraphUi.Anchor(Rect(input), .28f, 0, .83f, 1, 0, 0, -4, 0);
                input.SetTextWithoutNotify(alias ?? "");
                var restore = ui.Button(parent, text["Graph.ResetName"], () =>
                {
                    if (!preferences.PersonalCaliberNames.ContainsKey(key)) return;
                    Apply(() => preferences.PersonalCaliberNames.Remove(key));
                }, 16);
                GraphUi.Anchor(Rect(restore), .83f, 0, 1, 1);
                input.onEndEdit.AddListener(value =>
                {
                    var name = value.Trim();
                    preferences.PersonalCaliberNames.TryGetValue(key, out var saved);
                    if ((saved ?? "") == name || !frame.gameObject.activeInHierarchy) return;
                    if (name.Length == 0) preferences.PersonalCaliberNames.Remove(key);
                    else preferences.PersonalCaliberNames[key] = name;
                    changed();
                    // TMP is still dispatching the end-edit event. Rebind on the next row update.
                    rows.RefreshAfterInput(() => Render());
                });
            });
        }

        Option Toggle(string key, string title, bool enabled, Action action, bool canChange = true) =>
            new Option(key, title + " " + key, row =>
            {
                var button = ui.Button(row, AmmoGraphView.Check(enabled) + title, () => Apply(action), 17, false);
                GraphUi.Anchor(Rect(button), 0, 0, 1, 1);
                button.GetComponent<Image>().color = enabled ? GraphUi.Selected : GraphUi.Field;
                button.interactable = canChange;
            });

        sealed class Option
        {
            internal readonly string Search;
            internal readonly ContinuousRows.Entry Row;
            internal Option(string key, string search, Action<RectTransform> draw)
            { Search = search; Row = new ContinuousRows.Entry(key, draw); }
        }
    }
}
