import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

describe('authInterceptor', () => {
  let client: HttpClient;
  let http: HttpTestingController;

  function setUp(signedIn: boolean): void {
    sessionStorage.clear();
    if (signedIn) {
      sessionStorage.setItem(
        'settledesk.session',
        JSON.stringify({
          accessToken: 'token-1',
          expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
          user: { id: '1', email: 'marcus@settledesk.test', displayName: 'Marcus Bell', role: 'Analyst' },
        }),
      );
    }

    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    client = TestBed.inject(HttpClient);
    http = TestBed.inject(HttpTestingController);
  }

  afterEach(() => http.verify());

  it('sends the bearer token in both headers', () => {
    setUp(true);
    client.get('/api/contracts').subscribe();

    const request = http.expectOne('/api/contracts').request;
    expect(request.headers.get('Authorization')).toBe('Bearer token-1');
    expect(request.headers.get('X-SettleDesk-Authorization')).toBe('Bearer token-1');
  });

  it('sends neither header when nobody is signed in', () => {
    setUp(false);
    client.get('/api/contracts').subscribe();

    const request = http.expectOne('/api/contracts').request;
    expect(request.headers.has('Authorization')).toBe(false);
    expect(request.headers.has('X-SettleDesk-Authorization')).toBe(false);
  });

  it('sends neither header with the login request', () => {
    setUp(true);
    client.post('/api/auth/login', { email: 'marcus@settledesk.test', password: 'x' }).subscribe();

    const request = http.expectOne('/api/auth/login').request;
    expect(request.headers.has('Authorization')).toBe(false);
    expect(request.headers.has('X-SettleDesk-Authorization')).toBe(false);
  });

  it('signs out and returns to the login page when the API answers 401', () => {
    setUp(true);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    client.get('/api/contracts').subscribe({ error: () => undefined });

    http.expectOne('/api/contracts').flush('expired', { status: 401, statusText: 'Unauthorized' });

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login']);
  });
});
