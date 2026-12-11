import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { Contract } from '../../core/models';

type State = 'loading' | 'ready' | 'error';

@Component({
  selector: 'app-contracts',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, MatButtonModule, MatProgressBarModule, MatTableModule],
  templateUrl: './contracts.html',
  styleUrl: './contracts.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Contracts {
  private readonly http = inject(HttpClient);

  protected readonly columns = ['reference', 'commodity', 'quantity', 'totalValue', 'quality', 'incoterm', 'seller', 'buyer', 'contractDate'];
  protected readonly state = signal<State>('loading');
  protected readonly contracts = signal<Contract[]>([]);

  constructor() {
    this.load();
  }

  protected load(): void {
    this.state.set('loading');
    this.http.get<Contract[]>('/api/contracts').subscribe({
      next: (contracts) => {
        this.contracts.set(contracts);
        this.state.set('ready');
      },
      error: () => this.state.set('error'),
    });
  }
}
