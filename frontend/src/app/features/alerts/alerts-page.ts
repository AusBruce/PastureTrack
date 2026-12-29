import { ChangeDetectionStrategy, Component } from '@angular/core';
import { EmptyState } from '../../shared/empty-state';
import { PageHeader } from '../../shared/page-header';

@Component({
  selector: 'app-alerts-page',
  imports: [EmptyState, PageHeader],
  template: `
    <app-page-header
      heading="Alerts"
      description="Boundary, battery and connectivity problems that need attention."
    />
    <app-empty-state
      heading="No alert data"
      icon="alerts"
      message="Alert monitoring is not yet connected."
    />
  `,
  styles: `
    app-empty-state {
      min-height: 320px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertsPage {}
