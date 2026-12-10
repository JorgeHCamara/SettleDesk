import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { DocumentsService, POLL_INTERVAL_MS, isSettled } from './documents.service';
import { DocumentStatus, Submission, TrackedDocument } from './models';

export function trackedDocument(overrides: Partial<TrackedDocument> = {}): TrackedDocument {
  return {
    documentId: 'd0c5e7a1-0000-4000-8000-000000000001',
    submissionId: '5b3f1c2e-0000-4000-8000-000000000001',
    fileName: 'commercial-invoice-INV-8841.pdf',
    sizeBytes: 1670,
    status: 'RECEIVED',
    uploadedAt: '2026-12-09T14:00:00Z',
    updatedAt: '2026-12-09T14:00:00Z',
    attempts: [],
    extraction: null,
    ...overrides,
  };
}

export function submissionOf(...documents: TrackedDocument[]): Submission {
  return {
    submissionId: '5b3f1c2e-0000-4000-8000-000000000001',
    contractReference: 'CTR-1042',
    submittedAt: '2026-12-09T14:00:00Z',
    documents,
  };
}

describe('DocumentsService', () => {
  let service: DocumentsService;
  let http: HttpTestingController;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: POLL_INTERVAL_MS, useValue: 1000 }],
    });
    service = TestBed.inject(DocumentsService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
    vi.useRealTimers();
  });

  it('knows which statuses are settled', () => {
    const settled: DocumentStatus[] = ['COMPLETED', 'NEEDS_ATTENTION', 'QUARANTINED'];
    // EXTRACTED is not final: the match stage follows it.
    const working: DocumentStatus[] = ['RECEIVED', 'EXTRACTING', 'EXTRACTED', 'MATCHING'];

    expect(settled.every(isSettled)).toBe(true);
    expect(working.some(isSettled)).toBe(false);
  });

  it('uploads the files and the trimmed contract reference as multipart form data', () => {
    const invoice = new File(['%PDF-1.4'], 'invoice.pdf', { type: 'application/pdf' });
    const packingList = new File(['%PDF-1.4'], 'packing-list.pdf', { type: 'application/pdf' });

    service.upload([invoice, packingList], ' CTR-1042 ').subscribe();

    const request = http.expectOne('/api/submissions');
    const form = request.request.body as FormData;
    expect(request.request.method).toBe('POST');
    expect(form.getAll('files').map((file) => (file as File).name)).toEqual(['invoice.pdf', 'packing-list.pdf']);
    expect(form.get('contractReference')).toBe('CTR-1042');
    request.flush(submissionOf());
  });

  it('leaves the contract reference out when it is blank', () => {
    service.upload([new File(['%PDF-1.4'], 'invoice.pdf')], '   ').subscribe();

    const request = http.expectOne('/api/submissions');
    expect((request.request.body as FormData).has('contractReference')).toBe(false);
    request.flush(submissionOf());
  });

  it('polls a submission until every document is settled, then completes', () => {
    const seen: string[] = [];
    let completed = false;
    service.watchSubmission('s1').subscribe({
      next: (submission) => seen.push(submission.documents.map((document) => document.status).join(',')),
      complete: () => (completed = true),
    });

    vi.advanceTimersByTime(0);
    http.expectOne('/api/submissions/s1').flush(submissionOf(trackedDocument(), trackedDocument({ documentId: 'b' })));
    vi.advanceTimersByTime(1000);
    http.expectOne('/api/submissions/s1').flush(
      submissionOf(trackedDocument({ status: 'COMPLETED' }), trackedDocument({ documentId: 'b', status: 'EXTRACTED' })),
    );
    expect(completed).toBe(false);

    vi.advanceTimersByTime(1000);
    http.expectOne('/api/submissions/s1').flush(
      submissionOf(trackedDocument({ status: 'COMPLETED' }), trackedDocument({ documentId: 'b', status: 'NEEDS_ATTENTION' })),
    );

    expect(seen).toEqual(['RECEIVED,RECEIVED', 'COMPLETED,EXTRACTED', 'COMPLETED,NEEDS_ATTENTION']);
    expect(completed).toBe(true);
    vi.advanceTimersByTime(5000);
  });

  it('polls a document until it is settled, then completes', () => {
    const seen: DocumentStatus[] = [];
    let completed = false;
    service.watchDocument('d1').subscribe({ next: (document) => seen.push(document.status), complete: () => (completed = true) });

    vi.advanceTimersByTime(0);
    http.expectOne('/api/documents/d1').flush(trackedDocument({ status: 'EXTRACTED' }));
    vi.advanceTimersByTime(1000);
    http.expectOne('/api/documents/d1').flush(trackedDocument({ status: 'COMPLETED' }));

    expect(seen).toEqual(['EXTRACTED', 'COMPLETED']);
    expect(completed).toBe(true);
    vi.advanceTimersByTime(5000);
  });
});
