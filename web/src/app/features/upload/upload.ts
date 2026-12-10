import { DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { EMPTY, catchError, switchMap, tap } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { DocumentsService, isSettled } from '../../core/documents.service';
import { ProblemDetails, Submission, TrackedDocument } from '../../core/models';
import { StatusChip } from '../../core/status-chip';

export const MAX_FILES = 3;
export const MAX_FILE_BYTES = 10 * 1024 * 1024;

/** Deliveries the queue allows before a document goes to the dead-letter queue. */
const MAX_DELIVERIES = 3;

@Component({
  selector: 'app-upload',
  imports: [DecimalPipe, FormsModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatProgressBarModule, RouterLink, StatusChip],
  templateUrl: './upload.html',
  styleUrl: './upload.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Upload {
  private readonly documents = inject(DocumentsService);
  private readonly router = inject(Router);
  private readonly role = inject(AuthService).user;

  /** Bound from the ?submission= query parameter, so a reload keeps showing the same upload. */
  readonly submission = input<string>();

  protected readonly maxFiles = MAX_FILES;
  protected readonly canUpload = computed(() => ['Broker', 'Forwarder'].includes(this.role()?.role ?? ''));
  protected readonly files = signal<File[]>([]);
  protected readonly rejections = signal<string[]>([]);
  protected readonly contractReference = signal('');
  protected readonly dragging = signal(false);
  protected readonly uploading = signal(false);
  protected readonly uploadErrors = signal<string[]>([]);
  protected readonly tracked = signal<Submission | null>(null);
  protected readonly trackingFailed = signal(false);
  protected readonly working = computed(() => this.tracked()?.documents.some((document) => !isSettled(document.status)) ?? false);

  protected readonly trackedId = linkedSignal(() => this.submission());
  private readonly retry = signal(0);

  constructor() {
    toObservable(computed(() => ({ id: this.trackedId(), retry: this.retry() })))
      .pipe(
        tap(() => this.trackingFailed.set(false)),
        switchMap(({ id }) => {
          if (!id) {
            this.tracked.set(null);
            return EMPTY;
          }

          return this.documents.watchSubmission(id).pipe(
            catchError(() => {
              this.trackingFailed.set(true);
              return EMPTY;
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((submission) => this.tracked.set(submission));
  }

  protected onFilesPicked(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.addFiles(Array.from(input.files ?? []));
    input.value = '';
  }

  protected onDrop(event: DragEvent): void {
    event.preventDefault();
    this.dragging.set(false);
    this.addFiles(Array.from(event.dataTransfer?.files ?? []));
  }

  protected onDragOver(event: DragEvent): void {
    event.preventDefault();
    this.dragging.set(true);
  }

  protected remove(file: File): void {
    this.files.update((files) => files.filter((candidate) => candidate !== file));
    this.rejections.set([]);
  }

  protected upload(): void {
    if (this.files().length === 0 || this.uploading()) {
      return;
    }

    this.uploading.set(true);
    this.uploadErrors.set([]);
    this.documents.upload(this.files(), this.contractReference()).subscribe({
      next: (submission) => {
        this.uploading.set(false);
        this.files.set([]);
        this.rejections.set([]);
        this.tracked.set(submission);
        this.trackedId.set(submission.submissionId);
        void this.router.navigate([], { queryParams: { submission: submission.submissionId } });
      },
      error: (error: HttpErrorResponse) => {
        this.uploading.set(false);
        this.uploadErrors.set(describe(error));
      },
    });
  }

  protected startOver(): void {
    this.trackedId.set(undefined);
    this.uploadErrors.set([]);
    void this.router.navigate([], { queryParams: {} });
  }

  protected resumeTracking(): void {
    this.retry.update((count) => count + 1);
  }

  /** A short note for a document that is being retried or has run out of deliveries. */
  protected note(document: TrackedDocument): string {
    const failures = document.attempts.filter((attempt) => attempt.stage === 'Extract' && attempt.outcome === 'Failed').length;
    if (document.status === 'NEEDS_ATTENTION') {
      return failures > 0 ? `Could not be read after ${failures} attempts. An operator has to look at it.` : 'The upload did not finish.';
    }

    return failures > 0 && !isSettled(document.status) ? `Attempt ${failures} of ${MAX_DELIVERIES} failed. Trying again.` : '';
  }

  private addFiles(candidates: File[]): void {
    const accepted = [...this.files()];
    const rejections: string[] = [];
    for (const file of candidates) {
      if (!file.name.toLowerCase().endsWith('.pdf')) {
        rejections.push(`${file.name}: only PDF files are accepted.`);
      } else if (file.size === 0) {
        rejections.push(`${file.name}: the file is empty.`);
      } else if (file.size > MAX_FILE_BYTES) {
        rejections.push(`${file.name}: a document can be at most 10 MB.`);
      } else if (accepted.some((existing) => existing.name === file.name)) {
        rejections.push(`${file.name}: already added.`);
      } else if (accepted.length >= MAX_FILES) {
        rejections.push(`${file.name}: a submission holds at most ${MAX_FILES} documents.`);
      } else {
        accepted.push(file);
      }
    }

    this.files.set(accepted);
    this.rejections.set(rejections);
  }
}

function describe(error: HttpErrorResponse): string[] {
  const problem = (typeof error.error === 'object' && error.error !== null ? error.error : {}) as ProblemDetails;
  const validation = Object.values(problem.errors ?? {}).flat();
  if (validation.length > 0) {
    return validation;
  }

  if (error.status === 403) {
    return ['Only brokers and forwarders can upload documents.'];
  }

  return [problem.detail ?? 'The upload failed. Try again.'];
}
