import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  DeadLetter,
  LabAction,
  LabFailure,
  LabState,
  LedgerDocument,
  PipelineQueue,
  QueueDepth,
  RedriveResult,
  RerunResult,
} from './models';

/** The header that carries the run id of a redrive or a rerun. The API refuses both without it. */
export const IDEMPOTENCY_KEY = 'Idempotency-Key';

/** The word the operator types before a redrive. The API checks it too. */
export const REDRIVE_CONFIRMATION = 'REDRIVE';

/** The operator's tools (/api/admin) and the practice failures (/lab-api). Operator role only. */
@Injectable({ providedIn: 'root' })
export class OperationsService {
  private readonly http = inject(HttpClient);

  queues(): Observable<QueueDepth[]> {
    return this.http.get<QueueDepth[]>('/api/admin/queues');
  }

  deadLetters(queue: PipelineQueue): Observable<DeadLetter[]> {
    return this.http.get<DeadLetter[]>(`/api/admin/dead-letters/${queue}`);
  }

  /**
   * The run id travels as the Idempotency-Key header and makes the request safe to send
   * twice: the second one moves nothing.
   */
  redrive(queue: PipelineQueue, runId: string): Observable<RedriveResult> {
    return this.http.post<RedriveResult>(
      `/api/admin/dead-letters/${queue}/redrive`,
      { confirm: REDRIVE_CONFIRMATION },
      { headers: { [IDEMPOTENCY_KEY]: runId } },
    );
  }

  document(documentId: string): Observable<LedgerDocument> {
    return this.http.get<LedgerDocument>(`/api/admin/documents/${documentId}`);
  }

  /** One key per click. The same key again sends nothing and answers alreadyRun. */
  rerun(documentId: string, runId: string): Observable<RerunResult> {
    return this.http.post<RerunResult>(
      `/api/admin/documents/${documentId}/rerun`,
      {},
      { headers: { [IDEMPOTENCY_KEY]: runId } },
    );
  }

  quarantine(documentId: string, reason: string): Observable<{ detail: string }> {
    return this.http.post<{ detail: string }>(`/api/admin/documents/${documentId}/quarantine`, { reason });
  }

  labState(): Observable<LabState> {
    return this.http.get<LabState>('/lab-api/state');
  }

  labFailure(failure: LabFailure, body: Record<string, unknown>): Observable<LabAction> {
    return this.http.post<LabAction>(`/lab-api/failures/${failure}`, body);
  }

  labReset(): Observable<LabAction> {
    return this.http.post<LabAction>('/lab-api/reset', {});
  }
}
