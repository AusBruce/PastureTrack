import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, EMPTY, exhaustMap, finalize, from, Subject, switchMap } from 'rxjs';
import { canWriteDevices, CapabilitiesApi } from '../../api/capabilities-api';
import { DevicesApi, NewDevice } from '../../api/devices-api';
import { PageHeader } from '../../shared/page-header';
import { SaveFailure, saveFailureOf } from '../../shared/save-failure';
import { DeviceEditor } from './device-editor';
import { createDeviceForm, DeviceField, Saved } from './device-form';
import { parseQuery, toParams } from './device-query';

@Component({
  selector: 'app-device-register-page',
  imports: [DeviceEditor, MatButtonModule, PageHeader, RouterLink],
  templateUrl: './device-register-page.html',
  styleUrl: '../../shared/form-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DeviceRegisterPage {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly api = inject(DevicesApi);
  private readonly injector = inject(Injector);
  private readonly editor = viewChild(DeviceEditor);
  private readonly panel = viewChild<ElementRef<HTMLElement>>('problemPanel');

  private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
  protected readonly listParams = computed(() => toParams(parseQuery(this.queryParams())));

  protected readonly capabilities = inject(CapabilitiesApi).resource();
  protected readonly view = computed(() => {
    if (this.capabilities.hasValue()) {
      return canWriteDevices(this.capabilities) ? 'form' : 'unavailable';
    }
    return this.capabilities.status() === 'error' ? 'error' : 'loading';
  });

  protected readonly form = createDeviceForm();
  protected readonly submitting = signal(false);
  protected readonly problem = signal<SaveFailure['kind'] | null>(null);
  /** Where a duplicate leads: the collar that has the identifier, or the list if that is unknown. */
  protected readonly existingLink = signal<(string | number)[]>(['/devices']);

  private readonly submits = new Subject<NewDevice>();

  constructor() {
    this.submits
      .pipe(
        // While one request is out, further submits are ignored.
        exhaustMap((device) => {
          this.submitting.set(true);
          this.problem.set(null);
          return this.api.register(device).pipe(
            switchMap(({ id }) =>
              from(
                this.router.navigate(['/devices', id], {
                  queryParams: this.listParams(),
                  replaceUrl: true,
                  info: { saved: 'registered' } satisfies Saved,
                }),
              ),
            ),
            // Inside, so that one failure does not end the stream of submits.
            catchError((error: unknown) => {
              this.show(saveFailureOf(error));
              return EMPTY;
            }),
            finalize(() => {
              this.submitting.set(false);
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe();
  }

  protected submit(): void {
    const { identifier, label } = this.form.getRawValue();
    this.submits.next({ identifier: identifier.trim(), label: label.trim() || null });
  }

  private show(failure: SaveFailure): void {
    this.problem.set(failure.kind);
    if (failure.kind === 'duplicate') {
      const id = failure.existingDeviceId;
      this.existingLink.set(id === undefined ? ['/devices'] : ['/devices', id]);
    }
    const errors = failure.kind === 'invalid' || failure.kind === 'duplicate' ? failure.errors : {};
    for (const [field, message] of Object.entries(errors)) {
      const control = this.form.controls[field as DeviceField] as
        (typeof this.form.controls)[DeviceField] | undefined;
      control?.setErrors({ server: message });
      control?.markAsTouched();
    }
    // Focus goes to the field at fault, or otherwise to the explanation.
    afterNextRender(
      () => {
        if (this.form.invalid) {
          this.editor()?.focusFirstInvalid();
        } else {
          this.panel()?.nativeElement.focus();
        }
      },
      { injector: this.injector },
    );
  }
}
