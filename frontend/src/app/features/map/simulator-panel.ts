import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { catchError, EMPTY, exhaustMap, filter, Observable, Subject, tap } from 'rxjs';
import { SimulatorApi, SimulatorScenario, SimulatorState } from '../../api/simulator-api';
import { FarmTimePipe } from '../../shared/farm-time';

const SCENARIO_NAMES = {
  BoundaryBreach: 'Outside its paddock',
  LowBattery: 'Low battery',
  Offline: 'Not reporting',
} as const;

/**
 * Operator controls for the simulated collars. Shown only where the server accepts the commands, and
 * the server remains the authority. One command at a time; none is ever repeated automatically.
 */
@Component({
  selector: 'app-simulator-panel',
  imports: [FarmTimePipe, MatButtonModule, ReactiveFormsModule],
  templateUrl: './simulator-panel.html',
  styleUrl: './simulator-panel.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SimulatorPanel {
  private readonly api = inject(SimulatorApi);
  private readonly destroyRef = inject(DestroyRef);

  /** Changes whenever the page reads positions again; the state is read with them. */
  readonly at = input.required<string>();
  /** The collar of the selected animal, which scenarios apply to. */
  readonly collar = input<string | null>(null);
  /** A command succeeded, so positions may have changed. */
  readonly changed = output();

  protected readonly state = signal<SimulatorState | undefined>(undefined);
  protected readonly unavailable = signal(false);
  protected readonly busy = signal(false);
  protected readonly problem = signal<string | null>(null);
  protected readonly names = SCENARIO_NAMES;
  protected readonly interval = new FormControl<number | null>(30, {
    validators: [
      (control) => Validators.required(control),
      Validators.min(5),
      Validators.max(600),
      Validators.pattern(/^\d+$/),
    ],
  });
  /** Set once the field has been filled from the server, so that typing is never overwritten. */
  private filled = false;
  private commandCount = 0;

  private readonly commands = new Subject<() => Observable<SimulatorState>>();

  protected readonly scenarioOfCollar = computed(
    () =>
      this.state()?.scenarios.find((active) => active.deviceIdentifier === this.collar())
        ?.scenario ?? null,
  );

  constructor() {
    this.commands
      .pipe(
        exhaustMap((command) => {
          this.busy.set(true);
          this.problem.set(null);
          this.commandCount++;
          return command().pipe(
            tap((state) => {
              this.apply(state);
              this.busy.set(false);
              this.changed.emit();
            }),
            catchError((error: unknown) => {
              this.busy.set(false);
              this.problem.set(explain(error));
              this.read();
              return EMPTY;
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe();

    toObservable(this.at)
      .pipe(
        filter(() => !this.busy()),
        exhaustMap(() => this.latest()),
        takeUntilDestroyed(),
      )
      .subscribe();
  }

  protected start(): void {
    this.interval.markAsTouched();
    const seconds = this.interval.value;
    if (this.busy() || this.interval.invalid || seconds === null) {
      return;
    }
    this.commands.next(() => this.api.start(seconds));
  }

  protected stop(): void {
    if (!this.busy()) {
      this.commands.next(() => this.api.stop());
    }
  }

  protected scenario(deviceIdentifier: string, scenario: SimulatorScenario): void {
    if (!this.busy()) {
      this.commands.next(() => this.api.setScenario(deviceIdentifier, scenario));
    }
  }

  protected read(): void {
    this.latest().pipe(takeUntilDestroyed(this.destroyRef)).subscribe();
  }

  /** The state as read, unless a command was sent while it was on the way. */
  private latest(): Observable<SimulatorState> {
    const sent = this.commandCount;
    return this.api.state().pipe(
      filter(() => sent === this.commandCount),
      tap((state) => {
        this.apply(state);
      }),
      catchError(() => {
        this.unavailable.set(true);
        return EMPTY;
      }),
    );
  }

  private apply(state: SimulatorState): void {
    this.state.set(state);
    this.unavailable.set(false);
    if (!this.filled) {
      this.filled = true;
      this.interval.setValue(state.intervalSeconds);
    }
  }
}

function explain(error: unknown): string {
  if (error instanceof HttpErrorResponse && error.status >= 400 && error.status < 500) {
    const body = error.error as { title?: string; detail?: string } | null;
    return [body?.title ?? 'The simulator refused this', body?.detail].filter(Boolean).join('. ');
  }
  return 'There was no clear answer, so this may or may not have happened. Check the state shown before trying again.';
}
