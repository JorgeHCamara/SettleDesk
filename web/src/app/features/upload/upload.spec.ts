import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { POLL_INTERVAL_MS } from '../../core/documents.service';
import { submissionOf, trackedDocument } from '../../core/documents.service.spec';
import { ExtractedDocument, UserRole } from '../../core/models';
import { Upload } from './upload';

const SUBMISSION_URL = '/api/submissions/5b3f1c2e-0000-4000-8000-000000000001';

const invoiceFields: ExtractedDocument = {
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
};

function signIn(role: UserRole): void {
  sessionStorage.setItem(
    'settledesk.session',
    JSON.stringify({
      accessToken: 't',
      expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
      user: { id: '1', email: 'priya@northshore.test', displayName: 'Priya Nair', role },
    }),
  );
}

function pdf(name: string, size = 1670): File {
  const file = new File(['%PDF-1.4'], name, { type: 'application/pdf' });
  Object.defineProperty(file, 'size', { value: size });
  return file;
}

describe('Upload', () => {
  let fixture: ComponentFixture<Upload>;
  let http: HttpTestingController;
  let element: HTMLElement;

  async function create(role: UserRole = 'Broker', submission?: string): Promise<void> {
    signIn(role);
    TestBed.configureTestingModule({
      imports: [Upload],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), { provide: POLL_INTERVAL_MS, useValue: 1000 }],
    });
    fixture = TestBed.createComponent(Upload);
    if (submission) {
      fixture.componentRef.setInput('submission', submission);
    }
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    await settle();
  }

  /** Lets signals and effects run, then moves the polling clock forward. */
  async function settle(ms = 0): Promise<void> {
    await fixture.whenStable();
    vi.advanceTimersByTime(ms);
    await fixture.whenStable();
  }

  async function pick(...files: File[]): Promise<void> {
    const input = element.querySelector<HTMLInputElement>('input[type=file]')!;
    Object.defineProperty(input, 'files', { value: files, configurable: true });
    input.dispatchEvent(new Event('change'));
    await settle();
  }

  function button(label: string): HTMLButtonElement {
    return Array.from(element.querySelectorAll('button')).find((candidate) => candidate.textContent!.trim().startsWith(label))!;
  }

  beforeEach(() => {
    sessionStorage.clear();
    // Only the polling interval is faked. Angular's own scheduling keeps using real timers.
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
  });

  afterEach(() => {
    http.verify();
    vi.useRealTimers();
  });

  it('starts empty with the upload button disabled', async () => {
    await create();

    expect(element.textContent).toContain('No documents added yet.');
    expect(button('Upload 0').disabled).toBe(true);
  });

  it('tells other roles that they cannot upload', async () => {
    await create('Analyst');

    expect(element.textContent).toContain('Only brokers and forwarders upload documents.');
    expect(element.querySelector('input[type=file]')).toBeNull();
  });

  it('lists picked files and lets one be removed', async () => {
    await create();
    await pick(pdf('invoice.pdf'), pdf('packing-list.pdf'));

    expect(element.textContent).toContain('invoice.pdf');
    expect(button('Upload 2 documents').disabled).toBe(false);

    button('Remove invoice.pdf').click();
    await settle();

    expect(element.querySelectorAll('.upload__document')).toHaveLength(1);
    expect(button('Upload 1 document')).toBeDefined();
  });

  it('rejects files that are not PDFs, too large, empty, repeated or beyond three', async () => {
    await create();
    await pick(pdf('a.pdf'), pdf('notes.txt'), pdf('huge.pdf', 10 * 1024 * 1024 + 1), pdf('empty.pdf', 0), pdf('a.pdf'), pdf('b.pdf'), pdf('c.pdf'), pdf('d.pdf'));

    const alert = element.querySelector('[role=alert]')!.textContent!;
    expect(alert).toContain('notes.txt: only PDF files are accepted.');
    expect(alert).toContain('huge.pdf: a document can be at most 10 MB.');
    expect(alert).toContain('empty.pdf: the file is empty.');
    expect(alert).toContain('a.pdf: already added.');
    expect(alert).toContain('d.pdf: a submission holds at most 3 documents.');
    expect(element.querySelectorAll('.upload__document')).toHaveLength(3);
  });

  it('accepts dropped files', async () => {
    await create();
    const drop = new Event('drop') as DragEvent;
    Object.defineProperty(drop, 'dataTransfer', { value: { files: [pdf('dropped.pdf')] } });

    element.querySelector('.upload__drop')!.dispatchEvent(drop);
    await settle();

    expect(element.textContent).toContain('dropped.pdf');
  });

  it('uploads, then shows Received and later Completed with the invoice fields', async () => {
    await create();
    await pick(pdf('commercial-invoice-INV-8841.pdf'));

    button('Upload 1 document').click();
    await settle();
    expect(element.querySelector('mat-progress-bar')).not.toBeNull();
    http.expectOne({ method: 'POST', url: '/api/submissions' }).flush(submissionOf(trackedDocument()));
    await settle();

    expect(element.querySelector('app-status-chip')!.textContent).toContain('Received');
    expect(element.textContent).toContain('The documents are being read.');

    http.expectOne(SUBMISSION_URL).flush(submissionOf(trackedDocument({ status: 'EXTRACTING' })));
    await settle();
    expect(element.querySelector('app-status-chip')!.textContent).toContain('Extracting');

    await settle(1000);
    http.expectOne(SUBMISSION_URL).flush(submissionOf(trackedDocument({ status: 'COMPLETED', extraction: invoiceFields })));
    await settle();

    expect(element.querySelector('app-status-chip')!.textContent).toContain('Completed');
    expect(element.querySelector('.upload__summary')!.textContent).toMatch(/INV-8841\s+· CAD 288,000\.00\s+· 400 tonnes/);
    expect(element.textContent).toContain('Every document has been processed.');
    expect(element.querySelector('a[href="/documents/d0c5e7a1-0000-4000-8000-000000000001"]')).not.toBeNull();

    await settle(5000);
  });

  it('shows the retry note and then Needs attention for a document that cannot be read', async () => {
    await create('Forwarder', '5b3f1c2e-0000-4000-8000-000000000001');
    const failed = (receiveCount: number) => ({
      at: '2026-12-09T14:00:05Z',
      stage: 'Extract' as const,
      outcome: 'Failed' as const,
      receiveCount,
      error: 'DocumentUnreadableException: The file is not a readable PDF.',
    });

    http.expectOne(SUBMISSION_URL).flush(submissionOf(trackedDocument({ status: 'EXTRACTING', attempts: [failed(1)] })));
    await settle();
    expect(element.querySelector('.upload__note')!.textContent).toContain('Attempt 1 of 3 failed. Trying again.');

    await settle(1000);
    http.expectOne(SUBMISSION_URL).flush(
      submissionOf(trackedDocument({ status: 'NEEDS_ATTENTION', attempts: [failed(1), failed(2), failed(3)] })),
    );
    await settle();

    expect(element.querySelector('app-status-chip')!.textContent).toContain('Needs attention');
    expect(element.querySelector('.upload__note')!.textContent).toContain('Could not be read after 3 attempts.');
    await settle(5000);
  });

  it('shows the validation errors the API returns', async () => {
    await create();
    await pick(pdf('photo.pdf'));

    button('Upload 1 document').click();
    await settle();
    http
      .expectOne('/api/submissions')
      .flush({ title: 'Validation failed', errors: { 'Files[0]': ['photo.pdf is not a PDF file.'] } }, { status: 400, statusText: 'Bad Request' });
    await settle();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('photo.pdf is not a PDF file.');
    expect(button('Upload 1 document').disabled).toBe(false);
  });

  it('shows the problem detail when storage is unavailable', async () => {
    await create();
    await pick(pdf('invoice.pdf'));

    button('Upload 1 document').click();
    await settle();
    http
      .expectOne('/api/submissions')
      .flush({ detail: 'Object storage did not accept invoice.pdf. Try the upload again.' }, { status: 503, statusText: 'Service Unavailable' });
    await settle();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('Object storage did not accept invoice.pdf.');
  });

  it('offers a retry when the status cannot be refreshed', async () => {
    await create('Broker', '5b3f1c2e-0000-4000-8000-000000000001');
    http.expectOne(SUBMISSION_URL).flush(null, { status: 500, statusText: 'Server Error' });
    await settle();
    expect(element.querySelector('[role=alert]')!.textContent).toContain('could not be loaded');

    button('Try again').click();
    await settle();
    http.expectOne(SUBMISSION_URL).flush(submissionOf(trackedDocument({ status: 'COMPLETED', extraction: invoiceFields })));
    await settle();

    expect(element.textContent).toContain('INV-8841');
  });

  it('goes back to an empty form for another upload', async () => {
    await create('Broker', '5b3f1c2e-0000-4000-8000-000000000001');
    http.expectOne(SUBMISSION_URL).flush(submissionOf(trackedDocument({ status: 'COMPLETED', extraction: invoiceFields })));
    await settle();

    button('Upload more documents').click();
    await settle();

    expect(element.textContent).toContain('No documents added yet.');
  });
});
