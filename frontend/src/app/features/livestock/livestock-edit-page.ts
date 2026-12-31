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
import { canWriteLivestock, CapabilitiesApi } from '../../api/capabilities-api';
import { LivestockApi, LivestockType } from '../../api/livestock-api';
import { failureOf, recordKey } from '../../shared/load-failure';
import { PageHeader } from '../../shared/page-header';
import { SaveFailure, saveFailureOf } from '../../shared/save-failure';
import { LivestockEditor } from './livestock-editor';
import { createLivestockForm, holdType, LivestockField } from './livestock-form';
import { parseQuery, toParams } from './livestock-query';
import { Saved } from './livestock-register-page';

/** The record as the user has last been shown it. Its version is the only one ever sent. */
interface Reviewed {
  readonly id: number;
  readonly name: string | null;
  readonly type: LivestockType;
  readonly version: number;
}

type Command = 'save' | 'read-saved';

/**
 * Edits one animal's name and type. When someone else has saved first, the user is shown what was
 * saved and chooses; their entries stay in the form until they do.
 */
@Component({
  selector: 'app-livestock-edit-page',
  imports: [LivestockEditor, MatButtonModule, PageHeader, RouterLink],
  templateUrl: './livestock-edit-page.html',
  styleUrl: '../../shared/form-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockEditPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(LivestockApi);
  private readonly document = inject(DOCUMENT);
  private readonly injector = inject(Injector);
  private readonly editor = viewChild(LivestockEditor);
  private readonly problemPanel = viewChild<ElementRef<HTMLElement>>('problemPanel');
  private readonly conflictPanel = viewChild<ElementRef<HTMLElement>>('conflictPanel');
  private readonly content = viewChild.required<ElementRef<HTMLElement>>('content');
  private retryRequested = false;

  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly id = computed(() => recordKey(this.params().get('id')));
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));
  /** The animal's page, or the list when the address names no animal. */
  protected readonly detailLink = computed(() => {
    const id = this.id();
    return id === null ? ['/livestock'] : ['/livestock', id];
  });

  private readonly capabilities = inject(CapabilitiesApi).resource();
  private readonly resource = this.api.detailResource(this.id);

  protected readonly form = createLivestockForm();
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
  /** The animal turned out to be archived or gone while being edited. */
  private readonly ended = signal<'archived' | 'not-found' | null>(null);

  protected readonly entriesMatchSaved = computed(() => {
    this.entries();
    const saved = this.conflict()?.saved;
    const { name, type } = this.form.getRawValue();
    return !!saved && (name.trim() || null) === saved.name && type === saved.type;
  });

  protected readonly view = computed(() => {
    const id = this.id();
    if (id === null) {
      return 'not-found';
    }
    const ended = this.ended();
    if (ended) {
      return ended;
    }
    if (this.resource.status() === 'error') {
      return failureOf(this.resource.statusCode()) === 'not-found' ? 'not-found' : 'error';
    }
    if (this.capabilities.status() === 'error') {
      return 'error';
    }
    if (this.capabilities.hasValue() && !canWriteLivestock(this.capabilities)) {
      return 'unavailable';
    }
    // The form is shown only once it holds this animal's values.
    return this.capabilities.hasValue() && this.reviewed()?.id === id ? 'form' : 'loading';
  });

  protected readonly loading = computed(
    () => this.resource.isLoading() || this.capabilities.isLoading(),
  );

  protected readonly description = computed(() => {
    if (this.view() !== 'form' || !this.resource.hasValue()) {
      return 'Change an animal’s name and type.';
    }
    return `Change the name and type of ${this.resource.value().identifier}.`;
  });

  private readonly commands = new Subject<Command>();

  constructor() {
    // Fills the form once per animal, so that nothing typed is overwritten afterwards.
    effect(() => {
      if (!this.resource.hasValue()) {
        return;
      }
      const animal = this.resource.value();
      untracked(() => {
        if (animal.id !== this.id() || this.reviewed()?.id === animal.id) {
          return;
        }
        if (animal.archivedAt) {
          this.ended.set('archived');
          return;
        }
        this.form.controls.identifier.setValue(animal.identifier);
        this.form.controls.identifier.disable();
        this.use(animal);
      });
    });

    this.route.paramMap
      .pipe(
        map((params) => recordKey(params.get('id'))),
        distinctUntilChanged(),
        // Another animal cancels whatever was out for the last one and forgets its state.
        switchMap((id) => {
          this.reviewed.set(null);
          this.problem.set(null);
          this.conflict.set(null);
          this.ended.set(null);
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
      this.afterRender(() => this.editor()?.focus('name'));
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

  private use({ id, name, type, version }: Reviewed): void {
    this.reviewed.set({ id, name, type, version });
    this.form.controls.name.reset(name ?? '');
    this.form.controls.type.reset(type);
  }

  private busy(work: Observable<unknown>): Observable<unknown> {
    this.submitting.set(true);
    holdType(this.form, true);
    return work.pipe(
      finalize(() => {
        this.submitting.set(false);
        holdType(this.form, false);
      }),
    );
  }

  private save(id: number): Observable<unknown> {
    const reviewed = this.reviewed();
    const { name, type } = this.form.getRawValue();
    if (!reviewed || !type) {
      return EMPTY;
    }
    this.problem.set(null);
    const change = { type, name: name.trim() || null, version: reviewed.version };
    return this.api.update(id, change).pipe(
      switchMap(() =>
        from(
          this.router.navigate(['/livestock', id], {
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
      tap((animal) => {
        if (animal.archivedAt) {
          this.ended.set('archived');
          return;
        }
        const { name, type, version } = animal;
        const saved = { id, name, type, version };
        this.reviewed.set(saved);
        this.conflict.set({ saved });
        this.focusPanel();
      }),
      catchError((error: unknown) => {
        if (saveFailureOf(error).kind === 'not-found') {
          this.ended.set('not-found');
        } else {
          this.conflict.set({ saved: null });
          this.focusPanel();
        }
        return EMPTY;
      }),
    );
  }

  private show(failure: SaveFailure): void {
    if (failure.kind === 'archived' || failure.kind === 'not-found') {
      this.ended.set(failure.kind);
      return;
    }
    holdType(this.form, false);
    this.problem.set(failure.kind);
    if (failure.kind === 'unknown') {
      this.conflict.update((conflict) => conflict && { ...conflict, outdated: true });
    }
    const errors = failure.kind === 'invalid' || failure.kind === 'duplicate' ? failure.errors : {};
    for (const [field, message] of Object.entries(errors)) {
      const control = this.form.controls[field as LivestockField] as
        (typeof this.form.controls)[LivestockField] | undefined;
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
