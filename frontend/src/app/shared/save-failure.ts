import { HttpErrorResponse } from '@angular/common/http';

/** Messages from the server, one per field. */
export type FieldErrors = Readonly<Record<string, string>>;

/**
 * Why a write did not succeed. Every kind but `unknown` means that nothing was saved; `unknown`
 * means that there is no way to tell from here.
 */
export type SaveFailure =
  | { readonly kind: 'invalid'; readonly errors: FieldErrors }
  | {
      readonly kind: 'duplicate';
      readonly errors: FieldErrors;
      /** The collar that has the identifier, where the server says. */
      readonly existingDeviceId?: number;
    }
  | {
      readonly kind:
        | 'version-conflict'
        | 'archived'
        | 'no-farm'
        | 'not-found'
        | 'unavailable'
        | 'rejected'
        | 'busy'
        | 'unknown';
    };

const PROBLEM = 'urn:pasturetrack:problem:';

interface Problem {
  readonly type?: string;
  readonly errors?: Record<string, readonly string[]>;
  readonly existingDeviceId?: unknown;
}

export function saveFailureOf(error: unknown): SaveFailure {
  if (!(error instanceof HttpErrorResponse)) {
    return { kind: 'unknown' };
  }
  const problem = (error.error ?? {}) as Problem;
  const errors = Object.fromEntries(
    Object.entries(problem.errors ?? {}).map(([field, messages]) => [field, messages.join(' ')]),
  );

  switch (error.status) {
    case 400:
      return Object.keys(errors).length ? { kind: 'invalid', errors } : { kind: 'rejected' };
    case 403:
    case 405:
      return { kind: 'unavailable' };
    case 404:
      return { kind: 'not-found' };
    case 409:
      switch (problem.type) {
        case `${PROBLEM}duplicate-identifier`:
          return typeof problem.existingDeviceId === 'number'
            ? { kind: 'duplicate', errors, existingDeviceId: problem.existingDeviceId }
            : { kind: 'duplicate', errors };
        case `${PROBLEM}version-conflict`:
          return { kind: 'version-conflict' };
        case `${PROBLEM}livestock-archived`:
          return { kind: 'archived' };
        case `${PROBLEM}farm-missing`:
          return { kind: 'no-farm' };
        default:
          return { kind: 'rejected' };
      }
    case 503:
      // Only the server's own answer promises that nothing was written; a gateway's cannot.
      return { kind: problem.type === `${PROBLEM}database-busy` ? 'busy' : 'unknown' };
    default:
      return { kind: error.status >= 400 && error.status < 500 ? 'rejected' : 'unknown' };
  }
}
