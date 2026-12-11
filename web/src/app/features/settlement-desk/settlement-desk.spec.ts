import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Discrepancy, Invoice, SettlementQueue } from '../../core/models';
import { SettlementDesk } from './settlement-desk';

const QUEUE_URL = '/api/settlement/queue';

const mismatch: Discrepancy = {
  id: 'd15c0000-0000-4000-8000-000000000001',
  type: 'QuantityMismatch',
  expected: '392 tonne',
  actual: '400 tonne',
  detail: 'Invoice INV-8841 bills 400 tonne; the realized delivery for CTR-1042 is 392.',
  status: 'Open',
  raisedAt: '2026-11-18T15:00:00Z',
  resolutionNote: null,
  resolvedBy: null,
  resolvedAt: null,
  priceAdjustmentPerUnit: null,
};

const dockage: Discrepancy = {
  ...mismatch,
  id: 'd15c0000-0000-4000-8000-000000000002',
  type: 'QualityAdjustment',
  expected: 'dockage up to 1 %',
  actual: 'dockage 2.5 %',
  detail:
    'The delivery for CTR-1042 unloaded with 2.5 % dockage; the contract allows 1 %. The 1.5 points above the allowance change the price by CAD -10.80 per tonne, CAD -4,320.00 on the 400 tonne of invoice INV-8841.',
  priceAdjustmentPerUnit: -10.8,
};

function inv8841(overrides: Partial<Invoice> = {}): Invoice {
  return {
    id: '1e000000-0000-4000-8000-000000008841',
    reference: 'INV-8841',
    issuerName: 'Wascana Plains Grain Co-operative',
    contractId: 'c0471ac7-0000-4000-8000-000000001042',
    contractReference: 'CTR-1042',
    deliveryId: 'de11fe47-0000-4000-8000-000000000001',
    documentId: 'd0c00000-0000-4000-8000-000000000001',
    amount: 288000,
    currency: 'CAD',
    quantity: 400,
    quantityUnit: 'tonne',
    status: 'Held',
    createdAt: '2026-11-18T14:00:00Z',
    releasedBy: null,
    releasedAt: null,
    discrepancies: [mismatch],
    ...overrides,
  };
}

const NOTE = 'Short-shipped 8 tonnes; credit note CN-221 agreed.';

describe('SettlementDesk', () => {
  let fixture: ComponentFixture<SettlementDesk>;
  let http: HttpTestingController;
  let element: HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [SettlementDesk],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(SettlementDesk);
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => http.verify());

  async function show(queue: SettlementQueue): Promise<void> {
    http.expectOne(QUEUE_URL).flush(queue);
    await fixture.whenStable();
  }

  function button(label: string): HTMLButtonElement {
    const found = Array.from(element.querySelectorAll('button')).find((candidate) => candidate.textContent?.trim() === label);
    if (!found) {
      throw new Error(`No button labelled "${label}".`);
    }

    return found;
  }

  async function typeNote(text: string): Promise<void> {
    const textarea = element.querySelector('textarea')!;
    textarea.value = text;
    textarea.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  it('shows a progress bar while loading', () => {
    expect(element.querySelector('mat-progress-bar')).not.toBeNull();
    http.expectOne(QUEUE_URL).flush({ held: [], proposed: [] });
  });

  it('says so when nothing is held and nothing waits', async () => {
    await show({ held: [], proposed: [] });

    expect(element.textContent).toContain('No invoice is held.');
    expect(element.textContent).toContain('No matched invoice is waiting for release.');
  });

  it('shows the held invoice with its quantity mismatch, and release is blocked', async () => {
    await show({ held: [inv8841()], proposed: [] });

    const card = element.querySelector('mat-card')!.textContent!;
    expect(card).toContain('INV-8841');
    expect(card).toContain('Wascana Plains Grain Co-operative');
    expect(card).toContain('CTR-1042');
    expect(card).toContain('CAD288,000.00');
    expect(card).toContain('Quantity mismatch');
    expect(card).toContain('the realized delivery for CTR-1042 is 392');
    expect(card).toContain('392 tonne');
    expect(button('Release INV-8841').disabled).toBe(true);
    expect(card).toContain('Resolve every discrepancy before releasing.');
    expect(element.querySelector('a')!.getAttribute('href')).toBe('/documents/d0c00000-0000-4000-8000-000000000001');
  });

  it('shows a quality adjustment with what was found and the price adjustment per tonne', async () => {
    await show({ held: [inv8841({ discrepancies: [dockage] })], proposed: [] });

    const text = element.textContent!;
    expect(text).toContain('Quality adjustment');
    expect(text).toContain('dockage up to 1 %');
    expect(text).toContain('Found');
    expect(text).toContain('dockage 2.5 %');
    expect(text).toContain('Price adjustment');
    expect(text).toContain('CAD -10.80 per tonne');
    expect(button('Release INV-8841').disabled).toBe(true);
  });

  it('labels the note field with the discrepancy it belongs to', async () => {
    await show({ held: [inv8841()], proposed: [] });

    expect(element.querySelector('mat-label')!.textContent).toContain('Resolution note for Quantity mismatch on INV-8841');
  });

  it('needs a note before a discrepancy can be resolved', async () => {
    await show({ held: [inv8841()], proposed: [] });
    expect(button('Resolve').disabled).toBe(true);

    await typeNote('   ');
    expect(button('Resolve').disabled).toBe(true);

    await typeNote(NOTE);
    expect(button('Resolve').disabled).toBe(false);
  });

  it('resolves with the note, then releases the invoice', async () => {
    await show({ held: [inv8841()], proposed: [] });
    await typeNote(`  ${NOTE} `);

    button('Resolve').click();
    const resolve = http.expectOne(`/api/discrepancies/${mismatch.id}/resolve`);
    expect(resolve.request.method).toBe('POST');
    expect(resolve.request.body).toEqual({ note: NOTE });
    resolve.flush(
      inv8841({
        discrepancies: [
          { ...mismatch, status: 'Resolved', resolutionNote: NOTE, resolvedBy: 'marcus@settledesk.test', resolvedAt: '2026-11-20T13:00:00Z' },
        ],
      }),
    );
    await fixture.whenStable();

    expect(element.querySelector('textarea')).toBeNull();
    expect(element.textContent).toContain(NOTE);
    expect(element.textContent).toContain('marcus@settledesk.test');
    expect(element.querySelector('[role=status]')!.textContent).toContain('Quantity mismatch on INV-8841 resolved.');
    expect(button('Release INV-8841').disabled).toBe(false);

    button('Release INV-8841').click();
    const release = http.expectOne('/api/invoices/1e000000-0000-4000-8000-000000008841/release');
    expect(release.request.method).toBe('POST');
    release.flush(inv8841({ status: 'Released', discrepancies: [] }));
    await fixture.whenStable();

    expect(element.querySelector('mat-card')).toBeNull();
    expect(element.textContent).toContain('No invoice is held.');
    expect(element.querySelector('[role=status]')!.textContent).toContain('INV-8841 released for settlement.');
  });

  it('releases a matched invoice straight from the proposed list', async () => {
    await show({ held: [], proposed: [inv8841({ status: 'Matched', discrepancies: [] })] });
    expect(element.textContent).toContain('Matched, ready to release (1)');

    button('Release INV-8841').click();
    http.expectOne('/api/invoices/1e000000-0000-4000-8000-000000008841/release').flush(inv8841({ status: 'Released', discrepancies: [] }));
    await fixture.whenStable();

    expect(element.textContent).toContain('Matched, ready to release (0)');
  });

  it("shows the API's reason when an action is refused, and keeps the invoice", async () => {
    await show({ held: [], proposed: [inv8841({ status: 'Matched', discrepancies: [] })] });

    button('Release INV-8841').click();
    http
      .expectOne('/api/invoices/1e000000-0000-4000-8000-000000008841/release')
      .flush({ title: 'Not possible in the current state', detail: 'Invoice is already released.' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('Invoice is already released.');
    expect(element.querySelector('mat-card')).not.toBeNull();
    expect(button('Release INV-8841').disabled).toBe(false);
  });

  it('shows a plain message when the server fails during an action', async () => {
    await show({ held: [inv8841()], proposed: [] });
    await typeNote(NOTE);

    button('Resolve').click();
    http.expectOne(`/api/discrepancies/${mismatch.id}/resolve`).flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('The discrepancy could not be resolved. Try again.');
    expect(element.querySelector('textarea')!.value).toBe(NOTE);
  });

  it('tells someone who is not an analyst that the desk is not theirs', async () => {
    http.expectOne(QUEUE_URL).flush(null, { status: 403, statusText: 'Forbidden' });
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('The settlement desk is for analysts.');
  });

  it('shows an error with a retry that reloads', async () => {
    http.expectOne(QUEUE_URL).flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    expect(element.querySelector('[role=alert]')!.textContent).toContain('could not be loaded');

    button('Try again').click();
    await show({ held: [inv8841()], proposed: [] });

    expect(element.textContent).toContain('Held invoices (1)');
  });
});
