import { actors, expect, test } from '../fixtures/harness';

/**
 * The rendered layout of the Dashboard's "Import your Nayax sales history" reminder (issue #1354)
 * on a 390px phone screen: the alert, its title, its detail line and both of its actions are inside
 * the viewport, and neither the alert nor the page scrolls sideways.
 *
 * This is a browser test because jsdom computes no layout: the Jest specs beside the component
 * assert what is rendered and when, but "reads correctly at 390px" is only checkable against real
 * laid-out boxes with the application's compiled Tailwind CSS.
 *
 * The reminder read is answered in the browser with an eligible state - the one thing this test
 * stubs - so the layout check does not depend on the fixture's Nayax connection, plan or recorded
 * facts, and does not change when another test records one. Everything else is the real application:
 * the real Dashboard, the real access answer and capability gate, the real alert component and
 * its real styles. It **writes nothing**: "Don't remind me" is never pressed.
 */
const narrowViewport = { width: 390, height: 844 };

/** One CSS pixel of slack: a laid-out box edge is fractional, a viewport bound is not. */
const tolerance = 1;

test('at 390px the sales history reminder and both its actions fit without sideways scrolling', async ({ pageAs }) => {
  const page = await pageAs(actors.businessAOwner);
  await page.setViewportSize(narrowViewport);

  await page.route('**/api/imports/sales-history-reminder', (route) =>
    route.request().method() === 'GET'
      ? route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            shown: true,
            firstSalesImportAtUtc: null,
            firstSalesImportBy: null,
            dismissedAtUtc: null,
            dismissedBy: null
          })
        })
      : route.abort()
  );

  await page.goto('/');

  const alert = page.getByTestId('sales-history-reminder');
  await expect(alert).toBeVisible();
  await alert.scrollIntoViewIfNeeded();

  await expect(page.getByTestId('sales-history-reminder-title')).toHaveText('Import your Nayax sales history');
  const link = page.getByRole('link', { name: 'Import sales' });
  const dismiss = page.getByRole('button', { name: "Don't remind me" });
  await expect(link).toBeVisible();
  await expect(dismiss).toBeVisible();

  for (const box of [
    await alert.boundingBox(),
    await page.getByTestId('sales-history-reminder-detail').boundingBox(),
    await link.boundingBox(),
    await dismiss.boundingBox()
  ]) {
    expect(box).not.toBeNull();
    expect(box!.x).toBeGreaterThanOrEqual(-tolerance);
    expect(box!.x + box!.width).toBeLessThanOrEqual(narrowViewport.width + tolerance);
  }

  // The detail line wraps inside the alert rather than widening it.
  const overflow = await alert.evaluate((element) => element.scrollWidth - element.clientWidth);
  expect(overflow).toBeLessThanOrEqual(tolerance);

  const pageOverflow = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth
  );
  expect(pageOverflow).toBeLessThanOrEqual(tolerance);

  if (process.env['SALES_HISTORY_REMINDER_SCREENSHOT']) {
    await alert.screenshot({ path: process.env['SALES_HISTORY_REMINDER_SCREENSHOT'] });
  }
});
