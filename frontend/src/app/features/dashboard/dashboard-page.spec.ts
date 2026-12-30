import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { appConfig } from '../../app.config';
import { SUMMARY } from '../../testing/fake-dashboard-api';
import { provideFakeBreakpoints } from '../../testing/fake-breakpoints';
import { DashboardPage } from './dashboard-page';

const URL = '/api/v1/dashboard';

function setup({ mobile = false } = {}) {
  const breakpoints = provideFakeBreakpoints(mobile);
  TestBed.configureTestingModule({
    providers: [
      appConfig.providers,
      breakpoints.provider,
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });
  const fixture = TestBed.createComponent(DashboardPage);
  const http = TestBed.inject(HttpTestingController);
  // A pending request keeps the application unstable, so render without waiting for it.
  TestBed.tick();
  const element = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    await fixture.whenStable();
    TestBed.tick();
  };
  const respond = async (body = SUMMARY) => {
    http.expectOne(URL).flush(body);
    await settle();
  };
  const fail = async () => {
    http.expectOne(URL).flush('boom', { status: 500, statusText: 'Server Error' });
    await settle();
  };
  const text = (selector: string) =>
    [...element.querySelectorAll(selector)].map((node) =>
      node.textContent.replace(/\s+/g, ' ').trim(),
    );
  const cards = () => text('app-metric-card app-metric-value');
  const pairs = (list: string) =>
    [...element.querySelectorAll(`${list} div`)].map((row) =>
      [row.querySelector('dt'), row.querySelector('dd')]
        .map((cell) => cell?.textContent.trim())
        .join(' '),
    );
  const alerts = () => pairs('app-alert-summary dl');
  const collars = () => pairs('dl.collars');
  const headings = () => text('h2');
  const retryButton = () => element.querySelector('button');
  return {
    breakpoints,
    fixture,
    element,
    http,
    respond,
    fail,
    text,
    cards,
    alerts,
    collars,
    headings,
    retryButton,
    settle,
  };
}

const UNAVAILABLE = '—No data available';

describe('DashboardPage', () => {
  it('requests the summary once, from a relative address', async () => {
    const { http, respond, breakpoints, fixture } = setup();
    await respond();
    breakpoints.setCompact(true);
    await fixture.whenStable();

    http.expectNone(URL);
    http.verify();
  });

  it('shows livestock and collar health in the four cards', async () => {
    const { respond, cards, text } = setup();

    await respond();

    expect(text('h2').slice(0, 4)).toEqual([
      'Total livestock',
      'Online collars',
      'Offline collars',
      'Low battery',
    ]);
    expect(cards()).toEqual(['1,234', '15', '3', '6']);
  });

  it('shows the collar total and those awaiting a first signal as labelled figures', async () => {
    const { respond, collars, text } = setup();

    await respond();

    expect(collars()).toEqual(['Total collars 20', 'Awaiting first signal 2']);
    expect(text('app-page-header p')).toEqual([
      'Livestock, collar and alert figures use simulated data.',
    ]);
  });

  it('colours a card only when its count calls for it', async () => {
    const { respond, element } = setup();
    const tones = () =>
      [...element.querySelectorAll('app-metric-card section')].map((card) => card.className);

    await respond({ ...SUMMARY, deviceHealth: { ...SUMMARY.deviceHealth, offline: 0 } });

    expect(tones()).toEqual(['', 'positive', '', 'attention']);
  });

  it('does not call a farm with collars alone empty', async () => {
    const { respond, element, collars } = setup();

    await respond({
      ...SUMMARY,
      totalLivestock: 0,
      activeAlerts: 0,
      deviceHealth: { ...SUMMARY.deviceHealth, totalDevices: 2 },
    });

    expect(collars()[0]).toBe('Total collars 2');
    expect(element.textContent).not.toContain('data yet');
  });

  it('shows active, unacknowledged and each type of alert', async () => {
    const { respond, alerts } = setup();

    await respond();

    expect(alerts()).toEqual([
      'Active 9',
      'Unacknowledged 4',
      'Boundary breach 2',
      'Low battery 3',
      'Offline collar 4',
    ]);
  });

  it('shows placeholders and announces loading, without any figure', () => {
    const { element, cards, alerts, text } = setup();

    expect(cards()[0]).toBe('Loading');
    expect(alerts()[0]).toBe('Active Loading');
    expect(element.querySelectorAll('.skeleton')).toHaveLength(11);
    expect(text('[role="status"]')).toEqual(['Loading dashboard figures.']);
    expect(element.textContent).not.toMatch(/\d/);
  });

  it('shows real zeros and explains that there is no data', async () => {
    const { respond, cards, alerts, element } = setup();

    await respond({
      totalLivestock: 0,
      activeAlerts: 0,
      unacknowledgedAlerts: 0,
      alertsByType: { boundaryBreach: 0, lowBattery: 0, offline: 0 },
      deviceHealth: {
        totalDevices: 0,
        online: 0,
        offline: 0,
        lowBattery: 0,
        awaitingFirstSignal: 0,
      },
    });

    expect(cards()).toEqual(['0', '0', '0', '0']);
    expect(alerts()).toEqual([
      'Active 0',
      'Unacknowledged 0',
      'Boundary breach 0',
      'Low battery 0',
      'Offline collar 0',
    ]);
    expect(element.textContent).toContain('There is no livestock, collar or alert data yet.');
  });

  it('does not call a farm with livestock and no alerts empty', async () => {
    const { respond, element } = setup();

    await respond({ ...SUMMARY, activeAlerts: 0 });

    expect(element.textContent).not.toContain('There is no livestock, collar or alert data yet.');
  });

  it('reports a failure without showing zeros or internal detail', async () => {
    const { fail, cards, element, retryButton } = setup();

    await fail();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('could not be loaded');
    expect(retryButton()?.textContent.trim()).toBe('Retry');
    expect(cards()[0]).toBe(UNAVAILABLE);
    expect(element.textContent).not.toMatch(/\d|boom|Server Error/);
  });

  it('retries once, keeps the button, then shows the figures and takes focus', async () => {
    const { fail, respond, retryButton, cards, element, http } = setup();
    document.body.append(element);
    await fail();
    const button = retryButton();
    button?.focus();

    button?.click();
    TestBed.tick();
    button?.click(); // ignored while a retry is in progress

    expect(retryButton()).toBe(button);
    expect(document.activeElement).toBe(button);
    expect(button?.textContent.trim()).toBe('Retrying…');
    expect(button?.getAttribute('aria-disabled')).toBe('true');

    await respond();

    http.verify();
    expect(retryButton()).toBeNull();
    expect(cards()[0]).toBe('1,234');
    expect(document.activeElement?.getAttribute('aria-label')).toBe('Summary figures');
    element.remove();
  });

  it('offers Retry again when the retry also fails', async () => {
    const { fail, retryButton } = setup();
    await fail();

    retryButton()?.click();
    TestBed.tick();
    await fail();

    expect(retryButton()?.textContent.trim()).toBe('Retry');
    expect(retryButton()?.getAttribute('aria-disabled')).not.toBe('true');
  });

  it('puts alerts before paddocks on a phone and follows layout changes', async () => {
    const { headings, breakpoints, fixture, respond } = setup({ mobile: true });
    await respond();

    expect(headings().slice(4)).toEqual(['Active alerts', 'Paddock overview']);

    breakpoints.setCompact(false);
    await fixture.whenStable();

    expect(headings().slice(4)).toEqual(['Paddock overview', 'Active alerts']);
  });
});
