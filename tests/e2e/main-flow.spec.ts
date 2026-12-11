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

async function signOut(page: Page): Promise<void> {
  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page.getByRole('heading', { name: 'Sign in to SettleDesk' })).toBeVisible();
}

// The running example: Priya uploads the three CTR-1042 documents, Sofia confirms 392 of
// 400 bags, Marcus resolves the quantity mismatch and releases INV-8841.
test('coffee shipment CTR-1042 from upload to released invoice', async ({ page }) => {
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
      'CAD 48,250.00',
    );
    await signOut(page);
  });

  await test.step('Sofia confirms that 392 of 400 bags arrived', async () => {
    await signIn(page, 'sofia@harbourandgrain.test');
    await page.getByRole('link', { name: 'Deliveries' }).click();
    await page.getByLabel('bag arrived for CTR-1042').fill('392');
    await page.getByRole('row').filter({ hasText: 'CTR-1042' }).getByRole('button', { name: 'Confirm' }).click();
    await expect(page.getByRole('status')).toContainText('Arrival confirmed for CTR-1042: 392 of 400 bag.');
    await signOut(page);
  });

  await test.step('Marcus resolves the quantity mismatch and releases the invoice', async () => {
    await signIn(page, 'marcus@settledesk.test');
    await page.getByRole('link', { name: 'Settlement desk' }).click();
    const invoice = page.locator('mat-card').filter({ hasText: 'INV-8841' });
    await expect(invoice).toContainText('48,250.00');
    const release = invoice.getByRole('button', { name: 'Release INV-8841' });
    await expect(release).toBeDisabled();

    await invoice.getByRole('textbox').fill('Shipper confirmed 8 bags short; credit note agreed with the exporter.');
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

  await page.getByRole('link', { name: 'Lab' }).click();
  await expect(page.getByText('This is a practice failure.')).toBeVisible();
  await expect(page.getByRole('heading', { name: '1. Poison message' })).toBeVisible();
});
