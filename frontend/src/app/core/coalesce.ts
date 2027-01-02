import { defer, endWith, exhaustMap, expand, ignoreElements, Observable, tap, EMPTY } from 'rxjs';

/**
 * Runs `work` for the source's values, never two at once. Values that arrive during a run and that
 * `trailing` picks out lead to one more run afterwards; the others are dropped. `work` handles its
 * own errors.
 */
export const coalesce =
  <T>(work: () => Observable<unknown>, trailing: (value: T) => boolean = () => true) =>
  (source: Observable<T>): Observable<unknown> =>
    defer(() => {
      let wanted = false;
      let running = false;
      const run = () =>
        defer(() => {
          wanted = false;
          return work().pipe(ignoreElements(), endWith(null));
        });
      return source.pipe(
        tap((value) => {
          wanted ||= running && trailing(value);
        }),
        exhaustMap(() => {
          running = true;
          return run().pipe(
            expand(() => {
              if (wanted) {
                return run();
              }
              running = false;
              return EMPTY;
            }),
          );
        }),
      );
    });
