import { computed, inject, ResourceRef, signal, Signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import {
  catchError,
  defer,
  EMPTY,
  filter,
  Observable,
  switchMap,
  take,
  tap,
  ignoreElements,
} from 'rxjs';
import { coalesce } from './coalesce';
import { LiveKind, LiveUpdates } from './live-updates';

interface LiveRefresh<T, P> {
  readonly resource: Pick<ResourceRef<T | undefined>, 'value' | 'set' | 'isLoading' | 'hasValue'>;
  /** What the resource is showing, or null when it shows nothing to refresh. */
  readonly params: () => P | null;
  readonly fetch: (params: P) => Observable<T>;
  readonly kinds: readonly LiveKind[];
}

/**
 * Keeps a resource up to date without disturbing it: no loading state, and what is shown stays until a
 * newer answer arrives. An answer is used only if nothing else has loaded or been set since it was
 * asked for, so an older one never replaces a newer one. Call from an injection context.
 *
 * Returns whether the latest attempt failed, which means that what is shown may be out of date.
 */
export function liveRefresh<T, P>({
  resource,
  params,
  fetch,
  kinds,
}: LiveRefresh<T, P>): Signal<boolean> {
  const live = inject(LiveUpdates);
  const outdated = signal(false);
  const idle$ = toObservable(resource.isLoading);
  const shown = () => (resource.hasValue() ? resource.value() : undefined);

  const attempt = (current: P): Observable<unknown> =>
    idle$.pipe(
      // A load under way may have been asked for before the change, so this one follows it.
      filter(() => !resource.isLoading()),
      take(1),
      switchMap(() =>
        defer(() => {
          const before = shown();
          return fetch(current).pipe(
            switchMap((value) => {
              if (resource.isLoading() || shown() !== before) {
                return attempt(current);
              }
              resource.set(value);
              outdated.set(false);
              return EMPTY;
            }),
            catchError(() => {
              outdated.set(true);
              return EMPTY;
            }),
          );
        }),
      ),
    );

  toObservable(computed(params))
    .pipe(
      tap(() => {
        outdated.set(false);
      }),
      // Another record, page or filter abandons whatever was being read for the last one.
      switchMap((current) =>
        current === null
          ? EMPTY
          : live.changes(...kinds).pipe(
              coalesce(() => attempt(current)),
              ignoreElements(),
            ),
      ),
      takeUntilDestroyed(),
    )
    .subscribe();

  return outdated.asReadonly();
}
