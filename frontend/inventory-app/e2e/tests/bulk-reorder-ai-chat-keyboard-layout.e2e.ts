import type { APIRequestContext, Locator, Page, TestInfo } from '@playwright/test';
import { actors, expect, productByName, seeded, test } from '../fixtures/harness';

/**
 * Copy for AI chat / Paste recommendations (issue #1408) in a real browser at 390px, driven by the
 * keyboard alone once the dialog is open.
 *
 * jsdom answers neither half of the issue's "390px and keyboard" criterion: it lays nothing out,
 * so "fits a 390px screen without sideways scrolling" needs real boxes with the compiled Tailwind
 * CSS, and its focus model is not the browser's modal `<dialog>` tab order. Both tests here use
 * Tab/Shift+Tab to reach each control and Enter/Space to work it.
 *
 * The first test makes the Clipboard API refuse both the write and the read - the only way to see
 * both fallback boxes deterministically - and walks Select all, the pasted-text box, the name
 * mismatch tick and the existing Apply changes -> Confirm flow. Confirm **writes** the one product
 * Business B owns; the test reads it back through the API and restores its seeded settings in a
 * `finally`, so no other file sees the change (it stays well above its stock, so it never alerts in
 * between either). The second test grants the real clipboard and checks the round trip without any
 * fallback, then leaves with Escape, writing nothing.
 *
 * A screenshot of each state is written to the test's output folder and attached to its result.
 */
const narrowViewport = { width: 390, height: 844 };

/** One CSS pixel of slack: a laid-out box edge is fractional, a viewport bound is not. */
const tolerance = 1;

const seededSettings = { lowStockThreshold: 5, restockTo: 60 };

/** Presses Tab (or Shift+Tab) until `target` has focus, failing if it is never reached. */
async function tabTo(page: Page, target: Locator, key: 'Tab' | 'Shift+Tab' = 'Tab', maxPresses = 40): Promise<void> {
  for (let press = 0; press < maxPresses; press++) {
    if (await target.evaluate((element) => element === document.activeElement)) {
      return;
    }
    await page.keyboard.press(key);
  }
  await expect(target, `reachable with ${key} within ${maxPresses} presses`).toBeFocused();
}

async function expectInsideViewport(locator: Locator, what: string): Promise<void> {
  const box = await locator.boundingBox();
  expect(box, `${what} is rendered`).not.toBeNull();
  expect(box!.x, `${what} starts inside the 390px viewport`).toBeGreaterThanOrEqual(-tolerance);
  expect(box!.x + box!.width, `${what} ends inside the 390px viewport`).toBeLessThanOrEqual(narrowViewport.width + tolerance);
}

async function expectNoSidewaysScroll(page: Page, dialog: Locator): Promise<void> {
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1), 'the page does not scroll sideways').toBe(true);
  const aiFieldset = dialog.locator('fieldset').filter({ hasText: 'AI chat recommendations' });
  const overflow = await aiFieldset.evaluate((element) => element.scrollWidth - element.clientWidth);
  expect(overflow, 'the AI chat controls do not overflow their own box').toBeLessThanOrEqual(tolerance);
}

async function snapshot(page: Page, testInfo: TestInfo, name: string): Promise<void> {
  const path = testInfo.outputPath(`${name}.png`);
  await page.screenshot({ path });
  await testInfo.attach(name, { path, contentType: 'image/png' });
}

/** Selects Business B's one product on the phone card list and opens the dialog, by keyboard. */
async function openDialogByKeyboard(page: Page): Promise<Locator> {
  await page.setViewportSize(narrowViewport);
  await page.goto('/products');

  const select = page.getByRole('checkbox', { name: `Select ${seeded.businessBProduct}` }).locator('visible=true');
  await expect(select).toBeVisible();
  await select.focus();
  await page.keyboard.press('Space');

  const open = page.getByTestId('bulk-reorder-settings-button');
  await tabTo(page, open);
  await page.keyboard.press('Enter');

  const dialog = page.getByTestId('bulk-reorder-settings-dialog');
  await expect(dialog).toBeVisible();
  await expect(dialog.getByTestId('bulk-reorder-common-threshold'), 'focus moves into the dialog').toBeFocused();
  return dialog;
}

async function restoreSeededSettings(api: APIRequestContext, productId: number): Promise<void> {
  const current = await (await api.get(`/api/products/${productId}`)).json();
  if (current.lowStockThreshold === seededSettings.lowStockThreshold && current.restockTo === seededSettings.restockTo) {
    return;
  }
  const response = await api.post('/api/products/reorder-settings/bulk', {
    data: {
      items: [
        {
          productId,
          expectedLowStockThreshold: current.lowStockThreshold,
          expectedRestockTo: current.restockTo,
          ...seededSettings
        }
      ]
    }
  });
  expect(response.status(), 'the seeded reorder settings are restored').toBe(200);
}

test('at 390px both clipboard fallbacks, Select all, the mismatch tick and Confirm all work from the keyboard', async ({ pageAs, apiAs }, testInfo) => {
  const api = await apiAs(actors.businessBOwner);
  const product = await productByName(api, seeded.businessBProduct);

  const page = await pageAs(actors.businessBOwner);
  // The browser refusing clipboard access - what a denied permission or an unsupported browser
  // does - is the only state that shows both fallback boxes.
  await page.addInitScript(() => {
    const refused = () => Promise.reject(new DOMException('Clipboard access refused', 'NotAllowedError'));
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: refused, readText: refused } });
  });

  try {
    const dialog = await openDialogByKeyboard(page);
    await expectInsideViewport(dialog, 'the dialog');
    await expectNoSidewaysScroll(page, dialog);
    await snapshot(page, testInfo, '1-dialog-open-390px');

    // Copy for AI chat -> refused -> the read-only box and Select all.
    const copy = dialog.getByRole('button', { name: 'Copy for AI chat' });
    await tabTo(page, copy, 'Shift+Tab');
    await page.keyboard.press('Enter');
    const copyBox = dialog.getByTestId('bulk-reorder-copy-fallback-field');
    await expect(copyBox).toBeVisible();
    await expect(copy, 'showing the fallback box does not move focus away from the button just used').toBeFocused();
    await expect(copyBox).toHaveValue(new RegExp(`${product.id}\\t${seeded.businessBProduct}\\t5\\t60`));
    await expectInsideViewport(copyBox, 'the copy fallback box');
    await expectInsideViewport(dialog.getByTestId('bulk-reorder-copy-select-all'), 'Select all');
    await expectNoSidewaysScroll(page, dialog);

    await tabTo(page, dialog.getByTestId('bulk-reorder-copy-select-all'));
    await page.keyboard.press('Space');
    const selection = await copyBox.evaluate((element: HTMLTextAreaElement) => ({
      focused: element === document.activeElement,
      start: element.selectionStart,
      end: element.selectionEnd,
      length: element.value.length
    }));
    expect(selection, 'Select all focuses the box and selects every character').toEqual({
      focused: true,
      start: 0,
      end: selection.length,
      length: selection.length
    });
    await snapshot(page, testInfo, '2-copy-fallback-select-all-390px');

    // Paste recommendations -> refused -> the paste box, typed into, then Use this text.
    const paste = dialog.getByRole('button', { name: 'Paste recommendations' });
    await tabTo(page, paste, 'Shift+Tab');
    await page.keyboard.press('Enter');
    const pasteBox = dialog.getByTestId('bulk-reorder-paste-fallback-field');
    await expect(pasteBox).toBeVisible();
    await expect(paste, 'showing the paste box does not move focus away from the button just used').toBeFocused();
    await expectInsideViewport(pasteBox, 'the paste fallback box');
    await tabTo(page, pasteBox);
    // insertText is what a keyboard paste delivers: a Tab key would move focus instead.
    await page.keyboard.insertText(`${product.id}\tSomething else\t2\t9`);
    await tabTo(page, dialog.getByRole('button', { name: 'Use this text' }));
    await page.keyboard.press('Enter');

    const mismatch = dialog.getByTestId('bulk-reorder-paste-row-accept-mismatch');
    await expect(mismatch).toBeVisible();
    await expectInsideViewport(dialog.getByTestId('bulk-reorder-paste-review'), 'the paste review list');
    await expectNoSidewaysScroll(page, dialog);
    const proposedThreshold = dialog.getByRole('spinbutton', { name: `Proposed Low Stock Threshold for ${seeded.businessBProduct}` });
    const proposedRestockTo = dialog.getByRole('spinbutton', { name: `Proposed Restock To for ${seeded.businessBProduct}` });
    await expect(proposedThreshold, 'a mismatched row is held until it is ticked').toHaveValue('5');
    await snapshot(page, testInfo, '3-paste-name-mismatch-390px');

    await tabTo(page, mismatch);
    await page.keyboard.press('Space');
    await expect(proposedThreshold).toHaveValue('2');
    await expect(proposedRestockTo).toHaveValue('9');
    await expect(dialog.getByTestId('bulk-reorder-changing-count')).toHaveText('1 product will change');
    // Ticking removes the checkbox it was on; the dialog hands focus back to its first field
    // rather than leaving it on the page behind the modal.
    await expect(dialog.getByTestId('bulk-reorder-common-threshold')).toBeFocused();
    await proposedThreshold.scrollIntoViewIfNeeded();
    await snapshot(page, testInfo, '4-paste-accepted-390px');
    await tabTo(page, dialog.getByTestId('bulk-reorder-common-threshold'), 'Shift+Tab');

    // The existing review/confirm flow, by keyboard.
    await tabTo(page, dialog.getByRole('button', { name: 'Apply changes' }));
    await page.keyboard.press('Enter');
    await expect(dialog.getByTestId('bulk-reorder-settings-confirmation')).toContainText('Apply changes to 1 product?');
    await expectInsideViewport(dialog.getByRole('button', { name: 'Confirm' }), 'Confirm');
    await snapshot(page, testInfo, '5-confirmation-390px');

    await tabTo(page, dialog.getByRole('button', { name: 'Confirm' }));
    await page.keyboard.press('Enter');
    await expect(dialog).toBeHidden();

    const saved = await (await api.get(`/api/products/${product.id}`)).json();
    expect({ lowStockThreshold: saved.lowStockThreshold, restockTo: saved.restockTo }).toEqual({ lowStockThreshold: 2, restockTo: 9 });
  } finally {
    await restoreSeededSettings(api, product.id);
  }
});

test('at 390px the real clipboard round trip needs no fallback, and Escape leaves without writing', async ({ pageAs, apiAs }, testInfo) => {
  const api = await apiAs(actors.businessBOwner);
  const product = await productByName(api, seeded.businessBProduct);

  const page = await pageAs(actors.businessBOwner, { permissions: ['clipboard-read', 'clipboard-write'] });
  const dialog = await openDialogByKeyboard(page);

  await tabTo(page, dialog.getByRole('button', { name: 'Copy for AI chat' }), 'Shift+Tab');
  await page.keyboard.press('Enter');
  await expect
    .poll(() => page.evaluate(() => navigator.clipboard.readText()), { message: 'the clipboard holds the copied table' })
    .toContain(`${product.id}\t${seeded.businessBProduct}\t5\t60`);
  await expect(dialog.getByTestId('bulk-reorder-copy-fallback')).toHaveCount(0);

  await page.evaluate((text) => navigator.clipboard.writeText(text), `Product ID\tProduct name\tLow Stock Threshold\tRestock To\n${product.id}\t${seeded.businessBProduct}\t3\t11`);
  await tabTo(page, dialog.getByRole('button', { name: 'Paste recommendations' }));
  await page.keyboard.press('Enter');

  await expect(dialog.getByRole('spinbutton', { name: `Proposed Low Stock Threshold for ${seeded.businessBProduct}` })).toHaveValue('3');
  await expect(dialog.getByRole('spinbutton', { name: `Proposed Restock To for ${seeded.businessBProduct}` })).toHaveValue('11');
  await expect(dialog.getByTestId('bulk-reorder-paste-fallback')).toHaveCount(0);
  await expect(dialog.getByTestId('bulk-reorder-paste-review')).toHaveCount(0);
  await expectNoSidewaysScroll(page, dialog);
  await dialog.getByTestId('bulk-reorder-changing-count').scrollIntoViewIfNeeded();
  await snapshot(page, testInfo, '6-real-clipboard-paste-390px');

  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  const after = await (await api.get(`/api/products/${product.id}`)).json();
  expect({ lowStockThreshold: after.lowStockThreshold, restockTo: after.restockTo }).toEqual(seededSettings);
});
