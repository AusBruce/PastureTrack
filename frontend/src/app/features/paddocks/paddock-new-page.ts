import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { Router, RouterLink } from '@angular/router';
import { catchError, EMPTY, exhaustMap, finalize, from, Subject, switchMap, tap } from 'rxjs';
import { canManagePaddocks, CapabilitiesApi } from '../../api/capabilities-api';
import { ConfigApi } from '../../api/config-api';
import { MapApi } from '../../api/map-api';
import { PaddocksApi } from '../../api/paddocks-api';
import { MapArea } from '../../shared/map/map-canvas';
import { PageHeader } from '../../shared/page-header';
import { Leavable } from '../../shared/unsaved-changes';
import { discardChanges } from './discard-changes';
import { PaddockEditor } from './paddock-editor';
import { PaddockFailure, paddockFailureOf } from './paddock-failure';
import { createPaddockForm, paddockValues, showServerErrors } from './paddock-form';
import { PaddockNotice } from './paddock-notice';

@Component({
  selector: 'app-paddock-new-page',
  imports: [MatButtonModule, PaddockEditor, PageHeader, RouterLink],
  templateUrl: './paddock-new-page.html',
  styleUrl: './paddock-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:beforeunload)': 'warn($event)' },
})
export class PaddockNewPage implements Leavable {
  private readonly router = inject(Router);
  private readonly api = inject(PaddocksApi);
  private readonly dialog = inject(MatDialog);
  private readonly injector = inject(Injector);
  private readonly editor = viewChild(PaddockEditor);
  private readonly panel = viewChild<ElementRef<HTMLElement>>('problemPanel');
  private saved = false;

  protected readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly view = computed(() => {
    if (this.capabilities.hasValue()) {
      return canManagePaddocks(this.capabilities) ? 'form' : 'unavailable';
    }
    return this.capabilities.status() === 'error' ? 'error' : 'loading';
  });

  private readonly config = inject(ConfigApi).resource();
  protected readonly tiles = computed(() =>
    this.config.hasValue() ? this.config.value().tiles : null,
  );
  private readonly others = inject(MapApi).paddocksResource();
  protected readonly areas = computed<readonly MapArea[]>(() =>
    (this.others.hasValue() ? this.others.value() : []).map(({ id, name, boundary }) => ({
      id,
      name,
      vertices: boundary ?? [],
    })),
  );
  protected readonly mapReady = computed(
    () => this.others.hasValue() || this.others.status() === 'error',
  );

  protected readonly form = createPaddockForm();
  protected readonly submitting = signal(false);
  protected readonly problem = signal<PaddockFailure['kind'] | null>(null);

  private readonly submissions = new Subject<void>();

  constructor() {
    this.submissions
      .pipe(
        exhaustMap(() => {
          this.submitting.set(true);
          this.problem.set(null);
          return this.api.create(paddockValues(this.form)).pipe(
            tap(() => (this.saved = true)),
            switchMap((paddock) =>
              from(
                this.router.navigate(['/paddocks', paddock.id], {
                  replaceUrl: true,
                  info: { notice: 'Paddock created.' } satisfies PaddockNotice,
                }),
              ),
            ),
            catchError((error: unknown) => {
              this.show(paddockFailureOf(error));
              return EMPTY;
            }),
            finalize(() => {
              this.submitting.set(false);
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe();
  }

  canLeave() {
    return this.saved || !this.form.dirty ? true : discardChanges(this.dialog);
  }

  protected warn(event: BeforeUnloadEvent): void {
    if (!this.saved && this.form.dirty) {
      event.preventDefault();
    }
  }

  protected submit(): void {
    this.submissions.next();
  }

  private show(failure: PaddockFailure): void {
    this.problem.set(failure.kind);
    if (failure.kind === 'invalid' || failure.kind === 'duplicate') {
      showServerErrors(this.form, failure.errors);
    }
    if (this.form.invalid) {
      this.editor()?.focusFirstInvalid();
    } else {
      afterNextRender(() => this.panel()?.nativeElement.focus(), { injector: this.injector });
    }
  }
}
