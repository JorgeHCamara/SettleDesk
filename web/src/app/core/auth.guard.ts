import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { UserRole } from './models';

export const authGuard: CanActivateFn = () =>
  inject(AuthService).isAuthenticated() ? true : inject(Router).createUrlTree(['/login']);

/** Lets the given roles in. Anyone else goes to the contracts, and to the login page when signed out. */
export function roleGuard(...roles: UserRole[]): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    if (!auth.isAuthenticated()) {
      return inject(Router).createUrlTree(['/login']);
    }

    const role = auth.user()?.role;
    return role !== undefined && roles.includes(role) ? true : inject(Router).createUrlTree(['/contracts']);
  };
}

/** The operator console and the lab are for the Operator role. The API enforces it as well. */
export const operatorGuard: CanActivateFn = roleGuard('Operator');

/** The reconciliation reports are for the Analyst and the Operator. The API enforces it as well. */
export const reconciliationGuard: CanActivateFn = roleGuard('Analyst', 'Operator');
