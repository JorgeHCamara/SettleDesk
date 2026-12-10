import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { LabState } from '../../core/models';
import { Lab } from './lab';

const quiet: LabState = {
  flags: { extractDelaySeconds: 0, slowSqlMilliseconds: 0, apiFault: false },
  consumers: [
    { queue: 'ingest-queue', enabled: true, state: 'Enabled' },
    { queue: 'match-queue', enabled: true, state: 'Enabled' },
  ],
  consumerError: null,
  trafficRunning: false,
  trafficRequests: 0,
  trafficError: null,
  anyFailureOn: false,
};

describe('Lab', () => {
  let fixture: ComponentFixture<Lab>;
  let http: HttpTestingController;
  let element: HTMLElement;

  async function showState(state: LabState): Promise<void> {
    http.expectOne('/lab-api/state').flush(state);
    await fixture.whenStable();
  }

  function button(label: string): HTMLButtonElement {
    return Array.from(element.querySelectorAll('button')).find((candidate) => candidate.textContent?.trim() === label)!;
  }

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [Lab],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(Lab);
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => http.verify());

  it('always says that these are practice failures', async () => {
    expect(element.querySelector('.lab__banner')!.textContent).toContain('This is a practice failure.');
    await showState(quiet);
    expect(element.querySelector('.lab__banner')!.textContent).toContain('This is a practice failure.');
  });

  it('lists the six failures with their alert and runbook', async () => {
    await showState(quiet);

    const cards = Array.from(element.querySelectorAll('.lab__card')).map((card) => card.textContent!);
    expect(cards.length).toBe(6);
    expect(cards[0]).toContain('Poison message');
    expect(cards[0]).toContain('RB-002');
    expect(cards[5]).toContain('Bad deploy');
    expect(cards[5]).toContain('API 5xx rate is high');
    expect(element.textContent).toContain('No practice failure is switched on.');
  });

  it('uploads a corrupt PDF and reports what the lab did', async () => {
    await showState(quiet);
    button('Upload a corrupt PDF').click();

    const request = http.expectOne('/lab-api/failures/poison');
    expect(request.request.body).toEqual({ count: 1 });
    request.flush({ failure: 'poison', detail: '1 unreadable document(s) uploaded.', documentIds: ['d-1'] });
    await fixture.whenStable();
    await showState(quiet);

    expect(element.querySelector('[role=status]')!.textContent).toContain('1 unreadable document(s) uploaded.');
  });

  it('shows a switch that is on and turns it off again', async () => {
    await showState({ ...quiet, flags: { ...quiet.flags, slowSqlMilliseconds: 2000 }, trafficRunning: true, trafficRequests: 12, anyFailureOn: true });

    expect(element.textContent).toContain('A practice failure is switched on.');
    expect(element.textContent).toContain('Synthetic requests are running (12 sent).');
    expect(element.querySelectorAll('.lab__card--on').length).toBe(1);

    button('Turn it off').click();
    const request = http.expectOne('/lab-api/failures/slow-sql');
    expect(request.request.body).toEqual({ enabled: false });
    request.flush({ failure: 'slow-sql', detail: 'The SQL delay is off.', documentIds: [] });
    await fixture.whenStable();
    await showState(quiet);

    expect(element.querySelectorAll('.lab__card--on').length).toBe(0);
  });

  it('shows a paused consumer as the backlog switch being on', async () => {
    await showState({
      ...quiet,
      consumers: [{ queue: 'ingest-queue', enabled: false, state: 'Disabled' }, quiet.consumers[1]],
      anyFailureOn: true,
    });

    expect(element.querySelector('.lab__card--on')!.textContent).toContain('Queue backlog');
  });

  it('resets the lab', async () => {
    await showState({ ...quiet, flags: { ...quiet.flags, apiFault: true }, anyFailureOn: true });
    button('Reset the lab').click();

    http.expectOne('/lab-api/reset').flush({ failure: 'reset', detail: 'Flags off. Consumers running.', documentIds: [] });
    await fixture.whenStable();
    await showState(quiet);

    expect(element.querySelector('[role=status]')!.textContent).toContain('Flags off. Consumers running.');
    expect(element.textContent).toContain('No practice failure is switched on.');
  });

  it('says what the lab answered when a failure cannot be started', async () => {
    await showState(quiet);
    button('Pause the consumer').click();

    http
      .expectOne('/lab-api/failures/backlog')
      .flush({ title: 'x', detail: 'Function settledesk-extract has no event source mapping to pause.' }, { status: 503, statusText: 'x' });
    await fixture.whenStable();
    await showState(quiet);

    expect(element.querySelector('.lab__error')!.textContent).toContain('The lab did not answer.');
  });

  it('offers a retry when the lab cannot be reached', async () => {
    http.expectOne('/lab-api/state').flush('gone', { status: 502, statusText: 'Bad Gateway' });
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')!.textContent).toContain('The lab could not be reached.');
  });
});
