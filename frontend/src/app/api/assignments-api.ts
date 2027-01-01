import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

/** The body of `POST /api/v1/device-assignments`. */
export type NewAssignment = {
  readonly livestockId: number;
  readonly deviceId: number;
} & (
  | { readonly replaceExisting: false }
  /** The assignment the user was shown; nothing else is replaced. */
  | { readonly replaceExisting: true; readonly expectedAssignmentId: number }
);

/** What a write answers with. The server decides both times. */
export interface Assignment {
  readonly id: number;
  readonly livestockId: number;
  readonly deviceId: number;
  readonly startedAt: string;
  readonly endedAt: string | null;
}

/** Whose history is asked for: one animal's or one collar's. */
export type HistorySubjectKind = 'livestock' | 'device';

/** One period for which one collar was on one animal. */
export interface AssignmentPeriod {
  readonly id: number;
  readonly livestockId: number;
  readonly livestockIdentifier: string;
  readonly livestockName: string | null;
  readonly deviceId: number;
  readonly deviceIdentifier: string;
  readonly deviceLabel: string | null;
  readonly startedAt: string;
  /** Null while the collar is still on. */
  readonly endedAt: string | null;
}

/** `GET /api/v1/device-assignments?livestockId=` or `?deviceId=`, newest first. */
export interface AssignmentHistory {
  readonly subject: {
    readonly id: number;
    readonly identifier: string;
    /** The animal's name or the collar's label. */
    readonly name: string | null;
    readonly archivedAt: string | null;
  };
  /** The farm's IANA timezone. */
  readonly timeZone: string;
  readonly items: readonly AssignmentPeriod[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

@Injectable({ providedIn: 'root' })
export class AssignmentsApi {
  private readonly http = inject(HttpClient);

  /** Unsubscribing cancels the request. */
  history(
    kind: HistorySubjectKind,
    id: number,
    page: number,
    pageSize: number,
  ): Observable<AssignmentHistory> {
    const key = kind === 'livestock' ? 'livestockId' : 'deviceId';
    return this.http.get<AssignmentHistory>('/api/v1/device-assignments', {
      params: { [key]: id, page, pageSize },
    });
  }

  /** Sent once: a write is never repeated without the user asking. */
  assign(assignment: NewAssignment): Observable<Assignment> {
    return this.http.post<Assignment>('/api/v1/device-assignments', assignment);
  }

  /** Sent once. The empty object is required by the server. */
  end(id: number): Observable<Assignment> {
    return this.http.post<Assignment>(`/api/v1/device-assignments/${id.toString()}/end`, {});
  }
}
