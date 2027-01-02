import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Params, RouterLink } from '@angular/router';
import { startWith, switchMap } from 'rxjs';
import { MapTiles } from '../../api/config-api';
import { ConfirmData, ConfirmDialog } from '../../shared/confirm-dialog';
import { GeoPoint } from '../../shared/map/geo';
import { DraftPoint, MapArea, MapCanvas } from '../../shared/map/map-canvas';
import { MAX_POINTS } from './boundary';
import { Axis, LIMITS, PaddockForm, vertex, VertexGroup } from './paddock-form';

/**
 * The name, the corners as numbered fields, and a map of the same corners. The form is the only copy
 * of the boundary: a click or a drag on the map writes to it, and the map is drawn from it.
 */
@Component({
  selector: 'app-paddock-editor',
  imports: [
    MapCanvas,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    ReactiveFormsModule,
    RouterLink,
  ],
  templateUrl: './paddock-editor.html',
  styleUrl: './paddock-editor.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaddockEditor {
  readonly form = input.required<PaddockForm>();
  readonly submitLabel = input.required<string>();
  readonly submitting = input(false);
  readonly cancelLink = input.required<readonly (string | number)[]>();
  readonly cancelParams = input<Params>({});
  /** Other shapes, shown for reference while this one is drawn. */
  readonly areas = input<readonly MapArea[]>([]);
  readonly tiles = input<MapTiles | null>(null);
  /** False until the other shapes are known, so that the first view fits the farm. */
  readonly mapReady = input(true);
  /** Raised only for a form that passes its own checks. */
  readonly submitted = output();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly dialog = inject(MatDialog);
  private readonly canvas = viewChild(MapCanvas);

  protected readonly selected = signal<number | null>(null);
  protected readonly tilesFailed = signal(false);
  /** Set by a submit, after which the shape's problem is shown whatever has been touched. */
  protected readonly attempted = signal(false);
  protected readonly maxPoints = MAX_POINTS;

  /** Every change of value, status or touch, which OnPush would otherwise not notice. */
  private readonly events = toSignal(
    toObservable(this.form).pipe(switchMap((form) => form.events.pipe(startWith(null)))),
    // A new event is often equal to the last one.
    { equal: () => false },
  );

  protected readonly rows = computed(() => {
    this.events();
    return this.form().controls.boundary.controls.map((group) => ({
      group,
      latitude: message(group, 'latitude'),
      longitude: message(group, 'longitude'),
    }));
  });

  protected readonly draft = computed<readonly DraftPoint[]>(() => {
    this.events();
    return this.form().controls.boundary.controls.map(pointOf);
  });

  protected readonly nameMessage = computed(() => {
    this.events();
    const errors = this.form().controls.name.errors;
    if (!errors) {
      return '';
    }
    if (typeof errors['server'] === 'string') {
      return errors['server'];
    }
    return errors['required'] ? 'Enter a paddock name.' : 'Use at most 100 characters.';
  });

  /** What is wrong with the shape as a whole, once there is enough of it to judge. */
  protected readonly shapeMessage = computed(() => {
    this.events();
    const errors = this.form().controls.boundary.errors;
    const text: unknown = errors?.['server'] ?? errors?.['boundary'];
    if (typeof text !== 'string') {
      return '';
    }
    const complete = this.draft().every((point) => point !== null);
    return this.attempted() || complete ? text : '';
  });

  protected readonly status = computed(() => {
    const draft = this.draft();
    const given = draft.filter((point) => point !== null).length;
    return `${given.toString()} of ${draft.length.toString()} points given.`;
  });

  /** A click fills the first empty pair of fields, or adds a point after the last. */
  protected place(point: GeoPoint): void {
    if (this.submitting()) {
      return;
    }
    const rows = this.form().controls.boundary;
    let index = rows.controls.findIndex((group) => {
      const { latitude, longitude } = group.getRawValue();
      return latitude === null && longitude === null;
    });
    if (index < 0) {
      if (rows.length >= MAX_POINTS) {
        return;
      }
      rows.push(vertex());
      index = rows.length - 1;
    }
    this.write(index, point);
    this.selected.set(index);
  }

  protected moveCorner({ index, point }: { index: number; point: GeoPoint }): void {
    // While a save is out the fields hold what was sent; drawing again from them puts it back.
    if (!this.submitting()) {
      this.write(index, point);
    } else {
      this.form().controls.boundary.updateValueAndValidity();
    }
    this.selected.set(index);
  }

  protected add(): void {
    const rows = this.form().controls.boundary;
    if (!this.submitting() && rows.length < MAX_POINTS) {
      rows.push(vertex());
      this.focusRow(rows.length - 1);
    }
  }

  /** Halfway along the side that starts at this point, or empty if that cannot be told. */
  protected insertAfter(index: number): void {
    const rows = this.form().controls.boundary;
    if (this.submitting() || rows.length >= MAX_POINTS) {
      return;
    }
    const from = pointOf(rows.at(index));
    const to = pointOf(rows.at((index + 1) % rows.length));
    const half = (a: number, b: number) => Math.round((a + b) * 5e5) / 1e6;
    rows.insert(
      index + 1,
      vertex(
        from && to
          ? {
              latitude: half(from.latitude, to.latitude),
              longitude: half(from.longitude, to.longitude),
            }
          : null,
      ),
    );
    rows.markAsDirty();
    this.focusRow(index + 1);
  }

  protected remove(index: number): void {
    const rows = this.form().controls.boundary;
    if (this.submitting()) {
      return;
    }
    rows.removeAt(index);
    rows.markAsDirty();
    this.selected.set(null);
    this.focusRow(Math.min(index, rows.length - 1));
  }

  protected clear(): void {
    if (this.submitting()) {
      return;
    }
    const data: ConfirmData = {
      title: 'Clear every point?',
      lines: ['The boundary being drawn will be emptied. Nothing saved changes until you save.'],
      confirm: 'Clear points',
    };
    this.dialog
      .open<ConfirmDialog, ConfirmData, boolean>(ConfirmDialog, { data })
      .afterClosed()
      .subscribe((confirmed) => {
        if (confirmed) {
          const rows = this.form().controls.boundary;
          rows.clear({ emitEvent: false });
          for (let i = 0; i < 3; i++) {
            rows.push(vertex(), { emitEvent: false });
          }
          rows.markAsDirty();
          rows.updateValueAndValidity();
          this.selected.set(null);
          this.attempted.set(false);
          this.focusRow(0);
        }
      });
  }

  protected fit(): void {
    this.canvas()?.fit();
  }

  protected submit(): void {
    if (this.submitting()) {
      return;
    }
    if (this.form().invalid) {
      this.form().markAllAsTouched();
      this.attempted.set(true);
      this.focusFirstInvalid();
      return;
    }
    this.submitted.emit();
  }

  /** The first wrong field, or else the shape's message. */
  focusFirstInvalid(): void {
    this.attempted.set(true);
    afterNextRender(
      () => {
        const target =
          this.host.nativeElement.querySelector<HTMLElement>('input.ng-invalid') ??
          this.host.nativeElement.querySelector<HTMLElement>('.shape-problem');
        target?.focus();
      },
      { injector: this.injector },
    );
  }

  focusName(): void {
    this.host.nativeElement.querySelector<HTMLElement>('input[formcontrolname="name"]')?.focus();
  }

  private write(index: number, point: GeoPoint): void {
    const group = this.form().controls.boundary.at(index);
    group.setValue({ latitude: point.latitude, longitude: point.longitude });
    group.markAsDirty();
    group.markAllAsTouched();
  }

  private focusRow(index: number): void {
    afterNextRender(
      () => {
        this.host.nativeElement
          .querySelector<HTMLElement>(
            `[data-point="${index.toString()}"] input[formcontrolname="latitude"]`,
          )
          ?.focus();
      },
      { injector: this.injector },
    );
  }
}

/** The corner the fields describe, or null while they do not describe one. */
function pointOf(group: VertexGroup): DraftPoint {
  const { latitude, longitude } = group.getRawValue();
  return latitude === null ||
    longitude === null ||
    Math.abs(latitude) > LIMITS.latitude ||
    Math.abs(longitude) > LIMITS.longitude
    ? null
    : { latitude, longitude };
}

function message(group: VertexGroup, axis: Axis): string {
  const errors = group.controls[axis].errors;
  if (!errors) {
    return '';
  }
  if (typeof errors['server'] === 'string') {
    return errors['server'];
  }
  const limit = LIMITS[axis].toString();
  return `Enter a ${axis} from -${limit} to ${limit}.`;
}
