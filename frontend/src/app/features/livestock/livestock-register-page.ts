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
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, EMPTY, exhaustMap, finalize, from, Subject, switchMap } from 'rxjs';
import { canWriteLivestock, CapabilitiesApi } from '../../api/capabilities-api';
import { LivestockApi, NewLivestock } from '../../api/livestock-api';
import { PageHeader } from '../../shared/page-header';
import { SaveFailure, saveFailureOf } from '../../shared/save-failure';
import { LivestockEditor } from './livestock-editor';
import { createLivestockForm, holdType, LivestockField } from './livestock-form';
import { parseQuery, toParams } from './livestock-query';

/** Passed to the page a successful save opens, which says so once. */
export interface Saved {
  readonly saved:
    'registered' | 'updated' | 'collar-assigned' | 'collar-replaced' | 'collar-removed';
}

@Component({
  selector: 'app-livestock-register-page',
  imports: [LivestockEditor, MatButtonModule, PageHeader, RouterLink],
  templateUrl: './livestock-register-page.html',
  styleUrl: '../../shared/form-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockRegisterPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(LivestockApi);
  private readonly injector = inject(Injector);
  private readonly editor = viewChild(LivestockEditor);
  private readonly panel = viewChild<ElementRef<HTMLElement>>('problemPanel');

  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));

  protected readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly view = computed(() => {
    if (this.capabilities.hasValue()) {
      return canWriteLivestock(this.capabilities) ? 'form' : 'unavailable';
    }
    return this.capabilities.status() === 'error' ? 'error' : 'loading';
  });

  protected readonly form = createLivestockForm();
  protected readonly submitting = signal(false);
  protected readonly problem = signal<SaveFailure['kind'] | null>(null);
  /** The identifier last sent, to look for in the list. */
  protected readonly sent = signal('');

  private readonly submits = new Subject<NewLivestock>();

  constructor() {
    this.submits
      .pipe(
        // While one request is out, further submits are ignored.
        exhaustMap((animal) => {
          this.submitting.set(true);
          this.problem.set(null);
          this.sent.set(animal.identifier);
          holdType(this.form, true);
          return this.api.register(animal).pipe(
            switchMap(({ id }) =>
              from(
                this.router.navigate(['/livestock', id], {
                  queryParams: this.listParams(),
                  replaceUrl: true,
                  info: { saved: 'registered' } satisfies Saved,
                }),
              ),
            ),
            // Inside, so that one failure does not end the stream of submits.
            catchError((error: unknown) => {
              this.show(saveFailureOf(error));
              return EMPTY;
            }),
            finalize(() => {
              this.submitting.set(false);
              holdType(this.form, false);
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe();
  }

  protected submit(): void {
    const { identifier, type, name } = this.form.getRawValue();
    if (type) {
      this.submits.next({ identifier: identifier.trim(), type, name: name.trim() || null });
    }
  }

  private show(failure: SaveFailure): void {
    holdType(this.form, false);
    this.problem.set(failure.kind);
    const errors = failure.kind === 'invalid' || failure.kind === 'duplicate' ? failure.errors : {};
    for (const [field, message] of Object.entries(errors)) {
      const control = this.form.controls[field as LivestockField];
      control.setErrors({ server: message });
      control.markAsTouched();
    }
    // Focus goes to the field at fault, or otherwise to the explanation.
    afterNextRender(
      () => {
        if (Object.keys(errors).length) {
          this.editor()?.focusFirstInvalid();
        } else {
          this.panel()?.nativeElement.focus();
        }
      },
      { injector: this.injector },
    );
  }
}
