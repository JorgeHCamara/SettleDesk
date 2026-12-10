import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Observable } from 'rxjs';
import { LabAction, LabFailure, LabState } from '../../core/models';
import { OperationsService } from '../../core/operations.service';
import { problemMessage } from '../../core/settlement.service';

type State = 'loading' | 'ready' | 'error';

interface Practice {
  failure: LabFailure;
  title: string;
  what: string;
  alert: string;
  runbook: string;
  /** A switch stays on until it is turned off; a one-off just happens. */
  kind: 'switch' | 'once';
  startLabel: string;
  start: Record<string, unknown>;
  stop?: Record<string, unknown>;
}

const PRACTICES: Practice[] = [
  {
    failure: 'poison',
    title: '1. Poison message',
    what: 'Uploads one file that is not a readable PDF. Extraction fails three times and the message lands in ingest-dlq.',
    alert: 'Ingest dead-letter queue is not empty',
    runbook: 'RB-002',
    kind: 'once',
    startLabel: 'Upload a corrupt PDF',
    start: { count: 1 },
  },
  {
    failure: 'timeout',
    title: '2. Lambda timeout',
    what: 'Makes the extract stage wait 15 s per document, longer than the 10 s the function may run, and uploads two documents.',
    alert: 'Worker error rate is high',
    runbook: 'RB-001',
    kind: 'switch',
    startLabel: 'Turn the delay on',
    start: { enabled: true, seconds: 15, documents: 2 },
    stop: { enabled: false },
  },
  {
    failure: 'slow-sql',
    title: '3. Slow SQL',
    what: 'Makes SQL Server wait 2 s before every settlement read. Synthetic requests to the invoice list run while it is on.',
    alert: 'API p95 latency is high',
    runbook: 'RB-003',
    kind: 'switch',
    startLabel: 'Turn the SQL delay on',
    start: { enabled: true, milliseconds: 2000 },
    stop: { enabled: false },
  },
  {
    failure: 'backlog',
    title: '4. Queue backlog',
    what: 'Pauses the consumer of ingest-queue and uploads five documents, which wait in the queue.',
    alert: 'Oldest queue message is too old',
    runbook: 'RB-004',
    kind: 'switch',
    startLabel: 'Pause the consumer',
    start: { enabled: true, documents: 5 },
    stop: { enabled: false },
  },
  {
    failure: 'duplicate',
    title: '5. Duplicate delivery',
    what: 'Sends one document through the pipeline, then delivers its match message six more times. Each copy must be dropped.',
    alert: 'Idempotency rejections spike',
    runbook: 'RB-005',
    kind: 'once',
    startLabel: 'Deliver a message six more times',
    start: { count: 6 },
  },
  {
    failure: 'bad-deploy',
    title: '6. Bad deploy',
    what: 'Makes the API answer 500 on its business routes. Sign-in, health and this console keep working. Synthetic requests run while it is on.',
    alert: 'API 5xx rate is high',
    runbook: 'RB-006',
    kind: 'switch',
    startLabel: 'Turn the API fault on',
    start: { enabled: true },
    stop: { enabled: false },
  },
];

/** Buttons for the six practice failures of the production support lab, and the reset. */
@Component({
  selector: 'app-lab',
  imports: [MatButtonModule, MatProgressBarModule],
  templateUrl: './lab.html',
  styleUrl: './lab.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Lab {
  private readonly operations = inject(OperationsService);

  protected readonly practices = PRACTICES;
  protected readonly state = signal<State>('loading');
  protected readonly lab = signal<LabState | null>(null);
  protected readonly busy = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);
  protected readonly announcement = signal('');

  /** Which of the switches are on, by failure. */
  protected readonly on = computed<Partial<Record<LabFailure, boolean>>>(() => {
    const lab = this.lab();
    return lab
      ? {
          timeout: lab.flags.extractDelaySeconds > 0,
          'slow-sql': lab.flags.slowSqlMilliseconds > 0,
          'bad-deploy': lab.flags.apiFault,
          backlog: lab.consumers.some((consumer) => consumer.queue === 'ingest-queue' && !consumer.enabled),
        }
      : {};
  });

  constructor() {
    this.load();
  }

  protected load(): void {
    this.state.set('loading');
    this.refresh();
  }

  protected start(practice: Practice): void {
    this.run(practice.failure, this.operations.labFailure(practice.failure, practice.start));
  }

  protected stop(practice: Practice): void {
    if (practice.stop) {
      this.run(practice.failure, this.operations.labFailure(practice.failure, practice.stop));
    }
  }

  protected reset(): void {
    this.run('reset', this.operations.labReset());
  }

  private run(name: string, request: Observable<LabAction>): void {
    if (this.busy()) {
      return;
    }

    this.busy.set(name);
    this.actionError.set(null);
    this.announcement.set('');
    request.subscribe({
      next: (result) => {
        this.busy.set(null);
        this.announcement.set(result.detail);
        this.refresh();
      },
      error: (failure: unknown) => {
        this.busy.set(null);
        this.actionError.set(problemMessage(failure, 'The lab did not answer. Check the state below, then try again.'));
        this.refresh();
      },
    });
  }

  private refresh(): void {
    this.operations.labState().subscribe({
      next: (lab) => {
        this.lab.set(lab);
        this.state.set('ready');
      },
      error: () => this.state.set('error'),
    });
  }
}
