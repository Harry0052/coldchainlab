import { expect, test } from '@playwright/test';

test('loads cleanly, self-contained, with a build stamp and provenance', async ({ page, baseURL }) => {
  const errors: string[] = [];
  const foreign: string[] = [];
  const origin = new URL(baseURL ?? '').origin;
  page.on('console', (message) => {
    if (message.type() === 'error') errors.push(message.text());
  });
  page.on('pageerror', (error) => errors.push(String(error)));
  page.on('requestfailed', (request) => errors.push(`request failed: ${request.url()}`));
  page.on('request', (request) => {
    const url = new URL(request.url());
    if (url.protocol.startsWith('http') && url.origin !== origin) foreign.push(request.url());
  });

  await page.goto('./');
  await expect(page.locator('h1')).toBeVisible();
  await expect(page.locator('footer')).toContainText(/commit [0-9a-f]{7}/);
  await expect(page.locator('footer')).toContainText('License');

  const version = await (await page.request.get('./version.json')).json();
  expect(version.commit).toMatch(/^[0-9a-f]{40}$/);

  await expect(page.locator('body')).not.toContainText('TODO');
  expect(errors, 'console errors and failed requests').toEqual([]);
  expect(foreign, 'requests to other origins').toEqual([]);
});

test('core feature works on the real data', async ({ page }) => {
  await page.goto('./');
  const stats = page.locator('#stats');
  // Default drill: 5 min logger, 16 C limit, no dropout.
  await expect(stats).toContainText('7.70 min');
  await expect(stats).toContainText('10.00 min');
  await expect(stats).toContainText('2.30 min after the true excursion');
  await expect(stats).toContainText('noticed');

  // Slower logger notices later.
  await page.selectOption('#cadence', '20');
  await expect(stats).toContainText('20.00 min');

  // Dropout over minutes 5-15 with a 5 min logger: the first alert moves to minute 20 and a gap alert is raised.
  await page.selectOption('#cadence', '5');
  await page.selectOption('#drop-start', '5');
  await page.selectOption('#drop-length', '10');
  await expect(stats).toContainText('12.30 min after the true excursion');
  await expect(page.locator('#events')).toContainText('Data-gap alert');
  await expect(page.locator('#events')).toContainText('logger-dropout-1');

  // Validation against the real trace.
  await expect(page.locator('#fit-stats')).toContainText('0.38');
  await expect(page.locator('#thresholds')).toContainText('16');
  // Monte Carlo: closed form is interval / 2 and sits inside the CI for every interval.
  await expect(page.locator('#mc tr')).toHaveCount(6);
  await expect(page.locator('#mc tr', { hasText: '20' }).first()).toContainText('10.000');
  await expect(page.locator('#mc .pill.good')).toHaveCount(6);

  // CSV download works.
  const download = page.waitForEvent('download');
  await page.click('#dl-mc');
  expect((await download).suggestedFilename()).toBe('coldchainlab-montecarlo.csv');
});

test('usable at phone width', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('./');
  const overflow = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
  );
  expect(overflow, 'horizontal overflow in px').toBeLessThanOrEqual(1);
});

test('still renders when the browser blocks storage', async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(window, 'localStorage', {
      get() {
        throw new DOMException('Access is denied for this document.', 'SecurityError');
      },
    });
  });
  await page.goto('./');
  await expect(page.locator('h1')).toBeVisible();
  await page.getByRole('button', { name: /theme/i }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', /^(light|dark)$/);
});
