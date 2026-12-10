import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { Login } from './login';

describe('Login', () => {
  let fixture: ComponentFixture<Login>;
  let http: HttpTestingController;
  let element: HTMLElement;

  const fill = (selector: string, value: string) => {
    const input = element.querySelector<HTMLInputElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };
  const submit = async () => {
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  };

  beforeEach(async () => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      imports: [Login],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(Login);
    http = TestBed.inject(HttpTestingController);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  afterEach(() => http.verify());

  it('labels both fields', () => {
    const labels = Array.from(element.querySelectorAll('mat-label')).map((l) => l.textContent?.trim());
    expect(labels).toEqual(['Email', 'Password']);
  });

  it('does not call the API while the form is empty', async () => {
    await submit();

    http.expectNone('/api/auth/login');
    expect(element.textContent).toContain('Enter your email.');
  });

  it('signs in and opens the contracts page', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fill('input[type=email]', 'marcus@settledesk.test');
    fill('input[type=password]', 'secret');
    await submit();

    http.expectOne('/api/auth/login').flush({
      accessToken: 't',
      expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
      user: { id: '1', email: 'marcus@settledesk.test', displayName: 'Marcus Bell', role: 'Analyst' },
    });

    expect(navigate).toHaveBeenCalledWith(['/contracts']);
  });

  it('explains a rejected sign-in', async () => {
    fill('input[type=email]', 'marcus@settledesk.test');
    fill('input[type=password]', 'wrong');
    await submit();

    http.expectOne('/api/auth/login').flush(null, { status: 401, statusText: 'Unauthorized' });
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')?.textContent).toContain('The email or password is not correct.');
  });

  it('explains when the API is unavailable', async () => {
    fill('input[type=email]', 'marcus@settledesk.test');
    fill('input[type=password]', 'secret');
    await submit();

    http.expectOne('/api/auth/login').flush(null, { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();

    expect(element.querySelector('[role=alert]')?.textContent).toContain('not available right now');
  });
});
