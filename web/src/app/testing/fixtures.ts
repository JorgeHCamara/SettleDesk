// Fixtures shared by several spec files. They live outside any *.spec.ts file on purpose:
// a spec that imports another spec makes the test runner evaluate that file's describe()
// blocks inside the importing file, and the imported file can then report "No test suite
// found" when its own turn comes.
import { Submission, TrackedDocument } from '../core/models';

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
