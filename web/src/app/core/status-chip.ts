import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { DocumentStatus } from './models';

const LABELS: Record<DocumentStatus, string> = {
  RECEIVED: 'Received',
  EXTRACTING: 'Extracting',
  EXTRACTED: 'Extracted',
  MATCHING: 'Matching',
  COMPLETED: 'Completed',
  NEEDS_ATTENTION: 'Needs attention',
  QUARANTINED: 'Quarantined',
};

const TONES: Record<DocumentStatus, 'working' | 'done' | 'problem'> = {
  RECEIVED: 'working',
  EXTRACTING: 'working',
  EXTRACTED: 'working',
  MATCHING: 'working',
  COMPLETED: 'done',
  NEEDS_ATTENTION: 'problem',
  QUARANTINED: 'problem',
};

/** A document's pipeline status as a labelled chip. The label carries the meaning; colour only supports it. */
@Component({
  selector: 'app-status-chip',
  template: `<span class="chip" [class]="'chip--' + tone()">{{ label() }}</span>`,
  styles: `
    .chip {
      border: 1px solid currentColor;
      border-radius: 1rem;
      display: inline-block;
      font: var(--mat-sys-label-large);
      padding: 0.125rem 0.75rem;
      white-space: nowrap;
    }

    .chip--working {
      color: var(--mat-sys-on-surface-variant);
    }

    .chip--done {
      background: var(--mat-sys-primary-container);
      border-color: transparent;
      color: var(--mat-sys-on-primary-container);
    }

    .chip--problem {
      background: var(--mat-sys-error-container);
      border-color: transparent;
      color: var(--mat-sys-on-error-container);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatusChip {
  readonly status = input.required<DocumentStatus>();

  protected readonly label = computed(() => LABELS[this.status()]);
  protected readonly tone = computed(() => TONES[this.status()]);
}
