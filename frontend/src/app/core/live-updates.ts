import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { DestroyRef, inject, Injectable, signal } from '@angular/core';
import {
  auditTime,
  BehaviorSubject,
  distinctUntilChanged,
  filter,
  fromEvent,
  interval,
  map,
  merge,
  Observable,
  Subject,
  switchMap,
} from 'rxjs';
import { AppSettings } from '../api/config-api';
import { HUB_LINK, HubLink, retryDelay } from './hub-link';

export type ConnectionState = 'connecting' | 'connected' | 'reconnecting' | 'disconnected';

/** What a notice is about: collars, animals and paddocks; alerts; or positions. */
export type LiveKind = 'records' | 'alerts' | 'positions';

export interface LivePosition {
  readonly id: number;
  readonly latitude: number;
  readonly longitude: number;
  readonly recordedAt: string;
  readonly isStale: boolean;
  readonly revision: number;
}

/** The `positionsChanged` message, version 1. */
export interface PositionsChanged {
  readonly version: number;
  readonly dataSetId: string | null;
  readonly revision: number | null;
  readonly positions: readonly LivePosition[];
}

const METHODS: Readonly<Record<string, LiveKind>> = {
  positionsChanged: 'positions',
  devicesChanged: 'records',
  alertsChanged: 'alerts',
};

const PAYLOAD_VERSION = 1;
export const DEFAULT_RECONCILE_SECONDS = 30;
/** Notices arriving together lead to one read. */
export const COALESCE_MS = 250;
/**
 * How long a page stays out of view before it lets its connection go. An open connection keeps a host
 * that scales to zero awake, so a forgotten tab must not hold one.
 */
export const HIDDEN_RELEASE_MS = 5 * 60_000;

/**
 * The one connection to the monitoring hub. A message only says that something changed: what it is
 * now comes from the REST API, which is also asked on a timer in case a message never arrived.
 */
@Injectable({ providedIn: 'root' })
export class LiveUpdates {
  private readonly document = inject(DOCUMENT);
  private readonly http = inject(HttpClient);
  private readonly createLink = inject(HUB_LINK);

  private readonly connection = signal<ConnectionState>('connecting');
  readonly state = this.connection.asReadonly();

  private readonly notices = new Subject<LiveKind>();
  private readonly resync = new Subject<void>();
  private readonly pushed = new Subject<PositionsChanged>();
  private readonly reconcileSeconds = new BehaviorSubject(DEFAULT_RECONCILE_SECONDS);

  /** Positions as they are announced. The receiver decides whether they are newer than its own. */
  readonly positions$: Observable<PositionsChanged> = this.pushed.asObservable();

  private link: HubLink | null = null;
  private wanted = false;
  private destroyed = false;
  private starting = false;
  private attempts = 0;
  private retry: ReturnType<typeof setTimeout> | undefined;
  private releaseTimer: ReturnType<typeof setTimeout> | undefined;
  /** The page has been out of view too long: nothing connects until it is looked at again. */
  private released = false;
  /** Counts releases, so that an attempt to connect knows one happened while it was under way. */
  private releases = 0;
  private stopping: Promise<unknown> = Promise.resolve();
  private stopsPending = 0;

  constructor() {
    const visibilityChanged = () => {
      if (!this.wanted) {
        return;
      }
      if (!this.visible()) {
        this.scheduleRelease();
        return;
      }
      this.cancelRelease();
      if (this.released) {
        this.released = false;
        this.attempts = 0;
        this.connection.set('connecting');
        void this.start();
      } else if (this.connection() === 'disconnected') {
        void this.start();
      }
    };
    this.document.addEventListener('visibilitychange', visibilityChanged);
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.document.removeEventListener('visibilitychange', visibilityChanged);
      this.cancelRelease();
      clearTimeout(this.retry);
      // An attempt still under way must not open a connection after this.
      this.released = true;
      this.releases++;
      this.halt();
    });
  }

  /**
   * Connects, and goes on trying until the page has been hidden for {@link HIDDEN_RELEASE_MS}, then
   * again once it is back in view. Calling again does nothing.
   */
  connect(): void {
    if (this.wanted) {
      return;
    }
    this.wanted = true;
    this.http.get<AppSettings>('/api/v1/config').subscribe({
      next: (settings) => {
        if (settings.reconcileSeconds > 0) {
          this.reconcileSeconds.next(settings.reconcileSeconds);
        }
      },
      error: () => undefined, // the default interval will do
    });
    // A page opened in the background is told of no change of visibility.
    if (!this.visible()) {
      this.scheduleRelease();
    }
    void this.start();
  }

  /**
   * Emits when what is shown of these kinds may be out of date: a notice, a connection made or made
   * again, the page coming back into view, or the reconciliation interval. Silent while hidden.
   */
  changes(...kinds: LiveKind[]): Observable<void> {
    return merge(
      this.notices.pipe(filter((kind) => kinds.includes(kind))),
      this.resync,
      fromEvent(this.document, 'visibilitychange'),
      this.reconcileSeconds.pipe(
        distinctUntilChanged(),
        switchMap((seconds) => interval(seconds * 1000)),
      ),
    ).pipe(
      filter(() => this.visible()),
      auditTime(COALESCE_MS),
      map(() => undefined),
    );
  }

  private visible(): boolean {
    return this.document.visibilityState !== 'hidden';
  }

  private scheduleRelease(): void {
    this.releaseTimer ??= setTimeout(() => {
      this.release();
    }, HIDDEN_RELEASE_MS);
  }

  private cancelRelease(): void {
    clearTimeout(this.releaseTimer);
    this.releaseTimer = undefined;
  }

  private release(): void {
    this.releaseTimer = undefined;
    this.released = true;
    this.releases++;
    clearTimeout(this.retry);
    this.connection.set('disconnected');
    this.halt();
  }

  private halt(): void {
    if (!this.link) {
      return;
    }
    this.stopsPending++;
    this.stopping = this.link
      .stop()
      .catch(() => undefined)
      .finally(() => this.stopsPending--);
  }

  private async start(): Promise<void> {
    if (this.starting || this.destroyed || this.released) {
      return;
    }
    this.starting = true;
    clearTimeout(this.retry);
    const releases = this.releases;
    let failed = false;
    try {
      this.link ??= this.listen(await this.createLink());
      // A connection cannot be started while it is still stopping.
      await this.stopping;
      if (releases === this.releases) {
        await this.link.start();
      }
    } catch {
      failed = true;
    }
    this.starting = false;

    if (releases !== this.releases) {
      // Released while this was under way, so its outcome no longer counts.
      this.halt();
      void this.start();
    } else if (failed) {
      this.lost();
    } else {
      this.connected();
    }
  }

  private listen(link: HubLink): HubLink {
    for (const [method, kind] of Object.entries(METHODS)) {
      link.on(method, (payload) => {
        // A shape this version does not know is left to the next read.
        if ((payload as { version?: unknown }).version !== PAYLOAD_VERSION) {
          return;
        }
        if (kind === 'positions') {
          this.pushed.next(payload as PositionsChanged);
        }
        this.notices.next(kind);
      });
    }
    link.onreconnecting(() => {
      this.connection.set('reconnecting');
    });
    link.onreconnected(() => {
      this.connected();
    });
    link.onclose(() => {
      this.lost();
    });
    return link;
  }

  private connected(): void {
    if (this.destroyed || this.released) {
      return;
    }
    this.attempts = 0;
    this.connection.set('connected');
    // Whatever changed while nothing was listening is read now.
    this.resync.next();
  }

  private lost(): void {
    // A connection closed on purpose is neither reported nor retried.
    if (this.destroyed || this.released || this.stopsPending > 0) {
      return;
    }
    this.connection.set('disconnected');
    clearTimeout(this.retry);
    this.retry = setTimeout(() => void this.start(), retryDelay(this.attempts++));
  }
}
