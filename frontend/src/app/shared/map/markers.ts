import { divIcon, DivIcon } from 'leaflet';

export const CURRENT_RADIUS = 7;
export const STALE_PATH = 'M12 3.5 20.5 12 12 20.5 3.5 12z';

/** Stale and current differ in shape as well as colour (AC-003.3). */
const SHAPES = {
  current: `<circle cx="12" cy="12" r="${CURRENT_RADIUS.toString()}" class="pt-map-current"/>`,
  stale: `<path d="${STALE_PATH}" class="pt-map-stale"/>`,
  ring: '<circle cx="12" cy="12" r="10.5" class="pt-map-ring"/>',
};

export const markerSvg = (stale: boolean, selected = false): string =>
  `<svg viewBox="0 0 24 24" aria-hidden="true">${selected ? SHAPES.ring : ''}${
    stale ? SHAPES.stale : SHAPES.current
  }</svg>`;

const icons = new Map<string, DivIcon>();

/** One icon per appearance, shared by every marker that looks that way. */
export function animalIcon(stale: boolean, selected: boolean): DivIcon {
  const key = `${String(stale)}/${String(selected)}`;
  let icon = icons.get(key);
  if (!icon) {
    icon = divIcon({
      className: `pt-map-marker ${stale ? 'is-stale' : 'is-current'}${selected ? ' is-selected' : ''}`,
      html: markerSvg(stale, selected),
      // 24px targets; the list beside the map is the other way to each animal.
      iconSize: selected ? [36, 36] : [24, 24],
    });
    icons.set(key, icon);
  }
  return icon;
}
