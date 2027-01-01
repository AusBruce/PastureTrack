import {
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { debounceTime, distinctUntilChanged, map, startWith } from 'rxjs';
import type { MapPosition } from '../../api/map-api';
import { FarmTimePipe } from '../../shared/farm-time';
import { LocationShape } from '../../shared/map/location-shape';

export const ANIMAL_PAGE_SIZE = 8;

/** The plotted animals in words: the way to each one without using the map (NFR-006). */
@Component({
  selector: 'app-animal-list',
  imports: [
    FarmTimePipe,
    LocationShape,
    MatFormFieldModule,
    MatInputModule,
    MatPaginatorModule,
    ReactiveFormsModule,
  ],
  template: `
    <h2 id="animal-list-heading">Animals on the map</h2>
    <div class="filters">
      <mat-form-field subscriptSizing="dynamic">
        <mat-label>Find by ID or name</mat-label>
        <input matInput type="search" autocomplete="off" [formControl]="search" />
      </mat-form-field>
      <label class="check">
        <input type="checkbox" [checked]="staleOnly()" (change)="staleOnly.set(!staleOnly())" />
        Stale locations only
      </label>
    </div>
    <p class="count" role="status">{{ summary() }}</p>
    <ul aria-labelledby="animal-list-heading">
      @for (animal of shown(); track animal.id) {
        <li>
          <button
            type="button"
            [attr.data-animal]="animal.id"
            [attr.aria-pressed]="animal.id === selectedId()"
            (click)="picked.emit(animal.id)"
          >
            <app-location-shape [stale]="animal.isStale" />
            <span class="who">
              <strong>{{ animal.identifier }}</strong>
              @if (animal.name) {
                <span>{{ animal.name }}</span>
              }
            </span>
            <span class="when">
              {{ animal.isStale ? 'Stale, last seen' : 'Current,' }}
              {{ animal.recordedAt | farmTime: timeZone() }}
            </span>
          </button>
        </li>
      }
    </ul>
    @if (matches().length > pageSize) {
      <mat-paginator
        aria-label="Pages of animals"
        [length]="matches().length"
        [pageIndex]="page()"
        [pageSize]="pageSize"
        [hidePageSize]="true"
        (page)="turn($event)"
      />
    }
  `,
  styleUrl: './animal-list.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AnimalList {
  readonly animals = input.required<readonly MapPosition[]>();
  readonly selectedId = input<number | null>(null);
  readonly timeZone = input.required<string>();
  readonly picked = output<number>();

  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly pageSize = ANIMAL_PAGE_SIZE;
  protected readonly search = new FormControl('', { nonNullable: true });
  private readonly term = toSignal(
    this.search.valueChanges.pipe(
      debounceTime(200),
      map((value) => value.trim().toLocaleLowerCase('en-AU')),
      distinctUntilChanged(),
      startWith(''),
    ),
    { requireSync: true },
  );
  protected readonly staleOnly = signal(false);

  protected readonly matches = computed(() => {
    const term = this.term();
    const staleOnly = this.staleOnly();
    return this.animals().filter(
      (animal) =>
        (!staleOnly || animal.isStale) &&
        (!term ||
          animal.identifier.toLocaleLowerCase('en-AU').includes(term) ||
          (animal.name?.toLocaleLowerCase('en-AU').includes(term) ?? false)),
    );
  });

  /** A new search or filter starts at the first page; a refresh of the data does not. */
  protected readonly page = linkedSignal({
    source: () => [this.term(), this.staleOnly()] as const,
    computation: () => 0,
  });

  protected readonly shown = computed(() => {
    const matches = this.matches();
    const last = Math.max(0, Math.ceil(matches.length / this.pageSize) - 1);
    const start = Math.min(this.page(), last) * this.pageSize;
    return matches.slice(start, start + this.pageSize);
  });

  protected readonly summary = computed(() => {
    const count = this.matches().length;
    return `${count.toLocaleString('en-AU')} ${count === 1 ? 'animal' : 'animals'} listed`;
  });

  /** Returns focus to an animal's entry, if it is on screen. */
  focus(id: number): boolean {
    const button = this.element.nativeElement.querySelector<HTMLElement>(
      `button[data-animal="${id.toString()}"]`,
    );
    button?.focus();
    return !!button;
  }

  protected turn({ pageIndex }: PageEvent): void {
    this.page.set(pageIndex);
  }
}
