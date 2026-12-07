let cleanup, refresh;
export function bindPresentation() {
    unbindPresentation();
    const root = document.querySelector('.ag-app');
    if (!root) return;
    const pointSelector = '.ag-point,.ag-fan-point,.ag-ammo-tooltip-target[data-id]';
    let active, activeId, keyboardAnchor, x = 0, y = 0, timer, chart, frame;
    const tooltip = () => root.querySelector('.ag-tooltip');
    const menu = () => tooltip()?.querySelector('.ag-attribute-menu');
    const pinned = () => menu()?.open;

    function clearAnchor() {
        active?.removeAttribute('aria-describedby');
        active?.removeAttribute('aria-details');
        active?.removeAttribute('aria-keyshortcuts');
    }
    function hide() {
        clearTimeout(timer);
        clearAnchor();
        active = activeId = undefined;
        const tip = tooltip();
        tip?.removeAttribute('data-open');
        tip?.style.removeProperty('--ag-tooltip-room');
        if (pinned()) menu().open = false;
    }
    function place() {
        const tip = tooltip();
        if (!active) return;
        if (!tip || !active.isConnected || active.dataset.id !== activeId || !active.getClientRects().length
            || active.matches('.ag-point[data-expanded]')
            || active.matches('.ag-fan-point') && !active.closest('.ag-fan.is-expanded')) {
            hide();
            return;
        }
        if (activeId !== tip.dataset.group) {
            if (pinned()) hide();
            else { tip.removeAttribute('data-open'); clearAnchor(); }
            return;
        }
        tip.dataset.open = 'true';
        const { clientWidth: width, clientHeight: height } = document.documentElement;
        if (pinned()) {
            const box = tip.getBoundingClientRect();
            const top = Math.max(8, Math.min(box.top, height - 90));
            tip.style.left = `${Math.max(8, Math.min(box.left, width - box.width - 8))}px`;
            tip.style.top = `${top}px`;
            tip.style.setProperty('--ag-tooltip-room', `${height - top - 8}px`);
            return;
        }
        tip.style.removeProperty('--ag-tooltip-room');
        if (keyboardAnchor && active === document.activeElement) {
            const anchor = active.getBoundingClientRect();
            if (anchor.bottom < 0 || anchor.top > height) { hide(); return; }
            x = anchor.right;
            y = anchor.top;
        }
        const box = tip.getBoundingClientRect();
        const fan = active.closest('.ag-fan')?.getBoundingClientRect();
        let left = x + 14, top = y + 16;
        if (fan) {
            if (fan.right + box.width + 20 <= width) left = fan.right + 12;
            else if (fan.left - box.width - 12 >= 8) left = fan.left - box.width - 12;
            else {
                left = fan.left + (fan.width - box.width) / 2;
                top = fan.top - box.height - 12 >= 8 ? fan.top - box.height - 12 : fan.bottom + 12;
            }
        }
        tip.style.left = `${Math.max(8, Math.min(left, width - box.width - 8))}px`;
        tip.style.top = `${Math.max(8, Math.min(top, height - box.height - 8))}px`;
        active.setAttribute('aria-describedby', 'ag-tooltip-content');
        active.setAttribute('aria-details', 'ag-tooltip');
        active.setAttribute('aria-keyshortcuts', 'F2');
    }
    function update() {
        const toggle = root.querySelector('.ag-theme-toggle[role="switch"]');
        if (toggle) toggle.setAttribute('aria-checked', String(getComputedStyle(root).colorScheme === 'dark'));
        const sidebar = root.querySelector('.ag-sidebar');
        if (sidebar) {
            const workspace = root.querySelector('.ag-workspace');
            const top = workspace.getBoundingClientRect().top;
            // A sticky element's position depends on its own height. Measure its
            // container instead, and reserve the header when there is no table.
            const reserved = root.querySelector('.ag-table-panel') ? Math.max(0, top) : Math.max(0, top + window.scrollY);
            sidebar.style.setProperty('--ag-sidebar-height', `${Math.max(180, innerHeight - reserved)}px`);
        }
        const current = root.querySelector('.ag-chart-panel');
        if (current !== chart) { observer.disconnect(); chart = current; if (chart) observer.observe(chart); }
        if (chart) chart.closest('.ag-analysis').style.setProperty('--ag-chart-height', `${chart.getBoundingClientRect().height}px`);
        place();
    }
    const observer = new ResizeObserver(update);
    function schedule() { cancelAnimationFrame(frame); frame = requestAnimationFrame(update); }
    function enter(event) {
        const point = event.target.closest?.(pointSelector);
        if (event.target.closest?.('.ag-tooltip')) {
            clearTimeout(timer);
        } else if (point && !pinned()) {
            clearTimeout(timer);
            if (active !== point) clearAnchor();
            active = point;
            activeId = point.dataset.id;
            keyboardAnchor = event.type === 'focusin';
            const box = point.getBoundingClientRect();
            x = event.clientX ?? box.right;
            y = event.clientY ?? box.top;
            place();
        }
    }
    function leave(event) {
        const target = event.relatedTarget;
        if (pinned() || active?.contains(target) || tooltip()?.contains(target)) return;
        if (event.target.closest?.(pointSelector + ',.ag-tooltip')) {
            clearTimeout(timer);
            timer = setTimeout(() => {
                if (!pinned() && !tooltip()?.contains(document.activeElement)) hide();
            }, 180);
        }
    }
    function move(event) {
        if (pinned() || !active?.contains(event.target)) return;
        keyboardAnchor = false;
        x = event.clientX;
        y = event.clientY;
        place();
    }
    // Blazor delegates these native events to document. Keep the rendered
    // ammunition group anchored while its contextual menu is in use.
    function holdHover(event) {
        if (pinned() && event.target.closest?.(pointSelector)) event.stopPropagation();
    }
    function toggle(event) {
        if (event.target !== menu()) return;
        if (pinned()) clearTimeout(timer);
        else tooltip()?.style.removeProperty('--ag-tooltip-menu-room');
        place();
    }
    function outside(event) {
        const tip = tooltip();
        if (tip?.hasAttribute('data-open') && !tip.contains(event.target) && !active?.contains(event.target)) hide();
    }
    function key(event) {
        if (!tooltip()?.hasAttribute('data-open')) return;
        if (event.key === 'F2' && active?.contains(event.target)) {
            event.preventDefault();
            menu()?.querySelector('summary').focus({ preventScroll: true });
        }
        if (event.key === 'Escape') {
            if (tooltip().contains(event.target)) active?.focus({ preventScroll: true });
            hide();
        }
    }
    function scroll(event) {
        if (!pinned() && !event.target.closest?.('.ag-tooltip')
            && !(keyboardAnchor && active === document.activeElement)) hide();
        schedule();
    }
    root.addEventListener('pointerover', enter); root.addEventListener('pointerout', leave);
    root.addEventListener('focusin', enter); root.addEventListener('focusout', leave);
    root.addEventListener('mouseenter', holdHover, true); root.addEventListener('focus', holdHover, true);
    root.addEventListener('toggle', toggle, true);
    document.addEventListener('pointerdown', outside, true);
    root.addEventListener('pointermove', move); root.addEventListener('keydown', key);
    window.addEventListener('scroll', scroll, true); window.addEventListener('resize', update);
    const media = matchMedia('(prefers-color-scheme: dark)');
    media.addEventListener('change', schedule);
    refresh = update; update();
    cleanup = () => {
        hide(); clearTimeout(timer); cancelAnimationFrame(frame); observer.disconnect();
        root.removeEventListener('pointerover', enter); root.removeEventListener('pointerout', leave);
        root.removeEventListener('focusin', enter); root.removeEventListener('focusout', leave);
        root.removeEventListener('mouseenter', holdHover, true); root.removeEventListener('focus', holdHover, true);
        root.removeEventListener('toggle', toggle, true);
        document.removeEventListener('pointerdown', outside, true);
        root.removeEventListener('pointermove', move); root.removeEventListener('keydown', key);
        window.removeEventListener('scroll', scroll, true); window.removeEventListener('resize', update);
        media.removeEventListener('change', schedule);
    };
}
export function syncPresentation() { refresh?.(); }
export function unbindPresentation() { cleanup?.(); cleanup = refresh = undefined; }
export function oppositeTheme() { return getComputedStyle(document.querySelector('.ag-app')).colorScheme === 'dark' ? 'light' : 'dark'; }
