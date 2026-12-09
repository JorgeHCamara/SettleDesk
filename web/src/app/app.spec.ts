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
});
