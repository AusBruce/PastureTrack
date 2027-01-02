import { HttpErrorResponse } from '@angular/common/http';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { catchError, EMPTY, exhaustMap, finalize, map, Observable, Subject, tap } from 'rxjs';
import { CapabilitiesApi, canChangeSettings } from '../../api/capabilities-api';
import { SettingsApi, ThresholdRange, Thresholds } from '../../api/settings-api';
import { ConfirmData, ConfirmDialog } from '../../shared/confirm-dialog';
import { PageHeader } from '../../shared/page-header';
import { saveFailureOf } from '../../shared/save-failure';
import { Leavable } from '../../shared/unsaved-changes';

type Field = 'lowBatteryPercent' | 'offlineMinutes';
type Problem = 'invalid' | 'busy' | 'unavailable' | 'unknown' | 'rejected';

const whole = (control: AbstractControl<number | null>): ValidationErrors | null =>
  control.value === null || Number.isInteger(control.value) ? null : { whole: true };

/**
 * When a battery counts as low and a silent collar as offline (FR-017). The form is filled once and
 * then left alone: if someone else has saved first, what they saved is shown beside the entries and
 * the user chooses.
 */
@Component({
  selector: 'app-settings-page',
  imports: [MatButtonModule, MatFormFieldModule, MatInputModule, PageHeader, ReactiveFormsModule],
  templateUrl: './settings-page.html',
  styleUrls: ['../../shared/form-page.scss', './settings-page.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsPage implements Leavable {
  private readonly api = inject(SettingsApi);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly problemPanel = viewChild<ElementRef<HTMLElement>>('problemPanel');
  private readonly conflictPanel = viewChild<ElementRef<HTMLElement>>('conflictPanel');

  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly readOnly = computed(
    () => this.capabilities.hasValue() && !canChangeSettings(this.capabilities),
  );
  protected readonly writable = computed(() => canChangeSettings(this.capabilities));

  protected readonly form = new FormGroup({
    lowBatteryPercent: new FormControl<number | null>(null),
    offlineMinutes: new FormControl<number | null>(null),
  });

  /** The settings as the user has last been shown them. Only their version is ever sent. */
  protected readonly reviewed = signal<Thresholds | null>(null);
  protected readonly loadFailed = signal(false);
  protected readonly submitting = signal(false);
  protected readonly problem = signal<Problem | null>(null);
  /** Set from a refused save until the user decides; `saved` is null while it cannot be read. */
  protected readonly conflict = signal<{ readonly saved: Thresholds | null } | null>(null);
  protected readonly savedMessage = signal('');
  private readonly saves = new Subject<void>();

  constructor() {
    this.load();
    this.saves
      .pipe(
        exhaustMap(() => this.save()),
        takeUntilDestroyed(),
      )
      .subscribe();
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      this.savedMessage.set('');
    });
  }

  canLeave(): boolean | Observable<boolean> {
    if (!this.dirty()) {
      return true;
    }
    const data: ConfirmData = {
      title: 'Leave without saving?',
      lines: ['Your changes to the alert thresholds have not been saved.'],
      confirm: 'Leave',
      cancel: 'Stay',
    };
    return this.dialog
      .open<ConfirmDialog, ConfirmData, boolean>(ConfirmDialog, { data })
      .afterClosed()
      .pipe(map((leave) => leave === true));
  }

  protected load(): void {
    this.loadFailed.set(false);
    this.api
      .thresholds()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (settings) => {
          this.use(settings);
        },
        error: () => {
          this.loadFailed.set(true);
        },
      });
  }

  protected submit(): void {
    if (this.submitting()) {
      return;
    }
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.focusFirstInvalid();
      return;
    }
    this.saves.next();
  }

  protected useSaved(): void {
    const saved = this.conflict()?.saved;
    if (saved && !this.submitting()) {
      this.use(saved);
      this.conflict.set(null);
      this.problem.set(null);
      this.focus('#lowBatteryPercent');
    }
  }

  protected readSaved(): void {
    if (!this.submitting()) {
      this.readConflict().pipe(takeUntilDestroyed(this.destroyRef)).subscribe();
    }
  }

  protected message(field: Field, range: ThresholdRange): string {
    const errors = this.form.controls[field].errors;
    if (errors?.['server']) {
      return errors['server'] as string;
    }
    const wanted = `a whole number from ${String(range.minimum)} to ${String(range.maximum)}`;
    return errors?.['required'] ? `Enter ${wanted}.` : `Use ${wanted}.`;
  }

  private dirty(): boolean {
    const held = this.reviewed();
    const { lowBatteryPercent, offlineMinutes } = this.form.getRawValue();
    return (
      !!held &&
      this.writable() &&
      (lowBatteryPercent !== held.lowBatteryPercent || offlineMinutes !== held.offlineMinutes)
    );
  }

  /** The ranges come from the server, so that there is one place that decides them. */
  private use(settings: Thresholds): void {
    const ranged = ({ minimum, maximum }: ThresholdRange) => [
      // eslint-disable-next-line @typescript-eslint/unbound-method -- a static validator
      Validators.required,
      Validators.min(minimum),
      Validators.max(maximum),
      whole,
    ];
    this.reviewed.set(settings);
    this.form.controls.lowBatteryPercent.setValidators(ranged(settings.lowBatteryRange));
    this.form.controls.offlineMinutes.setValidators(ranged(settings.offlineRange));
    this.form.reset({
      lowBatteryPercent: settings.lowBatteryPercent,
      offlineMinutes: settings.offlineMinutes,
    });
  }

  private save(): Observable<unknown> {
    const reviewed = this.reviewed();
    const { lowBatteryPercent, offlineMinutes } = this.form.getRawValue();
    if (!reviewed || lowBatteryPercent === null || offlineMinutes === null) {
      return EMPTY;
    }
    this.submitting.set(true);
    this.problem.set(null);
    this.savedMessage.set('');
    const sent = { lowBatteryPercent, offlineMinutes, version: reviewed.version };
    return this.api.save(sent).pipe(
      tap((saved) => {
        this.use(saved);
        this.conflict.set(null);
        this.savedMessage.set('Thresholds saved. Every collar has been checked against them.');
      }),
      // Inside, so that one failure does not end the stream of saves.
      catchError((error: unknown) => this.refused(error)),
      finalize(() => {
        this.submitting.set(false);
      }),
    );
  }

  private refused(error: unknown): Observable<unknown> {
    const failure = saveFailureOf(error);
    if (failure.kind === 'version-conflict') {
      return this.readConflict();
    }
    if (failure.kind === 'invalid') {
      const controls: Record<string, FormControl<number | null> | undefined> = this.form.controls;
      for (const [field, message] of Object.entries(failure.errors)) {
        controls[field]?.setErrors({ server: message });
      }
      this.problem.set('invalid');
      this.focusFirstInvalid();
      return EMPTY;
    }
    // A write that was not answered may have happened; say so rather than guess.
    const status = error instanceof HttpErrorResponse ? error.status : 0;
    this.problem.set(
      failure.kind === 'busy' || failure.kind === 'unavailable'
        ? failure.kind
        : status >= 400 && status < 500
          ? 'rejected'
          : 'unknown',
    );
    this.focusPanel();
    return EMPTY;
  }

  /** Reads what was saved, to show beside the entries, which stay as they are. */
  private readConflict(): Observable<unknown> {
    return this.api.thresholds().pipe(
      tap((saved) => {
        this.reviewed.set(saved);
        this.conflict.set({ saved });
        this.focusPanel();
      }),
      catchError(() => {
        this.conflict.set({ saved: null });
        this.focusPanel();
        return EMPTY;
      }),
    );
  }

  private focusFirstInvalid(): void {
    const field = (Object.keys(this.form.controls) as Field[]).find(
      (name) => this.form.controls[name].invalid,
    );
    if (field) {
      this.focus(`#${field}`);
    }
  }

  private focusPanel(): void {
    afterNextRender(() => (this.problemPanel() ?? this.conflictPanel())?.nativeElement.focus(), {
      injector: this.injector,
    });
  }

  private focus(selector: string): void {
    afterNextRender(
      () => this.element.nativeElement.querySelector<HTMLElement>(selector)?.focus(),
      { injector: this.injector },
    );
  }
}
