import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { Delivery, Invoice, ProblemDetails, SettlementQueue } from './models';

@Injectable({ providedIn: 'root' })
export class SettlementService {
  private readonly http = inject(HttpClient);

  deliveries(): Observable<Delivery[]> {
    return this.http.get<Delivery[]>('/api/deliveries');
  }

  /** The shipper confirms what arrived. Invoices of the delivery are compared again by the API. */
  realize(
    deliveryId: string,
    realizedQuantity: number,
    quality: { grade: string | null; dockagePercent: number | null } = { grade: null, dockagePercent: null },
  ): Observable<Delivery> {
    return this.http.put<Delivery>(`/api/deliveries/${deliveryId}/realize`, {
      realizedQuantity,
      realizedOn: null,
      realizedGrade: quality.grade,
      realizedDockagePercent: quality.dockagePercent,
    });
  }

  queue(): Observable<SettlementQueue> {
    return this.http.get<SettlementQueue>('/api/settlement/queue');
  }

  resolve(discrepancyId: string, note: string): Observable<Invoice> {
    return this.http.post<Invoice>(`/api/discrepancies/${discrepancyId}/resolve`, { note });
  }

  release(invoiceId: string): Observable<Invoice> {
    return this.http.post<Invoice>(`/api/invoices/${invoiceId}/release`, {});
  }
}

/** The API's own explanation when it gives one, otherwise the fallback. */
export function problemMessage(failure: unknown, fallback: string): string {
  if (failure instanceof HttpErrorResponse && failure.status >= 400 && failure.status < 500) {
    const problem = failure.error as ProblemDetails | null;
    const validation = Object.values(problem?.errors ?? {}).flat()[0];
    return validation ?? problem?.detail ?? fallback;
  }

  return fallback;
}
