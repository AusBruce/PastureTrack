import { ChangeDetectionStrategy, Component } from '@angular/core';
import { EmptyState } from '../../shared/empty-state';
import { PageHeader } from '../../shared/page-header';

@Component({
  selector: 'app-paddocks-page',
  imports: [EmptyState, PageHeader],
  template: `
    <app-page-header
      heading="Paddocks"
      description="Grazing areas and the animals assigned to them."
    />
    <app-empty-state
      heading="No paddocks"
      icon="paddocks"
      message="Paddock information is not yet connected."
    />
  `,
  styles: `
    app-empty-state {
      min-height: 320px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaddocksPage {}
