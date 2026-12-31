import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/** The same limits as the server, applied to what it will store: the value without outer spaces. */
export const trimmedLength =
  (maximum: number, required: boolean): ValidatorFn =>
  (control: AbstractControl<string>): ValidationErrors | null => {
    const value = control.value.trim();
    if (required && !value) {
      return { required: true };
    }
    return value.length > maximum ? { maxlength: true } : null;
  };
