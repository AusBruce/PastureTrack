import { AbstractControl, FormControl, FormGroup, ValidationErrors } from '@angular/forms';
import { LivestockType } from '../../api/livestock-api';

export const IDENTIFIER_MAX_LENGTH = 50;
export const NAME_MAX_LENGTH = 100;

export type LivestockRecordForm = FormGroup<{
  identifier: FormControl<string>;
  type: FormControl<LivestockType | ''>;
  name: FormControl<string>;
}>;

export type LivestockField = keyof LivestockRecordForm['controls'];

/** The same limits as the server, applied to what it will store: the value without outer spaces. */
const length =
  (maximum: number, required: boolean) =>
  (control: AbstractControl<string>): ValidationErrors | null => {
    const value = control.value.trim();
    if (required && !value) {
      return { required: true };
    }
    return value.length > maximum ? { maxlength: true } : null;
  };

export function createLivestockForm(): LivestockRecordForm {
  return new FormGroup({
    identifier: new FormControl('', {
      nonNullable: true,
      validators: length(IDENTIFIER_MAX_LENGTH, true),
    }),
    type: new FormControl<LivestockType | ''>('', {
      nonNullable: true,
      validators: (control) => (control.value ? null : { required: true }),
    }),
    name: new FormControl('', { nonNullable: true, validators: length(NAME_MAX_LENGTH, false) }),
  });
}

/**
 * A select cannot be made read-only, so it is disabled while a save is out, lest a late choice be
 * dropped. Enabling re-runs the checks: release it before setting a message from the server.
 */
export function holdType(form: LivestockRecordForm, held: boolean): void {
  const { type } = form.controls;
  if (type.disabled !== held) {
    if (held) {
      type.disable();
    } else {
      type.enable();
    }
  }
}

const MESSAGES: Record<LivestockField, Record<string, string>> = {
  identifier: {
    required: 'Enter an animal ID.',
    maxlength: `Use at most ${IDENTIFIER_MAX_LENGTH.toString()} characters.`,
  },
  type: { required: 'Choose a type.' },
  name: { maxlength: `Use at most ${NAME_MAX_LENGTH.toString()} characters.` },
};

/** What to say about a field: the server's words if it gave any. */
export function fieldMessage(form: LivestockRecordForm, field: LivestockField): string {
  const errors = form.controls[field].errors;
  if (!errors) {
    return '';
  }
  const server: unknown = errors['server'];
  return typeof server === 'string' ? server : (MESSAGES[field][Object.keys(errors)[0]] ?? '');
}
