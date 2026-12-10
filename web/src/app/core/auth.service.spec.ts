import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { authGuard } from './auth.guard';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { LoginResponse } from './models';

const session = (expiresInMs: number): LoginResponse => ({
  accessToken: 'token-123',
  expiresAtUtc: new Date(Date.now() + expiresInMs).toISOString(),
  user: { id: '1', email: 'marcus@settledesk.test', displayName: 'Marcus Bell', role: 'Analyst' },
});

describe('AuthService, interceptor and guard', () => {
  let http: HttpTestingController;

  const configure = () => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  };

  beforeEach(() => sessionStorage.clear());
  afterEach(() => http.verify());

  it('stores the session after a successful login', () => {
    configure();
    const auth = TestBed.inject(AuthService);

    auth.login('marcus@settledesk.test', 'secret').subscribe();
    const request = http.expectOne('/api/auth/login');
    expect(request.request.body).toEqual({ email: 'marcus@settledesk.test', password: 'secret' });
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush(session(60_000));

    expect(auth.isAuthenticated()).toBe(true);
    expect(auth.user()?.role).toBe('Analyst');
    expect(sessionStorage.getItem('settledesk.session')).toContain('token-123');
  });

  it('drops an expired stored session', () => {
    sessionStorage.setItem('settledesk.session', JSON.stringify(session(-1)));
    configure();

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(sessionStorage.getItem('settledesk.session')).toBeNull();
  });

  it('sends the bearer token on API calls', () => {
    sessionStorage.setItem('settledesk.session', JSON.stringify(session(60_000)));
    configure();

    TestBed.inject(HttpClient).get('/api/contracts').subscribe();

    const request = http.expectOne('/api/contracts');
    expect(request.request.headers.get('Authorization')).toBe('Bearer token-123');
    request.flush([]);
  });

  it('signs out and goes to the login page when the API answers 401', () => {
    sessionStorage.setItem('settledesk.session', JSON.stringify(session(60_000)));
    configure();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    TestBed.inject(HttpClient).get('/api/contracts').subscribe({ error: () => undefined });
    http.expectOne('/api/contracts').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login']);
  });

  it('guards routes: signed-out users are sent to the login page', () => {
    configure();

    const result = TestBed.runInInjectionContext(() => authGuard({} as never, {} as never));

    expect(result).not.toBe(true);
    expect(TestBed.inject(Router).serializeUrl(result as never)).toBe('/login');
  });

  it('guards routes: signed-in users pass', () => {
    sessionStorage.setItem('settledesk.session', JSON.stringify(session(60_000)));
    configure();

    expect(TestBed.runInInjectionContext(() => authGuard({} as never, {} as never))).toBe(true);
  });
});
