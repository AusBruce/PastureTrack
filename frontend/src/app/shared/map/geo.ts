/** A WGS 84 position, as the API names it. */
export interface GeoPoint {
  readonly latitude: number;
  readonly longitude: number;
}

/**
 * The one place where named coordinates become Leaflet's order, latitude first. Geometry libraries
 * usually take longitude first, so the order is never left to the position in an array elsewhere.
 */
export const toLatLng = ({ latitude, longitude }: GeoPoint): [number, number] => [
  latitude,
  longitude,
];

/** Leaflet cannot place anything else, so such a value is left off the map. */
export const isPlottable = ({ latitude, longitude }: GeoPoint): boolean =>
  Number.isFinite(latitude) &&
  Number.isFinite(longitude) &&
  Math.abs(latitude) <= 90 &&
  Math.abs(longitude) <= 180;
