import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Observable, forkJoin } from 'rxjs';
import { DeadLetter, LedgerDocument, PipelineQueue, QueueDepth } from '../../core/models';
import { OperationsService, REDRIVE_CONFIRMATION } from '../../core/operations.service';
import { problemMessage } from '../../core/settlement.service';

type State = 'loading' | 'ready' | 'error';

interface RedriveDraft {
  queue: PipelineQueue;
  /** Made once when the confirmation opens, so a second click sends the same run. */
  runId: string;
  typed: string;
}

/** Queue depths, the dead-letter queues with redrive, rerun and quarantine, and a document's attempts. */
@Component({
  selector: 'app-operations',
  imports: [DatePipe, MatButtonModule, MatProgressBarModule],
  templateUrl: './operations.html',
  styleUrl: './operations.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Operations {
  private readonly operations = inject(OperationsService);

  protected readonly confirmation = REDRIVE_CONFIRMATION;
  protected readonly queueKeys: PipelineQueue[] = ['ingest', 'match'];

  protected readonly state = signal<State>('loading');
  protected readonly queues = signal<QueueDepth[]>([]);
  protected readonly deadLetters = signal<Record<PipelineQueue, DeadLetter[]>>({ ingest: [], match: [] });
  protected readonly redriveDraft = signal<RedriveDraft | null>(null);
  protected readonly quarantineDraft = signal<{ documentId: string; reason: string } | null>(null);
  protected readonly document = signal<LedgerDocument | null>(null);
  protected readonly busy = signal(false);
  protected readonly actionError = signal<string | null>(null);
  protected readonly announcement = signal('');

  constructor() {
    this.load();
  }

  protected load(): void {
    this.state.set('loading');
    this.refresh();
  }

  protected deadLetterName(queue: PipelineQueue): string {
    return `${queue}-dlq`;
  }

  /** The Idempotency-Key of a rerun whose outcome is not known yet, by document. */
  private readonly rerunKeys = new Map<string, string>();

  protected askRedrive(queue: PipelineQueue): void {
    this.actionError.set(null);
    this.redriveDraft.set({ queue, runId: crypto.randomUUID(), typed: '' });
  }

  protected typeConfirmation(event: Event): void {
    const typed = (event.target as HTMLInputElement).value;
    this.redriveDraft.update((draft) => (draft ? { ...draft, typed } : draft));
  }

  protected redrive(): void {
    const draft = this.redriveDraft();
    if (!draft || draft.typed !== REDRIVE_CONFIRMATION || this.busy()) {
      return;
    }

    this.run(this.operations.redrive(draft.queue, draft.runId), 'The redrive failed. Try again; the run id stays the same.', (result) => {
      this.redriveDraft.set(null);
      return result.alreadyRun
        ? `Redrive run ${result.runId} had already run. Nothing was moved.`
        : `Redrive run ${result.runId}: ${result.moved} message(s) moved out of ${result.queue}.`;
    });
  }

  protected rerun(letter: DeadLetter): void {
    const documentId = letter.documentId;
    if (!documentId || this.busy()) {
      return;
    }

    // One key per click. It is kept while the outcome is unknown (a timeout, a lost answer),
    // so clicking again repeats the same rerun instead of starting a second one.
    const runId = this.rerunKeys.get(documentId) ?? crypto.randomUUID();
    this.rerunKeys.set(documentId, runId);
    this.run(
      this.operations.rerun(documentId, runId),
      'The document could not be rerun. Try again; the same rerun is repeated, not a second one.',
      (result) => {
        this.rerunKeys.delete(documentId);
        return result.alreadyRun
          ? `Document ${documentId} had already been rerun by this request. Nothing more was sent.`
          : `Document ${documentId}: ${result.detail}`;
      },
    );
  }

  protected askQuarantine(letter: DeadLetter): void {
    if (letter.documentId) {
      this.actionError.set(null);
      this.quarantineDraft.set({ documentId: letter.documentId, reason: '' });
    }
  }

  protected typeReason(event: Event): void {
    const reason = (event.target as HTMLInputElement).value;
    this.quarantineDraft.update((draft) => (draft ? { ...draft, reason } : draft));
  }

  protected quarantine(): void {
    const draft = this.quarantineDraft();
    if (!draft || this.busy()) {
      return;
    }

    if (draft.reason.trim() === '') {
      this.actionError.set('Enter a reason for the quarantine. It is written to the ledger.');
      return;
    }

    this.run(
      this.operations.quarantine(draft.documentId, draft.reason.trim()),
      'The document could not be quarantined. Try again.',
      (result) => {
        this.quarantineDraft.set(null);
        return `Document ${draft.documentId} quarantined. ${result.detail}`;
      },
    );
  }

  protected showAttempts(documentId: string): void {
    this.actionError.set(null);
    this.operations.document(documentId).subscribe({
      next: (document) => this.document.set(document),
      error: (failure: unknown) => this.actionError.set(problemMessage(failure, 'The attempts could not be loaded. Try again.')),
    });
  }

  private run<T>(request: Observable<T>, fallback: string, done: (result: T) => string): void {
    this.busy.set(true);
    this.actionError.set(null);
    this.announcement.set('');
    request.subscribe({
      next: (result) => {
        this.busy.set(false);
        this.announcement.set(done(result));
        this.refresh();
      },
      error: (failure: unknown) => {
        this.busy.set(false);
        this.actionError.set(problemMessage(failure, fallback));
      },
    });
  }

  private refresh(): void {
    forkJoin({
      queues: this.operations.queues(),
      ingest: this.operations.deadLetters('ingest'),
      match: this.operations.deadLetters('match'),
    }).subscribe({
      next: ({ queues, ingest, match }) => {
        this.queues.set(queues);
        this.deadLetters.set({ ingest, match });
        this.state.set('ready');
        const open = this.document();
        if (open) {
          this.showAttempts(open.documentId);
        }
      },
      error: () => this.state.set('error'),
    });
  }
}
