import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import { LoginResponse } from './models';

const STORAGE_KEY = 'settledesk.session';

/** Holds the signed-in session. Kept in sessionStorage so it ends with the browser tab. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly session = signal<LoginResponse | null>(this.restore());

  readonly user = computed(() => this.session()?.user ?? null);
  readonly token = computed(() => this.session()?.accessToken ?? null);
  readonly isAuthenticated = computed(() => this.session() !== null);

  login(email: string, password: string): Observable<LoginResponse> {
    return this.http.post<LoginResponse>('/api/auth/login', { email, password }).pipe(
      tap((response) => {
        this.session.set(response);
        sessionStorage.setItem(STORAGE_KEY, JSON.stringify(response));
      }),
    );
  }

  logout(): void {
    this.session.set(null);
    sessionStorage.removeItem(STORAGE_KEY);
  }

  private restore(): LoginResponse | null {
    const raw = sessionStorage.getItem(STORAGE_KEY);
    if (!raw) {
      return null;
    }

    try {
      const stored = JSON.parse(raw) as LoginResponse;
      if (new Date(stored.expiresAtUtc).getTime() > Date.now()) {
        return stored;
      }
    } catch {
      // Unreadable session data is treated as signed out.
    }

    sessionStorage.removeItem(STORAGE_KEY);
    return null;
  }
}
