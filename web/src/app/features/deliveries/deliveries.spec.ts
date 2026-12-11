import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Delivery, UserRole } from '../../core/models';
import { Deliveries } from './deliveries';

const URL = '/api/deliveries';

const ctr1042: Delivery = {
  id: 'de11fe47-0000-4000-8000-000000000001',
  contractId: 'c0471ac7-0000-4000-8000-000000001042',
  contractReference: 'CTR-1042',
  plannedQuantity: 400,
  realizedQuantity: null,
  unit: 'tonne',
  status: 'Pending',
  originPort: 'Moose Jaw',
  destinationPort: 'Vancouver',
  plannedArrival: '2026-11-18',
  realizedOn: null,
  contractGrade: 'No. 1 Canada',
  dockageAllowancePercent: 1,
  realizedGrade: null,
  realizedDockagePercent: null,
};

const realized: Delivery = {
  ...ctr1042,
  realizedQuantity: 392,
  status: 'Realized',
  realizedOn: '2026-11-20',
  realizedGrade: 'No. 1 Canada',
  realizedDockagePercent: 1,
};

const ctr1044: Delivery = {
  ...ctr1042,
  id: 'de11fe47-0000-4000-8000-000000000003',
  contractReference: 'CTR-1044',
  contractGrade: null,
  dockageAllowancePercent: null,
};

function signIn(role: UserRole): void {
  sessionStorage.setItem(
    'settledesk.session',
    JSON.stringify({
      accessToken: 't',
      expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
      user: { id: '1', email: 'someone@settledesk.test', displayName: 'Someone', role },
    }),
  );
}

describe('Deliveries', () => {
  let fixture: ComponentFixture<Deliveries>;
  let http: HttpTestingController;
  let element: HTMLElement;

  async function create(role: UserRole): Promise<void> {
    signIn(role);
    TestBed.configureTestingModule({
      imports: [Deliveries],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(Deliveries);
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  }

  async function show(deliveries: Delivery[]): Promise<void> {
    http.expectOne(URL).flush(deliveries);
    await fixture.whenStable();
  }

  async function typeQuantity(value: string): Promise<void> {
    const input = element.querySelector<HTMLInputElement>('input[type=number]')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  function confirmButton(): HTMLButtonElement {
    return Array.from(element.querySelectorAll('button')).find((button) => button.textContent?.trim() === 'Confirm')!;
  }

  beforeEach(() => sessionStorage.clear());

  afterEach(() => http.verify());

  it('lists the planned delivery for CTR-1042', async () => {
    await create('Analyst');
    await show([ctr1042]);

    const row = element.querySelector('tr[mat-row]')!.textContent!;
    expect(row).toContain('CTR-1042');
    expect(row).toContain('Moose Jaw to Vancouver');
    expect(row).toContain('400 tonne');
    expect(row).toContain('Not yet');
    expect(row).toContain('Pending');
    expect(row).toContain('2026-11-18');
    expect(row).toContain('(planned)');
  });

  it('shows what arrived once a delivery is realized', async () => {
    await create('Analyst');
    await show([realized]);

    const row = element.querySelector('tr[mat-row]')!.textContent!;
    expect(row).toContain('392 tonne');
    expect(row).toContain('Realized');
    expect(row).toContain('2026-11-20');
    expect(row).not.toContain('(planned)');
  });

  it('offers no confirmation to roles other than the shipper', async () => {
    await create('Broker');
    await show([ctr1042]);

    expect(element.querySelector('input')).toBeNull();
    expect(element.textContent).not.toContain('Confirm arrival');
  });

  it('lets the shipper confirm 392 of 400 tonnes', async () => {
    await create('Shipper');
    await show([ctr1042]);
    const input = element.querySelector<HTMLInputElement>('input[type=number]')!;
    expect(input.value).toBe('400');
    expect(element.querySelector(`label[for="${input.id}"]`)!.textContent).toContain('tonne arrived for CTR-1042');

    await typeQuantity('392');
    confirmButton().click();
    const request = http.expectOne(`/api/deliveries/${ctr1042.id}/realize`);
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({
      realizedQuantity: 392,
      realizedOn: null,
      realizedGrade: 'No. 1 Canada',
      realizedDockagePercent: 1,
    });
    request.flush(realized);
    await fixture.whenStable();

    expect(element.querySelector('tr[mat-row]')!.textContent).toContain('392 tonne');
    expect(element.querySelector('input')).toBeNull();
    expect(element.querySelector('[role=status]')!.textContent).toContain('Arrival confirmed for CTR-1042: 392 of 400 tonne.');
  });

  it('sends the grade and dockage found at unload, starting from the contract terms', async () => {
    await create('Shipper');
    await show([ctr1042]);
    const dockage = element.querySelector<HTMLInputElement>(`#dockage-${ctr1042.id}`)!;
    const grade = element.querySelector<HTMLInputElement>(`#grade-${ctr1042.id}`)!;
    expect(grade.value).toBe('No. 1 Canada');
    expect(dockage.value).toBe('1');
    expect(element.querySelector(`label[for="${dockage.id}"]`)!.textContent).toContain('Dockage percent for CTR-1042');
    expect(element.querySelector('tr[mat-row]')!.textContent).toContain('up to 1.0 % dockage');

    dockage.value = '2.5';
    dockage.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    confirmButton().click();
    const request = http.expectOne(`/api/deliveries/${ctr1042.id}/realize`);
    expect(request.request.body).toEqual({
      realizedQuantity: 400,
      realizedOn: null,
      realizedGrade: 'No. 1 Canada',
      realizedDockagePercent: 2.5,
    });
    request.flush({ ...realized, realizedQuantity: 400, realizedDockagePercent: 2.5 });
    await fixture.whenStable();

    expect(element.querySelector('tr[mat-row]')!.textContent).toContain('No. 1 Canada, 2.5 % dockage');
  });

  it('refuses dockage outside 0 to 100 without calling the API', async () => {
    await create('Shipper');
    await show([ctr1042]);
    const dockage = element.querySelector<HTMLInputElement>(`#dockage-${ctr1042.id}`)!;

    dockage.value = '140';
    dockage.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    confirmButton().click();
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('Enter the dockage for CTR-1042');
  });

  it('asks for no grade or dockage when the contract has no quality terms', async () => {
    await create('Shipper');
    await show([ctr1044]);

    expect(element.querySelector(`#dockage-${ctr1044.id}`)).toBeNull();
    expect(element.querySelector('tr[mat-row]')!.textContent).toContain('No quality terms');
    confirmButton().click();
    const request = http.expectOne(`/api/deliveries/${ctr1044.id}/realize`);
    expect(request.request.body).toEqual({ realizedQuantity: 400, realizedOn: null, realizedGrade: null, realizedDockagePercent: null });
    request.flush({ ...ctr1044, realizedQuantity: 400, status: 'Realized', realizedOn: '2026-11-20' });
    await fixture.whenStable();
  });

  it.each(['', '-1', 'abc'])('refuses the quantity "%s" without calling the API', async (value) => {
    await create('Shipper');
    await show([ctr1042]);

    await typeQuantity(value);
    confirmButton().click();
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('Enter the quantity that arrived for CTR-1042');
  });

  it("shows the API's reason when the confirmation is refused", async () => {
    await create('Shipper');
    await show([ctr1042]);

    confirmButton().click();
    http
      .expectOne(`/api/deliveries/${ctr1042.id}/realize`)
      .flush({ title: 'Not possible in the current state', detail: 'Delivery is already realized.' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('Delivery is already realized.');
    expect(confirmButton().disabled).toBe(false);
  });

  it('shows an empty state', async () => {
    await create('Shipper');
    await show([]);

    expect(element.textContent).toContain('No deliveries yet.');
  });

  it('shows an error with a retry that reloads', async () => {
    await create('Shipper');
    http.expectOne(URL).flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    expect(element.querySelector('[role=alert]')!.textContent).toContain('could not be loaded');

    element.querySelector<HTMLButtonElement>('[role=alert] button')!.click();
    await show([ctr1042]);

    expect(element.querySelectorAll('tr[mat-row]').length).toBe(1);
  });
});
