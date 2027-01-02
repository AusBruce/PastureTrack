import { HubLink } from '../core/hub-link';

/** Stands in for the server's end of the monitoring hub. */
export class FakeHub implements HubLink {
  starts = 0;
  stops = 0;
  /** How many of the next attempts to connect fail. */
  failures = 0;
  private readonly handlers = new Map<string, (payload: unknown) => void>();
  private reconnecting: () => void = () => undefined;
  private reconnected: () => void = () => undefined;
  private closed: () => void = () => undefined;

  readonly create = (): Promise<HubLink> => Promise.resolve(this);

  on(method: string, handler: (payload: unknown) => void): void {
    this.handlers.set(method, handler);
  }

  onreconnecting(handler: () => void): void {
    this.reconnecting = handler;
  }

  onreconnected(handler: () => void): void {
    this.reconnected = handler;
  }

  onclose(handler: () => void): void {
    this.closed = handler;
  }

  start(): Promise<void> {
    this.starts++;
    if (this.failures > 0) {
      this.failures--;
      return Promise.reject(new Error('unreachable'));
    }
    return Promise.resolve();
  }

  stop(): Promise<void> {
    this.stops++;
    return Promise.resolve();
  }

  /** What the server sends. */
  send(method: string, payload: object = {}): void {
    this.handlers.get(method)?.({ version: 1, dataSetId: 'test', revision: 1, ...payload });
  }

  drop(): void {
    this.reconnecting();
  }

  restore(): void {
    this.reconnected();
  }

  close(): void {
    this.closed();
  }
}
