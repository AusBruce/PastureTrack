import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';

export interface ConfirmData {
  readonly title: string;
  readonly lines: readonly string[];
  readonly confirm: string;
  readonly cancel?: string;
}

/** Asks before something that cannot simply be undone. Closes with true only when confirmed. */
@Component({
  selector: 'app-confirm-dialog',
  imports: [MatButtonModule, MatDialogModule],
  template: `
    <h2 mat-dialog-title>{{ data.title }}</h2>
    <mat-dialog-content>
      @for (line of data.lines; track $index) {
        <p>{{ line }}</p>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton="outlined" type="button" cdkFocusInitial [mat-dialog-close]="false">
        {{ data.cancel ?? 'Cancel' }}
      </button>
      <button matButton="filled" type="button" [mat-dialog-close]="true">{{ data.confirm }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    h2,
    mat-dialog-content {
      overflow-wrap: anywhere;
    }
    mat-dialog-actions {
      flex-wrap: wrap;
      gap: var(--pt-space-2);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConfirmDialog {
  protected readonly data = inject<ConfirmData>(MAT_DIALOG_DATA);
}
