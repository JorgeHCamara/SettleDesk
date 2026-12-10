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
  {
    path: 'deliveries',
    title: 'Deliveries · SettleDesk',
    canActivate: [authGuard],
    loadComponent: () => import('./features/deliveries/deliveries').then((m) => m.Deliveries),
  },
  {
    path: 'settlement',
    title: 'Settlement desk · SettleDesk',
    canActivate: [authGuard],
    loadComponent: () => import('./features/settlement-desk/settlement-desk').then((m) => m.SettlementDesk),
  },
  { path: '', pathMatch: 'full', redirectTo: 'contracts' },
  { path: '**', redirectTo: 'contracts' },
];
