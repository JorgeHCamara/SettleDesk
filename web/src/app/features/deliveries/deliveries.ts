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
    'quality',
    'status',
    'arrival',
    ...(this.canRealize() ? ['confirm'] : []),
  ]);

  protected readonly state = signal<State>('loading');
  protected readonly deliveries = signal<Delivery[]>([]);

  /** Quantities being typed, by delivery id. A delivery not in here uses its planned quantity. */
  protected readonly quantities = signal<Record<string, string>>({});

  /** Grade and dockage being typed, by delivery id. They start from the contract's terms. */
  protected readonly grades = signal<Record<string, string>>({});
  protected readonly dockages = signal<Record<string, string>>({});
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

  /** Grade and dockage are asked for only when the contract has quality terms. */
  protected hasQualityTerms(delivery: Delivery): boolean {
    return delivery.contractGrade !== null || delivery.dockageAllowancePercent !== null;
  }

  protected grade(delivery: Delivery): string {
    return this.grades()[delivery.id] ?? delivery.contractGrade ?? '';
  }

  protected setGrade(delivery: Delivery, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.grades.update((grades) => ({ ...grades, [delivery.id]: value }));
  }

  protected dockage(delivery: Delivery): string {
    return this.dockages()[delivery.id] ?? (delivery.dockageAllowancePercent === null ? '' : String(delivery.dockageAllowancePercent));
  }

  protected setDockage(delivery: Delivery, event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.dockages.update((dockages) => ({ ...dockages, [delivery.id]: value }));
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

    let quality: { grade: string | null; dockagePercent: number | null } = { grade: null, dockagePercent: null };
    if (this.hasQualityTerms(delivery)) {
      const typedDockage = this.dockage(delivery).trim();
      const dockage = Number(typedDockage);
      if (typedDockage !== '' && (!Number.isFinite(dockage) || dockage < 0 || dockage > 100)) {
        this.actionError.set(`Enter the dockage for ${delivery.contractReference} as a percentage from 0 to 100.`);
        return;
      }

      quality = { grade: this.grade(delivery).trim() || null, dockagePercent: typedDockage === '' ? null : dockage };
    }

    this.busy.set(delivery.id);
    this.actionError.set(null);
    this.announcement.set('');
    this.settlement.realize(delivery.id, realized, quality).subscribe({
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
