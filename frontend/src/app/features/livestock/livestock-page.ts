import { ChangeDetectionStrategy, Component } from '@angular/core';
import { EmptyState } from '../../shared/empty-state';
import { PageHeader } from '../../shared/page-header';

@Component({
  selector: 'app-livestock-page',
  imports: [EmptyState, PageHeader],
  template: `
    <app-page-header
      heading="Livestock"
      description="Records and details for the animals on the farm."
    />
    <app-empty-state
      heading="No livestock records"
      icon="livestock"
      message="Livestock records are not yet connected."
    />
  `,
  styles: `
    app-empty-state {
      min-height: 320px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockPage {}
