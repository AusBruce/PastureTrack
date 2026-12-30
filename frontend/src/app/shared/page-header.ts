import { ChangeDetectionStrategy, Component, input } from '@angular/core';

@Component({
  selector: 'app-page-header',
  template: `
    <h1>{{ heading() }}</h1>
    <p>{{ description() }}</p>
  `,
  styles: `
    :host {
      display: block;
      margin-bottom: var(--pt-space-6);
    }
    h1 {
      margin: 0 0 var(--pt-space-1);
      font: var(--pt-font-page-title);
    }
    p {
      margin: 0;
      color: var(--pt-text-secondary);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PageHeader {
  readonly heading = input.required<string>();
  readonly description = input.required<string>();
}
