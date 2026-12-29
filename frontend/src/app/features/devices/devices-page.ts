import { ChangeDetectionStrategy, Component } from '@angular/core';
import { EmptyState } from '../../shared/empty-state';
import { PageHeader } from '../../shared/page-header';

@Component({
  selector: 'app-devices-page',
  imports: [EmptyState, PageHeader],
  template: `
    <app-page-header heading="Devices" description="GPS collar inventory and health." />
    <app-empty-state
      heading="No collar data"
      icon="devices"
      message="Collar information is not yet connected."
    />
  `,
  styles: `
    app-empty-state {
      min-height: 320px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DevicesPage {}
