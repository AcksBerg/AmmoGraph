import { bindUsability, unbindUsability } from './usability.js?v=26.2';
const key = 'spt-ammo-graph.v2';
const saveOwner = Symbol('ammo-graph-preferences');
const legacyKey = 'spt-ammo-graph.preferences.v1';
const options = `; Path=/; Max-Age=31536000; SameSite=Lax${location.protocol === 'https:' ? '; Secure' : ''}`;
const read = name => document.cookie.split('; ').find(c => c.startsWith(name + '='))?.slice(name.length + 1);
function validSimulator(value) {
    const id = v => typeof v === 'string' && v.length > 0 && v.length <= 128;
    const block = v => v && id(v.templateId) && Number.isInteger(v.count) && Math.abs(v.count) <= 1000;
    return value == null || (id(value.caliberId) && (value.armorId == null || id(value.armorId))
        && Number.isInteger(value.seed) && value.seed >= -2147483648 && value.seed <= 2147483647
        && Number.isInteger(value.zone) && value.zone >= 0 && value.zone <= 3
        && (value.pelletHitPercent == null || (typeof value.pelletHitPercent === 'number' && Number.isFinite(value.pelletHitPercent) && value.pelletHitPercent >= 0 && value.pelletHitPercent <= 100))
        && value.magazine && (value.magazine.start == null || block(value.magazine.start))
        && (value.magazine.end == null || block(value.magazine.end))
        && (value.magazine.capacity == null || (Number.isInteger(value.magazine.capacity) && value.magazine.capacity >= 1 && value.magazine.capacity <= 100))
        && Array.isArray(value.magazine.middle) && value.magazine.middle.length <= 100 && value.magazine.middle.every(block)
        && value.slots && typeof value.slots === 'object' && !Array.isArray(value.slots)
        && Object.keys(value.slots).length <= 64 && Object.entries(value.slots).every(([k,v]) => id(k) && (v == null || id(v))));
}
function valid(value) {
    return value && Array.isArray(value.calibers) && value.calibers.every(c => typeof c === 'string')
        && typeof value.xAxis === 'string' && typeof value.yAxis === 'string'
        && ['dynamicScale', 'showNames', 'showPellets', 'descending'].every(k => typeof value[k] === 'boolean')
        && ['language', 'search', 'caliberSearch', 'sortKey'].every(k => typeof value[k] === 'string')
        && (value.selectedId === null || typeof value.selectedId === 'string')
        && ['columns', 'excludedCalibers', 'excludedAmmo', 'includedDefaultAmmo', 'includedDefaultCalibers', 'tooltipColumns', 'detailColumns', 'xColumns', 'yColumns'].every(k => value[k] == null || (Array.isArray(value[k]) && value[k].every(s => typeof s === 'string')))
        && ['showFilters', 'showTable', 'showDetails', 'simAmmoNames'].every(k => value[k] == null || typeof value[k] === 'boolean')
        && (value.tableHeight == null || (Number.isInteger(value.tableHeight) && value.tableHeight >= 160 && value.tableHeight <= 760))
        && (value.theme == null || ['system', 'light', 'dark'].includes(value.theme))
        && (value.simulationMode == null || typeof value.simulationMode === 'boolean')
        && validSimulator(value.simulator)
        && (value.caliberNames == null || (typeof value.caliberNames === 'object' && !Array.isArray(value.caliberNames) && Object.entries(value.caliberNames).every(([k,v]) => k.length>0 && k.length<=128 && (v===null || (typeof v==='string' && v.length<=128)))));
}
function encode(value) { return btoa(String.fromCharCode(...new TextEncoder().encode(JSON.stringify(value)))); }
function decode(value) { return JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(value), c => c.charCodeAt(0)))); }
export function load() {
    try {
        let encoded = read(key);
        if (encoded?.startsWith('chunks:')) {
            const count = Number(encoded.slice(7));
            if (!Number.isInteger(count) || count < 1 || count > 8) return null;
            encoded = Array.from({ length: count }, (_, i) => read(`${key}.${i}`) ?? '').join('');
        }
        if (encoded) { const value = decode(encoded); return valid(value) ? value : null; }
        // One-time migration; future reads and writes use cookies exclusively.
        const old = JSON.parse(localStorage.getItem(legacyKey));
        if (!old || !Array.isArray(old.calibers) || !old.calibers.every(c => typeof c === 'string') || typeof old.xAxis !== 'string' || typeof old.yAxis !== 'string') return null;
        return { language: '', calibers: old.calibers, xAxis: old.xAxis, yAxis: old.yAxis, dynamicScale: !!old.dynamicScale,
            showNames: !!old.showNames, showPellets: !old.wholeLoad, search: '', caliberSearch: '', sortKey: 'Name', descending: false,
            selectedId: null, legacyWholeLoad: !!old.wholeLoad };
    } catch { return null; }
}
export function save(value) {
    try {
        const encoded = encode(value);
        const chunks = encoded.match(/.{1,3500}/g) || [];
        if (chunks.length > 8) return false;
        for (let i = 0; i < 8; i++) document.cookie = `${key}.${i}=; Path=/; Max-Age=0; SameSite=Lax`;
        if (chunks.length === 1) document.cookie = `${key}=${encoded}${options}`;
        else {
            chunks.forEach((chunk, i) => { document.cookie = `${key}.${i}=${chunk}${options}`; });
            document.cookie = `${key}=chunks:${chunks.length}${options}`;
        }
        const saved = read(key) === (chunks.length === 1 ? encoded : `chunks:${chunks.length}`)
            && chunks.every((chunk, i) => chunks.length === 1 || read(`${key}.${i}`) === chunk);
        if (saved) {
            localStorage.removeItem(legacyKey);
            window.dispatchEvent(new CustomEvent('ag-preferences-saved', { detail: { owner: saveOwner, value } }));
        }
        return saved;
    } catch { return false; }
}

// Coalesce rapid interactions. Applied feedback is immediate; saved feedback waits
// for the browser to confirm every cookie chunk. Failed persistence stays visible.
let saveTimer, statusTimer, latestPreferences;
function feedbackSaved(saved, announce) {
    const status = document.querySelector('[data-save-status]');
    const error = document.querySelector('[data-save-error]');
    if (error) error.hidden = saved;
    if (status) {
        status.textContent = saved && announce ? status.dataset.saved : '';
        clearTimeout(statusTimer);
        if (saved && announce) statusTimer = setTimeout(() => { status.textContent = ''; }, 2500);
    }
}
export function saveInitial(value) { latestPreferences = value; feedbackSaved(save(value), false); }
export function saveApplied(value) {
    latestPreferences = value;
    clearTimeout(saveTimer); clearTimeout(statusTimer);
    const status = document.querySelector('[data-save-status]');
    if (status) status.textContent = status.dataset.applied;
    saveTimer = setTimeout(() => { saveTimer = undefined; feedbackSaved(save(latestPreferences), true); }, 450);
}
// An explicit write from another loaded module supersedes a queued UI save.
function externalSave(event) {
    if (event.detail.owner === saveOwner) return;
    clearTimeout(saveTimer); saveTimer = undefined;
    latestPreferences = event.detail.value;
    feedbackSaved(true, false);
}
function retrySave(event) { if (event.target.closest?.('[data-retry-save]') && latestPreferences) saveApplied(latestPreferences); }
// Flush the latest applied state when navigating away during the debounce window.
function flushSave() { if (saveTimer && latestPreferences) { clearTimeout(saveTimer); saveTimer = undefined; save(latestPreferences); } }
let menuCleanup;
export function bindMenus() {
    unbindMenus();
    bindUsability();
    const root = document.querySelector('.ag-app');
    if (!root) return;
    function closeOutside(event) {
        const tooltipTarget = event.target.closest?.('.ag-tooltip')
            ? root.querySelector('[aria-details="ag-tooltip"]') : null;
        for (const menu of root.querySelectorAll('details.ag-icon-menu[open], .ag-armor-filters details[open], details.ag-ammo-picker[open]')) {
            if (menu.matches('.ag-ammo-picker') && menu.contains(tooltipTarget)) continue;
            if (!menu.contains(event.target)) menu.open = false;
        }
    }
    function escapeAttributes(event) {
        if (event.key !== 'Escape') return;
        const menu = root.querySelector('.ag-attribute-menu[open]');
        if (!menu) return;
        menu.open = false;
        menu.querySelector('summary').focus({ preventScroll: true });
        event.preventDefault();
        event.stopPropagation();
    }
    function escape(event) {
        if (event.key !== 'Escape') return;
        for (const menu of root.querySelectorAll('details.ag-icon-menu[open], .ag-armor-filters details[open], details.ag-ammo-picker[open]')) {
            menu.open = false;
            menu.querySelector('summary')?.focus();
        }
    }
    function positionMenu(menu) {
        const panel = menu.querySelector('.ag-menu-panel');
        const anchor = menu.querySelector('summary').getBoundingClientRect();
        if (menu.matches('.ag-attribute-menu')) {
            if (!anchor.width || !anchor.height) return;
            positionAttributeMenu(menu, panel, anchor);
            return;
        }
        menu.classList.remove('ag-menu-above');
        if (innerWidth > 600 && panel.getBoundingClientRect().bottom > innerHeight - 12 && anchor.top > innerHeight - anchor.bottom) menu.classList.add('ag-menu-above');
    }
    function positionAttributeMenu(menu, panel, anchor) {
        const gap = 8, edge = 12;
        const { clientWidth: width, clientHeight: height } = document.documentElement;
        const tooltip = menu.closest('.ag-tooltip');
        const card = tooltip?.getBoundingClientRect();
        const leftRoom = card ? card.left - edge - gap : 0;
        const rightRoom = card ? width - card.right - edge - gap : 0;
        const sideRoom = Math.max(leftRoom, rightRoom);
        const beside = sideRoom >= 420;
        panel.style.setProperty('--ag-menu-width', beside ? `${sideRoom}px` : '');
        const panelWidth = panel.offsetWidth;
        const panelHeight = panel.scrollHeight + panel.offsetHeight - panel.clientHeight;
        let left, y, room, aboveAnchor = false;
        if (beside) {
            left = leftRoom > rightRoom ? card.left - panelWidth - gap : card.right + gap;
            y = Math.max(edge, Math.min(anchor.top, height - edge - Math.min(panelHeight, height * .75, 720)));
            room = height - y - edge;
        } else {
            const inlineEnd = getComputedStyle(menu).direction === 'rtl' ? anchor.left : anchor.right - panelWidth;
            left = Math.max(edge, Math.min(inlineEnd, width - panelWidth - edge));
            const anchorTop = Math.max(edge, Math.min((card ?? anchor).top, height - edge));
            const anchorBottom = Math.max(edge, Math.min((card ?? anchor).bottom, height - edge));
            const below = height - anchorBottom - edge - gap;
            const above = anchorTop - edge - gap;
            aboveAnchor = panelHeight > below && above > below;
            y = aboveAnchor ? height - anchorTop + gap : anchorBottom + gap;
            room = aboveAnchor ? above : below;
        }
        // Leave the ammunition values visible while the menu is in use, even
        // when a change adds rows to a card with the menu beneath it.
        tooltip?.style.setProperty('--ag-tooltip-menu-room', !beside && !aboveAnchor ? `${card.height}px` : '');
        panel.style.setProperty('--ag-menu-left', `${left}px`);
        panel.style.setProperty('--ag-menu-y', `${y}px`);
        panel.style.setProperty('--ag-menu-room', `${Math.max(0, room)}px`);
        menu.classList.toggle('ag-menu-above', aboveAnchor);
    }
    function repositionAttributes(event) {
        if (event.target.closest?.('.ag-tooltip, .ag-attribute-menu .ag-menu-panel')) return;
        for (const menu of root.querySelectorAll('.ag-attribute-menu[open]')) positionMenu(menu);
    }
    function resizeMenus() {
        for (const menu of root.querySelectorAll('.ag-icon-menu[open]')) positionMenu(menu);
    }
    function toggleMenu(event) {
        const menu = event.target;
        if (!menu.matches('details.ag-icon-menu[open]')) return;
        if (menu.matches('.ag-attribute-menu')) {
            for (const other of root.querySelectorAll('details.ag-icon-menu[open]')) {
                if (other !== menu) other.open = false;
            }
        }
        positionMenu(menu);
    }
    function chooseAmmo(event) { if (event.target.closest?.('[data-ammo-choice]')) { const picker = event.target.closest('details.ag-ammo-picker'); if (picker) picker.open = false; } }
    function ammoKeys(event) {
        const picker = event.target.closest?.('details.ag-ammo-picker');
        if (!picker || !['ArrowDown','ArrowUp','Home','End'].includes(event.key)) return;
        const choices = [...picker.querySelectorAll('[data-ammo-choice]')];
        if (!choices.length) return;
        event.preventDefault();
        const wasOpen = picker.open;
        picker.open = true;
        const current = choices.indexOf(document.activeElement);
        let index = current;
        if (!wasOpen || current < 0) index = Math.max(0, choices.findIndex(e => e.getAttribute('aria-selected') === 'true'));
        else if (event.key === 'ArrowDown') index = Math.min(choices.length - 1, current + 1);
        else if (event.key === 'ArrowUp') index = Math.max(0, current - 1);
        if (event.key === 'Home') index = 0;
        if (event.key === 'End') index = choices.length - 1;
        choices[index].focus(); choices[index].scrollIntoView({block:'nearest'});
    }
    document.addEventListener('click', retrySave);
    window.addEventListener('pagehide', flushSave);
    window.addEventListener('ag-preferences-saved', externalSave);
    document.addEventListener('keydown', ammoKeys);
    document.addEventListener('click', chooseAmmo);
    document.addEventListener('pointerdown', closeOutside);
    document.addEventListener('keydown', escapeAttributes, true);
    document.addEventListener('keydown', escape);
    root.addEventListener('toggle', toggleMenu, true);
    window.addEventListener('scroll', repositionAttributes, true);
    window.addEventListener('resize', resizeMenus);
    menuCleanup = () => {
        flushSave();
        clearTimeout(statusTimer);
        document.removeEventListener('click', retrySave);
        window.removeEventListener('pagehide', flushSave);
        window.removeEventListener('ag-preferences-saved', externalSave);
        document.removeEventListener('keydown', ammoKeys);
        document.removeEventListener('click', chooseAmmo);
        document.removeEventListener('pointerdown', closeOutside);
        document.removeEventListener('keydown', escapeAttributes, true);
        document.removeEventListener('keydown', escape);
        root.removeEventListener('toggle', toggleMenu, true);
        window.removeEventListener('scroll', repositionAttributes, true);
        window.removeEventListener('resize', resizeMenus);
    };
}
export function unbindMenus() { unbindUsability(); menuCleanup?.(); menuCleanup = undefined; }
export { syncChart, destroyChart } from './navigation.js?v=26.1';
export { bindPresentation, syncPresentation, unbindPresentation, oppositeTheme } from './presentation.js?v=26.2';
export { syncFans, destroyFans } from './spiderfy.js?v=26.2';

