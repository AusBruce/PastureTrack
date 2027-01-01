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

@Injectable({ providedIn: 'root' })
export class AssignmentsApi {
  private readonly http = inject(HttpClient);

  /** Sent once: a write is never repeated without the user asking. */
  assign(assignment: NewAssignment): Observable<Assignment> {
    return this.http.post<Assignment>('/api/v1/device-assignments', assignment);
  }

  /** Sent once. The empty object is required by the server. */
  end(id: number): Observable<Assignment> {
    return this.http.post<Assignment>(`/api/v1/device-assignments/${id.toString()}/end`, {});
  }
}
