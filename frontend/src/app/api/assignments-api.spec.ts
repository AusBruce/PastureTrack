import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AssignmentsApi } from './assignments-api';

describe('AssignmentsApi', () => {
  let api: AssignmentsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(AssignmentsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
  });

  it('assigns with one POST of exactly what was reviewed', () => {
    const body = {
      livestockId: 7,
      deviceId: 492,
      replaceExisting: true,
      expectedAssignmentId: 563,
    } as const;
    api.assign(body).subscribe();

    const { request } = http.expectOne('/api/v1/device-assignments');
    expect([request.method, request.body]).toEqual(['POST', body]);
  });

  it('ends one assignment with an empty JSON object, which the server requires', () => {
    api.end(580).subscribe();

    const { request } = http.expectOne('/api/v1/device-assignments/580/end');
    expect([request.method, request.body]).toEqual(['POST', {}]);
    expect(request.detectContentTypeHeader()).toBe('application/json');
  });
});
