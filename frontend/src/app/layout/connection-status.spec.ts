import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { HUB_LINK } from '../core/hub-link';
import { LiveUpdates } from '../core/live-updates';
import { provideFakeApi } from '../testing/fake-api';
import { FakeHub } from '../testing/fake-hub';
import { ConnectionStatus } from './connection-status';

describe('ConnectionStatus', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('says in words what the connection is doing, in one polite status', async () => {
    const hub = new FakeHub();
    TestBed.configureTestingModule({
      providers: [provideFakeApi(), { provide: HUB_LINK, useValue: hub.create }],
    });
    const fixture = TestBed.createComponent(ConnectionStatus);
    const element = fixture.nativeElement as HTMLElement;
    const text = async () => {
      await vi.advanceTimersByTimeAsync(0);
      fixture.detectChanges();
      return element.querySelector('[role="status"]')?.textContent.replace(/\s+/g, ' ').trim();
    };
    expect(await text()).toBe('Live updates: Connecting');

    TestBed.inject(LiveUpdates).connect();
    expect(await text()).toBe('Live updates: Live');
    hub.drop();
    expect(await text()).toBe('Live updates: Reconnecting');
    hub.close();
    expect(await text()).toBe('Live updates: Not live');
  });
});
