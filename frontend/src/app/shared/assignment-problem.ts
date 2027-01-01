import {
  afterRenderEffect,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  input,
  output,
  viewChild,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { AssignmentFailure } from './assignment-failure';

/** What went wrong with an assignment command, in words, taking focus when it appears. */
@Component({
  selector: 'app-assignment-problem',
  imports: [MatButtonModule, RouterLink],
  template: `
    <div #panel class="panel problem" tabindex="-1" role="alert">
      @if (saved()) {
        <p>The server did not confirm, but the change appears to have been saved.</p>
      } @else {
        @switch (failure().kind) {
          @case ('animal-assigned') {
            <p>This animal now has a collar. Nothing was saved.</p>
          }
          @case ('device-assigned') {
            @if (wearer(); as wearer) {
              <p>
                That collar is now on
                <a [routerLink]="['/livestock', wearer.id]">{{ wearer.identifier }}</a>. Nothing was
                saved. Remove it from that animal first.
              </p>
            } @else {
              <p>That collar is now on an animal. Nothing was saved.</p>
            }
          }
          @case ('changed') {
            <p>This animal’s collar was changed by someone else. Nothing was saved.</p>
          }
          @case ('ended') {
            <p>This collar had already been removed. Nothing was saved.</p>
          }
          @case ('time') {
            <p>
              The assignment history is ahead of the server’s clock. Nothing was saved. Try again
              shortly.
            </p>
          }
          @case ('archived') {
            <p>This animal has been archived and cannot be given a collar. Nothing was saved.</p>
          }
          @case ('not-found') {
            <p>The animal, collar or assignment no longer exists. Nothing was saved.</p>
          }
          @case ('busy') {
            <p>The system is busy. Nothing was saved. Try again.</p>
          }
          @case ('unavailable') {
            <p>Changing collar assignments is not available on this server. Nothing was saved.</p>
          }
          @case ('unknown') {
            <p>
              The server did not confirm the change, so it may already have been saved. Check what
              is shown here before trying again.
            </p>
          }
          @default {
            <p>The server could not accept this change. Nothing was saved.</p>
          }
        }
      }
      <button
        matButton="outlined"
        type="button"
        [disabled]="checking()"
        disabledInteractive
        (click)="reviewAgain()"
      >
        {{ checking() ? 'Checking…' : 'Review again' }}
      </button>
    </div>
  `,
  styleUrl: './form-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AssignmentProblem {
  readonly failure = input.required<AssignmentFailure>();
  /** Set when a re-read shows that an unconfirmed change took effect. */
  readonly saved = input(false);
  /** While the current records are being read again. */
  readonly checking = input(false);
  readonly review = output();

  private readonly panel = viewChild.required<ElementRef<HTMLElement>>('panel');

  constructor() {
    afterRenderEffect(() => {
      this.failure();
      this.panel().nativeElement.focus();
    });
  }

  /** The button stays focusable while it looks disabled, so a click has to be refused here. */
  protected reviewAgain(): void {
    if (!this.checking()) {
      this.review.emit();
    }
  }

  protected wearer() {
    const failure = this.failure();
    return failure.kind === 'device-assigned' ? failure.wearer : undefined;
  }
}
