import { ChangeDetectionStrategy, Component } from '@angular/core';
import { EmptyState } from '../../shared/empty-state';
import { PageHeader } from '../../shared/page-header';

@Component({
  selector: 'app-map-page',
  imports: [EmptyState, PageHeader],
  template: `
    <app-page-header
      heading="Farm map"
      description="Where livestock are in relation to paddock boundaries."
    />
    <app-empty-state
      heading="Map not yet available"
      icon="map"
      message="Positions and boundaries are not yet connected."
    />
  `,
  styles: `
    app-empty-state {
      min-height: 320px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MapPage {}
