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

  constructor() {
    const becameVisible = () => {
      if (this.visible() && this.connection() === 'disconnected') {
        void this.start();
      }
    };
    this.document.addEventListener('visibilitychange', becameVisible);
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.document.removeEventListener('visibilitychange', becameVisible);
      clearTimeout(this.retry);
      void this.link?.stop().catch(() => undefined);
    });
  }

  /** Connects, and goes on trying for as long as the application runs. Calling again does nothing. */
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

  private async start(): Promise<void> {
    if (this.starting || this.destroyed) {
      return;
    }
    this.starting = true;
    clearTimeout(this.retry);
    try {
      this.link ??= this.listen(await this.createLink());
      await this.link.start();
      this.connected();
    } catch {
      this.lost();
    } finally {
      this.starting = false;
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
    if (this.destroyed) {
      return;
    }
    this.attempts = 0;
    this.connection.set('connected');
    // Whatever changed while nothing was listening is read now.
    this.resync.next();
  }

  private lost(): void {
    if (this.destroyed) {
      return;
    }
    this.connection.set('disconnected');
    clearTimeout(this.retry);
    this.retry = setTimeout(() => void this.start(), retryDelay(this.attempts++));
  }
}
