import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import {
  PAYLOAD_HASH_ENABLED,
  hashPayload,
  isSecureHttps,
  needsPayloadHash,
  payloadHashInterceptor,
  sha256Hex,
} from './payload-hash.interceptor';

const EMPTY = 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855';
const ABC = 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad';

function utf8(text: string): Uint8Array<ArrayBuffer> {
  return new TextEncoder().encode(text);
}

describe('hashPayload', () => {
  it('knows the SHA-256 test vectors', async () => {
    expect(await sha256Hex(utf8(''))).toBe(EMPTY);
    expect(await sha256Hex(utf8('abc'))).toBe(ABC);
  });

  it.each([[null], [undefined]])('hashes the empty string for no body and leaves it alone (%s)', async (body) => {
    expect(await hashPayload(body)).toEqual({ body, contentType: null, hash: EMPTY });
  });

  it('hashes the UTF-8 bytes of a string', async () => {
    expect(await hashPayload('abc')).toEqual({ body: 'abc', contentType: null, hash: ABC });
    expect((await hashPayload('Café Moose Jaw')).hash).toBe(await sha256Hex(utf8('Café Moose Jaw')));
  });

  it('sends an object as its JSON text and hashes that text', async () => {
    const payload = await hashPayload({ note: 'Sofia confirmed 392 of 400 tonnes.' });

    expect(payload.body).toBe('{"note":"Sofia confirmed 392 of 400 tonnes."}');
    expect(payload.contentType).toBe('application/json');
    expect(payload.hash).toBe(await sha256Hex(utf8('{"note":"Sofia confirmed 392 of 400 tonnes."}')));
  });

  it('hashes the bytes of a Blob and of an ArrayBuffer', async () => {
    const blob = new Blob(['abc']);
    expect(await hashPayload(blob)).toEqual({ body: blob, contentType: null, hash: ABC });

    const buffer = utf8('abc').buffer;
    expect((await hashPayload(buffer)).hash).toBe(ABC);
  });

  it('says which requests need a hash', () => {
    expect(needsPayloadHash('POST', '/api/invoices/1/release')).toBe(true);
    expect(needsPayloadHash('PUT', '/api/deliveries/1/realize')).toBe(true);
    expect(needsPayloadHash('PATCH', '/api/x')).toBe(true);
    expect(needsPayloadHash('DELETE', '/api/x')).toBe(true);
    expect(needsPayloadHash('GET', '/api/contracts')).toBe(false);
    expect(needsPayloadHash('POST', '/lab-api/reset')).toBe(false);
  });

  it('is off in the test page, which is not https', () => {
    expect(isSecureHttps()).toBe(false);
  });
});

describe('payloadHashInterceptor', () => {
  let client: HttpClient;
  let http: HttpTestingController;

  function setUp(https: boolean): void {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([payloadHashInterceptor])),
        provideHttpClientTesting(),
        { provide: PAYLOAD_HASH_ENABLED, useValue: https },
      ],
    });
    client = TestBed.inject(HttpClient);
    http = TestBed.inject(HttpTestingController);
  }

  /** The hash is made asynchronously, so the request reaches the backend a moment later. */
  function sent(url: string): Promise<TestRequest> {
    return vi.waitFor(() => http.expectOne(url));
  }

  afterEach(() => {
    http.verify();
    vi.unstubAllGlobals();
  });

  it('sends a JSON body as the text it hashed', async () => {
    setUp(true);
    client.post('/api/discrepancies/d-1/resolve', { note: 'Short shipment accepted.' }).subscribe();

    const { request } = await sent('/api/discrepancies/d-1/resolve');
    expect(request.body).toBe('{"note":"Short shipment accepted."}');
    expect(request.headers.get('Content-Type')).toBe('application/json');
    expect(request.headers.get('x-amz-content-sha256')).toBe(await sha256Hex(utf8('{"note":"Short shipment accepted."}')));
  });

  it('keeps the other headers of the request', async () => {
    setUp(true);
    client.post('/api/admin/reconciliation/run', {}, { headers: { 'Idempotency-Key': 'k-1' } }).subscribe();

    const { request } = await sent('/api/admin/reconciliation/run');
    expect(request.body).toBe('{}');
    expect(request.headers.get('Idempotency-Key')).toBe('k-1');
    expect(request.headers.get('x-amz-content-sha256')).toBe(await sha256Hex(utf8('{}')));
  });

  it('hashes the empty string for a request without a body', async () => {
    setUp(true);
    client.delete('/api/things/1').subscribe();

    const { request } = await sent('/api/things/1');
    expect(request.body).toBeNull();
    expect(request.headers.get('x-amz-content-sha256')).toBe(EMPTY);
  });

  it('sends a form as the multipart bytes it hashed, with their boundary', async () => {
    // jsdom has its own FormData and File, which the runtime's Response does not understand.
    // A browser has one of each for both. The spec therefore uses the runtime's FormData and
    // text fields only; a file part is first sent by the smoke test against CloudFront.
    const runtimeForm = await new Response('', { headers: { 'content-type': 'application/x-www-form-urlencoded' } }).formData();
    vi.stubGlobal('FormData', runtimeForm.constructor);
    setUp(true);
    const form = new FormData();
    form.append('contractReference', 'CTR-1042');
    form.append('note', 'Sofia confirmed 392 of 400 tonnes.');
    client.post('/api/documents', form).subscribe();

    const { request } = await sent('/api/documents');
    const contentType = request.headers.get('Content-Type')!;
    expect(contentType).toMatch(/^multipart\/form-data; boundary=/);
    const boundary = contentType.split('boundary=')[1];

    expect(request.body).toBeInstanceOf(Blob);
    const bytes = await (request.body as Blob).arrayBuffer();
    const text = new TextDecoder().decode(bytes);
    expect(text).toContain(`--${boundary}`);
    expect(text).toContain('CTR-1042');
    expect(text).toContain('name="note"');
    expect(text).toContain('Sofia confirmed 392 of 400 tonnes.');
    expect(request.headers.get('x-amz-content-sha256')).toBe(await sha256Hex(bytes));
  });

  it('leaves a GET untouched', () => {
    setUp(true);
    client.get('/api/contracts').subscribe();

    const { request } = http.expectOne('/api/contracts');
    expect(request.headers.has('x-amz-content-sha256')).toBe(false);
  });

  it('leaves a request to another path untouched', () => {
    setUp(true);
    const body = { documents: 3 };
    client.post('/lab-api/failures/poison', body).subscribe();

    const { request } = http.expectOne('/lab-api/failures/poison');
    expect(request.body).toBe(body);
    expect(request.headers.has('x-amz-content-sha256')).toBe(false);
  });

  it('leaves every request untouched outside https', () => {
    setUp(false);
    const body = { note: 'local' };
    client.post('/api/discrepancies/d-1/resolve', body).subscribe();

    const { request } = http.expectOne('/api/discrepancies/d-1/resolve');
    expect(request.body).toBe(body);
    expect(request.headers.has('x-amz-content-sha256')).toBe(false);
    expect(request.headers.has('Content-Type')).toBe(false);
  });
});
