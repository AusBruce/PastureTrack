import { HttpErrorResponse } from '@angular/common/http';
import { saveFailureOf } from './save-failure';

/**
 * Why an assignment command did not succeed. Every kind but `unknown` means that nothing was
 * saved; `unknown` means that there is no way to tell from here.
 */
export type AssignmentFailure =
  | {
      readonly kind: 'device-assigned';
      readonly wearer?: { readonly id: number; readonly identifier: string };
    }
  | {
      readonly kind:
        | 'animal-assigned'
        | 'changed'
        | 'ended'
        | 'time'
        | 'archived'
        | 'not-found'
        | 'unavailable'
        | 'rejected'
        | 'busy'
        | 'unknown';
    };

const PROBLEM = 'urn:pasturetrack:problem:';

interface Problem {
  readonly type?: string;
  readonly wearer?: { readonly id: number; readonly identifier: string };
}

export function assignmentFailureOf(error: unknown): AssignmentFailure {
  if (!(error instanceof HttpErrorResponse)) {
    return { kind: 'unknown' };
  }
  const problem = (error.error ?? {}) as Problem;
  switch (problem.type?.replace(PROBLEM, '')) {
    case 'animal-already-assigned':
      return { kind: 'animal-assigned' };
    case 'device-already-assigned':
      return { kind: 'device-assigned', wearer: problem.wearer };
    case 'assignment-changed':
      return { kind: 'changed' };
    case 'assignment-ended':
      return { kind: 'ended' };
    case 'assignment-time-conflict':
      return { kind: 'time' };
    case 'livestock-not-found':
    case 'device-not-found':
    case 'assignment-not-found':
      return { kind: 'not-found' };
  }

  const { kind } = saveFailureOf(error);
  switch (kind) {
    case 'archived':
    case 'busy':
    case 'unknown':
    case 'unavailable':
      return { kind };
    // Where writes are not allowed the address itself is unknown.
    case 'not-found':
      return { kind: 'unavailable' };
    default:
      return { kind: 'rejected' };
  }
}
