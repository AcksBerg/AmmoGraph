import { chromium } from 'playwright';
import assert from 'node:assert/strict';
import { mkdir, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { openSettingsSection } from './settings-helper.mjs';

const browser = await chromium.launch({ executablePath: process.env.CHROME_PATH || 'C:/Program Files/Google/Chrome/Application/chrome.exe', headless: true });
const context = await browser.newContext({ viewport: { width: 1600, height: 1100 }, colorScheme: 'dark', ignoreHTTPSErrors: true });
const page = await context.newPage();
const errors = [], passed = [];
const artifacts = fileURLToPath(new URL('../artifacts/', import.meta.url));
page.on('pageerror', e => errors.push(e.message));
page.on('console', m => { if (m.type() === 'error' && !m.text().includes('favicon')) errors.push(m.text()); });
const url = process.env.AMMOGRAPH_URL || 'http://127.0.0.1:6973/AmmoGraph';
const ready = () => page.locator('.ag-app[data-ready="true"]').waitFor();
async function until(fn) { for (let i = 0; i < 150; i++) { if (await fn()) return; await page.waitForTimeout(100); } throw Error('UI timeout'); }
async function check(name, fn) { await fn(); passed.push(name); console.log('PASS', name); }
const saved = () => page.evaluate(async () => (await import('/ammo-graph/preferences.js?v=26.1')).load());
const names = () => page.getByRole('checkbox', { name: 'Show all names', exact: true });
await mkdir(artifacts, { recursive: true });
try {
    await page.goto(url); await ready();
    await page.locator('#ag-language').selectOption('en');
    await check('New visitors get names; explicit false survives reload', async () => {
        assert.equal(await names().isChecked(), true);
        await names().uncheck();
        await until(async () => (await saved())?.showNames === false);
        await page.reload(); await ready();
        assert.equal(await names().isChecked(), false);
        await names().check();
        await until(async () => (await saved()).showNames === true);
        for (const width of [390, 768, 1600]) {
            await page.setViewportSize({ width, height: 1100 });
            await page.waitForTimeout(80); // Let layout and label fitting settle before measuring.
            const boxes = await page.locator('.ag-point-name:visible').evaluateAll(nodes => nodes.map(n => n.getBoundingClientRect()).map(b => ({ left: b.left, right: b.right, top: b.top, bottom: b.bottom })));
            for (let i = 0; i < boxes.length; i++) for (let j = i + 1; j < boxes.length; j++) {
                const a = boxes[i], b = boxes[j];
                assert.ok(a.right <= b.left || a.left >= b.right || a.bottom <= b.top || a.top >= b.bottom, 'Visible default graph labels do not overlap');
            }
        }
    });
    await check('Applied and persisted feedback is distinct and rapid changes settle on the latest value', async () => {
        await names().uncheck();
        await until(async () => (await page.locator('[data-save-status]').textContent()).includes('Applied'));
        await names().check(); await names().uncheck();
        await until(async () => (await page.locator('[data-save-status]').textContent()).includes('Saved'));
        assert.equal((await saved()).showNames, false);
    });
    await check('Failed browser persistence stays visible through unrelated actions and can be retried', async () => {
        await page.evaluate(() => {
            window.cookieDescriptor = Object.getOwnPropertyDescriptor(Document.prototype, 'cookie');
            Object.defineProperty(Document.prototype, 'cookie', { ...window.cookieDescriptor, set() {} });
        });
        await names().check();
        await page.locator('[data-save-error]').waitFor({ state: 'visible' });
        assert.equal(await page.locator('[data-save-error] [role=alert]').isVisible(), true);
        await page.locator('.ag-point').first().focus();
        assert.equal(await page.locator('[data-save-error]').isVisible(), true);
        assert.equal((await saved()).showNames, false);
        await page.evaluate(() => Object.defineProperty(Document.prototype, 'cookie', window.cookieDescriptor));
        await page.locator('[data-retry-save]').click();
        await page.locator('[data-save-error]').waitFor({ state: 'hidden' });
        assert.equal((await saved()).showNames, true);
    });
    await check('Display Elements and the two other settings sections retain the accordion', async () => {
        await openSettingsSection(page, 'view');
        assert.equal(await page.locator('[data-settings-section=view] > summary').innerText(), 'Display Elements\nFilters, table and details');
        assert.deepEqual(await page.locator('.ag-exclusion-panel > details').evaluateAll(sections => sections.map(section => section.dataset.settingsSection)),
            ['view', 'caliber-names', 'exclusions']);
        assert.equal(await page.locator('.ag-settings-categories, [data-open-settings]').count(), 0);
        await openSettingsSection(page, 'caliber-names');
        assert.equal(await page.locator('[data-settings-section=view]').evaluate(e => e.open), false);
        await page.locator('[data-settings-section=exclusions] > summary').click();
        assert.equal(await page.locator('[data-settings-section=caliber-names]').evaluate(e => e.open), false);
        assert.ok((await page.locator('.ag-exclusion-panel').textContent()).includes('save automatically'));
        await page.keyboard.press('Escape');
        assert.ok((await page.locator('.ag-column-picker>summary').textContent()).trim().length > 3);
    });
    await check('Table resizing works with dragging, separator keys and slider; sorting and reload remain functional', async () => {
        const handle = page.locator('[data-table-resize]'), slider = page.locator('[data-table-height]');
        await handle.scrollIntoViewIfNeeded();
        const box = await handle.boundingBox();
        await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
        await page.mouse.down(); await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2 + 80, { steps: 5 }); await page.mouse.up();
        await until(async () => await slider.inputValue() === '440');
        await handle.focus(); await page.keyboard.press('ArrowDown');
        await until(async () => await slider.inputValue() === '460');
        await slider.focus(); await page.keyboard.press('ArrowLeft');
        await until(async () => await slider.inputValue() === '440');
        await until(async () => (await saved()).tableHeight === 440);
        await page.locator('th[data-column=Damage] button').click();
        await until(async () => await page.locator('th[data-column=Damage]').getAttribute('aria-sort') === 'ascending');
        await page.locator('tr[data-ammo] .ag-ammo-name').first().click();
        assert.ok(await page.locator('[data-detail=Name]').textContent());
        await page.reload(); await ready();
        assert.equal(await slider.inputValue(), '440');
        assert.equal(Math.round((await page.locator('#ag-ammunition-table').boundingBox()).height), 440);
        await until(async () => !(await page.locator('[data-save-status]').textContent()));
        await page.locator('.ag-table-panel').screenshot({ path: artifacts + 'usability-table.png' });
    });
    await check('Narrow viewports keep labeled navigation, menus and a bounded scrollable table', async () => {
        for (const width of [320, 390, 768]) {
            await page.setViewportSize({ width, height: 740 });
            await page.locator('.ag-header-actions .ag-language').scrollIntoViewIfNeeded();
            assert.equal(await page.locator('#ag-language').isVisible(), true);
            assert.equal(await page.locator('[data-view-toggle]').count(), 0);
            const overflow = await page.evaluate(() => document.documentElement.scrollWidth - innerWidth);
            assert.ok(overflow <= 1, `No page overflow at ${width}px: ${overflow}`);
            await openSettingsSection(page, 'view');
            const menu = await page.locator('.ag-exclusion-panel').boundingBox();
            assert.ok(menu.x >= 0 && menu.x + menu.width <= width + 1);
            await page.keyboard.press('Escape');
            const tableHeight = (await page.locator('#ag-ammunition-table').boundingBox()).height;
            assert.ok(tableHeight >= 160 && tableHeight <= 481);
        }
        await page.setViewportSize({ width: 390, height: 740 });
        await page.screenshot({ path: artifacts + 'usability-mobile.png', fullPage: true });
    });
    await check('Legacy browser preference migration preserves an explicit choice to hide names', async () => {
        const legacyContext = await browser.newContext({ ignoreHTTPSErrors: true });
        await legacyContext.addInitScript(() => localStorage.setItem('spt-ammo-graph.preferences.v1', JSON.stringify({ calibers: ['Caliber545x39'], xAxis: 'Damage', yAxis: 'PenetrationPower', dynamicScale: true, showNames: false, wholeLoad: true })));
        const legacy = await legacyContext.newPage(); await legacy.goto(url);
        await legacy.locator('.ag-app[data-ready="true"]').waitFor();
        assert.equal(await legacy.locator('.ag-chart-options input[type=checkbox]').last().isChecked(), false);
        await until(async () => await legacy.evaluate(() => document.cookie.includes('spt-ammo-graph.v2')));
        assert.equal(await legacy.evaluate(() => localStorage.getItem('spt-ammo-graph.preferences.v1')), null);
        await legacyContext.close();
    });
    await check('The former simulator cookie opens the graph and preserves graph settings', async () => {
        const oldContext = await browser.newContext({ ignoreHTTPSErrors: true });
        try {
            const graph = {
                language: 'en', calibers: ['Caliber545x39'], xAxis: 'InitialSpeed', yAxis: 'Damage', dynamicScale: true,
                showNames: false, showPellets: true, search: '7N40', caliberSearch: '5.45', sortKey: 'Damage', descending: true,
                selectedId: null, columns: ['Name', 'Caliber', 'Damage'], tooltipColumns: ['Damage'], detailColumns: ['Damage'],
                xColumns: ['InitialSpeed', 'Damage'], yColumns: ['InitialSpeed', 'Damage'], theme: 'light', tableHeight: 420,
                caliberNames: { '545x39': '5.45 fixture alias' }, excludedAmmo: ['000000000000000000000001']
            };
            const old = { ...graph, simulationMode: true, simulator: { caliberId: 'other', magazine: null },
                simulatorSearch: 'ignore obsolete search', simAmmoNames: false };
            await oldContext.addCookies([{ name: 'spt-ammo-graph.v2', value: Buffer.from(JSON.stringify(old)).toString('base64'), url }]);
            const restored = await oldContext.newPage();
            await restored.goto(url);
            await restored.locator('.ag-app[data-ready="true"]').waitFor();
            assert.equal(await restored.locator('[data-view-toggle], [data-simulator]').count(), 0);
            assert.equal(await restored.locator('#ag-x').inputValue(), 'InitialSpeed');
            assert.equal(await restored.locator('#ag-y').inputValue(), 'Damage');
            assert.equal(await restored.locator('.ag-table-heading .ag-input').inputValue(), '7N40');
            assert.equal(await restored.locator('.ag-sidebar>.ag-input').inputValue(), '5.45');
            assert.equal(await restored.locator('.ag-app').getAttribute('data-theme'), 'light');
            assert.equal(await restored.locator('[data-table-height]').inputValue(), '420');
            assert.ok(await restored.getByText('5.45 fixture alias', { exact: true }).count());
            const graphSettings = await restored.evaluate(async () => (await import('/ammo-graph/preferences.js')).load());
            assert.ok(graphSettings.excludedAmmo.includes(graph.excludedAmmo[0]));
            for (const setting of ['simulationMode', 'simulator', 'simulatorSearch', 'simAmmoNames'])
                assert.equal(Object.hasOwn(graphSettings, setting), false);
            const obsolete = await oldContext.request.get(new URL('/ammo-graph/simulation-navigation.js', url).href);
            assert.equal(obsolete.status(), 404);
        } finally { await oldContext.close(); }
    });
    assert.deepEqual(errors, []);
    await writeFile(artifacts + 'usability-checks.json', JSON.stringify({ passed, errors }, null, 2));
} catch (error) {
    await page.screenshot({ path: artifacts + 'usability-failure.png', fullPage: true }).catch(() => {});
    throw error;
} finally { await browser.close(); }
