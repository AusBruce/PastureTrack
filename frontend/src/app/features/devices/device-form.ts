import { FormControl, FormGroup } from '@angular/forms';
import { trimmedLength } from '../../shared/trimmed-length';

export const IDENTIFIER_MAX_LENGTH = 50;
export const LABEL_MAX_LENGTH = 100;

export type DeviceRecordForm = FormGroup<{
  identifier: FormControl<string>;
  label: FormControl<string>;
}>;

export type DeviceField = keyof DeviceRecordForm['controls'];

/** Passed to the page a successful save opens, which says so once. */
export interface Saved {
  readonly saved: 'registered' | 'updated' | 'collar-assigned' | 'collar-removed';
}

export function createDeviceForm(): DeviceRecordForm {
  return new FormGroup({
    identifier: new FormControl('', {
      nonNullable: true,
      validators: trimmedLength(IDENTIFIER_MAX_LENGTH, true),
    }),
    label: new FormControl('', {
      nonNullable: true,
      validators: trimmedLength(LABEL_MAX_LENGTH, false),
    }),
  });
}

const MESSAGES: Record<DeviceField, Record<string, string>> = {
  identifier: {
    required: 'Enter a device ID.',
    maxlength: `Use at most ${IDENTIFIER_MAX_LENGTH.toString()} characters.`,
  },
  label: { maxlength: `Use at most ${LABEL_MAX_LENGTH.toString()} characters.` },
};

/** What to say about a field: the server's words if it gave any. */
export function fieldMessage(form: DeviceRecordForm, field: DeviceField): string {
  const errors = form.controls[field].errors;
  if (!errors) {
    return '';
  }
  const server: unknown = errors['server'];
  return typeof server === 'string' ? server : (MESSAGES[field][Object.keys(errors)[0]] ?? '');
}
