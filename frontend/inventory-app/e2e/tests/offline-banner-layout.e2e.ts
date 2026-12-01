import type { Locator, Page } from '@playwright/test';
import { actors, expect, test } from '../fixtures/harness';

/**
 * The offline indicator (issue #1391) in a real browser, at 390px and on a desktop width.
 *
 * Playwright's `setOffline` is what the browser itself does when the device loses its network: it
 * flips `navigator.onLine` and fires the window's `offline`/`online` events, the only signals the
 * indicator reads. This checks what jsdom cannot: the strip is laid out inside the viewport without
 * sideways scrolling, it does not overlap the user control or the narrow layout's menu opener, the
 * page underneath keeps what was typed into it, and going back online hides the strip without a
 * navigation or a reload. It **writes nothing**: no form is submitted.
 *
 * Real-device airplane mode and the installed app are #1390's manual checks, not this test's.
 */
const viewports = [
  { name: '390px phone', width: 390, height: 844 },
  { name: 'desktop', width: 1280, height: 800 }
] as const;

const message = "You're offline. Reconnect to continue using Restockroo.";

/** One CSS pixel of slack: a laid-out box edge is fractional, a viewport bound is not. */
const tolerance = 1;

async function boxOf(locator: Locator): Promise<{ x: number; y: number; width: number; height: number }> {
  const box = await locator.boundingBox();
  expect(box).not.toBeNull();
  return box!;
}

function overlaps(a: { x: number; y: number; width: number; height: number }, b: typeof a): boolean {
  return a.x < b.x + b.width - tolerance && b.x < a.x + a.width - tolerance && a.y < b.y + b.height - tolerance && b.y < a.y + a.height - tolerance;
}

async function pageWidthFits(page: Page): Promise<boolean> {
  return page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1);
}

for (const viewport of viewports) {
  test(`at ${viewport.name} the offline banner fits, covers no control, and leaves the page alone`, async ({ pageAs }) => {
    const page = await pageAs(actors.businessAOwner);
    await page.setViewportSize({ width: viewport.width, height: viewport.height });

    await page.goto('/expenses/new');
    const firstField = page.getByLabel('Description');
    await expect(firstField).toBeVisible();
    await firstField.fill('Typed while online');

    const banner = page.getByTestId('offline-banner');
    await expect(banner).toHaveCount(0);
    const urlBefore = page.url();
    const navigations: string[] = [];
    page.on('framenavigated', (frame) => {
      if (frame === page.mainFrame()) {
        navigations.push(frame.url());
      }
    });

    await page.context().setOffline(true);

    await expect(banner).toHaveCount(1);
    await expect(banner).toHaveText(message);
    await expect(page.getByTestId('offline-banner-region')).toHaveAttribute('aria-live', 'polite');

    const bannerBox = await boxOf(banner);
    expect(bannerBox.x).toBeGreaterThanOrEqual(-tolerance);
    expect(bannerBox.x + bannerBox.width).toBeLessThanOrEqual(viewport.width + tolerance);
    expect(await pageWidthFits(page)).toBe(true);

    const userControl = page.locator('header app-user-menu button').first();
    await expect(userControl).toBeVisible();
    expect(overlaps(bannerBox, await boxOf(userControl))).toBe(false);
    const opener = page.locator('header button[aria-controls="primary-navigation"]');
    if ((await opener.count()) > 0) {
      expect(overlaps(bannerBox, await boxOf(opener))).toBe(false);
    }

    await page.context().setOffline(false);

    await expect(banner).toHaveCount(0);
    await expect(firstField).toHaveValue('Typed while online');
    expect(page.url()).toBe(urlBefore);
    expect(navigations).toEqual([]);
  });
}
