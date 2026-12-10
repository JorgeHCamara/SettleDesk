import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';

export const routes: Routes = [
  { path: 'login', title: 'Sign in · SettleDesk', loadComponent: () => import('./features/login/login').then((m) => m.Login) },
  {
    path: 'contracts',
    title: 'Contracts · SettleDesk',
    canActivate: [authGuard],
    loadComponent: () => import('./features/contracts/contracts').then((m) => m.Contracts),
  },
  {
    path: 'upload',
    title: 'Upload documents · SettleDesk',
    canActivate: [authGuard],
    loadComponent: () => import('./features/upload/upload').then((m) => m.Upload),
  },
  {
    path: 'documents/:id',
    title: 'Document review · SettleDesk',
    canActivate: [authGuard],
    loadComponent: () => import('./features/document-review/document-review').then((m) => m.DocumentReview),
  },
  { path: '', pathMatch: 'full', redirectTo: 'contracts' },
  { path: '**', redirectTo: 'contracts' },
];
