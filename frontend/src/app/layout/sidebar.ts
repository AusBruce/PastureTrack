import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { Brand } from './brand';
import { FARM, NAVIGATION_ITEMS } from './navigation';

@Component({
  selector: 'app-sidebar',
  imports: [Brand, MatButtonModule, MatIconModule, MatListModule, RouterLink, RouterLinkActive],
  templateUrl: './sidebar.html',
  styleUrl: './sidebar.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Sidebar {
  /** Whether the sidebar is shown as an overlay drawer. */
  readonly compact = input(false);
  readonly closeRequested = output();
  readonly itemSelected = output();

  protected readonly items = NAVIGATION_ITEMS;
  protected readonly farm = FARM;
}
