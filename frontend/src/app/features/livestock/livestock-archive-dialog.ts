import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  Signal,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { catchError, EMPTY, exhaustMap, Subject, tap } from 'rxjs';
import { LivestockApi, LivestockDetail } from '../../api/livestock-api';
import { AssignmentFailure, assignmentFailureOf } from '../../shared/assignment-failure';
import { saveFailureOf } from '../../shared/save-failure';

export interface ArchiveDialogData {
  /** What the user is asked to confirm. The request is built from this and nothing newer. */
  readonly animal: LivestockDetail;
  /** The record as the page holds it now, to recognise a change whose answer was lost. */
  readonly latest: Signal<LivestockDetail | undefined>;
  readonly checking: Signal<boolean>;
  /** Reads the record again. */
  readonly failed: () => void;
}

/** Absent when the dialog was dismissed. */
export type ArchiveDialogResult = 'archived';

/** A stale version and a changed assignment both mean that what was confirmed is out of date. */
const failureKindOf = (error: unknown): AssignmentFailure['kind'] =>
  saveFailureOf(error).kind === 'version-conflict' ? 'changed' : assignmentFailureOf(error).kind;

/** Confirms that one animal is to be archived, and sends it once. */
@Component({
  selector: 'app-livestock-archive-dialog',
  imports: [MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>Archive {{ animal.identifier }}?</h2>
    <mat-dialog-content>
      @if (failure(); as failure) {
        <div #problem class="problem" tabindex="-1" role="alert">
          @if (appearsSaved()) {
            <p>The server did not confirm, but the animal appears to have been archived.</p>
          } @else {
            @switch (failure) {
              @case ('changed') {
                <p>
                  This animal, its collar or its paddock was changed by someone else. Nothing was
                  saved.
                </p>
              }
              @case ('time') {
                <p>
                  The assignment history is ahead of the server’s clock. Nothing was saved. Try
                  again shortly.
                </p>
              }
              @case ('busy') {
                <p>The system is busy. Nothing was saved. Try again.</p>
              }
              @case ('unavailable') {
                <p>Archiving is not available on this server. Nothing was saved.</p>
              }
              @case ('unknown') {
                <p>
                  The server did not confirm the change, so the animal may already have been
                  archived.
                </p>
              }
              @default {
                <p>The server could not accept this. Nothing was saved.</p>
              }
            }
            <p>Close this and check the record before trying again.</p>
          }
        </div>
      } @else {
        <p>{{ animal.name ?? 'Name unavailable' }} · {{ animal.type }}</p>
        <ul>
          <li>It leaves the livestock list and the farm totals.</li>
          @if (animal.collar; as collar) {
            <li>Collar {{ collar.identifier }} is removed and can be used again.</li>
          }
          @if (animal.paddock; as paddock) {
            <li>Its assignment to {{ paddock.name }} ends.</li>
          }
          <li>
            Active alerts about the animal are resolved. Battery and offline alerts stay with the
            collar.
          </li>
          <li>Its history is kept. An archived animal cannot be restored.</li>
        </ul>
      }
      <p class="pt-visually-hidden" role="status">{{ submitting() ? 'Archiving.' : '' }}</p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button
        matButton="outlined"
        type="button"
        cdkFocusInitial
        [disabled]="submitting() || (!!failure() && data.checking())"
        disabledInteractive
        (click)="close()"
      >
        {{ failure() ? (data.checking() ? 'Checking…' : 'Close') : 'Cancel' }}
      </button>
      @if (!failure()) {
        <button
          matButton="filled"
          type="button"
          [disabled]="submitting()"
          disabledInteractive
          (click)="confirm()"
        >
          {{ submitting() ? 'Archiving…' : 'Archive animal' }}
        </button>
      }
    </mat-dialog-actions>
  `,
  styles: `
    h2,
    mat-dialog-content {
      overflow-wrap: anywhere;
    }
    ul {
      margin: 0;
      padding-left: var(--pt-space-5);
    }
    .problem {
      padding-left: var(--pt-space-3);
      border-left: 4px solid var(--pt-warning-strong);
    }
    mat-dialog-actions {
      flex-wrap: wrap;
      gap: var(--pt-space-2);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LivestockArchiveDialog {
  private readonly api = inject(LivestockApi);
  private readonly dialog =
    inject<MatDialogRef<LivestockArchiveDialog, ArchiveDialogResult>>(MatDialogRef);
  private readonly injector = inject(Injector);
  private readonly problem = viewChild<ElementRef<HTMLElement>>('problem');

  protected readonly data = inject<ArchiveDialogData>(MAT_DIALOG_DATA);
  protected readonly animal = this.data.animal;

  protected readonly submitting = signal(false);
  protected readonly failure = signal<AssignmentFailure['kind'] | null>(null);
  protected readonly appearsSaved = computed(
    () => this.failure() === 'unknown' && !this.data.checking() && !!this.data.latest()?.archivedAt,
  );

  private readonly confirmed = new Subject<void>();

  constructor() {
    this.confirmed
      .pipe(
        exhaustMap(() =>
          this.api
            .archive(this.animal.id, {
              version: this.animal.version,
              expectedAssignmentId: this.animal.collar?.assignmentId ?? null,
              expectedPaddockId: this.animal.paddock?.id ?? null,
            })
            .pipe(
              tap(() => {
                this.dialog.close('archived');
              }),
              catchError((error: unknown) => {
                this.fail(failureKindOf(error));
                return EMPTY;
              }),
            ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe();
  }

  protected confirm(): void {
    // A disabled button that stays focusable still receives clicks and Enter.
    if (this.submitting() || this.failure()) {
      return;
    }
    this.submitting.set(true);
    // Neither Escape nor the backdrop can hide a request whose outcome is not yet known.
    this.dialog.disableClose = true;
    this.confirmed.next();
  }

  protected close(): void {
    // As the button shows: not while sending, nor while "Checking…". Escape still leaves then.
    if (!this.submitting() && !(this.failure() && this.data.checking())) {
      this.dialog.close();
    }
  }

  private fail(kind: AssignmentFailure['kind']): void {
    this.failure.set(kind);
    this.submitting.set(false);
    this.dialog.disableClose = false;
    this.data.failed();
    afterNextRender(
      () => {
        this.problem()?.nativeElement.focus();
      },
      { injector: this.injector },
    );
  }
}
