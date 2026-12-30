import { TestBed } from '@angular/core/testing';
import { appConfig } from '../../app.config';
import { provideFakeBreakpoints } from '../../testing/fake-breakpoints';
import { DashboardPage } from './dashboard-page';

async function setup({ mobile = false } = {}) {
  const breakpoints = provideFakeBreakpoints(mobile);
  TestBed.configureTestingModule({ providers: [appConfig.providers, breakpoints.provider] });
  const fixture = TestBed.createComponent(DashboardPage);
  await fixture.whenStable();
  const element = fixture.nativeElement as HTMLElement;
  const headings = () => [...element.querySelectorAll('h2')].map((h) => h.textContent.trim());
  return { breakpoints, fixture, element, headings };
}

const METRICS = ['Total livestock', 'Online collars', 'Offline collars', 'Low battery'];

describe('DashboardPage', () => {
  it('shows the four summary figures, then paddocks before alerts', async () => {
    const { element, headings } = await setup();

    expect(element.querySelector('h1')?.textContent).toBe('Farm overview');
    expect(headings()).toEqual([...METRICS, 'Paddock overview', 'Active alerts']);
  });

  it('states that no value is available instead of showing a number', async () => {
    const { element } = await setup();
    const cards = [...element.querySelectorAll('app-metric-card')];

    expect(cards).toHaveLength(4);
    for (const card of cards) {
      expect(card.querySelector('p [aria-hidden="true"]')?.textContent).toBe('—');
      expect(card.textContent).toContain('No data available');
      expect(card.textContent).not.toMatch(/\d/);
    }
  });

  it('puts alerts before paddocks on a phone and follows layout changes', async () => {
    const { headings, breakpoints, fixture } = await setup({ mobile: true });

    expect(headings().slice(4)).toEqual(['Active alerts', 'Paddock overview']);

    breakpoints.setCompact(false);
    await fixture.whenStable();

    expect(headings().slice(4)).toEqual(['Paddock overview', 'Active alerts']);
  });
});
