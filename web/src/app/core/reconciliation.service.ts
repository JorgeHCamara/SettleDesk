import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ReconciliationReport, ReconciliationReportDetail, ReconciliationRunResult } from './models';
import { IDEMPOTENCY_KEY } from './operations.service';

/** The reconciliation reports (Analyst and Operator) and the manual run (Operator only). */
@Injectable({ providedIn: 'root' })
export class ReconciliationService {
  private readonly http = inject(HttpClient);

  /** Newest first. */
  reports(): Observable<ReconciliationReport[]> {
    return this.http.get<ReconciliationReport[]>('/api/reconciliation/reports');
  }

  /** One report with its leftovers. */
  report(id: string): Observable<ReconciliationReportDetail> {
    return this.http.get<ReconciliationReportDetail>(`/api/reconciliation/reports/${id}`);
  }

  /** One key per click. The same key again starts nothing and answers alreadyRun. */
  run(runId: string): Observable<ReconciliationRunResult> {
    return this.http.post<ReconciliationRunResult>(
      '/api/admin/reconciliation/run',
      {},
      { headers: { [IDEMPOTENCY_KEY]: runId } },
    );
  }
}
