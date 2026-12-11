import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Contract } from '../../core/models';
import { Contracts } from './contracts';

const ctr1042: Contract = {
  id: 'c0471ac7-0000-4000-8000-000000001042',
  reference: 'CTR-1042',
  commodity: 'Canola, No. 1 Canada',
  quantity: 400,
  unit: 'tonne',
  unitPrice: 720.00,
  currency: 'CAD',
  totalValue: 288000,
  incoterm: 'CPT',
  seller: 'Wascana Plains Grain Co-operative',
  buyer: 'Harbour and Grain Terminals Ltd.',
  contractDate: '2026-09-14',
  grade: 'No. 1 Canada',
  dockageAllowancePercent: 1,
};

describe('Contracts', () => {
  let fixture: ComponentFixture<Contracts>;
  let http: HttpTestingController;
  let element: HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [Contracts],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(Contracts);
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => http.verify());

  it('shows a progress bar while loading', () => {
    expect(element.querySelector('mat-progress-bar')).not.toBeNull();
    http.expectOne('/api/contracts').flush([]);
  });

  it('lists CTR-1042 with its value', async () => {
    http.expectOne('/api/contracts').flush([ctr1042]);
    await fixture.whenStable();

    const row = element.querySelector('tr[mat-row]')!.textContent!;
    expect(row).toContain('CTR-1042');
    expect(row).toContain('CAD288,000.00');
    expect(row).toContain('400 tonne');
    expect(row).toContain('Harbour and Grain Terminals Ltd.');
  });

  it('shows an empty state', async () => {
    http.expectOne('/api/contracts').flush([]);
    await fixture.whenStable();

    expect(element.textContent).toContain('No contracts yet.');
  });

  it('shows an error with a retry that reloads', async () => {
    http.expectOne('/api/contracts').flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    expect(element.querySelector('[role=alert]')?.textContent).toContain('could not be loaded');

    element.querySelector<HTMLButtonElement>('[role=alert] button')!.click();
    http.expectOne('/api/contracts').flush([ctr1042]);
    await fixture.whenStable();

    expect(element.textContent).toContain('CTR-1042');
  });
});
