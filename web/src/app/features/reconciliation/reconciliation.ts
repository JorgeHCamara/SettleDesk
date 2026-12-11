import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { AuthService } from '../../core/auth.service';
import { LeftoverKind, ReconciliationLeftover, ReconciliationReport, ReconciliationReportDetail } from '../../core/models';
import { ReconciliationService } from '../../core/reconciliation.service';
import { problemMessage } from '../../core/settlement.service';

type State = 'loading' | 'ready' | 'error';

interface KindText {
  label: string;
  /** The role that can clear this kind of leftover. */
  whoActs: string;
}

/** In the order the groups are shown: money first, then deliveries, then the pipeline. */
const KINDS: Record<LeftoverKind, KindText> = {
  HeldInvoice: { label: 'Invoice on hold', whoActs: 'Analyst' },
  UnreleasedInvoice: { label: 'Invoice waiting for release', whoActs: 'Analyst' },
  ReleasedWithoutSettlementLine: { label: 'Released without a settlement line', whoActs: 'Analyst' },
  SettlementLineMismatch: { label: 'Settlement line differs from its invoice', whoActs: 'Analyst' },
  OrphanSettlementLine: { label: 'Settlement line without an invoice', whoActs: 'Analyst' },
  DeliveredNotInvoiced: { label: 'Delivered but not invoiced', whoActs: 'Broker' },
  DeliveryOverdue: { label: 'Delivery overdue', whoActs: 'Shipper' },
  StuckDocument: { label: 'Document stuck in the pipeline', whoActs: 'Operator' },
};

const KIND_ORDER = Object.keys(KINDS);

interface LeftoverGroup extends KindText {
  kind: string;
  leftovers: ReconciliationLeftover[];
}

function kindText(kind: string): KindText {
  // A kind this page does not know yet is shown under its own name.
  return (KINDS as Record<string, KindText | undefined>)[kind] ?? { label: kind, whoActs: 'Not known' };
}

function groupByKind(leftovers: ReconciliationLeftover[]): LeftoverGroup[] {
  const groups = new Map<string, LeftoverGroup>();
  for (const leftover of leftovers) {
    const group = groups.get(leftover.kind) ?? { kind: leftover.kind, ...kindText(leftover.kind), leftovers: [] };
    group.leftovers.push(leftover);
    groups.set(leftover.kind, group);
  }

  const position = (kind: string): number => {
    const index = KIND_ORDER.indexOf(kind);
    return index === -1 ? KIND_ORDER.length : index;
  };
  return [...groups.values()].sort((a, b) => position(a.kind) - position(b.kind));
}

/** The reconciliation runs, the leftovers of one run, and for the operator a manual run. */
@Component({
  selector: 'app-reconciliation',
  imports: [DatePipe, MatButtonModule, MatProgressBarModule],
  templateUrl: './reconciliation.html',
  styleUrl: './reconciliation.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Reconciliation {
  private readonly reconciliation = inject(ReconciliationService);
  private readonly auth = inject(AuthService);

  protected readonly isOperator = computed(() => this.auth.user()?.role === 'Operator');

  protected readonly state = signal<State>('loading');
  protected readonly reports = signal<ReconciliationReport[]>([]);
  protected readonly selectedId = signal<string | null>(null);
  protected readonly detail = signal<ReconciliationReportDetail | null>(null);
  protected readonly detailError = signal(false);
  protected readonly groups = computed(() => groupByKind(this.detail()?.leftovers ?? []));
  protected readonly busy = signal(false);
  protected readonly actionError = signal<string | null>(null);
  protected readonly announcement = signal('');

  /** The Idempotency-Key of a run whose outcome is not known yet. */
  private runKey: string | null = null;

  constructor() {
    this.load();
  }

  protected load(): void {
    this.state.set('loading');
    this.refresh();
  }

  protected select(report: ReconciliationReport): void {
    this.selectedId.set(report.id);
    this.detail.set(null);
    this.loadDetail(report.id);
  }

  protected close(): void {
    this.selectedId.set(null);
    this.detail.set(null);
    this.detailError.set(false);
  }

  protected retryDetail(): void {
    const id = this.selectedId();
    if (id) {
      this.loadDetail(id);
    }
  }

  protected run(): void {
    if (this.busy()) {
      return;
    }

    // One key per click. It is kept while the outcome is unknown (a timeout, a lost answer),
    // so clicking again repeats the same run instead of starting a second one.
    const runId = this.runKey ?? crypto.randomUUID();
    this.runKey = runId;
    this.busy.set(true);
    this.actionError.set(null);
    this.announcement.set('');
    this.reconciliation.run(runId).subscribe({
      next: (result) => {
        this.runKey = null;
        this.busy.set(false);
        this.announcement.set(
          result.alreadyRun
            ? 'That run had already been started. Nothing new was started.'
            : 'Reconciliation started. The report appears here when it is finished.',
        );
        this.refresh();
      },
      error: (failure: unknown) => {
        this.busy.set(false);
        this.actionError.set(
          problemMessage(failure, 'Reconciliation could not be started. Try again; the same run is repeated, not a second one.'),
        );
      },
    });
  }

  private loadDetail(id: string): void {
    this.detailError.set(false);
    this.reconciliation.report(id).subscribe({
      next: (detail) => {
        // An answer for a report that is no longer selected is dropped.
        if (this.selectedId() === id) {
          this.detail.set(detail);
        }
      },
      error: () => {
        if (this.selectedId() === id) {
          this.detailError.set(true);
        }
      },
    });
  }

  private refresh(): void {
    this.reconciliation.reports().subscribe({
      next: (reports) => {
        this.reports.set(reports);
        this.state.set('ready');
        const open = this.selectedId();
        if (open && reports.some((report) => report.id === open)) {
          this.loadDetail(open);
        } else if (open) {
          this.close();
        }
      },
      error: () => this.state.set('error'),
    });
  }
}
