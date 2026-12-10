import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { EMPTY, catchError, switchMap, tap } from 'rxjs';
import { DocumentsService, isSettled } from '../../core/documents.service';
import { ExtractedDocument, TrackedDocument } from '../../core/models';
import { StatusChip } from '../../core/status-chip';

type State = 'loading' | 'ready' | 'not-found' | 'error';

interface Field {
  label: string;
  value: string;
}

const TYPE_LABELS: Record<ExtractedDocument['documentType'], string> = {
  BillOfLading: 'Bill of lading',
  CommercialInvoice: 'Commercial invoice',
  PackingList: 'Packing list',
};

@Component({
  selector: 'app-document-review',
  imports: [DatePipe, MatButtonModule, MatProgressBarModule, RouterLink, StatusChip],
  providers: [DecimalPipe],
  templateUrl: './document-review.html',
  styleUrl: './document-review.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DocumentReview {
  private readonly documents = inject(DocumentsService);
  private readonly decimal = inject(DecimalPipe);

  /** Bound from the route parameter. */
  readonly id = input.required<string>();

  protected readonly state = signal<State>('loading');
  protected readonly document = signal<TrackedDocument | null>(null);
  protected readonly working = computed(() => {
    const document = this.document();
    return document !== null && !isSettled(document.status);
  });
  protected readonly fields = computed(() => toFields(this.document()?.extraction ?? null, this.decimal));

  private readonly retry = signal(0);

  constructor() {
    toObservable(computed(() => ({ id: this.id(), retry: this.retry() })))
      .pipe(
        tap(() => {
          this.state.set('loading');
          this.document.set(null);
        }),
        switchMap(({ id }) =>
          this.documents.watchDocument(id).pipe(
            catchError((error: HttpErrorResponse) => {
              this.state.set(error.status === 404 ? 'not-found' : 'error');
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((document) => {
        this.document.set(document);
        this.state.set('ready');
      });
  }

  protected reload(): void {
    this.retry.update((count) => count + 1);
  }
}

function toFields(extraction: ExtractedDocument | null, decimal: DecimalPipe): Field[] {
  if (extraction === null) {
    return [];
  }

  const amount = (value: number | null, digits: string) => (value === null ? null : decimal.transform(value, digits));
  const candidates: [string, string | null][] = [
    ['Document type', TYPE_LABELS[extraction.documentType]],
    ['Document reference', extraction.documentReference],
    ['Contract reference', extraction.contractReference],
    ['Document date', extraction.documentDate],
    ['Seller', extraction.parties.seller],
    ['Buyer', extraction.parties.buyer],
    ['Broker', extraction.parties.broker],
    ['Carrier', extraction.parties.carrier],
    ['Commodity', extraction.commodity],
    ['Quantity', extraction.quantity === null ? null : `${amount(extraction.quantity, '1.0-4')} ${extraction.quantityUnit ?? ''}s`.trim()],
    ['Unit price', extraction.unitPrice === null ? null : `${extraction.currency ?? ''} ${amount(extraction.unitPrice, '1.2-4')}`.trim()],
    ['Total amount', extraction.totalAmount === null ? null : `${extraction.currency ?? ''} ${amount(extraction.totalAmount, '1.2-2')}`.trim()],
    ['Gross weight', extraction.grossWeightKg === null ? null : `${amount(extraction.grossWeightKg, '1.2-2')} kg`],
    ['Net weight', extraction.netWeightKg === null ? null : `${amount(extraction.netWeightKg, '1.2-2')} kg`],
    ['Port of loading', extraction.portOfLoading],
    ['Port of discharge', extraction.portOfDischarge],
  ];

  return candidates.filter((entry): entry is [string, string] => entry[1] !== null).map(([label, value]) => ({ label, value }));
}
