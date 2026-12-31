import {
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  output,
} from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Params, RouterLink } from '@angular/router';
import { switchMap } from 'rxjs';
import { DeviceRecordForm, fieldMessage } from './device-form';

/**
 * The fields, buttons and field messages shared by registration and editing. The page owns the
 * form and decides what submitting it means. A disabled identifier is shown as text.
 */
@Component({
  selector: 'app-device-editor',
  imports: [MatButtonModule, MatFormFieldModule, MatInputModule, ReactiveFormsModule, RouterLink],
  templateUrl: './device-editor.html',
  styleUrl: './device-editor.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DeviceEditor {
  readonly form = input.required<DeviceRecordForm>();
  readonly submitLabel = input.required<string>();
  readonly submitting = input(false);
  readonly cancelLink = input.required<readonly (string | number)[]>();
  readonly cancelParams = input<Params>({});
  /** Raised only for a form that passes its own checks. */
  readonly submitted = output();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** Errors can be set from outside, which OnPush would otherwise not notice. */
  private readonly events = toSignal(
    toObservable(this.form).pipe(switchMap((form) => form.events)),
  );

  protected readonly messages = computed(() => {
    this.events();
    const form = this.form();
    return {
      identifier: fieldMessage(form, 'identifier'),
      label: fieldMessage(form, 'label'),
    };
  });

  focusFirstInvalid(): void {
    const first = Object.entries(this.form().controls).find(([, control]) => control.invalid);
    if (first) {
      this.focus(first[0]);
    }
  }

  focus(field: string): void {
    this.host.nativeElement.querySelector<HTMLElement>(`[formcontrolname="${field}"]`)?.focus();
  }

  protected submit(): void {
    if (this.submitting()) {
      return;
    }
    if (this.form().invalid) {
      this.form().markAllAsTouched();
      this.focusFirstInvalid();
      return;
    }
    this.submitted.emit();
  }
}
