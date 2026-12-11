import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { POLL_INTERVAL_MS } from '../../core/documents.service';
import { trackedDocument } from '../../core/documents.service.spec';
import { DocumentReview } from './document-review';

const URL = '/api/documents/d0c5e7a1-0000-4000-8000-000000000001';

describe('DocumentReview', () => {
  let fixture: ComponentFixture<DocumentReview>;
  let http: HttpTestingController;
  let element: HTMLElement;

  async function settle(ms = 0): Promise<void> {
    await fixture.whenStable();
    vi.advanceTimersByTime(ms);
    await fixture.whenStable();
  }

  beforeEach(async () => {
    // Only the polling interval is faked. Angular's own scheduling keeps using real timers.
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    TestBed.configureTestingModule({
      imports: [DocumentReview],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), { provide: POLL_INTERVAL_MS, useValue: 1000 }],
    });
    fixture = TestBed.createComponent(DocumentReview);
    fixture.componentRef.setInput('id', 'd0c5e7a1-0000-4000-8000-000000000001');
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    await settle();
  });

  afterEach(() => {
    http.verify();
    vi.useRealTimers();
  });

  it('shows a progress bar while loading', () => {
    expect(element.querySelector('mat-progress-bar')).not.toBeNull();
    http.expectOne(URL).flush(trackedDocument({ status: 'COMPLETED' }));
  });

  it('shows the extracted invoice fields and the attempt trail', async () => {
    http.expectOne(URL).flush(
      trackedDocument({
        status: 'COMPLETED',
        attempts: [
          { at: '2026-12-09T14:00:00Z', stage: 'Upload', outcome: 'Succeeded', receiveCount: null, error: null },
          { at: '2026-12-09T14:00:03Z', stage: 'Extract', outcome: 'Succeeded', receiveCount: 1, error: null },
        ],
        extraction: {
          documentType: 'CommercialInvoice',
          documentReference: 'INV-8841',
          contractReference: 'CTR-1042',
          parties: { seller: 'Wascana Plains Grain Co-operative', buyer: 'Harbour and Grain Terminals Ltd.', broker: 'Northshore Grain Brokerage', carrier: null },
          commodity: 'Canola, No. 1 Canada',
          quantity: 400,
          quantityUnit: 'tonne',
          grossWeightKg: null,
          netWeightKg: null,
          currency: 'CAD',
          unitPrice: 720.00,
          totalAmount: 288000,
          documentDate: '2026-10-22',
          portOfLoading: 'Moose Jaw',
          portOfDischarge: 'Vancouver',
        },
      }),
    );
    await settle();

    const fields = Object.fromEntries(
      Array.from(element.querySelectorAll('.review__field')).map((field) => [
        field.querySelector('dt')!.textContent!.trim(),
        field.querySelector('dd')!.textContent!.trim(),
      ]),
    );
    expect(fields).toMatchObject({
      'Document type': 'Commercial invoice',
      'Document reference': 'INV-8841',
      'Contract reference': 'CTR-1042',
      'Total amount': 'CAD 288,000.00',
      'Unit price': 'CAD 720.00',
      Quantity: '400 tonnes',
      Buyer: 'Harbour and Grain Terminals Ltd.',
    });
    expect(fields['Carrier']).toBeUndefined();
    expect(fields['Gross weight']).toBeUndefined();
    expect(element.querySelector('app-status-chip')!.textContent).toContain('Completed');
    expect(element.querySelectorAll('.review__attempts tbody tr')).toHaveLength(2);
    expect(element.querySelector('a[href="/upload?submission=5b3f1c2e-0000-4000-8000-000000000001"]')).not.toBeNull();
    await settle(5000);
  });

  it('keeps polling while the document is being processed', async () => {
    http.expectOne(URL).flush(trackedDocument({ status: 'RECEIVED' }));
    await settle();
    expect(element.textContent).toContain('The fields appear here once the document has been read.');
    expect(element.textContent).toContain('No attempts recorded yet.');

    await settle(1000);
    http.expectOne(URL).flush(trackedDocument({ status: 'EXTRACTING' }));
    await settle();
    expect(element.querySelector('app-status-chip')!.textContent).toContain('Extracting');

    await settle(1000);
    http.expectOne(URL).flush(trackedDocument({ status: 'COMPLETED' }));
    await settle(5000);
  });

  it('shows the failed attempts of a document that needs attention', async () => {
    const failed = (receiveCount: number) => ({
      at: '2026-12-09T14:00:05Z',
      stage: 'Extract' as const,
      outcome: 'Failed' as const,
      receiveCount,
      error: 'DocumentUnreadableException: The file is not a readable PDF.',
    });
    http.expectOne(URL).flush(trackedDocument({ status: 'NEEDS_ATTENTION', attempts: [failed(1), failed(2), failed(3)] }));
    await settle();

    expect(element.querySelector('app-status-chip')!.textContent).toContain('Needs attention');
    expect(element.textContent).toContain('No fields could be read from this document.');
    const rows = element.querySelectorAll('.review__attempt--failed');
    expect(rows).toHaveLength(3);
    expect(rows[2].textContent).toContain('The file is not a readable PDF.');
    await settle(5000);
  });

  it('says so when the document does not exist', async () => {
    http.expectOne(URL).flush({ title: 'Document not found' }, { status: 404, statusText: 'Not Found' });
    await settle();

    expect(element.querySelector('h1')!.textContent).toContain('Document not found');
  });

  it('shows an error with a retry that reloads', async () => {
    http.expectOne(URL).flush(null, { status: 500, statusText: 'Server Error' });
    await settle();
    expect(element.querySelector('[role=alert]')!.textContent).toContain('could not be loaded');

    element.querySelector<HTMLButtonElement>('[role=alert] button')!.click();
    await settle();
    http.expectOne(URL).flush(trackedDocument({ status: 'COMPLETED' }));
    await settle();

    expect(element.querySelector('h1')!.textContent).toContain('commercial-invoice-INV-8841.pdf');
  });
});
