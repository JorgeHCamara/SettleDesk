import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { AuthService } from '../../core/auth.service';
import { Delivery } from '../../core/models';
import { SettlementService, problemMessage } from '../../core/settlement.service';

type State = 'loading' | 'ready' | 'error';

/** Planned and realized deliveries. The shipper confirms here what arrived. */
@Component({
  selector: 'app-deliveries',
  imports: [DatePipe, DecimalPipe, MatButtonModule, MatProgressBarModule, MatTableModule],
  templateUrl: './deliveries.html',
  styleUrl: './deliveries.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Deliveries {
  private readonly settlement = inject(SettlementService);
  private readonly auth = inject(AuthService);

  protected readonly canRealize = computed(() => this.auth.user()?.role === 'Shipper');
  protected readonly columns = computed(() => [
    'contract',
    'route',
    'planned',
    'realized',
    'status',
    'arrival',
    ...(this.canRealize() ? ['confirm'] : []),
  ]);

  protected readonly state = signal<State>('loading');
  protected readonly deliveries = signal<Delivery[]>([]);

  /** Quantities being typed, by delivery id. A delivery not in here uses its planned quantity. */
  protected readonly quantities = signal<Record<string, string>>({});
  protected readonly busy = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);
  protected readonly announcement = signal('');

  constructor() {
    this.load();
  }

  protected load(): void {
    this.state.set('loading');
    this.settlement.deliveries().subscribe({
      next: (deliveries) => {
        this.deliveries.set(deliveries);
        this.state.set('ready');
      },
      error: () => this.state.set('error'),
    });
  }

  protected quantity(delivery: Delivery): string {
    return this.quantities()[delivery.id] ?? String(delivery.plannedQuantity);
  }

  protected setQuantity(delivery: Delivery, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.quantities.update((quantities) => ({ ...quantities, [delivery.id]: value }));
  }

  protected confirm(delivery: Delivery): void {
    if (this.busy()) {
      return;
    }

    const typed = this.quantity(delivery).trim();
    const realized = Number(typed);
    if (typed === '' || !Number.isFinite(realized) || realized < 0) {
      this.actionError.set(`Enter the quantity that arrived for ${delivery.contractReference} as a number, 0 or more.`);
      return;
    }

    this.busy.set(delivery.id);
    this.actionError.set(null);
    this.announcement.set('');
    this.settlement.realize(delivery.id, realized).subscribe({
      next: (updated) => {
        this.deliveries.update((deliveries) => deliveries.map((current) => (current.id === updated.id ? updated : current)));
        this.busy.set(null);
        this.announcement.set(
          `Arrival confirmed for ${updated.contractReference}: ${updated.realizedQuantity} of ${updated.plannedQuantity} ${updated.unit}.`,
        );
      },
      error: (failure: unknown) => {
        this.busy.set(null);
        this.actionError.set(problemMessage(failure, 'The arrival could not be confirmed. Try again.'));
      },
    });
  }
}
