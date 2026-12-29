import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { routes } from './app.routes';

describe('App', () => {
  let fixture: ComponentFixture<App>;
  let element: HTMLElement;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter(routes)],
    }).compileComponents();

    fixture = TestBed.createComponent(App);
    element = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  });

  it('should create the app', () => {
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('should render the product name as the main heading', () => {
    expect(element.querySelector('main h1')?.textContent?.trim()).toBe('PastureTrack');
  });

  it('should render the welcome content', () => {
    const text = element.querySelector('main')?.textContent;

    expect(text).toContain('Smart Farm Operations Portal');
    expect(text).toContain('Application initialisation successful');
  });
});
