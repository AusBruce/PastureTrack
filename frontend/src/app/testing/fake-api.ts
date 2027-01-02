import {
  HttpInterceptorFn,
  HttpResponse,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import { of } from 'rxjs';
import { DashboardSummary } from '../api/dashboard-api';
import { HUB_LINK } from '../core/hub-link';
import { FakeHub } from './fake-hub';

export const SUMMARY: DashboardSummary = {
  totalLivestock: 1234,
  activeAlerts: 9,
  unacknowledgedAlerts: 4,
  alertsByType: { boundaryBreach: 2, lowBattery: 3, offline: 4 },
  deviceHealth: { totalDevices: 20, online: 15, offline: 3, lowBattery: 6, awaitingFirstSignal: 2 },
};

const EMPTY_LIST = { items: [], page: 1, pageSize: 25, totalCount: 0 };

const answer =
  (overrides: Record<string, unknown>): HttpInterceptorFn =>
  (request) => {
    const bodies: Record<string, unknown> = {
      '/api/v1/capabilities': {
        livestockWrites: true,
        deviceWrites: true,
        assignmentWrites: true,
        simulatorControl: false,
        paddockWrites: true,
        alertWrites: true,
        settingsWrites: true,
      },
      '/api/v1/dashboard': SUMMARY,
      '/api/v1/config': { tiles: null, refreshSeconds: 10, reconcileSeconds: 30, readOnly: false },
      '/api/v1/map/paddocks': [],
      '/api/v1/map/positions': {
        dataSetId: 'test',
        asOfRevision: 0,
        timeZone: 'UTC',
        generatedAt: '2027-01-15T03:00:00Z',
        freshnessMinutes: 5,
        activeAnimals: 0,
        withoutLocation: 0,
        items: [],
      },
      '/api/v1/livestock': EMPTY_LIST,
      '/api/v1/paddocks': [],
      '/api/v1/alerts': { ...EMPTY_LIST, timeZone: 'UTC' },
      '/api/v1/settings/thresholds': {
        lowBatteryPercent: 20,
        offlineMinutes: 15,
        version: 0,
        lowBatteryRange: { minimum: 1, maximum: 99, default: 20 },
        offlineRange: { minimum: 1, maximum: 1440, default: 15 },
      },
      '/api/v1/devices': { ...EMPTY_LIST, timeZone: 'UTC' },
      '/api/v1/device-assignments': {
        ...EMPTY_LIST,
        subject: { id: 1, identifier: 'LV-0001', name: null, archivedAt: null },
        timeZone: 'UTC',
      },
    };
    return of(new HttpResponse({ body: overrides[request.url] ?? bodies[request.url] }));
  };

/** Answers at once, with a monitoring hub that accepts the connection and says nothing. */
export const provideFakeApi = (overrides: Record<string, unknown> = {}) => [
  provideHttpClient(withInterceptors([answer(overrides)])),
  { provide: HUB_LINK, useValue: new FakeHub().create },
];
