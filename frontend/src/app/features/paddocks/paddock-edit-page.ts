import {
  afterNextRender,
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
import { MatDialog } from '@angular/material/dialog';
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
import { canManagePaddocks, CapabilitiesApi } from '../../api/capabilities-api';
import { ConfigApi } from '../../api/config-api';
import { MapApi } from '../../api/map-api';
import { Paddock, PaddockSave, PaddocksApi } from '../../api/paddocks-api';
import { failureOf, recordKey } from '../../shared/load-failure';
import { MapArea } from '../../shared/map/map-canvas';
import { PageHeader } from '../../shared/page-header';
import { Leavable } from '../../shared/unsaved-changes';
import { discardChanges } from './discard-changes';
import { PaddockEditor } from './paddock-editor';
import { PaddockFailure, paddockFailureOf } from './paddock-failure';
import {
  createPaddockForm,
  fillPaddockForm,
  paddockValues,
  showServerErrors,
} from './paddock-form';
import { PaddockNotice } from './paddock-notice';

type Command = 'save' | 'read-saved';

const sameShape = (a: PaddockSave, b: Paddock): boolean =>
  a.name === b.name && JSON.stringify(a.boundary) === JSON.stringify(b.boundary);

/**
 * Changes a paddock's name and boundary. When someone else has saved first, the user is shown what
 * was saved and chooses; their own drawing stays in the form until they do.
 */
@Component({
  selector: 'app-paddock-edit-page',
  imports: [MatButtonModule, PaddockEditor, PageHeader, RouterLink],
  templateUrl: './paddock-edit-page.html',
  styleUrl: './paddock-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:beforeunload)': 'warn($event)' },
})
export class PaddockEditPage implements Leavable {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(PaddocksApi);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);
  private readonly editor = viewChild(PaddockEditor);
  private readonly problemPanel = viewChild<ElementRef<HTMLElement>>('problemPanel');
  private readonly conflictPanel = viewChild<ElementRef<HTMLElement>>('conflictPanel');
  private done = false;

  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  protected readonly id = computed(() => recordKey(this.params().get('id')));
  protected readonly detailLink = computed(() => {
    const id = this.id();
    return id === null ? ['/paddocks'] : ['/paddocks', id];
  });

  private readonly capabilities = inject(CapabilitiesApi).resource();
  private readonly resource = this.api.detailResource(this.id);
  private readonly config = inject(ConfigApi).resource();
  protected readonly tiles = computed(() =>
    this.config.hasValue() ? this.config.value().tiles : null,
  );
  private readonly others = inject(MapApi).paddocksResource();

  protected readonly form = createPaddockForm();
  private readonly entries = toSignal(this.form.valueChanges);
  /** The record as last shown. Its version is the only one ever sent. */
  protected readonly reviewed = signal<Paddock | null>(null);
  protected readonly submitting = signal(false);
  protected readonly problem = signal<PaddockFailure['kind'] | null>(null);
  /** Set from a refused save until the user decides; `saved` is null while it cannot be read. */
  protected readonly conflict = signal<{ readonly saved: Paddock | null } | null>(null);
  private readonly ended = signal<'retired' | 'not-found' | null>(null);

  protected readonly entriesMatchSaved = computed(() => {
    this.entries();
    const saved = this.conflict()?.saved;
    return !!saved && this.form.valid && sameShape(paddockValues(this.form), saved);
  });

  /** The other paddocks for reference, and after a conflict the shape that is saved now. */
  protected readonly areas = computed<readonly MapArea[]>(() => {
    const saved = this.conflict()?.saved;
    const others = (this.others.hasValue() ? this.others.value() : [])
      .filter((paddock) => paddock.id !== this.id())
      .map(({ id, name, boundary }) => ({ id, name, vertices: boundary ?? [] }));
    return saved
      ? [...others, { id: saved.id, name: 'Saved now', vertices: saved.boundary ?? [] }]
      : others;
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
    if (this.capabilities.hasValue() && !canManagePaddocks(this.capabilities)) {
      return 'unavailable';
    }
    return this.capabilities.hasValue() && this.reviewed()?.id === id ? 'form' : 'loading';
  });

  private readonly commands = new Subject<Command>();

  constructor() {
    // Fills the form once per paddock, so that nothing drawn is overwritten afterwards.
    effect(() => {
      if (!this.resource.hasValue()) {
        return;
      }
      const paddock = this.resource.value();
      untracked(() => {
        if (paddock.id !== this.id() || this.reviewed()?.id === paddock.id) {
          return;
        }
        if (paddock.retiredAt) {
          this.ended.set('retired');
          return;
        }
        fillPaddockForm(this.form, paddock.name, paddock.boundary);
        this.reviewed.set(paddock);
      });
    });

    this.route.paramMap
      .pipe(
        map((params) => recordKey(params.get('id'))),
        distinctUntilChanged(),
        // Another paddock cancels whatever was out for the last one and forgets its state.
        switchMap((id) => {
          this.reviewed.set(null);
          this.problem.set(null);
          this.conflict.set(null);
          this.ended.set(null);
          this.done = false;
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
  }

  canLeave() {
    return this.done || this.ended() || !this.form.dirty ? true : discardChanges(this.dialog);
  }

  protected warn(event: BeforeUnloadEvent): void {
    if (!this.done && !this.ended() && this.form.dirty) {
      event.preventDefault();
    }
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
    const saved = this.conflict()?.saved;
    if (saved && !this.submitting()) {
      fillPaddockForm(this.form, saved.name, saved.boundary);
      this.form.markAsPristine();
      this.conflict.set(null);
      this.problem.set(null);
      afterNextRender(() => this.editor()?.focusName(), { injector: this.injector });
    }
  }

  protected retry(): void {
    if (this.resource.status() === 'error') {
      this.resource.reload();
    }
    if (this.capabilities.status() === 'error') {
      this.capabilities.reload();
    }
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
    if (!reviewed || this.form.invalid) {
      return EMPTY;
    }
    this.problem.set(null);
    return this.api.update(id, { ...paddockValues(this.form), version: reviewed.version }).pipe(
      tap(() => (this.done = true)),
      switchMap(() =>
        from(
          this.router.navigate(['/paddocks', id], {
            replaceUrl: true,
            info: { notice: 'Changes saved.' } satisfies PaddockNotice,
          }),
        ),
      ),
      // Inside, so that one failure does not end the stream of commands.
      catchError((error: unknown) => {
        const failure = paddockFailureOf(error);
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
      tap((paddock) => {
        if (paddock.retiredAt) {
          this.ended.set('retired');
          return;
        }
        this.reviewed.set(paddock);
        this.conflict.set({ saved: paddock });
        this.focusPanel();
      }),
      catchError((error: unknown) => {
        if (paddockFailureOf(error).kind === 'not-found') {
          this.ended.set('not-found');
        } else {
          this.conflict.set({ saved: null });
          this.focusPanel();
        }
        return EMPTY;
      }),
    );
  }

  private show(failure: PaddockFailure): void {
    if (failure.kind === 'retired' || failure.kind === 'not-found') {
      this.ended.set(failure.kind);
      return;
    }
    this.problem.set(failure.kind);
    if (failure.kind === 'invalid' || failure.kind === 'duplicate') {
      showServerErrors(this.form, failure.errors);
    }
    if (this.form.invalid) {
      this.editor()?.focusFirstInvalid();
    } else {
      this.focusPanel();
    }
  }

  private focusPanel(): void {
    // A failure of the latest attempt is more urgent than the conflict it may sit under.
    afterNextRender(() => (this.problemPanel() ?? this.conflictPanel())?.nativeElement.focus(), {
      injector: this.injector,
    });
  }
}
