import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { canManagePaddocks, CapabilitiesApi } from '../../api/capabilities-api';
import { ConfigApi } from '../../api/config-api';
import { MapApi } from '../../api/map-api';
import { EmptyState } from '../../shared/empty-state';
import { MapArea, MapCanvas } from '../../shared/map/map-canvas';
import { PageHeader } from '../../shared/page-header';
import { PaddockNotice } from './paddock-notice';

/** Every paddock in use, on a map and as a list (AC-008.5). */
@Component({
  selector: 'app-paddocks-page',
  imports: [EmptyState, MapCanvas, MatButtonModule, PageHeader, RouterLink],
  templateUrl: './paddocks-page.html',
  styleUrl: './paddock-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaddocksPage {
  private readonly router = inject(Router);
  private readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly writable = computed(() => canManagePaddocks(this.capabilities));

  private readonly config = inject(ConfigApi).resource();
  protected readonly tiles = computed(() =>
    this.config.hasValue() ? this.config.value().tiles : null,
  );
  protected readonly tilesFailed = signal(false);

  protected readonly resource = inject(MapApi).paddocksResource();
  protected readonly paddocks = computed(() =>
    this.resource.hasValue() ? this.resource.value() : undefined,
  );
  protected readonly areas = computed<readonly MapArea[]>(() =>
    (this.paddocks() ?? []).map(({ id, name, boundary }) => ({
      id,
      name,
      vertices: boundary ?? [],
    })),
  );

  protected readonly notice =
    (inject(Router).currentNavigation()?.extras.info as Partial<PaddockNotice> | undefined)
      ?.notice ?? '';

  protected readonly announcement = computed(() => {
    if (this.resource.isLoading()) {
      return 'Loading paddocks.';
    }
    const count = this.paddocks()?.length;
    const loaded =
      count === undefined ? '' : `${count.toString()} ${count === 1 ? 'paddock' : 'paddocks'}.`;
    return `${this.notice} ${loaded}`.trim();
  });

  protected open(id: number): void {
    void this.router.navigate(['/paddocks', id]);
  }
}
