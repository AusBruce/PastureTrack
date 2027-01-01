import { HttpErrorResponse } from '@angular/common/http';
import { SaveFailure, saveFailureOf } from '../../shared/save-failure';

/** As for any save, with the reasons only a paddock has. */
export type PaddockFailure =
  | SaveFailure
  | { readonly kind: 'retired' }
  | { readonly kind: 'occupied'; readonly assignedAnimals: number };

const PROBLEM = 'urn:pasturetrack:problem:';

export function paddockFailureOf(error: unknown): PaddockFailure {
  if (error instanceof HttpErrorResponse && error.status === 409) {
    const problem = (error.error ?? {}) as {
      type?: string;
      assignedAnimals?: unknown;
      errors?: Record<string, readonly string[]>;
    };
    switch (problem.type) {
      case `${PROBLEM}duplicate-name`:
        return {
          kind: 'duplicate',
          errors: {
            name: problem.errors?.['name']?.join(' ') ?? 'Another paddock has this name.',
          },
        };
      case `${PROBLEM}paddock-retired`:
        return { kind: 'retired' };
      case `${PROBLEM}paddock-occupied`:
        if (typeof problem.assignedAnimals === 'number') {
          return { kind: 'occupied', assignedAnimals: problem.assignedAnimals };
        }
    }
  }
  return saveFailureOf(error);
}
