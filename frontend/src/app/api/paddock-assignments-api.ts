import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export interface PaddockAssignment {
  readonly id: number;
  readonly livestockId: number;
  readonly paddockId: number;
  readonly startedAt: string;
  readonly endedAt: string | null;
}

/** The body of `POST /api/v1/paddock-assignments`: all of these animals move, or none does. */
export interface PaddockMoves {
  readonly paddockId: number;
  readonly animals: readonly {
    readonly livestockId: number;
    /** The assignment the user was shown; null for none. */
    readonly expectedAssignmentId: number | null;
  }[];
}

export interface PaddockAssigned {
  readonly assigned: readonly PaddockAssignment[];
  /** Already in the paddock, so nothing was written for them. */
  readonly unchanged: readonly number[];
}

@Injectable({ providedIn: 'root' })
export class PaddockAssignmentsApi {
  private readonly http = inject(HttpClient);

  /** Sent once: a write is never repeated without the user asking. */
  assign(moves: PaddockMoves): Observable<PaddockAssigned> {
    return this.http.post<PaddockAssigned>('/api/v1/paddock-assignments', moves);
  }

  /** Takes animals out of their paddocks, all or none. Sent once, as for `assign`. */
  end(
    assignmentIds: readonly number[],
  ): Observable<{ readonly ended: readonly PaddockAssignment[] }> {
    return this.http.post<{ readonly ended: readonly PaddockAssignment[] }>(
      '/api/v1/paddock-assignments/end',
      { assignmentIds },
    );
  }
}
