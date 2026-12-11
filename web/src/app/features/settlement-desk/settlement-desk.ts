import { CurrencyPipe, DatePipe, DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { Discrepancy, DiscrepancyType, Invoice, SettlementQueue } from '../../core/models';
import { SettlementService, problemMessage } from '../../core/settlement.service';

type State = 'loading' | 'ready' | 'forbidden' | 'error';

const TYPE_LABELS: Record<DiscrepancyType, string> = {
  QuantityMismatch: 'Quantity mismatch',
  QualityAdjustment: 'Quality adjustment',
  AmountMismatch: 'Amount mismatch',
  MissingContract: 'Missing contract',
};

/** The analyst's desk: resolve discrepancies with a note, then release invoices for settlement. */
@Component({
  selector: 'app-settlement-desk',
  imports: [
    CurrencyPipe,
    DatePipe,
    DecimalPipe,
    NgTemplateOutlet,
    RouterLink,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
  ],
  templateUrl: './settlement-desk.html',
  styleUrl: './settlement-desk.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettlementDesk {
  private readonly settlement = inject(SettlementService);

  protected readonly state = signal<State>('loading');
  protected readonly queue = signal<SettlementQueue>({ held: [], proposed: [] });

  /** Resolution notes being typed, by discrepancy id. */
  protected readonly notes = signal<Record<string, string>>({});

  /** The id of the discrepancy or invoice whose request is in flight. One action at a time. */
  protected readonly busy = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);

  /** Announced to screen readers after an action succeeds. */
  protected readonly announcement = signal('');

  constructor() {
    this.load();
  }

  protected load(): void {
    this.state.set('loading');
    this.settlement.queue().subscribe({
      next: (queue) => {
        this.queue.set(queue);
        this.state.set('ready');
      },
      error: (failure: unknown) =>
        this.state.set(failure instanceof HttpErrorResponse && failure.status === 403 ? 'forbidden' : 'error'),
    });
  }

  protected typeLabel(type: DiscrepancyType): string {
    return TYPE_LABELS[type];
  }

  protected hasOpen(invoice: Invoice): boolean {
    return invoice.discrepancies.some((discrepancy) => discrepancy.status === 'Open');
  }

  protected note(discrepancy: Discrepancy): string {
    return this.notes()[discrepancy.id] ?? '';
  }

  protected setNote(discrepancy: Discrepancy, event: Event): void {
    const value = (event.target as HTMLTextAreaElement).value;
    this.notes.update((notes) => ({ ...notes, [discrepancy.id]: value }));
  }

  protected resolve(invoice: Invoice, discrepancy: Discrepancy): void {
    const note = this.note(discrepancy).trim();
    if (!note || this.busy()) {
      return;
    }

    this.begin(discrepancy.id);
    this.settlement.resolve(discrepancy.id, note).subscribe({
      next: (updated) => {
        this.queue.update((queue) => ({
          ...queue,
          held: queue.held.map((held) => (held.id === updated.id ? updated : held)),
        }));
        this.busy.set(null);
        this.announcement.set(`${this.typeLabel(discrepancy.type)} on ${invoice.reference} resolved.`);
      },
      error: (failure: unknown) => this.fail(failure, 'The discrepancy could not be resolved. Try again.'),
    });
  }

  protected release(invoice: Invoice): void {
    if (this.hasOpen(invoice) || this.busy()) {
      return;
    }

    this.begin(invoice.id);
    this.settlement.release(invoice.id).subscribe({
      next: () => {
        this.queue.update((queue) => ({
          held: queue.held.filter((held) => held.id !== invoice.id),
          proposed: queue.proposed.filter((proposed) => proposed.id !== invoice.id),
        }));
        this.busy.set(null);
        this.announcement.set(`${invoice.reference} released for settlement.`);
      },
      error: (failure: unknown) => this.fail(failure, 'The invoice could not be released. Try again.'),
    });
  }

  private begin(id: string): void {
    this.busy.set(id);
    this.actionError.set(null);
    this.announcement.set('');
  }

  private fail(failure: unknown, fallback: string): void {
    this.busy.set(null);
    this.actionError.set(problemMessage(failure, fallback));
  }
}
