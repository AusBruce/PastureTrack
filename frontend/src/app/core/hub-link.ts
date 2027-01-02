import { InjectionToken } from '@angular/core';

export const HUB_PATH = '/hubs/monitoring';

/** The little of a SignalR connection that is used, so that tests can stand in for the server. */
export interface HubLink {
  on(method: string, handler: (payload: unknown) => void): void;
  onreconnecting(handler: () => void): void;
  onreconnected(handler: () => void): void;
  onclose(handler: () => void): void;
  start(): Promise<void>;
  stop(): Promise<void>;
}

/** Short automatic attempts; after the last, the connection closes and the service takes over. */
const AUTOMATIC_ATTEMPTS = 4;
const FIRST_DELAY_MS = 1000;
const LONGEST_DELAY_MS = 30_000;

/** Doubles each time up to half a minute, spread so that many pages do not return in step. */
export function retryDelay(attempt: number, random: () => number = Math.random): number {
  const capped = Math.min(LONGEST_DELAY_MS, FIRST_DELAY_MS * 2 ** attempt);
  return capped / 2 + (random() * capped) / 2;
}

export const HUB_LINK = new InjectionToken<() => Promise<HubLink>>('HUB_LINK', {
  providedIn: 'root',
  factory: () => async () => {
    // Loaded when first wanted, which keeps it out of what every visit downloads first.
    const { HubConnectionBuilder, LogLevel } = await import('@microsoft/signalr');
    return new HubConnectionBuilder()
      .withUrl(HUB_PATH)
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: ({ previousRetryCount }) =>
          previousRetryCount < AUTOMATIC_ATTEMPTS ? retryDelay(previousRetryCount) : null,
      })
      .configureLogging(LogLevel.None)
      .build();
  },
});
