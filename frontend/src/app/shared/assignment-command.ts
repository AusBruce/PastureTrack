import { HttpResourceRef } from '@angular/common/http';
import { computed, Signal, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  catchError,
  EMPTY,
  exhaustMap,
  finalize,
  Observable,
  startWith,
  Subject,
  switchMap,
} from 'rxjs';
import { AssignmentFailure, assignmentFailureOf } from './assignment-failure';
import { failureOf } from './load-failure';

/**
 * Sends one assignment command at a time for a page. Call from an injection context.
 * @param failed What to do after a failure, such as reading the current records again.
 */
export function assignmentCommand(failed: () => void) {
  const submitting = signal(false);
  const failure = signal<AssignmentFailure | null>(null);
  const commands = new Subject<Observable<unknown>>();
  const resets = new Subject<void>();

  resets
    .pipe(
      startWith(undefined),
      // A reset abandons whatever was out for the record the page showed before.
      switchMap(() =>
        commands.pipe(
          // While one request is out, further submits are ignored, and so never sent.
          exhaustMap((work) => {
            submitting.set(true);
            failure.set(null);
            return work.pipe(
              // Inside, so that one failure does not end the stream of commands.
              catchError((error: unknown) => {
                failure.set(assignmentFailureOf(error));
                failed();
                return EMPTY;
              }),
              finalize(() => {
                submitting.set(false);
              }),
            );
          }),
        ),
      ),
      takeUntilDestroyed(),
    )
    .subscribe();

  return {
    submitting: submitting.asReadonly(),
    failure: failure.asReadonly(),
    run: (work: Observable<unknown>) => {
      commands.next(work);
    },
    dismiss: () => {
      failure.set(null);
    },
    reset: () => {
      failure.set(null);
      resets.next();
    },
  };
}

/** Passed back to the detail page on cancel, so that focus returns to where the user was. */
export interface ReturnFocus {
  readonly focus: 'assignment';
}

export type PageState = 'not-found' | 'error' | 'unavailable' | 'loading' | 'ready';

/** Whether a page that changes one record can be shown yet. */
export function pageState(
  id: Signal<number | null>,
  record: HttpResourceRef<unknown>,
  capabilities: HttpResourceRef<unknown>,
  allowed: () => boolean,
): Signal<PageState> {
  return computed(() => {
    if (id() === null) {
      return 'not-found';
    }
    if (record.status() === 'error') {
      return failureOf(record.statusCode()) === 'not-found' ? 'not-found' : 'error';
    }
    if (capabilities.status() === 'error') {
      return 'error';
    }
    if (capabilities.hasValue() && !allowed()) {
      return 'unavailable';
    }
    return capabilities.hasValue() && record.hasValue() ? 'ready' : 'loading';
  });
}
