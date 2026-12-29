import { BreakpointObserver } from '@angular/cdk/layout';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  Injector,
  linkedSignal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatSidenavModule } from '@angular/material/sidenav';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter, map, skip } from 'rxjs';
import { Sidebar } from './sidebar';
import { TopToolbar } from './top-toolbar';

/** Below this width the sidebar becomes an overlay drawer. */
export const COMPACT_LAYOUT_QUERY = '(max-width: 1023.98px)';

@Component({
  selector: 'app-application-shell',
  imports: [MatSidenavModule, RouterOutlet, Sidebar, TopToolbar],
  templateUrl: './application-shell.html',
  styleUrl: './application-shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ApplicationShell {
  private readonly injector = inject(Injector);
  private readonly main = viewChild.required<ElementRef<HTMLElement>>('main');

  protected readonly isCompact = toSignal(
    inject(BreakpointObserver)
      .observe(COMPACT_LAYOUT_QUERY)
      .pipe(map((state) => state.matches)),
    { requireSync: true },
  );

  /** Whether the overlay drawer is open. Closes itself when the layout changes. */
  protected readonly drawerOpen = linkedSignal({
    source: this.isCompact,
    computation: () => false,
  });

  constructor() {
    inject(Router)
      .events.pipe(
        filter((event) => event instanceof NavigationEnd),
        skip(1), // the initial page load keeps the browser's own focus
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        this.drawerOpen.set(false);
        afterNextRender(
          () => {
            this.focusMain();
          },
          { injector: this.injector },
        );
      });
  }

  protected toggleDrawer(): void {
    this.drawerOpen.update((open) => !open);
  }

  protected closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  protected skipToContent(event: Event): void {
    event.preventDefault(); // with <base href="/">, the fragment link would reload the root
    this.focusMain();
  }

  private focusMain(): void {
    this.main().nativeElement.focus();
  }
}
