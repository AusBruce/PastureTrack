import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ApplicationShell } from './layout/application-shell';

@Component({
  selector: 'app-root',
  imports: [ApplicationShell],
  template: '<app-application-shell />',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {}
