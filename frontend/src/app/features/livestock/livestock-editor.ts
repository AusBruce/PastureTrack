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
import { MatSelectModule } from '@angular/material/select';
import { Params, RouterLink } from '@angular/router';
import { switchMap } from 'rxjs';
import { LIVESTOCK_TYPES } from '../../api/livestock-api';
import { fieldMessage, LivestockRecordForm } from './livestock-form';

/**
 * The fields, buttons and field messages shared by registration and editing. The page owns the
 * form and decides what submitting it means. A disabled identifier is shown as text.
 */
@Component({
  selector: 'app-livestock-editor',
  imports: [
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    ReactiveFormsModule,
    RouterLink,
  ],
  templateUrl: './livestock-editor.html',
  styleUrl: './livestock-editor.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockEditor {
  readonly form = input.required<LivestockRecordForm>();
  readonly submitLabel = input.required<string>();
  readonly submitting = input(false);
  readonly cancelLink = input.required<readonly (string | number)[]>();
  readonly cancelParams = input<Params>({});
  /** Raised only for a form that passes its own checks. */
  readonly submitted = output();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly types = LIVESTOCK_TYPES;

  /** Errors can be set from outside, which OnPush would otherwise not notice. */
  private readonly events = toSignal(
    toObservable(this.form).pipe(switchMap((form) => form.events)),
  );

  protected readonly messages = computed(() => {
    this.events();
    const form = this.form();
    return {
      identifier: fieldMessage(form, 'identifier'),
      type: fieldMessage(form, 'type'),
      name: fieldMessage(form, 'name'),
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
