import { TestBed } from '@angular/core/testing';
import { App } from './app';
import { appConfig } from './app.config';
import { provideFakeBreakpoints } from './testing/fake-breakpoints';
import { provideFakeDashboardApi } from './testing/fake-dashboard-api';

describe('App', () => {
  it('renders the application shell with the product name', async () => {
    TestBed.configureTestingModule({
      providers: [
        appConfig.providers,
        provideFakeDashboardApi(),
        provideFakeBreakpoints().provider,
      ],
    });
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('app-application-shell')).not.toBeNull();
    expect(element.textContent).toContain('PastureTrack');
    expect(element.textContent).toContain('Willow Creek Farm');
    expect(element.textContent).toContain('Simulated data');
  });
});
