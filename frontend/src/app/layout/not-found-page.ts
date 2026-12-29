import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { PageHeader } from '../shared/page-header';

@Component({
  selector: 'app-not-found-page',
  imports: [MatButtonModule, PageHeader, RouterLink],
  template: `
    <app-page-header
      heading="Page not found"
      description="Error 404. The address does not match a page in PastureTrack."
    />
    <a mat-flat-button routerLink="/dashboard">Return to dashboard</a>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NotFoundPage {}
