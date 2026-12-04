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
        const int PageSize = 36;
        static readonly string[] Categories =
        {
            "Graph.General", "Graph.AxisAttributes", "Graph.Attributes", "Graph.Columns",
            "Graph.CaliberNames", "Graph.Exclusions"
        };
        readonly GraphUi ui;
        readonly GraphCatalog catalog;
        readonly GraphPreferences preferences;
        readonly ClientText text;
        readonly Action changed;
        readonly ScrollRect content;
        readonly TextMeshProUGUI pageLabel;
        readonly TMP_InputField search;
        readonly Button[] choices;
        readonly Button previous, next;
        int category, page;
        string query = "";

        internal GraphSettings(RectTransform frame, GraphUi ui, GraphCatalog catalog, GraphPreferences preferences,
            ClientText text, Action changed, int category)
        {
            this.ui = ui;
            this.catalog = catalog;
            this.preferences = preferences;
            this.text = text;
            this.changed = changed;
            this.category = category;
            choices = Categories.Select((key, index) =>
            {
                var button = ui.Button(frame, text[key], () => Open(index), 18, false);
                GraphUi.Top(Rect(button), 12, 67 + index * 44, 226, 40);
                return button;
            }).ToArray();
            search = ui.Input(frame, text["Graph.FilterOptions"], value => { query = value; page = 0; Render(); });
            GraphUi.Anchor(Rect(search), 0, 1, 1, 1, 249, -99, -13, -62);
            content = GraphUi.Scroll(frame, "Settings options", false, true);
            GraphUi.Anchor(Rect(content), 0, 0, 1, 1, 249, 57, -13, -111);
            var reset = ui.Button(frame, text["Graph.RestoreDefaults"], Reset, 17);
            GraphUi.Anchor(Rect(reset), 0, 0, 0, 0, 12, 12, 237, 49);
            previous = ui.Button(frame, "‹", () => { if (page > 0) { page--; Render(); } }, 21);
            next = ui.Button(frame, "›", () => { page++; Render(); }, 21);
            GraphUi.Anchor(Rect(previous), 1, 0, 1, 0, -180, 12, -139, 49);
            GraphUi.Anchor(Rect(next), 1, 0, 1, 0, -55, 12, -13, 49);
            pageLabel = ui.Label(frame, size: 15, alignment: TextAlignmentOptions.Center);
            GraphUi.Anchor(pageLabel.rectTransform, 1, 0, 1, 0, -133, 12, -60, 49);
            Render();
        }

        static RectTransform Rect(Component component) => (RectTransform)component.transform;

        void Open(int index)
        {
            category = index;
            query = "";
            search.SetTextWithoutNotify("");
            page = 0;
            Render();
        }

        void Apply(Action edit)
        {
            edit();
            changed();
            Render();
        }

        void Reset()
        {
            Apply(() =>
            {
                var defaults = new GraphPreferences();
                switch (category)
                {
                    case 0:
                        preferences.LabelsVisible = defaults.LabelsVisible;
                        preferences.DynamicAxes = defaults.DynamicAxes;
                        preferences.ShowPellets = defaults.ShowPellets;
                        preferences.TableHeight = defaults.TableHeight;
                        preferences.Viewport = new GraphViewport();
                        break;
                    case 1:
                        preferences.AxisAttributes = defaults.AxisAttributes;
                        preferences.YAxisAttributes = defaults.YAxisAttributes;
                        preferences.XAxis = defaults.XAxis;
                        preferences.YAxis = defaults.YAxis;
                        preferences.Viewport = new GraphViewport();
                        break;
                    case 2:
                        preferences.TooltipAttributes = defaults.TooltipAttributes;
                        preferences.DetailAttributes = defaults.DetailAttributes;
                        break;
                    case 3:
                        preferences.Columns = defaults.Columns;
                        preferences.SortKey = defaults.SortKey;
                        preferences.Descending = defaults.Descending;
                        break;
                    case 4:
                        preferences.PersonalCaliberNames.Clear();
                        break;
                    case 5:
                        preferences.ExcludedCalibers = defaults.ExcludedCalibers;
                        preferences.ExcludedTemplates = defaults.ExcludedTemplates;
                        preferences.IncludedDefaultCalibers = defaults.IncludedDefaultCalibers;
                        preferences.IncludedDefaultTemplates = defaults.IncludedDefaultTemplates;
                        break;
                }
            });
        }

        void Render()
        {
            for (int i = 0; i < choices.Length; i++)
                choices[i].GetComponent<Image>().color = i == category ? GraphUi.Selected : GraphUi.Field;
            foreach (Transform child in content.content)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
            var options = Rows().Where(option => GraphNumbers.Matches(query, option.Search)).ToArray();
            int pages = Math.Max(1, (options.Length + PageSize - 1) / PageSize);
            page = Mathf.Clamp(page, 0, pages - 1);
            pageLabel.text = (page + 1) + " / " + pages;
            previous.interactable = page > 0;
            next.interactable = page + 1 < pages;
            var displayed = options.Skip(page * PageSize).Take(PageSize).ToArray();
            for (int i = 0; i < displayed.Length; i++)
                displayed[i].Build(content.content, i);
            if (displayed.Length == 0)
                GraphUi.Top(ui.Label(content.content, text["Graph.NoMatches"], 18).rectTransform, 8, 8, 430, 38);
            content.content.sizeDelta = new Vector2(0, Math.Max(42, displayed.Length * 43));
            content.verticalNormalizedPosition = 1;
        }

        IEnumerable<SettingRow> Rows()
        {
            switch (category)
            {
                case 0:
                    yield return Toggle("Graph.Labels", preferences.LabelsVisible, () => preferences.LabelsVisible = !preferences.LabelsVisible);
                    yield return Toggle("Graph.AutoScale", preferences.DynamicAxes, () => { preferences.DynamicAxes = !preferences.DynamicAxes; preferences.Viewport = new GraphViewport(); });
                    yield return Toggle("Graph.Pellets", preferences.ShowPellets, () => preferences.ShowPellets = !preferences.ShowPellets);
                    break;
                case 1:
                    var axes = catalog.Axes.Select(metric => metric.Id).ToArray();
                    foreach (var key in axes)
                    {
                        string title = catalog.MetricLabel(key, text);
                        yield return OptionPair(title,
                            "X " + AmmoGraphView.Check(AxisEnabled(preferences.AxisAttributes, key)),
                            "Y " + AmmoGraphView.Check(AxisEnabled(preferences.YAxisAttributes, key)),
                            () => SwitchAxis(true, key, axes), () => SwitchAxis(false, key, axes));
                    }
                    break;
                case 2:
                    var metricKeys = catalog.Reference.Data.Metrics.Select(metric => metric.Id).ToArray();
                    foreach (var key in metricKeys)
                    {
                        string title = catalog.MetricLabel(key, text);
                        string[] tooltips = preferences.TooltipAttributes.Length == 0 ? new[] { preferences.XAxis, preferences.YAxis } : preferences.TooltipAttributes;
                        string[] details = preferences.DetailAttributes.Length == 0 ? GraphCatalog.DefaultDetails.Concat(catalog.Reference.Data.Metrics
                            .Where(metric => metric.Representation == "referenceStk").Select(metric => metric.Id)).ToArray() : preferences.DetailAttributes;
                        yield return OptionPair(title, AmmoGraphView.Check(tooltips.Contains(key)) + text["Graph.Tooltip"],
                            AmmoGraphView.Check(details.Contains(key)) + text["Graph.Details"],
                            () => preferences.TooltipAttributes = Switch(tooltips.Where(metricKeys.Contains), key, true),
                            () => preferences.DetailAttributes = Switch(details.Where(metricKeys.Contains), key, true));
                    }
                    break;
                case 3:
                    foreach (var key in catalog.Columns)
                        yield return Toggle(catalog.MetricLabel(key, text), preferences.Columns.Contains(key), () =>
                        {
                            preferences.Columns = Switch(preferences.Columns.Where(catalog.Columns.Contains), key, true);
                            if (!preferences.Columns.Contains(preferences.SortKey))
                            {
                                preferences.SortKey = preferences.Columns[0];
                                preferences.Descending = false;
                            }
                        }, false);
                    break;
                case 4:
                    foreach (var caliber in catalog.Calibers.GroupBy(group => GraphCatalog.NameKey(group.Id)).Select(group => group.First()))
                        yield return NameRow(caliber);
                    break;
                default:
                    foreach (var caliber in catalog.Calibers)
                    {
                        var ammo = caliber.Ammunition[0];
                        bool hidden = preferences.ExcludedCalibers.Contains(caliber.Id) ||
                            ammo.DefaultCaliberExcluded && !preferences.IncludedDefaultCalibers.Contains(caliber.Id);
                        yield return Toggle(text["Graph.Calibers"] + " · " + catalog.CaliberName(caliber, preferences, text)
                            + (ammo.DefaultCaliberExcluded ? "  ·  " + text["Graph.Default"] : ""), !hidden, () =>
                            SetExcluded(caliber.Id, hidden, ammo.DefaultCaliberExcluded, true), false);
                    }
                    foreach (var ammo in catalog.Reference.Data.Ammunition.Where(entry => entry.Variant != "pellet"))
                    {
                        bool byDefault = ammo.DefaultExclusionReason != null;
                        bool hidden = preferences.ExcludedTemplates.Contains(ammo.TemplateId) ||
                            byDefault && !preferences.IncludedDefaultTemplates.Contains(ammo.TemplateId);
                        string label = ammo.Name + "  ·  " + catalog.CaliberName(ammo, preferences, text) +
                            (byDefault ? "  ·  " + text[ammo.DefaultExclusionReason] : "");
                        yield return Toggle(label, !hidden, () => SetExcluded(ammo.TemplateId, hidden, byDefault, false), false);
                    }
                    break;
            }
        }

        static bool AxisEnabled(string[] enabled, string key) => enabled.Length == 0 || enabled.Contains(key);

        void SwitchAxis(bool xAxis, string key, string[] axes)
        {
            var stored = xAxis ? preferences.AxisAttributes : preferences.YAxisAttributes;
            string[] next = Switch(stored.Length == 0 ? axes : stored.Where(axes.Contains), key, true);
            if (xAxis)
            {
                preferences.AxisAttributes = next;
                if (!next.Contains(preferences.XAxis)) preferences.XAxis = next[0];
            }
            else
            {
                preferences.YAxisAttributes = next;
                if (!next.Contains(preferences.YAxis)) preferences.YAxis = next[0];
            }
            preferences.Viewport = new GraphViewport();
        }

        static string[] Switch(IEnumerable<string> source, string key, bool retainOne)
        {
            var current = source.Distinct().ToArray();
            if (!current.Contains(key)) return current.Concat(new[] { key }).ToArray();
            return retainOne && current.Length == 1 ? current : current.Where(value => value != key).ToArray();
        }

        void SetExcluded(string key, bool currentlyHidden, bool byDefault, bool caliber)
        {
            var exclusions = caliber ? preferences.ExcludedCalibers : preferences.ExcludedTemplates;
            var inclusions = caliber ? preferences.IncludedDefaultCalibers : preferences.IncludedDefaultTemplates;
            exclusions = With(exclusions, key, !currentlyHidden && !byDefault);
            inclusions = With(inclusions, key, currentlyHidden && byDefault);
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

        SettingRow NameRow(GraphCaliber caliber)
        {
            string key = GraphCatalog.NameKey(caliber.Id);
            return new SettingRow(caliber.Name + " " + key, (parent, index) =>
            {
                var row = Row(parent, index);
                GraphUi.Anchor(ui.Label(row, caliber.Name + "  ·  " + key, 17).rectTransform, 0, 0, 0.53f, 1, 7, 0, -5, 0);
                var input = ui.Input(row, text["Graph.Default"], _ => { }, 80);
                GraphUi.Anchor(Rect(input), 0.53f, 0, 1, 1, 0, 0, -6, 0);
                if (preferences.PersonalCaliberNames.TryGetValue(key, out var saved)) input.SetTextWithoutNotify(saved);
                input.onEndEdit.AddListener(value =>
                {
                    string name = value.Trim();
                    if (name == saved || name.Length == 0 && saved == null) return;
                    if (name.Length == 0) preferences.PersonalCaliberNames.Remove(key);
                    else preferences.PersonalCaliberNames[key] = name;
                    saved = name.Length == 0 ? null : name;
                    changed();
                });
            });
        }

        SettingRow Toggle(string key, bool enabled, Action action, bool localize = true)
        {
            string title = localize ? text[key] : key;
            return new SettingRow(title, (parent, index) =>
            {
                var row = Row(parent, index);
                var button = ui.Button(row, AmmoGraphView.Check(enabled) + title, () => Apply(action), 17, false);
                GraphUi.Anchor(Rect(button), 0, 0, 1, 1);
                button.GetComponent<Image>().color = enabled ? GraphUi.Selected : GraphUi.Field;
            });
        }

        SettingRow OptionPair(string title, string left, string right, Action a, Action b)
        {
            return new SettingRow(title, (parent, index) =>
            {
                var row = Row(parent, index);
                GraphUi.Anchor(ui.Label(row, title, 17).rectTransform, 0, 0, 0.62f, 1, 8, 0, -6, 0);
                GraphUi.Anchor(Rect(ui.Button(row, left, () => Apply(a), 16)), 0.62f, 0, 0.81f, 1, 0, 0, -4, 0);
                GraphUi.Anchor(Rect(ui.Button(row, right, () => Apply(b), 16)), 0.81f, 0, 1, 1);
            });
        }

        static RectTransform Row(Transform parent, int index)
        {
            var row = GraphUi.Rect("Setting", parent);
            GraphUi.Anchor(row, 0, 1, 1, 1, 0, -43 * index - 39, 0, -43 * index);
            GraphUi.Paint(row, GraphUi.Panel);
            return row;
        }

        sealed class SettingRow
        {
            internal readonly string Search;
            internal readonly Action<Transform, int> Build;
            internal SettingRow(string search, Action<Transform, int> build) { Search = search; Build = build; }
        }
    }
}
