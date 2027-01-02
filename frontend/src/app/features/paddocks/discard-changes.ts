import { MatDialog } from '@angular/material/dialog';
import { map, Observable } from 'rxjs';
import { ConfirmData, ConfirmDialog } from '../../shared/confirm-dialog';

/** True only if the reader chooses to lose what they have drawn or typed. */
export function discardChanges(dialog: MatDialog): Observable<boolean> {
  const data: ConfirmData = {
    title: 'Leave without saving?',
    lines: ['Your changes to this paddock have not been saved.'],
    confirm: 'Leave without saving',
    cancel: 'Keep editing',
  };
  return dialog
    .open<ConfirmDialog, ConfirmData, boolean>(ConfirmDialog, { data })
    .afterClosed()
    .pipe(map((leave) => leave === true));
}
