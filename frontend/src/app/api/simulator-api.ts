import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export type SimulatorScenario = 'Normal' | 'BoundaryBreach' | 'LowBattery' | 'Offline';

export interface ActiveScenario {
  readonly deviceIdentifier: string;
  readonly scenario: Exclude<SimulatorScenario, 'Normal'>;
  /** For Offline: when the collar will count as offline, or null if nothing dates its silence. */
  readonly offlineAt: string | null;
  readonly isPending: boolean;
}

/** `GET /api/v1/simulator`, and what each command answers. */
export interface SimulatorState {
  readonly running: boolean;
  readonly intervalSeconds: number;
  readonly minIntervalSeconds: number;
  readonly maxIntervalSeconds: number;
  readonly startedAt: string | null;
  readonly lastCycleAt: string | null;
  readonly lastCycleFailed: boolean;
  readonly acceptedReadings: number;
  readonly refusedReadings: number;
  readonly scenarios: readonly ActiveScenario[];
  readonly timeZone: string;
}

@Injectable({ providedIn: 'root' })
export class SimulatorApi {
  private readonly http = inject(HttpClient);
  private readonly url = '/api/v1/simulator';

  state(): Observable<SimulatorState> {
    return this.http.get<SimulatorState>(this.url);
  }

  start(intervalSeconds: number): Observable<SimulatorState> {
    return this.http.post<SimulatorState>(`${this.url}/start`, { intervalSeconds });
  }

  stop(): Observable<SimulatorState> {
    return this.http.post<SimulatorState>(`${this.url}/stop`, {});
  }

  setScenario(deviceIdentifier: string, scenario: SimulatorScenario): Observable<SimulatorState> {
    return this.http.post<SimulatorState>(`${this.url}/scenarios`, { deviceIdentifier, scenario });
  }
}
