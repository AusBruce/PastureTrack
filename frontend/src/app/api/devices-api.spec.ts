import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { DevicesApi } from './devices-api';

describe('DevicesApi', () => {
  let api: DevicesApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(DevicesApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
  });

  const RECORD = { id: 511, identifier: 'COL-2001', label: null, version: 0 };

  it('registers with one POST of what the user entered', () => {
    const answers: unknown[] = [];
    api.register({ identifier: 'COL-2001', label: null }).subscribe((r) => answers.push(r));

    const { request, flush } = bound(http.expectOne('/api/v1/devices'));
    expect([request.method, request.body]).toEqual([
      'POST',
      { identifier: 'COL-2001', label: null },
    ]);
    flush(RECORD);
    expect(answers).toEqual([RECORD]);
  });

  it('updates with one PUT of the label and version', () => {
    api.update(511, { label: 'North mob', version: 3 }).subscribe();

    const { request, flush } = bound(http.expectOne('/api/v1/devices/511'));
    expect([request.method, request.body]).toEqual(['PUT', { label: 'North mob', version: 3 }]);
    flush(RECORD);
  });

  it.each(['register', 'update'] as const)('does not repeat a failed %s', (write) => {
    const errors: unknown[] = [];
    const sent =
      write === 'register'
        ? api.register({ identifier: 'COL-2001', label: null })
        : api.update(511, { label: null, version: 0 });
    sent.subscribe({ error: (error: unknown) => errors.push(error) });

    http.expectOne((r) => r.url.startsWith('/api/v1/devices')).error(new ProgressEvent('error'));

    expect(errors).toHaveLength(1); // and afterEach finds no second request
  });

  it('reads one device', () => {
    api.detail(511).subscribe();

    expect(http.expectOne('/api/v1/devices/511').request.method).toBe('GET');
  });
});

function bound(test: ReturnType<HttpTestingController['expectOne']>) {
  return {
    request: test.request,
    flush: (body: object) => {
      test.flush(body);
    },
  };
}
