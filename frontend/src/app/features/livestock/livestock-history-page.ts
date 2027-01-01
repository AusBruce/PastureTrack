import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { AssignmentHistoryView } from '../../shared/assignment-history';
import { recordKey } from '../../shared/load-failure';
import { parseQuery, toParams } from './livestock-query';

/** The collars one animal has worn. */
@Component({
  selector: 'app-livestock-history-page',
  imports: [AssignmentHistoryView],
  template: `
    <app-assignment-history kind="livestock" [subjectId]="id()" [listParams]="listParams()" />
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockHistoryPage {
  private readonly route = inject(ActivatedRoute);
  private readonly params = toSignal(this.route.paramMap, { requireSync: true });
  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly id = computed(() => recordKey(this.params().get('id')));
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));
}
