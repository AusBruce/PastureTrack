import { boundaryProblem, openRing } from './boundary';
import {
  createPaddockForm,
  fillPaddockForm,
  paddockValues,
  showServerErrors,
} from './paddock-form';

const ring = (...points: [number, number][]) =>
  points.map(([latitude, longitude]) => ({ latitude, longitude }));

const SQUARE = ring([-36.7, 144.2], [-36.7, 144.21], [-36.71, 144.21], [-36.71, 144.2]);
const CROSSES = 'The boundary crosses or touches itself';

// The same cases as the server's PaddockRuleTests, so that the two do not drift apart.
describe('boundaryProblem', () => {
  it('accepts a triangle, a square and a concave shape, drawn either way round', () => {
    const concave = ring([0, 0], [0, 3], [1, 3], [1, 1], [3, 1], [3, 0]);

    for (const shape of [ring([0, 0], [0, 1], [1, 0]), SQUARE, [...SQUARE].reverse(), concave]) {
      expect(boundaryProblem(shape)).toBeNull();
    }
  });

  it('needs three different points', () => {
    const expected = 'Give at least three different points.';

    expect(boundaryProblem([])).toBe(expected);
    expect(boundaryProblem(ring([0, 0], [0, 1]))).toBe(expected);
    expect(boundaryProblem(ring([0, 0], [0, 1], [0, 0]))).toBe(expected);
    expect(boundaryProblem(ring([0, 0], [0, 1], [0, 1 + 1e-10]))).toBe(expected);
  });

  it('names a repeated point', () => {
    const repeated = [...SQUARE.slice(0, 3), SQUARE[1], SQUARE[3]];

    expect(boundaryProblem(repeated)).toBe('Point 4 repeats point 2. Give each point once.');
  });

  it('treats a last point that repeats the first as closing the ring', () => {
    const closed = [...SQUARE, SQUARE[0]];

    expect(openRing(closed)).toEqual(SQUARE);
    expect(boundaryProblem(closed)).toBeNull();
    expect(openRing(SQUARE)).toBe(SQUARE);
  });

  it('refuses points on one line and next to no area', () => {
    const line = 'The points lie on one line, so the boundary encloses no area.';

    expect(boundaryProblem(ring([0, 0], [0, 1], [0, 2]))).toBe(line);
    expect(boundaryProblem(ring([0, 0], [1, 1], [2, 2], [3, 3]))).toBe(line);
    expect(boundaryProblem(ring([0, 0], [0, 0.0000001], [0.000000005, 0.00000005]))).toBe(
      'The boundary encloses no area.',
    );
  });

  it('says where a boundary crosses itself, in latitude and longitude', () => {
    expect(boundaryProblem(ring([0, 0], [1, 1], [1, 0], [0, 1]))).toBe(
      `${CROSSES} near latitude 0.500000, longitude 0.500000.`,
    );
    // Not symmetrical, so that swapped coordinates would show.
    expect(boundaryProblem(ring([0, 0], [2, 10], [2, 0], [0, 10]))).toBe(
      `${CROSSES} near latitude 1.000000, longitude 5.000000.`,
    );
  });

  it('refuses a corner resting on another side and a spike that doubles back', () => {
    expect(boundaryProblem(ring([0, 0], [0, 4], [4, 4], [0, 2], [4, 0]))).toContain(CROSSES);
    expect(boundaryProblem(ring([0, 0], [0, 4], [0, 2], [4, 2]))).toContain(CROSSES);
  });

  it('has a greatest number of points', () => {
    const circle = (count: number) =>
      Array.from({ length: count }, (_, i) => ({
        latitude: Math.sin((2 * Math.PI * i) / count),
        longitude: Math.cos((2 * Math.PI * i) / count),
      }));

    expect(boundaryProblem(circle(200))).toBeNull();
    expect(boundaryProblem(circle(201))).toBe('Use at most 200 points.');
  });
});

describe('paddock form', () => {
  it('starts with three empty points and is invalid', () => {
    const form = createPaddockForm();

    expect(form.controls.boundary.length).toBe(3);
    expect(form.controls.name.errors).toEqual({ required: true });
    expect(form.valid).toBe(false);
  });

  it('checks each coordinate, then the shape as a whole', () => {
    const form = createPaddockForm();
    fillPaddockForm(form, 'North', ring([0, 0], [1, 1], [91, -181]));
    const wrong = form.controls.boundary.at(2).controls;

    expect(wrong.latitude.errors?.['max']).toBeDefined();
    expect(wrong.longitude.errors?.['min']).toBeDefined();
    // The shape is not judged while a field is wrong by itself.
    expect(form.controls.boundary.errors).toBeNull();

    form.controls.boundary.at(2).setValue({ latitude: 2, longitude: 2 });
    expect(form.controls.boundary.errors?.['boundary']).toContain('on one line');
    form.controls.boundary.at(2).setValue({ latitude: 0, longitude: 1 });
    expect(form.valid).toBe(true);
  });

  it('replaces its rows when filled, and sends a trimmed name and an open ring', () => {
    const form = createPaddockForm();

    fillPaddockForm(form, '  North ', [...SQUARE, SQUARE[0]]);

    expect(form.controls.boundary.length).toBe(5);
    expect(paddockValues(form)).toEqual({ name: 'North', boundary: SQUARE });
  });

  it('puts each server message on the field it is about', () => {
    const form = createPaddockForm();

    showServerErrors(form, {
      name: 'Taken.',
      boundary: 'Bad shape.',
      'boundary[1].longitude': 'Bad point.',
      'boundary[9].latitude': 'No such row.',
    });

    expect(form.controls.name.errors).toEqual({ server: 'Taken.' });
    expect(form.controls.boundary.errors).toEqual({ server: 'Bad shape.' });
    expect(form.controls.boundary.at(1).controls.longitude.errors).toEqual({
      server: 'Bad point.',
    });
  });
});
