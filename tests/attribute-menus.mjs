import { chromium } from 'playwright';
import assert from 'node:assert/strict';
import { openAttributeMenu, setAttribute } from './attribute-menu-helper.mjs';
import { openSettingsSection } from './settings-helper.mjs';

const url = process.env.AMMOGRAPH_URL || 'http://127.0.0.1:6973/AmmoGraph';
const browser = await chromium.launch({
    executablePath: process.env.CHROME_PATH || 'C:/Program Files/Google/Chrome/Application/chrome.exe',
    headless: true
});
const context = await browser.newContext({ ignoreHTTPSErrors: true, viewport: { width: 1440, height: 900 } });
const page = await context.newPage();
const errors = [];
page.on('pageerror', error => errors.push(error.message));
page.on('console', message => { if (message.type() === 'error') errors.push(message.text()); });

const defaults = ['Damage', 'PenetrationPower', 'InitialSpeed'];
const tip = page.locator('.ag-tooltip');
const menu = scope => page.locator(`[data-attributes="${scope}"]`);
const summary = scope => menu(scope).locator(':scope > summary');
const panel = scope => menu(scope).locator('.ag-menu-panel');
const reset = scope => panel(scope).locator(':scope > button');
const options = axis => page.locator(`#ag-${axis} option`).evaluateAll(es => es.map(e => e.value));
const preferenceModule = '/ammo-graph/preferences.js';
const saved = () => page.evaluate(async path => (await import(path)).load(), preferenceModule);
const ready = () => page.locator('.ag-app[data-ready="true"]').waitFor();
const pressEscape = () => page.keyboard.press('Escape');
async function language(lang) {
    await page.locator('#ag-language').selectOption(lang);
    await page.locator(`.ag-app[lang="${lang}"]`).waitFor();
}

async function focusPoint() {
    const point = page.locator('.ag-point:not([data-id*=","])').first();
    await point.scrollIntoViewIfNeeded();
    await page.locator('.ag-chart').focus();
    await point.focus();
    await tip.waitFor();
    return point;
}

async function assertBounded(locator) {
    await locator.waitFor();
    await page.evaluate(() => new Promise(requestAnimationFrame));
    const box = await locator.boundingBox();
    const viewport = await page.evaluate(() => ({
        width: document.documentElement.clientWidth, height: document.documentElement.clientHeight
    }));
    assert.ok(box.x >= 0 && box.y >= 0 && box.x + box.width <= viewport.width + 1
        && box.y + box.height <= viewport.height + 1, JSON.stringify({ box, viewport }));
}

async function assertTooltipAndMenuVisible() {
    await assertBounded(tip);
    await assertBounded(panel('tooltip'));
    const card = await tip.boundingBox(), dialog = await panel('tooltip').boundingBox();
    assert.ok(card.x + card.width <= dialog.x + 1 || dialog.x + dialog.width <= card.x + 1
        || card.y + card.height <= dialog.y + 1 || dialog.y + dialog.height <= card.y + 1,
    JSON.stringify({ card, dialog }));
}

try {
    await page.goto(url);
    await ready();
    await language('de');
    assert.equal(await summary('axes').innerText(), 'Achsenattribute');
    assert.equal(await summary('details').innerText(), 'Attribute');
    assert.equal(await page.locator('.ag-apply-filter-help').getAttribute('title'),
        'Wählt alle Kaliber aus, die dem aktuellen Suchfilter entsprechen, und hebt die Auswahl aller anderen Kaliber auf.');
    await language('en');
    assert.equal(await summary('axes').innerText(), 'Axis Attributes');
    assert.equal(await summary('details').innerText(), 'Attributes');
    assert.equal(await page.locator('.ag-select-hint').isVisible(), true);
    assert.ok(await menu('axes').evaluate(e => e.previousElementSibling.querySelector('select')?.id === 'ag-y'));
    const icons = await page.locator('.ag-column-picker > summary svg, .ag-attribute-menu > summary svg').evaluateAll(es => es.map(e => e.outerHTML));
    assert.equal(icons.length, 4);
    assert.equal(new Set(icons).size, 1);
    const controls = await page.locator('.ag-attribute-menu > summary').evaluateAll(es => es.map(e => e.getAttribute('aria-controls')));
    assert.equal(new Set(controls).size, 3);
    const filter = page.locator('.ag-apply-filter');
    assert.equal(await filter.isDisabled(), true);
    await page.locator('.ag-sidebar > .ag-input').fill('5.45');
    await page.locator('.ag-apply-filter:enabled').waitFor();
    assert.equal(await page.locator('#ag-apply-filter-hint').textContent(),
        'Selects all calibers matching the current search filter and deselects all other calibers.');
    await page.locator('.ag-sidebar > .ag-input').clear();
    assert.equal(await page.locator('.ag-table-heading .ag-table-tools > input').count(), 1);
    const settings = await openSettingsSection(page, 'view');
    assert.match(await settings.locator('summary').innerText(), /^Display Elements/);
    await settings.locator('#ag-show-details').uncheck();
    await summary('details').waitFor({ state: 'detached' });
    await settings.locator('#ag-show-details').check();
    await summary('details').waitFor();
    await pressEscape();
    console.log('PASS Labels, eye icons, unique links, axis placement, settings visibility, filter help and table search');

    const axes = await openAttributeMenu(page, 'axes');
    const shotsKey = await axes.locator('input[data-attribute^="ShotsToKill"]').first().getAttribute('data-attribute');
    await setAttribute(axes, shotsKey, true);
    for (const axis of ['x', 'y']) assert.deepEqual(await options(axis), [...defaults, shotsKey]);
    await setAttribute(axes, 'Damage', false);
    assert.equal(await page.locator('#ag-x').inputValue(), 'PenetrationPower');
    for (const key of ['PenetrationPower', 'InitialSpeed', shotsKey]) await setAttribute(axes, key, false);
    assert.equal(await page.locator('#ag-x').isDisabled(), true);
    assert.equal(await page.locator('#ag-y').isDisabled(), true);
    assert.equal(await page.locator('.ag-swap').isDisabled(), true);
    assert.equal(await panel('axes').locator('.ag-count').innerText(), '0');
    await pressEscape();
    await openAttributeMenu(page, 'axes');
    assert.equal(await reset('axes').innerText(), 'Default Attributes');
    await reset('axes').click();
    await page.waitForFunction(() => document.querySelectorAll('#ag-x option').length === 3);
    assert.deepEqual(await options('x'), defaults);
    assert.deepEqual(await options('y'), defaults);
    await pressEscape();
    await page.locator('#ag-y').selectOption('InitialSpeed');
    await page.locator('.ag-swap').click();
    await page.waitForFunction(() => document.querySelector('#ag-x')?.value === 'InitialSpeed');
    await page.locator('#ag-x').selectOption('Damage');
    console.log('PASS Shots to Kill, axis fallback, empty list, reset and swap');

    const details = await openAttributeMenu(page, 'details');
    await setAttribute(details, 'AmmoRec', true);
    await pressEscape();
    await page.locator('.ag-ammo-name').first().click();
    await page.locator('[data-detail="AmmoRec"]').waitFor();
    const keptColumns = await saved().then(prefs => prefs.columns);
    const point = await focusPoint();
    assert.equal(await summary('tooltip').innerText(), 'Attributes');
    assert.equal(await tip.getAttribute('role'), 'region');
    await point.press('F2');
    assert.ok(await summary('tooltip').evaluate(e => document.activeElement === e));
    await page.keyboard.press('Enter');
    await assertTooltipAndMenuVisible();
    const group = await tip.getAttribute('data-group');
    const initial = await tip.boundingBox();
    const chartState = () => page.locator('.ag-chart').evaluate(e => [e.dataset.zoom, e.dataset.viewXMin, e.dataset.viewYMin]);
    const chartBefore = await chartState();
    const selectedBefore = await page.locator('tr.is-selected').getAttribute('data-ammo');
    await page.keyboard.press('Tab');
    assert.ok(await panel('tooltip').evaluate(e => e.contains(document.activeElement)));
    await page.keyboard.press('Space');
    await panel('tooltip').locator('.ag-count').filter({ hasText: /^2$/ }).waitFor();
    const tooltip = menu('tooltip');
    await setAttribute(tooltip, 'ArmorDamage', true);
    await tip.locator('[data-tooltip-column="ArmorDamage"]').waitFor();
    await tip.locator('.ag-tooltip-scroll').evaluate(e => e.scrollTop = e.scrollHeight);
    await panel('tooltip').hover();
    await page.mouse.wheel(0, 100);
    const menuBox = await panel('tooltip').boundingBox();
    await page.mouse.move(menuBox.x + 6, menuBox.y + 6);
    await page.mouse.down();
    await page.mouse.move(menuBox.x + 24, menuBox.y + 14, { steps: 4 });
    await page.mouse.up();
    await page.waitForTimeout(230);
    assert.equal(await tip.getAttribute('data-group'), group);
    assert.equal(await tip.isVisible(), true);
    assert.ok(await menu('tooltip').evaluate(e => e.open));
    assert.deepEqual(await chartState(), chartBefore);
    assert.equal(await page.locator('tr.is-selected').getAttribute('data-ammo'), selectedBefore);
    const after = await tip.boundingBox();
    assert.deepEqual([after.x, after.y], [initial.x, initial.y]);
    await assertTooltipAndMenuVisible();
    assert.equal(await page.locator('[data-detail="ArmorDamage"]').count(), 0);
    assert.equal(await page.locator('[data-tooltip-column="AmmoRec"]').count(), 0);
    assert.deepEqual(await options('x'), defaults);
    await page.waitForFunction(async path => (await (await import(path)).load())?.tooltipColumns.includes('ArmorDamage'), preferenceModule);
    assert.deepEqual((await saved()).columns, keptColumns);
    await pressEscape();
    assert.equal(await panel('tooltip').isVisible(), false);
    assert.ok(await tip.isVisible());
    await pressEscape();
    assert.equal(await tip.isVisible(), false);
    await focusPoint();
    await openAttributeMenu(page, 'tooltip');
    await page.locator('.ag-chart-heading h1').click();
    assert.equal(await tip.isVisible(), false);
    assert.equal(await menu('tooltip').evaluate(e => e.open), false);
    await focusPoint();
    await openAttributeMenu(page, 'tooltip');
    const ammoSearch = page.locator('.ag-table-tools > input');
    await ammoSearch.evaluate(input => {
        input.value = 'AmmoGraph-no-match-947231';
        input.dispatchEvent(new Event('input', { bubbles: true }));
    });
    await page.locator('.ag-chart-empty').waitFor();
    assert.equal(await tip.isVisible(), false);
    assert.equal(await menu('tooltip').evaluate(e => e.open), false);
    await ammoSearch.clear();
    await page.locator('.ag-chart').waitFor();
    await page.waitForFunction(async path => (await (await import(path)).load())?.search === '', preferenceModule);
    assert.equal(await page.locator('[data-view-toggle], [data-simulator]').count(), 0);
    console.log('PASS Tooltip pinning, keyboard and pointer input, scrolling, Escape, outside click, filtering and independent preferences');

    // Load the same cookie fields used by earlier releases, with non-catalog order.
    assert.equal(await page.evaluate(async path => {
        const preferences = await import(path);
        const current = preferences.load();
        return preferences.save({ ...current, tooltipColumns: ['InitialSpeed', 'Name', 'Damage'],
            detailColumns: ['PenetrationPower', 'Caliber', 'Damage'],
            xColumns: ['InitialSpeed', 'Damage'], yColumns: ['Damage', 'PenetrationPower'] });
    }, preferenceModule), true);
    await page.reload();
    await ready();
    assert.deepEqual(await options('x'), ['InitialSpeed', 'Damage', 'PenetrationPower']);
    assert.deepEqual(await options('y'), await options('x'));
    await focusPoint();
    const metricOrder = () => tip.locator('.ag-tooltip-metric').evaluateAll(es => es.map(e => e.dataset.tooltipColumn));
    assert.deepEqual(await metricOrder(), ['InitialSpeed', 'Damage']);
    await openAttributeMenu(page, 'tooltip');
    await setAttribute(tooltip, 'PenetrationPower', true);
    assert.deepEqual(await metricOrder(), ['InitialSpeed', 'Damage', 'PenetrationPower']);
    await reset('tooltip').click();
    await page.waitForFunction(order => Array.from(document.querySelectorAll('.ag-tooltip-metric'), e => e.dataset.tooltipColumn).join() === order, defaults.join());
    await pressEscape();
    await pressEscape();
    await page.locator('.ag-details').evaluate(e => e.scrollTop = 0);
    const detailOrder = () => page.locator('.ag-details .ag-primary-values').evaluateAll(es => es.map(e => e.dataset.detail));
    assert.deepEqual(await detailOrder(), ['PenetrationPower', 'Damage']);
    await openAttributeMenu(page, 'details');
    await reset('details').click();
    await page.waitForFunction(order => Array.from(document.querySelectorAll('.ag-details .ag-primary-values'), e => e.dataset.detail).join() === order, defaults.join());
    await pressEscape();
    await page.waitForFunction(async path => {
        const current = (await import(path)).load();
        const defaults = 'Damage,PenetrationPower,InitialSpeed';
        return current?.detailColumns?.join() === defaults && current?.tooltipColumns?.join() === defaults;
    }, preferenceModule);
    assert.equal(await page.evaluate(async path => {
        const preferences = await import(path);
        const current = preferences.load();
        delete current.xColumns;
        delete current.yColumns;
        return preferences.save({ ...current, xAxis: 'AmmoRec' });
    }, preferenceModule), true);
    await page.reload();
    await ready();
    assert.equal(await page.locator('#ag-x').inputValue(), 'AmmoRec');
    assert.ok((await options('y')).includes('AmmoRec'));
    console.log('PASS Ordered legacy cookie restoration, appended choices, defaults and legacy axis migration');

    await page.setViewportSize({ width: 1024, height: 800 });
    await page.locator('.ag-ammo-name').first().click();
    await page.locator('.ag-all-values').click();
    await page.locator('.ag-extra-values').waitFor();
    const detailsPanel = page.locator('.ag-details');
    for (const locale of ['en', 'de', 'fr', 'ru', 'ar', 'ja']) {
        await language(locale);
        await page.locator('.ag-extra-values').waitFor();
        assert.ok(await detailsPanel.evaluate(element => element.scrollHeight > element.clientHeight), locale);
        const layout = await summary('details').evaluate(button => {
            const text = button.querySelector('span');
            const range = document.createRange();
            range.selectNodeContents(text);
            const lines = [...range.getClientRects()];
            const bounds = button.getBoundingClientRect();
            const panel = button.closest('.ag-details');
            return {
                lines: lines.length,
                fits: lines.every(line => line.left >= bounds.left - 1 && line.right <= bounds.right + 1),
                panelOverflow: panel.scrollWidth - panel.clientWidth
            };
        });
        assert.deepEqual(layout, { lines: 1, fits: true, panelOverflow: 0 }, locale);
    }
    await page.locator('.ag-all-values').click();
    await page.locator('.ag-extra-values').waitFor({ state: 'detached' });
    console.log('PASS Full details attribute label fits on one line with a scrollbar in six locales');

    for (const { width, height, lang, theme } of [
        { width: 1440, height: 900, lang: 'en', theme: 'dark' },
        { width: 768, height: 600, lang: 'de', theme: 'light' },
        { width: 360, height: 680, lang: 'ar', theme: 'light' },
        { width: 320, height: 480, lang: 'en', theme: 'dark' }
    ]) {
        await page.setViewportSize({ width, height });
        await page.emulateMedia({ colorScheme: theme });
        await language(lang);
        assert.equal(await page.locator('.ag-app').getAttribute('dir'), lang === 'ar' ? 'rtl' : 'ltr');
        assert.equal(await page.locator('.ag-app').evaluate(e => getComputedStyle(e).colorScheme), theme);
        for (const scope of ['axes', 'details', 'tooltip']) {
            if (scope === 'tooltip') {
                const anchor = await focusPoint();
                await anchor.press('F2');
                await page.keyboard.press('Enter');
            } else await openAttributeMenu(page, scope);
            if (scope === 'tooltip') await assertTooltipAndMenuVisible();
            else await assertBounded(panel(scope));
            await pressEscape();
            if (scope === 'tooltip') await pressEscape();
        }
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    }
    assert.deepEqual(errors, []);
    console.log('PASS Desktop, tablet, narrow mobile, light, dark and RTL rendering without browser errors');
} finally {
    await browser.close();
}
