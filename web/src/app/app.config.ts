import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { routes } from './app.routes';
import { authInterceptor } from './core/auth.interceptor';
import { payloadHashInterceptor } from './core/payload-hash.interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // Route and query parameters arrive as component inputs.
    provideRouter(routes, withComponentInputBinding()),
    // The payload hash comes last: it hashes the body exactly as it leaves.
    provideHttpClient(withInterceptors([authInterceptor, payloadHashInterceptor])),
  ],
};
