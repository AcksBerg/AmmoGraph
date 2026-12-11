# Interface tour

[Project overview](../README.md) · [Usage](usage.md) · [Developer guide](development.md)

These screenshots were recreated on 2026-11-16 from the live SPT server running AmmoGraph 0.25.5, using separate temporary browser contexts. They show the English interface in the dark theme, with both themes shown for the header. Available ammunition, values, and calibers depend on the installed mods. See [documentation maintenance](testing.md#updating-screenshots) to regenerate all 19 images.

## Overview

The header uses the original AmmoGraph logo on a white badge. Its border and shadow separate it from both theme backgrounds while keeping the black lettering and colored points visible.

![AmmoGraph header in the light theme, showing the logo on a bordered white badge](images/header-light.png)

![AmmoGraph header in the dark theme, showing the same logo on a white badge](images/header-dark.png)

In the code: the logo is served from [wwwroot/AmmoGraph.png](../wwwroot/AmmoGraph.png), displayed by [AmmoGraphPage](../Web/AmmoGraphPage.razor), and styled by `.ag-brand-mark` in [graph.css](../wwwroot/graph.css).

![Desktop view with header, caliber list, axis selectors, chart, selected ammunition, and the start of the comparison table](images/overview.png)

Language selection, settings, and the theme toggle are at the top. Choose calibers on the left, compare points in the center, and inspect a selected cartridge on the right. The table sits below the chart.

In the code, [AmmoGraphPage.razor](../Web/AmmoGraphPage.razor) assembles these sections. [GraphLayout.razor](../Web/GraphLayout.razor) supplies the page layout, and [graph.css](../wwwroot/graph.css) controls its sizing and appearance.

## Caliber filter

<img src="images/caliber-filter.png" alt="Caliber search, All/None controls, and a caliber list with symbols and checkboxes" width="280">

A checked box activates a caliber. Search narrows the displayed list; **Apply filter** makes the matches the new selection. Colors and symbols connect the list to the chart and table.

In the code: `SearchedCalibers`, `Toggle`, and `ApplyCaliberFilter` in [AmmoGraphPage](../Web/AmmoGraphPage.razor), with search rules in [AmmoSearch](../Core/AmmoSearch.cs).

## Chart and selected ammunition

![Scatter plot with a highlighted reference cartridge and its statistics in the right-hand details panel](images/chart-details.png)

Each point represents at least one ammunition variant. Hovering a grouped point fans its cartridges out in a circle, with dashed connectors to their original shared position. Larger groups use several rings. Click an individual symbol to pin that cartridge as the comparison reference; hovering it shows its own tooltip and comparison values. The fan closes when you leave it, press Escape, or navigate the chart. Keyboard focus also opens it. Use the mouse wheel to zoom and drag to pan.

In the code: SVG fan members and `Select` in [AmmoGraphPage](../Web/AmmoGraphPage.razor), fan positioning and interaction in [spiderfy.js](../wwwroot/spiderfy.js), comparisons in [AmmoComparison](../Core/AmmoComparison.cs), local navigation in [navigation.js](../wwwroot/navigation.js), and detail values in [ComparedValue](../Web/ComparedValue.razor).

## Comparison table

![Table with ammunition names, calibers, damage, penetration, velocity, and differences from the selected reference](images/comparison-table.png)

Numeric cells show the cartridge's value and, when a reference is selected, its difference from that reference. Search filters both the table and chart while the table is visible. The labeled eye button opens column selection; table headers control sorting. Use the handle below the table or its height slider to adjust the scroll region.

In the code: `VisibleItems`, `OrderedColumns`, and `SortItems` in [AmmoGraphPage](../Web/AmmoGraphPage.razor), numeric cells in [TableValue](../Web/TableValue.razor), and column selection in [ColumnPicker](../Web/ColumnPicker.razor).

## Shots to Kill

Add **Shots to Kill · Armor Class N** in **Axis Attributes**, then select it in either axis dropdown. The table has its own column picker. Classes reflect eligible loaded armor data; class 10 is excluded.

![Axis Attributes checkbox menu showing the reference-armor Shots to Kill metrics](images/shots-to-kill-attributes.png)

![Shots to Kill against armor class 6 on the horizontal axis, with damage on the vertical axis and the selected cartridge's result in the details panel](images/shots-to-kill-graph.png)

Lower shot counts are better. Only successful numeric results receive coordinates on an axis using Shots to Kill. The table keeps capped results as **100+**, without an additional graph notice. Such comparisons show direction without a numeric difference.

![Table sorted by armor-class-6 Shots to Kill, showing capped 100+ results and comparisons with a successful reference cartridge](images/shots-to-kill-table.png)

These are fixed reference calculations against an 85 HP chest target, separate from the interactive magazine settings. See [Shots to Kill](shots-to-kill.md) for averaging, success thresholds and the fixed buckshot assumptions.

In the code: [ShotsToKillEvaluation](../Core/ShotsToKill.cs) prepares and attaches results; [AmmoComparison](../Core/AmmoComparison.cs), [TableValue](../Web/TableValue.razor), and [ComparedValue](../Web/ComparedValue.razor) handle ordering and display.

## View settings

![Settings showing visibility controls for the filter sidebar, table, and selected ammunition](images/view-settings.png)

Use **Display Elements** to show or hide the filter sidebar, table, and selected-ammunition panel. The remaining sections use the available space.

In the code: [ExclusionEditor](../Web/ExclusionEditor.razor) and the view toggles in [AmmoGraphPage](../Web/AmmoGraphPage.razor).

## Attribute menus

![Axis Attributes menu open beside the X- and Y-axis selectors](images/attribute-menus.png)

![Ammunition tooltip with its Attributes menu open](images/tooltip-attributes.png)

**Axis Attributes** follows the Y-axis selector. **Attributes** appears beside the selected-ammunition heading and at the top of each tooltip. All three menus use the same eye icon, checkbox grid, count and reset layout as the **Columns** menu. The tooltip keeps the active cartridge visible while its menu is open. The menu sits beside the card when space allows and moves above or below it at narrower widths.

Each menu updates its own ordered list. New selections appear last, and **Default Attributes** restores damage, penetration and velocity. The [AttributeMenu component](../Web/AttributeMenu.razor) sends each change to the page’s `SetAttributes` callback.

## Personal caliber names

![Caliber name editor with a loaded caliber selector, display name input, and personal save and reset actions](images/caliber-names.png)

Visitors can assign their own display names here. **Delete name** suppresses the selected mapping in this browser. **Restore defaults** clears personal name changes and suppressions. The server file is preserved.

In the code: [CaliberNameEditor](../Web/CaliberNameEditor.razor), `SavePersonalName` and `EffectiveCaliberNames` in [AmmoGraphPage](../Web/AmmoGraphPage.razor), and overrides in [CaliberNameMap](../Core/CaliberNameMap.cs).

## Hide calibers and ammunition

![Personal caliber and ammunition exclusions with separate lists and reset actions](images/exclusions.png)

In these lists, a checked box means hidden. Entries hidden by default remain available and can be made visible again. The settings belong to the current browser.

In the code: [ExclusionEditor](../Web/ExclusionEditor.razor), exclusion state in [AmmoGraphPage](../Web/AmmoGraphPage.razor), and server defaults in [DefaultExclusions](../Core/DefaultExclusions.cs).

See the [native Ballistics Simulator](../README.md#use-ammograph) for customizable virtual equipment and magazine trials. The website continues to provide [reference Shots to Kill](shots-to-kill.md).
