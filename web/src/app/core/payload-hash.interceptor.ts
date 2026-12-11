import { HttpInterceptorFn, HttpParams } from '@angular/common/http';
import { InjectionToken, inject } from '@angular/core';
import { from, switchMap } from 'rxjs';

/** The header in which Lambda expects the SHA-256 of the body when CloudFront signs the request. */
export const PAYLOAD_HASH_HEADER = 'x-amz-content-sha256';

const METHODS_WITH_HASH = ['POST', 'PUT', 'PATCH', 'DELETE'];
const JSON_CONTENT_TYPE = 'application/json';
const FORM_CONTENT_TYPE = 'application/x-www-form-urlencoded;charset=UTF-8';

/** True on the AWS deployment (https). The local stack is http://localhost and has no crypto.subtle need. */
export function isSecureHttps(): boolean {
  return globalThis.isSecureContext === true && globalThis.location?.protocol === 'https:';
}

/** Whether requests get a payload hash. A spec can provide `true` to turn it on. */
export const PAYLOAD_HASH_ENABLED = new InjectionToken<boolean>('PAYLOAD_HASH_ENABLED', {
  providedIn: 'root',
  factory: isSecureHttps,
});

export interface HashedPayload {
  /** The body to send. Its bytes are the ones that were hashed. */
  body: unknown;
  /** The Content-Type that belongs to those bytes, or null when Angular's own choice is right. */
  contentType: string | null;
  /** Lowercase hex SHA-256 of the bytes. */
  hash: string;
}

/** Lowercase hex SHA-256. */
export async function sha256Hex(bytes: BufferSource): Promise<string> {
  const digest = await crypto.subtle.digest('SHA-256', bytes);
  return Array.from(new Uint8Array(digest), (byte) => byte.toString(16).padStart(2, '0')).join('');
}

function utf8(text: string): Uint8Array<ArrayBuffer> {
  return new TextEncoder().encode(text);
}

/**
 * Turns a request body into the exact bytes that go on the wire and hashes them.
 * A FormData body becomes a Blob here, so that the multipart boundary in the Content-Type
 * is the one inside the hashed bytes. An object becomes its JSON text.
 */
export async function hashPayload(body: unknown): Promise<HashedPayload> {
  if (body === null || body === undefined) {
    return { body, contentType: null, hash: await sha256Hex(utf8('')) };
  }

  if (body instanceof FormData) {
    const response = new Response(body);
    const bytes = await response.arrayBuffer();
    const contentType = response.headers.get('content-type');
    return { body: new Blob([bytes]), contentType, hash: await sha256Hex(bytes) };
  }

  if (typeof body === 'string') {
    return { body, contentType: null, hash: await sha256Hex(utf8(body)) };
  }

  if (body instanceof Blob) {
    return { body, contentType: null, hash: await sha256Hex(await body.arrayBuffer()) };
  }

  // The tag, not instanceof: a buffer made in another realm (a worker, a test runner) is still a buffer.
  if (Object.prototype.toString.call(body) === '[object ArrayBuffer]' || ArrayBuffer.isView(body)) {
    return { body, contentType: null, hash: await sha256Hex(body as BufferSource) };
  }

  if (body instanceof HttpParams || body instanceof URLSearchParams) {
    const text = body.toString();
    return { body: text, contentType: FORM_CONTENT_TYPE, hash: await sha256Hex(utf8(text)) };
  }

  const text = JSON.stringify(body);
  return { body: text, contentType: JSON_CONTENT_TYPE, hash: await sha256Hex(utf8(text)) };
}

/** Requests that change something on the API carry a hash. Reads and other hosts do not. */
export function needsPayloadHash(method: string, url: string): boolean {
  return METHODS_WITH_HASH.includes(method.toUpperCase()) && url.startsWith('/api/');
}

/**
 * In AWS the API is a Lambda function URL behind CloudFront, which signs the request. Lambda
 * then requires the SHA-256 of the body in x-amz-content-sha256. Outside https (the local
 * stack) the request passes through untouched.
 */
export const payloadHashInterceptor: HttpInterceptorFn = (request, next) => {
  if (!inject(PAYLOAD_HASH_ENABLED) || !needsPayloadHash(request.method, request.url)) {
    return next(request);
  }

  return from(hashPayload(request.body)).pipe(
    switchMap((payload) => {
      const setHeaders: Record<string, string> = { [PAYLOAD_HASH_HEADER]: payload.hash };
      // A multipart body must carry the boundary that was hashed. A caller's own type wins otherwise.
      if (payload.contentType && (request.body instanceof FormData || !request.headers.has('Content-Type'))) {
        setHeaders['Content-Type'] = payload.contentType;
      }

      return next(request.clone({ body: payload.body, setHeaders }));
    }),
  );
};
