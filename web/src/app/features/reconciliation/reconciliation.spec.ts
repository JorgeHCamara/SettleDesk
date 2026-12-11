import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReconciliationReport, ReconciliationReportDetail, UserRole } from '../../core/models';
import { Reconciliation } from './reconciliation';

const LIST = '/api/reconciliation/reports';
const RUN = '/api/admin/reconciliation/run';

const withLeftovers: ReconciliationReport = {
  id: 'rep-2',
  runId: 'run-2',
  status: 'Completed',
  startedAt: '2026-12-10T06:00:00Z',
  completedAt: '2026-12-10T06:00:04Z',
  invoicesChecked: 3,
  deliveriesChecked: 2,
  settlementLinesChecked: 1,
  documentsChecked: 9,
  leftoverCount: 4,
  failureReason: null,
};

const clean: ReconciliationReport = {
  ...withLeftovers,
  id: 'rep-1',
  runId: 'run-1',
  startedAt: '2026-12-09T06:00:00Z',
  completedAt: '2026-12-09T06:00:03Z',
  leftoverCount: 0,
};

const failed: ReconciliationReport = {
  ...withLeftovers,
  id: 'rep-0',
  runId: 'run-0',
  status: 'Failed',
  startedAt: '2026-12-08T06:00:00Z',
  completedAt: '2026-12-08T06:00:01Z',
  invoicesChecked: 0,
  deliveriesChecked: 0,
  settlementLinesChecked: 0,
  documentsChecked: 0,
  leftoverCount: 0,
  failureReason: 'The database did not answer in time.',
};

const detail: ReconciliationReportDetail = {
  ...withLeftovers,
  leftovers: [
    { kind: 'StuckDocument', entityType: 'Document', entityId: 'doc-17', reference: 'doc-17', detail: 'NEEDS_ATTENTION since 09:00. INC-017.' },
    { kind: 'HeldInvoice', entityType: 'Invoice', entityId: 'inv-1', reference: 'INV-8841', detail: 'Held by a quantity mismatch: 392 of 400 tonnes.' },
    { kind: 'DeliveryOverdue', entityType: 'Delivery', entityId: 'del-2', reference: 'CTR-1043', detail: 'Planned arrival was 2026-12-01.' },
    { kind: 'HeldInvoice', entityType: 'Invoice', entityId: 'inv-2', reference: 'INV-8850', detail: 'Held by an amount mismatch.' },
  ],
};

describe('Reconciliation', () => {
  let fixture: ComponentFixture<Reconciliation>;
  let http: HttpTestingController;
  let element: HTMLElement;

  async function setUp(role: UserRole): Promise<void> {
    sessionStorage.setItem(
      'settledesk.session',
      JSON.stringify({
        accessToken: 't',
        expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
        user: { id: '1', email: 'someone@settledesk.test', displayName: 'Someone', role },
      }),
    );
    TestBed.configureTestingModule({
      imports: [Reconciliation],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(Reconciliation);
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  }

  async function flushList(reports: ReconciliationReport[] = [withLeftovers, clean, failed]): Promise<void> {
    http.expectOne(LIST).flush(reports);
    await fixture.whenStable();
  }

  function button(label: string): HTMLButtonElement {
    return Array.from(element.querySelectorAll('button')).find((candidate) => candidate.textContent?.trim() === label)!;
  }

  /** Opens the report in the given row of the list and answers with the given detail. */
  async function open(row: number, answer: ReconciliationReportDetail): Promise<void> {
    element.querySelectorAll<HTMLButtonElement>('.reconciliation__table tbody tr button')[row].click();
    http.expectOne(`${LIST}/${answer.id}`).flush(answer);
    await fixture.whenStable();
  }

  function status(): string {
    return element.querySelector('[role=status]')!.textContent!.trim();
  }

  beforeEach(() => sessionStorage.clear());

  afterEach(() => http.verify());

  it('lists the runs with their status, counts and leftovers', async () => {
    await setUp('Analyst');
    await flushList();

    expect(element.querySelector('h1')!.textContent).toContain('Reconciliation reports');
    expect(element.querySelector('caption')!.textContent).toContain('Runs, newest first');
    const rows = Array.from(element.querySelectorAll('.reconciliation__table tbody tr')).map((row) =>
      Array.from(row.querySelectorAll('th, td'))
        .slice(0, 7)
        .map((cell) => cell.textContent!.trim()),
    );
    expect(rows).toEqual([
      ['2026-12-10 06:00:00', 'Completed', '3', '2', '1', '9', '4'],
      ['2026-12-09 06:00:00', 'Completed', '3', '2', '1', '9', '0'],
      ['2026-12-08 06:00:00', 'Failed', '0', '0', '0', '0', '0'],
    ]);
    expect(element.querySelectorAll('thead th[scope=col]').length).toBe(8);
    expect(element.querySelectorAll('.reconciliation__row--alert').length).toBe(1);
  });

  it('says so when no reconciliation has run', async () => {
    await setUp('Analyst');
    await flushList([]);

    expect(element.textContent).toContain('No reconciliation has run yet.');
    expect(element.querySelector('table')).toBeNull();
  });

  it('offers a retry when the reports cannot be loaded', async () => {
    await setUp('Analyst');
    http.expectOne(LIST).flush('down', { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('The reconciliation reports could not be loaded.');
    button('Try again').click();
    await flushList();
    expect(element.querySelectorAll('.reconciliation__table tbody tr').length).toBe(3);
  });

  it('loads the selected report and shows its leftovers grouped by kind', async () => {
    await setUp('Analyst');
    await flushList();
    await open(0, detail);

    expect(element.querySelector('.reconciliation__row--selected')!.textContent).toContain('2026-12-10 06:00:00');
    expect(element.querySelector('h2')!.textContent).toContain('Run started 2026-12-10 06:00:00 UTC');
    const table = element.querySelector('.reconciliation__table--leftovers')!;
    expect(table.querySelector('caption')!.textContent).toContain('4 leftover(s), grouped by kind');
    expect(table.querySelectorAll('tbody').length).toBe(3);
    const rows = Array.from(table.querySelectorAll('tbody tr')).map((row) =>
      Array.from(row.querySelectorAll('th, td')).map((cell) => cell.textContent!.trim()),
    );
    expect(rows).toEqual([
      ['Invoice on hold', 'INV-8841', 'Held by a quantity mismatch: 392 of 400 tonnes.', 'Analyst'],
      ['Invoice on hold', 'INV-8850', 'Held by an amount mismatch.', 'Analyst'],
      ['Delivery overdue', 'CTR-1043', 'Planned arrival was 2026-12-01.', 'Shipper'],
      ['Document stuck in the pipeline', 'doc-17', 'NEEDS_ATTENTION since 09:00. INC-017.', 'Operator'],
    ]);
  });

  it('names every kind of leftover in plain language, with who acts', async () => {
    await setUp('Analyst');
    await flushList();
    const kinds = [
      'HeldInvoice',
      'UnreleasedInvoice',
      'ReleasedWithoutSettlementLine',
      'SettlementLineMismatch',
      'OrphanSettlementLine',
      'DeliveredNotInvoiced',
      'DeliveryOverdue',
      'StuckDocument',
      'SomethingNew',
    ];
    await open(0, {
      ...withLeftovers,
      leftovers: kinds.map((kind, index) => ({ kind, entityType: 'X', entityId: `${index}`, reference: `R-${index}`, detail: 'd' })),
    });

    const rows = Array.from(element.querySelectorAll('.reconciliation__table--leftovers tbody tr')).map((row) => [
      row.querySelector('th')!.textContent!.trim(),
      row.querySelector('td:last-child')!.textContent!.trim(),
    ]);
    expect(rows).toEqual([
      ['Invoice on hold', 'Analyst'],
      ['Invoice waiting for release', 'Analyst'],
      ['Released without a settlement line', 'Analyst'],
      ['Settlement line differs from its invoice', 'Analyst'],
      ['Settlement line without an invoice', 'Analyst'],
      ['Delivered but not invoiced', 'Broker'],
      ['Delivery overdue', 'Shipper'],
      ['Document stuck in the pipeline', 'Operator'],
      ['SomethingNew', 'Not known'],
    ]);
  });

  it('says that nothing is left over for a clean run', async () => {
    await setUp('Analyst');
    await flushList();
    await open(1, { ...clean, leftovers: [] });

    expect(element.textContent).toContain('Nothing is left over. Every settlement, delivery and invoice agrees.');
    expect(element.querySelector('.reconciliation__table--leftovers')).toBeNull();
  });

  it('shows why a failed run failed, and does not call it clean', async () => {
    await setUp('Analyst');
    await flushList();
    await open(2, { ...failed, leftovers: [] });

    expect(element.querySelector('.reconciliation__failure')!.textContent).toContain(
      'This run failed. The database did not answer in time.',
    );
    expect(element.textContent).not.toContain('Nothing is left over.');
  });

  it('offers a retry when the selected report cannot be loaded, and closes it', async () => {
    await setUp('Analyst');
    await flushList();
    element.querySelector<HTMLButtonElement>('.reconciliation__table tbody tr button')!.click();
    http.expectOne(`${LIST}/rep-2`).flush('down', { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();
    expect(element.textContent).toContain('The report could not be loaded.');

    button('Try again').click();
    http.expectOne(`${LIST}/rep-2`).flush(detail);
    await fixture.whenStable();
    expect(element.querySelector('.reconciliation__table--leftovers')).not.toBeNull();

    button('Close').click();
    await fixture.whenStable();
    expect(element.querySelector('.reconciliation__table--leftovers')).toBeNull();
    expect(element.querySelector('.reconciliation__row--selected')).toBeNull();
  });

  it('refreshes the list and the open report on request', async () => {
    await setUp('Analyst');
    await flushList();
    await open(0, detail);

    button('Refresh').click();
    await flushList([{ ...withLeftovers, leftoverCount: 1 }]);
    http.expectOne(`${LIST}/rep-2`).flush({ ...detail, leftoverCount: 1, leftovers: [detail.leftovers[0]] });
    await fixture.whenStable();

    expect(element.querySelectorAll('.reconciliation__table--leftovers tbody tr').length).toBe(1);
  });

  it('hides the run button from the analyst', async () => {
    await setUp('Analyst');
    await flushList();

    expect(button('Run reconciliation now')).toBeUndefined();
    expect(button('Refresh')).toBeTruthy();
  });

  it('lets the operator start a run, with one Idempotency-Key per click and a new one for the next click', async () => {
    await setUp('Operator');
    await flushList([]);

    button('Run reconciliation now').click();
    await fixture.whenStable();
    expect(button('Run reconciliation now').disabled).toBe(true);
    const first = http.expectOne(RUN);
    expect(first.request.method).toBe('POST');
    expect(first.request.body).toEqual({});
    const firstKey = first.request.headers.get('Idempotency-Key')!;
    expect(firstKey).toMatch(/^[0-9a-f-]{36}$/);
    first.flush({ runId: firstKey, executionArn: 'arn:aws:states:ca-central-1:000000000000:execution:reconcile:x', alreadyRun: false });
    await fixture.whenStable();
    await flushList([{ ...withLeftovers, status: 'Running', completedAt: null }]);

    expect(status()).toBe('Reconciliation started. The report appears here when it is finished.');
    expect(element.querySelector('.reconciliation__table tbody tr')!.textContent).toContain('Running');
    expect(button('Run reconciliation now').disabled).toBe(false);

    button('Run reconciliation now').click();
    const second = http.expectOne(RUN);
    expect(second.request.headers.get('Idempotency-Key')).not.toBe(firstKey);
    second.flush({ runId: 'x', executionArn: null, alreadyRun: false });
    await fixture.whenStable();
    await flushList();
  });

  it('repeats the same run, with the same key, when the answer was lost', async () => {
    await setUp('Operator');
    await flushList();

    button('Run reconciliation now').click();
    const first = http.expectOne(RUN);
    const key = first.request.headers.get('Idempotency-Key')!;
    first.flush('gateway', { status: 504, statusText: 'Gateway Timeout' });
    await fixture.whenStable();
    expect(element.querySelector('.reconciliation__error')!.textContent).toContain('Reconciliation could not be started.');
    expect(status()).toBe('');

    button('Run reconciliation now').click();
    const second = http.expectOne(RUN);
    expect(second.request.headers.get('Idempotency-Key')).toBe(key);
    second.flush({ runId: key, executionArn: null, alreadyRun: true });
    await fixture.whenStable();
    await flushList();

    expect(status()).toBe('That run had already been started. Nothing new was started.');
    expect(element.querySelector('.reconciliation__error')).toBeNull();

    button('Run reconciliation now').click();
    const third = http.expectOne(RUN);
    expect(third.request.headers.get('Idempotency-Key')).not.toBe(key);
    third.flush({ runId: 'y', executionArn: null, alreadyRun: false });
    await fixture.whenStable();
    await flushList();
  });

  it('shows what the API says when it refuses a run', async () => {
    await setUp('Operator');
    await flushList();

    button('Run reconciliation now').click();
    http.expectOne(RUN).flush({ detail: 'A reconciliation run is already in progress.' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('.reconciliation__error')!.textContent).toContain('A reconciliation run is already in progress.');
  });
});
