import { AbstractControl, FormArray, FormControl, FormGroup, Validators } from '@angular/forms';
import { PaddockCorner, PaddockSave } from '../../api/paddocks-api';
import { trimmedLength } from '../../shared/trimmed-length';
import { boundaryProblem, NAME_MAX_LENGTH, openRing } from './boundary';

export type VertexGroup = FormGroup<{
  latitude: FormControl<number | null>;
  longitude: FormControl<number | null>;
}>;

export type PaddockForm = FormGroup<{
  name: FormControl<string>;
  boundary: FormArray<VertexGroup>;
}>;

export type Axis = 'latitude' | 'longitude';

export const LIMITS: Record<Axis, number> = { latitude: 90, longitude: 180 };

const coordinate = (value: number | null, axis: Axis): FormControl<number | null> =>
  new FormControl<number | null>(value, [
    (control) => Validators.required(control),
    Validators.min(-LIMITS[axis]),
    Validators.max(LIMITS[axis]),
  ]);

export const vertex = (corner?: PaddockCorner | null): VertexGroup =>
  new FormGroup({
    latitude: coordinate(corner ? corner.latitude : null, 'latitude'),
    longitude: coordinate(corner ? corner.longitude : null, 'longitude'),
  });

/** The shape as a whole. Says nothing while a field is wrong by itself: that field says so. */
function wholeBoundary(control: AbstractControl): { boundary: string } | null {
  // Only ever attached to the boundary's own array.
  const { controls: rows } = control as unknown as { controls: VertexGroup[] };
  if (rows.length < 3) {
    return { boundary: 'Give at least three different points.' };
  }
  if (rows.some((row) => row.invalid)) {
    return null;
  }
  const problem = boundaryProblem(rows.map((row) => row.getRawValue() as PaddockCorner));
  return problem ? { boundary: problem } : null;
}

/** A new paddock starts with the fewest points it can have, ready to be filled. */
export function createPaddockForm(): PaddockForm {
  return new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: trimmedLength(NAME_MAX_LENGTH, true),
    }),
    boundary: new FormArray([vertex(), vertex(), vertex()], { validators: wholeBoundary }),
  });
}

/** Replaces everything in the form with a stored paddock. */
export function fillPaddockForm(
  form: PaddockForm,
  name: string,
  corners: readonly PaddockCorner[] | null,
): void {
  form.controls.name.reset(name);
  const rows = form.controls.boundary;
  rows.clear({ emitEvent: false });
  for (const corner of corners ?? [null, null, null]) {
    rows.push(vertex(corner), { emitEvent: false });
  }
  rows.updateValueAndValidity();
}

/** What the form would send. Only a valid form is sent, so every value is there. */
export function paddockValues(form: PaddockForm): PaddockSave {
  const { name, boundary } = form.getRawValue();
  return { name: name.trim(), boundary: openRing(boundary as PaddockCorner[]) };
}

/** Puts the server's messages on the fields they are about. */
export function showServerErrors(
  form: PaddockForm,
  errors: Readonly<Record<string, string>>,
): void {
  for (const [key, message] of Object.entries(errors)) {
    const corner = /^boundary\[(\d+)\]\.(latitude|longitude)$/.exec(key);
    const control = corner
      ? form.controls.boundary.controls.at(Number(corner[1]))?.controls[corner[2] as Axis]
      : key === 'name'
        ? form.controls.name
        : key === 'boundary'
          ? form.controls.boundary
          : null;
    control?.setErrors({ server: message });
    control?.markAsTouched();
  }
}
