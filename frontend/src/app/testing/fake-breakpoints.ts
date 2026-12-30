import { BreakpointObserver, BreakpointState } from '@angular/cdk/layout';
import { BehaviorSubject } from 'rxjs';

/** A BreakpointObserver that tests drive by hand, so that no real viewport is involved. */
export function provideFakeBreakpoints(initiallyCompact = false) {
  const state = (matches: boolean): BreakpointState => ({ matches, breakpoints: {} });
  const states = new BehaviorSubject(state(initiallyCompact));

  return {
    provider: { provide: BreakpointObserver, useValue: { observe: () => states } },
    setCompact: (compact: boolean) => {
      states.next(state(compact));
    },
  };
}
