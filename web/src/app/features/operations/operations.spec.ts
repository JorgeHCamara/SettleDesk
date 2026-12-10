import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { DeadLetter, LedgerDocument, QueueDepth } from '../../core/models';
import { Operations } from './operations';

const DOCUMENT_ID = 'd0c5e7a1-0000-4000-8000-000000000017';

const depths: QueueDepth[] = [
  { queue: 'ingest-queue', isDeadLetter: false, visible: 0, inFlight: 0 },
  { queue: 'ingest-dlq', isDeadLetter: true, visible: 1, inFlight: 0 },
  { queue: 'match-queue', isDeadLetter: false, visible: 0, inFlight: 0 },
  { queue: 'match-dlq', isDeadLetter: true, visible: 0, inFlight: 0 },
];

const corruptPdf: DeadLetter = {
  messageId: 'm-1',
  queue: 'ingest-dlq',
  documentId: DOCUMENT_ID,
  submissionId: '5b3f1c2e-0000-4000-8000-000000000017',
  storageKey: `incoming/5b3f1c2e-0000-4000-8000-000000000017/${DOCUMENT_ID}.pdf`,
  sentAt: '2026-12-10T09:00:00Z',
  ledgerStatus: 'NEEDS_ATTENTION',
  lastError: 'The file is not a readable PDF.',
};

const ledgerDocument: LedgerDocument = {
  documentId: DOCUMENT_ID,
  submissionId: corruptPdf.submissionId!,
  status: 'NEEDS_ATTENTION',
  storageKey: corruptPdf.storageKey!,
  updatedAt: '2026-12-10T09:02:00Z',
  attempts: [
    { at: '2026-12-10T09:00:01Z', stage: 'Extract', outcome: 'Failed', receiveCount: 1, error: 'The file is not a readable PDF.', note: null },
    { at: '2026-12-10T09:05:00Z', stage: 'Redrive', outcome: 'Succeeded', receiveCount: null, error: null, note: 'Redrive run r-1 by Ana Costa.' },
  ],
};

describe('Operations', () => {
  let fixture: ComponentFixture<Operations>;
  let http: HttpTestingController;
  let element: HTMLElement;

  async function flushLists(ingest: DeadLetter[] = [corruptPdf], match: DeadLetter[] = []): Promise<void> {
    http.expectOne('/api/admin/queues').flush(depths);
    http.expectOne('/api/admin/dead-letters/ingest').flush(ingest);
    http.expectOne('/api/admin/dead-letters/match').flush(match);
    await fixture.whenStable();
  }

  function button(label: string): HTMLButtonElement {
    return Array.from(element.querySelectorAll('button')).find((candidate) => candidate.textContent?.trim() === label)!;
  }

  async function type(selector: string, value: string): Promise<void> {
    const input = element.querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [Operations],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(Operations);
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => http.verify());

  it('shows the queue depths and the dead letter with its ledger state', async () => {
    await flushLists();

    const text = element.textContent!;
    expect(text).toContain('ingest-queue');
    expect(text).toContain(DOCUMENT_ID);
    expect(text).toContain('NEEDS_ATTENTION');
    expect(text).toContain('The file is not a readable PDF.');
    expect(text).toContain('match-dlq is empty.');
    expect(element.querySelectorAll('.operations__row--alert').length).toBe(1);
  });

  it('offers a retry when the queues cannot be loaded', async () => {
    // The two dead-letter requests were started with it; they are cancelled when the first one fails.
    const others = http.match((request) => request.url.startsWith('/api/admin/dead-letters/'));
    http.expectOne('/api/admin/queues').flush('down', { status: 503, statusText: 'Service Unavailable' });
    expect(others.every((request) => request.cancelled)).toBe(true);
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('The queues could not be loaded.');
    expect(button('Try again')).toBeTruthy();
  });

  it('does not offer a redrive for an empty dead-letter queue', async () => {
    await flushLists();

    expect(button('Redrive match-dlq').disabled).toBe(true);
    expect(button('Redrive ingest-dlq').disabled).toBe(false);
  });

  it('redrives only after REDRIVE is typed, and sends a run id', async () => {
    await flushLists();
    button('Redrive ingest-dlq').click();
    await fixture.whenStable();

    expect(button('Redrive now').disabled).toBe(true);
    await type('#confirm-ingest', 'redrive');
    expect(button('Redrive now').disabled).toBe(true);
    await type('#confirm-ingest', 'REDRIVE');
    button('Redrive now').click();
    await fixture.whenStable();

    const request = http.expectOne('/api/admin/dead-letters/ingest/redrive');
    expect(request.request.body).toEqual({ confirm: 'REDRIVE' });
    const runId = request.request.headers.get('Idempotency-Key')!;
    expect(runId).toMatch(/^[0-9a-f-]{36}$/);
    request.flush({ runId, queue: 'ingest-dlq', moved: 1, alreadyRun: false });
    await fixture.whenStable();
    await flushLists([]);

    expect(element.querySelector('[role=status]')!.textContent).toContain('1 message(s) moved out of ingest-dlq');
    expect(element.textContent).toContain('ingest-dlq is empty.');
  });

  it('keeps the run id when the redrive fails, so the retry cannot run twice', async () => {
    await flushLists();
    button('Redrive ingest-dlq').click();
    await fixture.whenStable();
    await type('#confirm-ingest', 'REDRIVE');

    button('Redrive now').click();
    const first = http.expectOne('/api/admin/dead-letters/ingest/redrive');
    const runId = first.request.headers.get('Idempotency-Key')!;
    first.flush('gateway', { status: 504, statusText: 'Gateway Timeout' });
    await fixture.whenStable();
    expect(element.querySelector('.operations__error')!.textContent).toContain('The redrive failed.');

    button('Redrive now').click();
    const second = http.expectOne('/api/admin/dead-letters/ingest/redrive');
    expect(second.request.headers.get('Idempotency-Key')).toBe(runId);
    second.flush({ runId, queue: 'ingest-dlq', moved: 0, alreadyRun: true });
    await fixture.whenStable();
    await flushLists([]);

    expect(element.querySelector('[role=status]')!.textContent).toContain('had already run. Nothing was moved.');
  });

  it('asks for a reason before a quarantine', async () => {
    await flushLists();
    button('Quarantine').click();
    await fixture.whenStable();

    button('Quarantine now').click();
    await fixture.whenStable();
    expect(element.querySelector('.operations__error')!.textContent).toContain('Enter a reason');

    await type('#quarantine-reason', 'Corrupt PDF, INC-017');
    button('Quarantine now').click();
    const request = http.expectOne(`/api/admin/documents/${DOCUMENT_ID}/quarantine`);
    expect(request.request.body).toEqual({ reason: 'Corrupt PDF, INC-017' });
    request.flush({ detail: 'File moved to quarantine/x.pdf.' });
    await fixture.whenStable();
    await flushLists([]);

    expect(element.querySelector('[role=status]')!.textContent).toContain(`Document ${DOCUMENT_ID} quarantined.`);
  });

  it('reruns with one Idempotency-Key per click and a new one for the next click', async () => {
    await flushLists();
    button('Rerun').click();
    const first = http.expectOne(`/api/admin/documents/${DOCUMENT_ID}/rerun`);
    const firstKey = first.request.headers.get('Idempotency-Key')!;
    expect(firstKey).toMatch(/^[0-9a-f-]{36}$/);
    first.flush({ runId: firstKey, documentId: DOCUMENT_ID, queue: 'ingest-queue', alreadyRun: false, detail: 'Sent to ingest-queue.' });
    await fixture.whenStable();
    await flushLists();
    expect(element.querySelector('[role=status]')!.textContent).toContain('Sent to ingest-queue.');

    button('Rerun').click();
    const second = http.expectOne(`/api/admin/documents/${DOCUMENT_ID}/rerun`);
    expect(second.request.headers.get('Idempotency-Key')).not.toBe(firstKey);
    second.flush({ runId: 'x', documentId: DOCUMENT_ID, queue: 'ingest-queue', alreadyRun: false, detail: 'Sent to ingest-queue.' });
    await fixture.whenStable();
    await flushLists();
  });

  it('repeats the same rerun, with the same key, when the answer was lost', async () => {
    await flushLists();
    button('Rerun').click();
    const first = http.expectOne(`/api/admin/documents/${DOCUMENT_ID}/rerun`);
    const key = first.request.headers.get('Idempotency-Key')!;
    first.flush('gateway', { status: 504, statusText: 'Gateway Timeout' });
    await fixture.whenStable();
    expect(element.querySelector('.operations__error')!.textContent).toContain('could not be rerun');

    button('Rerun').click();
    const second = http.expectOne(`/api/admin/documents/${DOCUMENT_ID}/rerun`);
    expect(second.request.headers.get('Idempotency-Key')).toBe(key);
    second.flush({ runId: key, documentId: DOCUMENT_ID, queue: 'ingest-queue', alreadyRun: true, detail: 'Sent to ingest-queue.' });
    await fixture.whenStable();
    await flushLists();

    expect(element.querySelector('[role=status]')!.textContent).toContain('had already been rerun by this request');
  });

  it('reruns a document and shows what the API says when it refuses', async () => {
    await flushLists();
    button('Rerun').click();
    http
      .expectOne(`/api/admin/documents/${DOCUMENT_ID}/rerun`)
      .flush({ detail: 'The document is quarantined and is not processed again.' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('.operations__error')!.textContent).toContain('The document is quarantined');
  });

  it('shows the attempts of a document as a timeline', async () => {
    await flushLists();
    button('Attempts').click();
    http.expectOne(`/api/admin/documents/${DOCUMENT_ID}`).flush(ledgerDocument);
    await fixture.whenStable();

    const items = Array.from(element.querySelectorAll('.operations__timeline li')).map((item) => item.textContent!);
    expect(items.length).toBe(2);
    expect(items[0]).toContain('Extract');
    expect(items[0]).toContain('(delivery 1)');
    expect(items[0]).toContain('The file is not a readable PDF.');
    expect(items[1]).toContain('Redrive run r-1 by Ana Costa.');
  });
});
