import { BreakpointObserver } from '@angular/cdk/layout';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  linkedSignal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatSidenav, MatSidenavModule } from '@angular/material/sidenav';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { distinctUntilChanged, filter, map, skip } from 'rxjs';
import { ConfigApi } from '../api/config-api';
import { LiveUpdates } from '../core/live-updates';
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
  private readonly toolbar = viewChild.required(TopToolbar);
  private readonly drawer = viewChild.required<MatSidenav, ElementRef<HTMLElement>>('drawer', {
    read: ElementRef,
  });

  private readonly compactLayout = inject(BreakpointObserver)
    .observe(COMPACT_LAYOUT_QUERY)
    .pipe(map((state) => state.matches));

  protected readonly isCompact = toSignal(this.compactLayout, { requireSync: true });

  /** Whether the overlay drawer is open. Closes itself when the layout changes. */
  protected readonly drawerOpen = linkedSignal({
    source: this.isCompact,
    computation: () => false,
  });

  private readonly config = inject(ConfigApi).resource();

  /** Whether the server says it is a read-only demonstration (DA-001). */
  protected readonly readOnly = computed(
    () => this.config.hasValue() && this.config.value().readOnly,
  );

  constructor() {
    const live = inject(LiveUpdates);
    live.connect();
    // A server that was unreachable at start-up is asked again.
    live
      .changes('records')
      .pipe(takeUntilDestroyed())
      .subscribe(() => {
        if (this.config.error()) {
          this.config.reload();
        }
      });
    this.compactLayout.pipe(skip(1), takeUntilDestroyed()).subscribe((compact) => {
      this.keepFocusVisible(compact);
    });

    inject(Router)
      .events.pipe(
        filter((event) => event instanceof NavigationEnd),
        // A change of query string alone stays on the page, so focus must stay where it is.
        map((event) => event.urlAfterRedirects.split('?')[0]),
        distinctUntilChanged(),
        skip(1), // the initial page load keeps the browser's own focus
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        this.closeDrawer();
        this.afterRender(() => {
          this.focusMain();
        });
      });
  }

  protected toggleDrawer(): void {
    this.drawerOpen.update((open) => !open);
  }

  protected closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  /** Closes the overlay without going anywhere, so focus returns to the button that opened it. */
  protected dismissDrawer(): void {
    if (!this.drawerOpen()) {
      return;
    }
    this.closeDrawer();
    // After rendering, so that this has the last word over MatSidenav's own focus restoration.
    this.afterRender(() => {
      this.toolbar().focusMenuButton();
    });
  }

  protected skipToContent(event: Event): void {
    event.preventDefault(); // with <base href="/">, the fragment link would reload the root
    this.focusMain();
  }

  /** Moves focus when a layout change is about to hide or remove the focused control. */
  private keepFocusVisible(compact: boolean): void {
    const focused = document.activeElement;
    const inDrawer = this.drawer().nativeElement.contains(focused);
    if (!inDrawer && !this.toolbar().menuButtonHasFocus()) {
      return;
    }
    this.afterRender(() => {
      if (compact) {
        this.toolbar().focusMenuButton();
      } else if (!focused?.isConnected) {
        this.focusMain();
      }
    });
  }

  private afterRender(callback: () => void): void {
    afterNextRender(callback, { injector: this.injector });
  }

  private focusMain(): void {
    this.main().nativeElement.focus();
  }
}
