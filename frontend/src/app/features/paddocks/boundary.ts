import { GeoPoint } from '../../shared/map/geo';

/**
 * The same rules as the server's `PaddockBoundary`, so that a shape is refused while it is drawn.
 * The server decides: this only saves a round trip.
 */
export const MAX_POINTS = 200;
export const NAME_MAX_LENGTH = 100;
/** Degrees: the rounding tolerance of BR-009. */
const TOLERANCE = 1e-9;
const MIN_AREA = 1e-12;

const same = (a: GeoPoint, b: GeoPoint): boolean =>
  Math.abs(a.latitude - b.latitude) <= TOLERANCE &&
  Math.abs(a.longitude - b.longitude) <= TOLERANCE;

/** Without a last point that only repeats the first. */
export function openRing(points: readonly GeoPoint[]): readonly GeoPoint[] {
  return points.length > 1 && same(points[0], points[points.length - 1])
    ? points.slice(0, -1)
    : points;
}

/** How far to the left of the line a to b the point p lies, in degrees; x is longitude. */
function offset(a: GeoPoint, b: GeoPoint, p: GeoPoint): number {
  const north = b.latitude - a.latitude;
  const east = b.longitude - a.longitude;
  const length = Math.hypot(north, east);
  return (east * (p.latitude - a.latitude) - north * (p.longitude - a.longitude)) / length;
}

const side = (value: number): number => (Math.abs(value) <= TOLERANCE ? 0 : Math.sign(value));

/** Whether p, already known to be on the line through a and b, lies between them. */
const within = (a: GeoPoint, b: GeoPoint, p: GeoPoint): boolean =>
  p.latitude >= Math.min(a.latitude, b.latitude) - TOLERANCE &&
  p.latitude <= Math.max(a.latitude, b.latitude) + TOLERANCE &&
  p.longitude >= Math.min(a.longitude, b.longitude) - TOLERANCE &&
  p.longitude <= Math.max(a.longitude, b.longitude) + TOLERANCE;

/** Where two sides with no corner in common cross or touch, or null. */
function meeting(a: GeoPoint, b: GeoPoint, c: GeoPoint, d: GeoPoint): GeoPoint | null {
  const [sc, sd, sa, sb] = [
    side(offset(a, b, c)),
    side(offset(a, b, d)),
    side(offset(c, d, a)),
    side(offset(c, d, b)),
  ];
  if (sc * sd < 0 && sa * sb < 0) {
    const t = offset(c, d, a) / (offset(c, d, a) - offset(c, d, b));
    return {
      latitude: a.latitude + t * (b.latitude - a.latitude),
      longitude: a.longitude + t * (b.longitude - a.longitude),
    };
  }
  if (sc === 0 && within(a, b, c)) {
    return c;
  }
  if (sd === 0 && within(a, b, d)) {
    return d;
  }
  if (sa === 0 && within(c, d, a)) {
    return a;
  }
  return sb === 0 && within(c, d, b) ? b : null;
}

/** The first place the outline meets itself, or null. */
function selfContact(ring: readonly GeoPoint[]): GeoPoint | null {
  const count = ring.length;
  const at = (i: number) => ring[i % count];
  for (let i = 0; i < count; i++) {
    // The next side shares a corner; it is at fault only if it doubles back along this one.
    const [from, corner, to] = [at(i), at(i + 1), at(i + 2)];
    if (side(offset(from, corner, to)) === 0) {
      if (within(from, corner, to)) {
        return to;
      }
      if (within(corner, to, from)) {
        return from;
      }
    }
    for (let j = i + 2; j < count; j++) {
      if (i === 0 && j === count - 1) {
        continue;
      }
      const found = meeting(at(i), at(i + 1), at(j), at(j + 1));
      if (found) {
        return found;
      }
    }
  }
  return null;
}

function area(ring: readonly GeoPoint[]): number {
  const twice = ring.reduce((sum, p, i) => {
    const q = ring[(i + 1) % ring.length];
    return sum + (p.longitude * q.latitude - q.longitude * p.latitude);
  }, 0);
  return Math.abs(twice) / 2;
}

/** Why the points, each complete and in range, cannot be a boundary; or null if they can. */
export function boundaryProblem(points: readonly GeoPoint[]): string | null {
  const ring = openRing(points);
  if (ring.length > MAX_POINTS) {
    return `Use at most ${MAX_POINTS.toString()} points.`;
  }
  let repeat: [number, number] | null = null;
  for (let again = 1; again < ring.length && !repeat; again++) {
    const first = ring.slice(0, again).findIndex((p) => same(p, ring[again]));
    repeat = first < 0 ? null : [first, again];
  }
  if (ring.length - (repeat ? 1 : 0) < 3) {
    return 'Give at least three different points.';
  }
  if (repeat) {
    return `Point ${(repeat[1] + 1).toString()} repeats point ${(repeat[0] + 1).toString()}. Give each point once.`;
  }
  if (ring.every((p) => side(offset(ring[0], ring[1], p)) === 0)) {
    return 'The points lie on one line, so the boundary encloses no area.';
  }
  const contact = selfContact(ring);
  if (contact) {
    return `The boundary crosses or touches itself near latitude ${contact.latitude.toFixed(6)}, longitude ${contact.longitude.toFixed(6)}.`;
  }
  return area(ring) < MIN_AREA ? 'The boundary encloses no area.' : null;
}
