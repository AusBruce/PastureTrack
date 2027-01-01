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
import { distinctUntilChanged, from, map, switchMap } from 'rxjs';
import { AssignmentsApi } from '../../api/assignments-api';
import { canManageAssignments, CapabilitiesApi } from '../../api/capabilities-api';
import { LivestockApi } from '../../api/livestock-api';
import { assignmentCommand, pageState, ReturnFocus } from '../../shared/assignment-command';
import { AssignmentProblem } from '../../shared/assignment-problem';
import { recordKey } from '../../shared/load-failure';
import { PageHeader } from '../../shared/page-header';
import { parseQuery, toParams } from './livestock-query';
import type { Saved } from './livestock-register-page';

/** Confirms taking the collar off one animal. It ends the assignment shown, and no later one. */
@Component({
  selector: 'app-livestock-collar-remove-page',
  imports: [AssignmentProblem, MatButtonModule, PageHeader, RouterLink],
  templateUrl: './livestock-collar-remove-page.html',
  styleUrl: '../../shared/form-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockCollarRemovePage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(AssignmentsApi);
  private readonly injector = inject(Injector);
  private readonly content = viewChild.required<ElementRef<HTMLElement>>('content');

  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly id = computed(() => recordKey(this.params().get('id')));
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));
  protected readonly detailLink = computed(() => {
    const id = this.id();
    return id === null ? ['/livestock'] : ['/livestock', id];
  });

  protected readonly record = inject(LivestockApi).detailResource(this.id);
  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly view = pageState(this.id, this.record, this.capabilities, () =>
    canManageAssignments(this.capabilities),
  );
  protected readonly animal = computed(() =>
    this.record.hasValue() ? this.record.value() : undefined,
  );

  protected readonly command = assignmentCommand(() => {
    this.record.reload();
  });

  private readonly attempted = signal(false);
  protected readonly appearsSaved = computed(
    () =>
      this.attempted() &&
      this.command.failure()?.kind === 'unknown' &&
      !this.record.isLoading() &&
      this.animal()?.collar === null,
  );

  constructor() {
    this.route.paramMap
      .pipe(
        map((params) => recordKey(params.get('id'))),
        distinctUntilChanged(),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        this.command.reset();
        this.attempted.set(false);
      });
  }

  protected confirm(): void {
    const animal = this.animal();
    // After a failure the user looks at what is there now before anything else is sent.
    if (!animal?.collar || this.command.failure() || this.record.isLoading()) {
      return;
    }
    this.attempted.set(true);
    this.command.run(
      this.api.end(animal.collar.assignmentId).pipe(
        switchMap(() =>
          from(
            this.router.navigate(['/livestock', animal.id], {
              queryParams: this.listParams(),
              replaceUrl: true,
              info: { saved: 'collar-removed' } satisfies Saved,
            }),
          ),
        ),
      ),
    );
  }

  protected cancel(): void {
    if (!this.command.submitting()) {
      void this.router.navigate(this.detailLink(), {
        queryParams: this.listParams(),
        replaceUrl: true,
        info: { focus: 'assignment' } satisfies ReturnFocus,
      });
    }
  }

  protected reviewAgain(): void {
    this.command.dismiss();
    afterNextRender(
      () => {
        this.content().nativeElement.focus();
      },
      { injector: this.injector },
    );
  }

  protected retry(): void {
    this.record.reload();
    this.capabilities.reload();
  }
}
