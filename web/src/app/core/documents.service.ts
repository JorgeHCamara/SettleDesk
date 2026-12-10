import { HttpClient } from '@angular/common/http';
import { Injectable, InjectionToken, inject } from '@angular/core';
import { Observable, switchMap, takeWhile, timer } from 'rxjs';
import { DocumentStatus, Submission, TrackedDocument } from './models';

/** How often a page asks the API for a document's status while the pipeline is working. */
export const POLL_INTERVAL_MS = new InjectionToken<number>('POLL_INTERVAL_MS', { factory: () => 2000 });

/** Statuses the pipeline leaves a document in. Nothing changes after these without a person acting. EXTRACTED is not one: matching follows. */
const SETTLED: ReadonlySet<DocumentStatus> = new Set(['COMPLETED', 'NEEDS_ATTENTION', 'QUARANTINED']);

export function isSettled(status: DocumentStatus): boolean {
  return SETTLED.has(status);
}

@Injectable({ providedIn: 'root' })
export class DocumentsService {
  private readonly http = inject(HttpClient);
  private readonly pollInterval = inject(POLL_INTERVAL_MS);

  upload(files: readonly File[], contractReference: string): Observable<Submission> {
    const form = new FormData();
    for (const file of files) {
      form.append('files', file, file.name);
    }
    if (contractReference.trim()) {
      form.append('contractReference', contractReference.trim());
    }

    return this.http.post<Submission>('/api/submissions', form);
  }

  /** Emits the submission now and on every poll, and completes once every document is settled. */
  watchSubmission(submissionId: string): Observable<Submission> {
    return timer(0, this.pollInterval).pipe(
      switchMap(() => this.http.get<Submission>(`/api/submissions/${submissionId}`)),
      takeWhile((submission) => submission.documents.some((document) => !isSettled(document.status)), true),
    );
  }

  /** Emits the document now and on every poll, and completes once it is settled. */
  watchDocument(documentId: string): Observable<TrackedDocument> {
    return timer(0, this.pollInterval).pipe(
      switchMap(() => this.http.get<TrackedDocument>(`/api/documents/${documentId}`)),
      takeWhile((document) => !isSettled(document.status), true),
    );
  }
}
