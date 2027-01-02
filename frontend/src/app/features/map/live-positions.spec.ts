import { MapPosition, MapPositions } from '../../api/map-api';
import { LivePosition } from '../../core/live-updates';
import { applyPositions, mergeSnapshot } from './live-positions';

const animal = (id: number, revision: number, latitude = -37): MapPosition =>
  ({
    id,
    latitude,
    longitude: 145,
    recordedAt: '2027-01-02T00:00:00Z',
    isStale: true,
    collarStatus: 'Offline',
    revision,
  }) as MapPosition;

const snapshot = (items: MapPosition[], asOfRevision = 10, dataSetId = 'a'): MapPositions =>
  ({ dataSetId, asOfRevision, items }) as unknown as MapPositions;

const announced = (id: number, revision: number, latitude: number): LivePosition => ({
  id,
  revision,
  latitude,
  longitude: 146,
  recordedAt: '2027-01-02T00:05:00Z',
  isStale: false,
});

const push = (positions: LivePosition[], dataSetId = 'a') => ({
  version: 1,
  dataSetId,
  revision: 12,
  positions,
});

describe('announced positions', () => {
  it('move only the animals they are newer than', () => {
    const held = snapshot([animal(1, 5), animal(2, 9)]);

    const { positions, unknown } = applyPositions(
      held,
      push([announced(1, 11, -36), announced(2, 9, -35)]),
    );

    expect(unknown).toBe(false);
    expect(positions.items[0]).toMatchObject({
      latitude: -36,
      longitude: 146,
      isStale: false,
      collarStatus: 'Online',
      revision: 11,
    });
    expect(positions.items[1]).toBe(held.items[1]); // a repeat or an older message changes nothing
  });

  it('leave the snapshot untouched when nothing in them is newer', () => {
    const held = snapshot([animal(1, 5)]);

    expect(applyPositions(held, push([announced(1, 4, -36)])).positions).toBe(held);
  });

  it('ask for a fresh read for an animal not held or data that was replaced', () => {
    const held = snapshot([animal(1, 5)]);

    expect(applyPositions(held, push([announced(3, 11, -36)])).unknown).toBe(true);
    const replaced = applyPositions(held, push([announced(1, 11, -36)], 'b'));
    expect([replaced.unknown, replaced.positions]).toEqual([true, held]);
  });

  it('survive a snapshot taken before them', () => {
    const held = snapshot([animal(1, 12, -36), animal(2, 9)], 10);
    const older = snapshot([animal(1, 5), animal(2, 11, -34)], 11);

    const merged = mergeSnapshot(held, older);

    expect(merged.items.map((a) => a.latitude)).toEqual([-36, -34]);
  });

  it('overlay only the position on a snapshot with newer details of the animal', () => {
    const held = snapshot([{ ...animal(1, 12, -36), name: 'Old', collarIdentifier: 'COL-1' }], 10);
    const read = snapshot([{ ...animal(1, 11), name: 'New', collarIdentifier: 'COL-2' }], 11);

    expect(mergeSnapshot(held, read).items[0]).toMatchObject({
      name: 'New',
      collarIdentifier: 'COL-2',
      latitude: -36,
      revision: 12,
    });
  });

  it('do not survive replaced data, or an animal leaving the map', () => {
    const held = snapshot([animal(1, 12, -36)], 10);

    const other = snapshot([animal(1, 1)], 2, 'b');
    expect(mergeSnapshot(held, other)).toBe(other);
    expect(mergeSnapshot(held, snapshot([], 11)).items).toEqual([]);
    expect(mergeSnapshot(undefined, other)).toBe(other);
  });
});
