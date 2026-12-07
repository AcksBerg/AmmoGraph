export async function openAttributeMenu(page, scope) {
    const menu = page.locator(`[data-attributes="${scope}"]`);
    if (!(await menu.evaluate(e => e.open))) await menu.locator(':scope > summary').click();
    return menu;
}

export async function setAttribute(menu, key, selected) {
    const checkbox = menu.locator(`input[data-attribute="${key}"]`);
    if (await checkbox.isChecked() === selected) return;
    const count = Number(await menu.locator('.ag-count').innerText()) + (selected ? 1 : -1);
    await checkbox.setChecked(selected);
    await menu.page().waitForFunction(({scope, count}) =>
        Number(document.querySelector(`[data-attributes="${scope}"] .ag-count`)?.textContent) === count,
    {scope: await menu.getAttribute('data-attributes'), count});
}
