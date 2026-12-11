import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, CanActivateFn, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { authGuard, operatorGuard, reconciliationGuard } from './auth.guard';
import { UserRole } from './models';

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

/** 'allowed', or the path the guard sends the user to. */
function outcome(guard: CanActivateFn): string {
  TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
  const result = TestBed.runInInjectionContext(() => guard({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));
  return result === true ? 'allowed' : TestBed.inject(Router).serializeUrl(result as UrlTree);
}

describe('guards', () => {
  beforeEach(() => sessionStorage.clear());

  it('sends a signed-out user to the login page', () => {
    expect(outcome(authGuard)).toBe('/login');
  });

  it('lets any signed-in user through the plain guard', () => {
    signIn('Broker');
    expect(outcome(authGuard)).toBe('allowed');
  });

  it.each<[UserRole, string]>([
    ['Operator', 'allowed'],
    ['Analyst', '/contracts'],
    ['Broker', '/contracts'],
  ])('keeps the operator console for the operator (%s)', (role, expected) => {
    signIn(role);
    expect(outcome(operatorGuard)).toBe(expected);
  });

  it.each<[UserRole, string]>([
    ['Analyst', 'allowed'],
    ['Operator', 'allowed'],
    ['Forwarder', '/contracts'],
    ['Broker', '/contracts'],
    ['Shipper', '/contracts'],
  ])('opens the reconciliation reports for the analyst and the operator (%s)', (role, expected) => {
    signIn(role);
    expect(outcome(reconciliationGuard)).toBe(expected);
  });

  it('sends a signed-out user from the reconciliation reports to the login page', () => {
    expect(outcome(reconciliationGuard)).toBe('/login');
  });
});
