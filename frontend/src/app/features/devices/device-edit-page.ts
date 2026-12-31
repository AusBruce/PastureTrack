import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  afterRenderEffect,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  catchError,
  distinctUntilChanged,
  EMPTY,
  exhaustMap,
  finalize,
  from,
  map,
  Observable,
  Subject,
  switchMap,
  tap,
} from 'rxjs';
import { canWriteDevices, CapabilitiesApi } from '../../api/capabilities-api';
import { DevicesApi } from '../../api/devices-api';
import { failureOf, recordKey } from '../../shared/load-failure';
import { PageHeader } from '../../shared/page-header';
import { SaveFailure, saveFailureOf } from '../../shared/save-failure';
import { DeviceEditor } from './device-editor';
import { createDeviceForm, DeviceField, Saved } from './device-form';
import { parseQuery, toParams } from './device-query';

/** The record as the user has last been shown it. Its version is the only one ever sent. */
interface Reviewed {
  readonly id: number;
  readonly label: string | null;
  readonly version: number;
}

type Command = 'save' | 'read-saved';

/**
 * Edits one collar's label. When someone else has saved first, the user is shown what was saved and
 * chooses; their entry stays in the form until they do. Telemetry never causes a conflict.
 */
@Component({
  selector: 'app-device-edit-page',
  imports: [DeviceEditor, MatButtonModule, PageHeader, RouterLink],
  templateUrl: './device-edit-page.html',
  styleUrl: '../../shared/form-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DeviceEditPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(DevicesApi);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly editor = viewChild(DeviceEditor);
  private readonly problemPanel = viewChild<ElementRef<HTMLElement>>('problemPanel');
  private readonly conflictPanel = viewChild<ElementRef<HTMLElement>>('conflictPanel');
  private readonly content = viewChild.required<ElementRef<HTMLElement>>('content');
  private retryRequested = false;

  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly id = computed(() => recordKey(this.params().get('id')));
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));
  /** The collar's page, or the list when the address names no collar. */
  protected readonly detailLink = computed(() => {
    const id = this.id();
    return id === null ? ['/devices'] : ['/devices', id];
  });

  private readonly capabilities = inject(CapabilitiesApi).resource();
  private readonly resource = this.api.detailResource(this.id);

  protected readonly form = createDeviceForm();
  private readonly entries = toSignal(this.form.valueChanges);
  protected readonly reviewed = signal<Reviewed | null>(null);
  protected readonly submitting = signal(false);
  protected readonly problem = signal<SaveFailure['kind'] | null>(null);
  /**
   * Set from a refused save until the user decides; `saved` is null while it cannot be read.
   * `outdated` means that a later attempt may have changed what was read.
   */
  protected readonly conflict = signal<{
    readonly saved: Reviewed | null;
    readonly outdated?: boolean;
  } | null>(null);
  /** The collar turned out not to exist while being edited. */
  private readonly missing = signal(false);

  protected readonly entriesMatchSaved = computed(() => {
    this.entries();
    const saved = this.conflict()?.saved;
    const label = this.form.controls.label.value.trim() || null;
    return !!saved && label === saved.label;
  });

  protected readonly view = computed(() => {
    const id = this.id();
    if (id === null || this.missing()) {
      return 'not-found';
    }
    if (this.resource.status() === 'error') {
      return failureOf(this.resource.statusCode()) === 'not-found' ? 'not-found' : 'error';
    }
    if (this.capabilities.status() === 'error') {
      return 'error';
    }
    if (this.capabilities.hasValue() && !canWriteDevices(this.capabilities)) {
      return 'unavailable';
    }
    // The form is shown only once it holds this collar's values.
    return this.capabilities.hasValue() && this.reviewed()?.id === id ? 'form' : 'loading';
  });

  protected readonly loading = computed(
    () => this.resource.isLoading() || this.capabilities.isLoading(),
  );

  protected readonly description = computed(() => {
    if (this.view() !== 'form' || !this.resource.hasValue()) {
      return 'Change a GPS collar’s label.';
    }
    return `Change the label of ${this.resource.value().identifier}.`;
  });

  private readonly commands = new Subject<Command>();

  constructor() {
    // Fills the form once per collar, so that nothing typed is overwritten afterwards.
    effect(() => {
      if (!this.resource.hasValue()) {
        return;
      }
      const device = this.resource.value();
      untracked(() => {
        if (device.id !== this.id() || this.reviewed()?.id === device.id) {
          return;
        }
        this.form.controls.identifier.setValue(device.identifier);
        this.form.controls.identifier.disable();
        this.use(device);
      });
    });

    this.route.paramMap
      .pipe(
        map((params) => recordKey(params.get('id'))),
        distinctUntilChanged(),
        // Another collar cancels whatever was out for the last one and forgets its state.
        switchMap((id) => {
          this.reviewed.set(null);
          this.problem.set(null);
          this.conflict.set(null);
          this.missing.set(false);
          this.form.reset();
          return this.commands.pipe(
            exhaustMap((command) =>
              id === null ? EMPTY : this.busy(command === 'save' ? this.save(id) : this.read(id)),
            ),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe();

    // A retry that succeeds removes the focused button.
    afterRenderEffect(() => {
      const view = this.view();
      if (this.retryRequested && !this.loading() && view !== 'loading' && view !== 'error') {
        this.retryRequested = false;
        if (this.document.activeElement === this.document.body) {
          this.content().nativeElement.focus();
        }
      }
    });
  }

  protected submit(): void {
    this.commands.next('save');
  }

  protected readSaved(): void {
    if (!this.submitting()) {
      this.commands.next('read-saved');
    }
  }

  protected useSaved(): void {
    // While a request is out the form holds what was sent, and must go on holding it.
    const saved = this.conflict()?.saved;
    if (saved && !this.submitting()) {
      this.use(saved);
      this.conflict.set(null);
      this.problem.set(null);
      this.afterRender(() => this.editor()?.focus('label'));
    }
  }

  protected retry(): void {
    this.retryRequested = true;
    if (this.resource.status() === 'error') {
      this.resource.reload();
    }
    if (this.capabilities.status() === 'error') {
      this.capabilities.reload();
    }
  }

  private use({ id, label, version }: Reviewed): void {
    this.reviewed.set({ id, label, version });
    this.form.controls.label.reset(label ?? '');
  }

  private busy(work: Observable<unknown>): Observable<unknown> {
    this.submitting.set(true);
    return work.pipe(
      finalize(() => {
        this.submitting.set(false);
      }),
    );
  }

  private save(id: number): Observable<unknown> {
    const reviewed = this.reviewed();
    if (!reviewed) {
      return EMPTY;
    }
    this.problem.set(null);
    const label = this.form.controls.label.value.trim() || null;
    return this.api.update(id, { label, version: reviewed.version }).pipe(
      switchMap(() =>
        from(
          this.router.navigate(['/devices', id], {
            queryParams: this.listParams(),
            replaceUrl: true,
            info: { saved: 'updated' } satisfies Saved,
          }),
        ),
      ),
      // Inside, so that one failure does not end the stream of commands.
      catchError((error: unknown) => {
        const failure = saveFailureOf(error);
        if (failure.kind === 'version-conflict') {
          return this.read(id);
        }
        this.show(failure);
        return EMPTY;
      }),
    );
  }

  /** Reads what was saved, to show beside the entries. Only a version shown is ever adopted. */
  private read(id: number): Observable<unknown> {
    return this.api.detail(id).pipe(
      tap(({ label, version }) => {
        const saved = { id, label, version };
        this.reviewed.set(saved);
        this.conflict.set({ saved });
        this.focusPanel();
      }),
      catchError((error: unknown) => {
        if (saveFailureOf(error).kind === 'not-found') {
          this.missing.set(true);
        } else {
          this.conflict.set({ saved: null });
          this.focusPanel();
        }
        return EMPTY;
      }),
    );
  }

  private show(failure: SaveFailure): void {
    if (failure.kind === 'not-found') {
      this.missing.set(true);
      return;
    }
    this.problem.set(failure.kind);
    if (failure.kind === 'unknown') {
      this.conflict.update((conflict) => conflict && { ...conflict, outdated: true });
    }
    const errors = failure.kind === 'invalid' || failure.kind === 'duplicate' ? failure.errors : {};
    for (const [field, message] of Object.entries(errors)) {
      const control = this.form.controls[field as DeviceField] as
        (typeof this.form.controls)[DeviceField] | undefined;
      control?.setErrors({ server: message });
      control?.markAsTouched();
    }
    if (this.form.invalid) {
      this.afterRender(() => this.editor()?.focusFirstInvalid());
    } else {
      this.focusPanel();
    }
  }

  private focusPanel(): void {
    // A failure of the latest attempt is more urgent than the conflict it may sit under.
    this.afterRender(() => (this.problemPanel() ?? this.conflictPanel())?.nativeElement.focus());
  }

  private afterRender(action: () => void): void {
    afterNextRender(action, { injector: this.injector });
  }
}
