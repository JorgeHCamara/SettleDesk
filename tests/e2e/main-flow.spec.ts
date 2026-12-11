import { expect, Page, test } from '@playwright/test';
import path from 'node:path';

const PASSWORD = process.env.SEED_USER_PASSWORD ?? 'SettleDesk-Demo-2026!';
const SAMPLES = path.resolve(__dirname, '../../samples/documents');

async function signIn(page: Page, email: string): Promise<void> {
  await page.goto('/login');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(PASSWORD);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('navigation', { name: 'Main' })).toBeVisible();
}

// How long the upload page may wait for the three documents. Cold Lambda starts on a slow
// machine need more than the default.
const PIPELINE_TIMEOUT = Number(process.env.SETTLEDESK_PIPELINE_TIMEOUT_MS ?? 150_000);

// With SETTLEDESK_SCREENSHOTS=1 the flow also writes the screenshots the README shows.
const SCREENSHOTS = process.env.SETTLEDESK_SCREENSHOTS ? path.resolve(__dirname, '../../docs/screenshots') : null;
const GRAFANA_URL = process.env.SETTLEDESK_GRAFANA_URL ?? 'http://localhost:3000';

async function shot(page: Page, name: string): Promise<void> {
  if (SCREENSHOTS) {
    await page.screenshot({ path: path.join(SCREENSHOTS, `${name}.png`) });
  }
}

async function signOut(page: Page): Promise<void> {
  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByRole('heading', { name: 'Sign in to SettleDesk' })).toBeVisible();
}

// The running example: Priya uploads the three CTR-1042 documents, Sofia confirms that all
// 400 tonnes arrived with 2.5 percent dockage against an allowance of 1.0, Marcus resolves the
// quality adjustment (CAD -10.80 per tonne) and releases INV-8841. The second scenario, 392 of
// 400 tonnes, is covered by the API tests.
test('canola shipment CTR-1042 from upload to released invoice', async ({ page }) => {
  await test.step('Priya uploads the bill of lading, the invoice and the packing list', async () => {
    await signIn(page, 'priya@northshore.test');
    await page.getByRole('link', { name: 'Upload' }).click();
    await page.locator('input[type=file]').setInputFiles([
      path.join(SAMPLES, 'bill-of-lading-BL-20417.pdf'),
      path.join(SAMPLES, 'commercial-invoice-INV-8841.pdf'),
      path.join(SAMPLES, 'packing-list-PL-5530.pdf'),
    ]);
    await page.getByLabel('Contract reference (optional)').fill('CTR-1042');
    await page.getByRole('button', { name: 'Upload 3 documents' }).click();

    // The page polls on its own until the pipeline has read all three.
    await expect(page.getByText('Every document has been processed.')).toBeVisible({ timeout: PIPELINE_TIMEOUT });
    await expect(page.locator('.upload__document').filter({ hasText: 'Completed' })).toHaveCount(3);
    await expect(page.locator('.upload__document').filter({ hasText: 'commercial-invoice-INV-8841.pdf' })).toContainText(
      'CAD 288,000.00',
    );
    await shot(page, 'upload-completed');
    await signOut(page);
  });

  await test.step('Sofia confirms 400 tonnes of No. 1 Canada with 2.5 percent dockage', async () => {
    await signIn(page, 'sofia@harbourandgrain.test');
    await page.getByRole('link', { name: 'Deliveries' }).click();
    await expect(page.getByLabel('tonne arrived for CTR-1042')).toHaveValue('400');
    await expect(page.getByLabel('Grade at unload for CTR-1042')).toHaveValue('No. 1 Canada');
    await page.getByLabel('Dockage percent for CTR-1042').fill('2.5');
    await page.getByRole('row').filter({ hasText: 'CTR-1042' }).getByRole('button', { name: 'Confirm' }).click();
    await expect(page.getByRole('status')).toContainText('Arrival confirmed for CTR-1042: 400 of 400 tonne.');
    await expect(page.getByRole('row').filter({ hasText: 'CTR-1042' })).toContainText('No. 1 Canada, 2.5 % dockage');
    await signOut(page);
  });

  await test.step('Marcus resolves the quality adjustment and releases the invoice', async () => {
    await signIn(page, 'marcus@settledesk.test');
    await page.getByRole('link', { name: 'Settlement desk' }).click();
    const invoice = page.locator('mat-card').filter({ hasText: 'INV-8841' });
    await expect(invoice).toContainText('288,000.00');
    const release = invoice.getByRole('button', { name: 'Release INV-8841' });
    await expect(invoice).toContainText('Quality adjustment');
    await expect(invoice).toContainText('dockage 2.5 %');
    await expect(invoice).toContainText('CAD -10.80 per tonne');
    await expect(release).toBeDisabled();
    await shot(page, 'settlement-desk-held');

    await invoice.getByRole('textbox').fill('Terminal confirmed 2.5 % dockage; credit note CN-305 for CAD 4,320.00 agreed with the elevator.');
    await invoice.getByRole('button', { name: 'Resolve' }).click();
    await expect(page.getByRole('status')).toContainText('on INV-8841 resolved.');

    await release.click();
    await expect(page.getByRole('status')).toContainText('INV-8841 released for settlement.');
    await expect(page.getByText('No invoice is held. Nothing needs a decision.')).toBeVisible();
  });
});

test('the operator sees the console and the lab, with the practice banner', async ({ page }) => {
  await signIn(page, 'ana@settledesk.test');
  await page.getByRole('link', { name: 'Operator console' }).click();
  await expect(page.getByRole('heading', { name: 'Queue depths' })).toBeVisible();
  await expect(page.getByRole('rowheader', { name: 'ingest-dlq' })).toBeVisible();
  await shot(page, 'operator-console');

  await page.getByRole('link', { name: 'Lab' }).click();
  await expect(page.getByText('This is a practice failure.')).toBeVisible();
  await expect(page.getByRole('heading', { name: '1. Poison message' })).toBeVisible();
});

test('the ingest pipeline dashboard for the README', async ({ page }) => {
  test.skip(!SCREENSHOTS, 'only when SETTLEDESK_SCREENSHOTS is set');
  await page.goto(`${GRAFANA_URL}/d/settledesk-ingest/ingest-pipeline?from=now-15m&to=now&kiosk`);
  await expect(page.getByText('Messages in dead-letter queues')).toBeVisible({ timeout: 30_000 });
  await page.waitForTimeout(5_000); // the panels draw after their queries return
  await shot(page, 'grafana-ingest-pipeline');
});
