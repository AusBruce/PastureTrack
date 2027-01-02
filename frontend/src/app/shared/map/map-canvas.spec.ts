import { TestBed } from '@angular/core/testing';
import { DraftPoint, MapCanvas } from './map-canvas';
import { GeoPoint } from './geo';

const CORNERS: readonly DraftPoint[] = [
  { latitude: -36.7, longitude: 144.2 },
  null,
  { latitude: -36.71, longitude: 144.21 },
  { latitude: -36.71, longitude: 144.2 },
];

async function draw(draft: readonly DraftPoint[] | null) {
  const fixture = TestBed.createComponent(MapCanvas);
  fixture.componentRef.setInput('label', 'Map');
  fixture.componentRef.setInput('draft', draft);
  document.body.appendChild(fixture.nativeElement as HTMLElement);
  await fixture.whenStable();
  const element = fixture.nativeElement as HTMLElement;
  return { fixture, element };
}

describe('MapCanvas editing', () => {
  afterEach(() => {
    document.body.innerHTML = '';
  });

  it('numbers a marker for each complete corner, as the fields are numbered', async () => {
    const { element } = await draw(CORNERS);

    const markers = [...element.querySelectorAll('.pt-map-corner')];
    expect(markers.map((marker) => marker.textContent)).toEqual(['1', '3', '4']);
    // The fields are the keyboard route, so the markers take no tab stops.
    expect(markers.every((marker) => !marker.hasAttribute('tabindex'))).toBe(true);
    expect(element.querySelectorAll('path.pt-map-draft')).toHaveLength(1);
  });

  it('marks the selected corner and draws none when nothing is being edited', async () => {
    const { fixture, element } = await draw(CORNERS);

    fixture.componentRef.setInput('draftSelected', 2);
    await fixture.whenStable();
    expect(element.querySelector('.pt-map-corner.is-selected')?.textContent).toBe('3');

    fixture.componentRef.setInput('draft', null);
    await fixture.whenStable();
    expect(element.querySelectorAll('.pt-map-corner')).toHaveLength(0);
  });

  it('reports a click as a rounded latitude and longitude, only while editing', async () => {
    const clicks: GeoPoint[] = [];
    const { fixture, element } = await draw([]);
    fixture.componentInstance.mapClicked.subscribe((point) => clicks.push(point));
    const click = () => {
      const surface = element.querySelector('.leaflet-container');
      surface?.dispatchEvent(new MouseEvent('click', { bubbles: true, clientX: 10, clientY: 10 }));
    };

    click();
    expect(clicks).toHaveLength(1);
    const [{ latitude, longitude }] = clicks;
    expect(Math.abs(latitude)).toBeLessThanOrEqual(90);
    expect(Math.abs(longitude)).toBeLessThanOrEqual(180);
    expect(Number.isInteger(Number((latitude * 1e6).toFixed(3)))).toBe(true);

    fixture.componentRef.setInput('draft', null);
    await fixture.whenStable();
    click();
    expect(clicks).toHaveLength(1);
  });
});
