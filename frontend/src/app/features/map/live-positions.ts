import { MapPositions } from '../../api/map-api';
import { PositionsChanged } from '../../core/live-updates';

/**
 * The held positions with those announced that are newer than them. `unknown` says that the message
 * cannot be applied in full, for an animal not held or data that has been replaced, so that a fresh
 * read is wanted.
 */
export function applyPositions(
  held: MapPositions,
  pushed: PositionsChanged,
): { positions: MapPositions; unknown: boolean } {
  if (pushed.dataSetId !== held.dataSetId) {
    return { positions: held, unknown: true };
  }
  const announced = new Map(pushed.positions.map((position) => [position.id, position]));
  let moved = 0;
  const items = held.items.map((animal) => {
    const position = announced.get(animal.id);
    announced.delete(animal.id);
    // An older or repeated message never moves an animal back.
    if (!position || position.revision <= animal.revision) {
      return animal;
    }
    moved++;
    const { latitude, longitude, recordedAt, isStale, revision } = position;
    // A position just received means the collar has just been heard from.
    return {
      ...animal,
      latitude,
      longitude,
      recordedAt,
      isStale,
      revision,
      collarStatus: 'Online' as const,
    };
  });
  return { positions: moved ? { ...held, items } : held, unknown: announced.size > 0 };
}

/**
 * A newly read snapshot, keeping any position announced after it was taken. A snapshot of other data
 * replaces everything.
 */
export function mergeSnapshot(held: MapPositions | undefined, read: MapPositions): MapPositions {
  if (held?.dataSetId !== read.dataSetId) {
    return read;
  }
  const newer = new Map(
    held.items.filter((animal) => animal.revision > read.asOfRevision).map((a) => [a.id, a]),
  );
  if (newer.size === 0) {
    return read;
  }
  return {
    ...read,
    items: read.items.map((animal) => {
      const ahead = newer.get(animal.id);
      if (!ahead || ahead.revision <= animal.revision) {
        return animal;
      }
      // Only what an announcement carries: the name and collar are as just read.
      const { latitude, longitude, recordedAt, isStale, collarStatus, revision } = ahead;
      return { ...animal, latitude, longitude, recordedAt, isStale, collarStatus, revision };
    }),
  };
}
