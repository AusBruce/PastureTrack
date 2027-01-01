import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  input,
  linkedSignal,
  OnInit,
  output,
  ResourceStatus,
  signal,
  untracked,
} from '@angular/core';
import { outputFromObservable, rxResource } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { debounceTime, distinctUntilChanged, map, Observable } from 'rxjs';

export const PICKER_PAGE_SIZE = 10;
export const PICKER_DEBOUNCE_MS = 300;

/** One record that can be chosen. The words carry everything, status included. */
export interface PickerItem {
  readonly id: number;
  readonly title: string;
  readonly details: readonly string[];
}

/**
 * The records a picker offers: one page of a server-side search. A new search or page cancels the
 * request for the old one. Call from an injection context.
 * @param enabled No request is made until the page can use the answer.
 */
export function pickerState<T extends PickerItem>(
  load: (search: string, page: number) => Observable<{ items: T[]; totalCount: number }>,
  enabled: () => boolean,
) {
  const search = signal('');
  const page = signal(1);
  const selectedId = signal<number | null>(null);
  const results = rxResource({
    params: () => (enabled() ? { search: search(), page: page() } : undefined),
    stream: ({ params }) => load(params.search, params.page),
  });
  const items = computed(() => (results.hasValue() ? results.value().items : []));
  /** Kept while another page loads, so that the pager, and the focus on it, stay. */
  const total = linkedSignal<ResourceStatus, number>({
    source: results.status,
    computation: (status, previous) => {
      if (results.hasValue()) {
        return results.value().totalCount;
      }
      return status === 'error' ? 0 : (previous?.value ?? 0);
    },
  });

  // A page that has emptied, as others take its records, moves to the last one.
  effect(() => {
    if (results.hasValue() && !items().length && total() > 0) {
      untracked(() => {
        page.set(Math.ceil(total() / PICKER_PAGE_SIZE));
      });
    }
  });

  return {
    search: search.asReadonly(),
    page,
    items,
    total,
    selectedId,
    /** Only what is on screen counts as chosen. */
    selected: computed(() => items().find((item) => item.id === selectedId()) ?? null),
    loading: results.isLoading,
    failed: computed(() => results.status() === 'error'),
    reload: () => {
      results.reload();
    },
    find: (term: string) => {
      search.set(term);
      page.set(1);
    },
    reset: () => {
      search.set('');
      page.set(1);
      selectedId.set(null);
    },
  };
}

/** A search box and one page of radio buttons. It shows what it is given and reports choices. */
@Component({
  selector: 'app-record-picker',
  imports: [MatButtonModule, MatFormFieldModule, MatInputModule, ReactiveFormsModule],
  templateUrl: './record-picker.html',
  styleUrl: './record-picker.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RecordPicker implements OnInit {
  /** The search in force, so that a picker drawn again says what its results are for. */
  readonly search = input.required<string>();
  readonly searchLabel = input.required<string>();
  readonly legend = input.required<string>();
  readonly emptyMessage = input.required<string>();
  readonly items = input.required<readonly PickerItem[]>();
  readonly selectedId = input.required<number | null>();
  readonly page = input.required<number>();
  readonly total = input.required<number>();
  readonly loading = input(false);
  readonly failed = input(false);
  readonly disabled = input(false);

  protected readonly term = new FormControl('', { nonNullable: true });

  /** What was typed, once typing stops. */
  readonly searched = outputFromObservable(
    this.term.valueChanges.pipe(
      debounceTime(PICKER_DEBOUNCE_MS),
      map((value) => value.trim()),
      distinctUntilChanged(),
    ),
  );
  readonly chosen = output<number>();
  readonly paged = output<number>();
  readonly retry = output();

  ngOnInit(): void {
    this.term.setValue(this.search(), { emitEvent: false });
  }

  /** A button that looks disabled stays focusable, so it still receives clicks and Enter. */
  protected turn(step: -1 | 1): void {
    const page = this.page() + step;
    if (!this.disabled() && !this.loading() && page >= 1 && page <= this.pages()) {
      this.paged.emit(page);
    }
  }

  protected readonly pages = computed(() => Math.ceil(this.total() / PICKER_PAGE_SIZE));
  protected readonly summary = computed(() => {
    if (this.failed()) {
      return '';
    }
    if (this.loading()) {
      return 'Searching…';
    }
    const total = this.total();
    if (!total) {
      return this.emptyMessage();
    }
    const first = (this.page() - 1) * PICKER_PAGE_SIZE + 1;
    const last = first + this.items().length - 1;
    return `${first.toString()}–${last.toString()} of ${total.toLocaleString('en-AU')}`;
  });
}
