import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { AuthService } from './core/auth.service';

describe('App', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
  });

  it('hides the toolbar when nobody is signed in', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();

    expect((fixture.nativeElement as HTMLElement).querySelector('mat-toolbar')).toBeNull();
  });

  it('shows the signed-in user and role', async () => {
    sessionStorage.setItem(
      'settledesk.session',
      JSON.stringify({
        accessToken: 't',
        expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
        user: { id: '1', email: 'marcus@settledesk.test', displayName: 'Marcus Bell', role: 'Analyst' },
      }),
    );
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(true);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Marcus Bell · Analyst');
  });

  it.each([
    ['Analyst', true],
    ['Shipper', false],
  ])('links the settlement desk for the analyst only (%s)', async (role, linked) => {
    sessionStorage.setItem(
      'settledesk.session',
      JSON.stringify({
        accessToken: 't',
        expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
        user: { id: '1', email: 'someone@settledesk.test', displayName: 'Someone', role },
      }),
    );
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();

    const links = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('nav a')).map((link) => link.textContent?.trim());
    expect(links).toContain('Deliveries');
    expect(links.includes('Settlement desk')).toBe(linked);
  });

  it.each([
    ['Analyst', true],
    ['Operator', true],
    ['Broker', false],
    ['Shipper', false],
  ])('links the reconciliation reports for the analyst and the operator (%s)', async (role, linked) => {
    sessionStorage.setItem(
      'settledesk.session',
      JSON.stringify({
        accessToken: 't',
        expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
        user: { id: '1', email: 'someone@settledesk.test', displayName: 'Someone', role },
      }),
    );
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();

    const links = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('nav a')).map((link) => link.textContent?.trim());
    expect(links.includes('Reconciliation')).toBe(linked);
  });
});
