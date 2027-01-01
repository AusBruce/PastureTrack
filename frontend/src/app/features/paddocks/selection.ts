import { HttpErrorResponse } from '@angular/common/http';
import { LivestockDetail, LivestockListItem } from '../../api/livestock-api';

/** An animal the user has chosen, as it was last shown to them. That is what is sent. */
export interface Chosen {
  readonly id: number;
  readonly identifier: string;
  readonly name: string | null;
  readonly paddockId: number | null;
  readonly paddockName: string | null;
  readonly assignmentId: number | null;
}

/** The server takes no more than this in one request. */
export const MAX_SELECTED = 500;

export const fromListItem = (item: LivestockListItem): Chosen => ({
  id: item.id,
  identifier: item.identifier,
  name: item.name,
  paddockId: item.paddockId,
  paddockName: item.paddockName,
  assignmentId: item.paddockAssignmentId,
});

export const fromDetail = (animal: LivestockDetail): Chosen => ({
  id: animal.id,
  identifier: animal.identifier,
  name: animal.name,
  paddockId: animal.paddock?.id ?? null,
  paddockName: animal.paddock?.name ?? null,
  assignmentId: animal.paddock?.assignmentId ?? null,
});

export const sameChoice = (a: Chosen, b: Chosen): boolean =>
  a.identifier === b.identifier &&
  a.name === b.name &&
  a.paddockId === b.paddockId &&
  a.paddockName === b.paddockName &&
  a.assignmentId === b.assignmentId;

export interface Refusal {
  readonly livestockId: number | null;
  readonly reason: 'NotFound' | 'Archived' | 'Changed' | 'Ended';
}

/** Why a move did not happen. Every kind but `unknown` means that nothing was changed. */
export type MoveFailure =
  | { readonly kind: 'refused'; readonly refusals: readonly Refusal[] }
  | {
      readonly kind: 'paddock-gone' | 'time' | 'busy' | 'unavailable' | 'rejected' | 'unknown';
    };

const PROBLEM = 'urn:pasturetrack:problem:';

export function moveFailureOf(error: unknown): MoveFailure {
  if (!(error instanceof HttpErrorResponse)) {
    return { kind: 'unknown' };
  }
  const problem = (error.error ?? {}) as { type?: string; animals?: readonly Refusal[] };
  if (problem.type === `${PROBLEM}paddock-assignments-refused` && problem.animals) {
    return { kind: 'refused', refusals: problem.animals };
  }
  if (
    problem.type === `${PROBLEM}paddock-retired` ||
    problem.type === `${PROBLEM}paddock-not-found`
  ) {
    return { kind: 'paddock-gone' };
  }
  if (problem.type === `${PROBLEM}assignment-time-conflict`) {
    return { kind: 'time' };
  }
  if (error.status === 403 || error.status === 404 || error.status === 405) {
    return { kind: 'unavailable' };
  }
  if (error.status === 503 && problem.type === `${PROBLEM}database-busy`) {
    return { kind: 'busy' };
  }
  return { kind: error.status >= 400 && error.status < 500 ? 'rejected' : 'unknown' };
}
