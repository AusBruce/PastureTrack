import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  input,
  output,
  viewChild,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatToolbarModule } from '@angular/material/toolbar';
import { ConnectionStatus } from './connection-status';
import { Brand } from './brand';
import { FARM } from './navigation';

@Component({
  selector: 'app-top-toolbar',
  imports: [Brand, ConnectionStatus, MatButtonModule, MatIconModule, MatToolbarModule],
  templateUrl: './top-toolbar.html',
  styleUrl: './top-toolbar.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TopToolbar {
  /** Whether navigation is collapsed behind the menu button. */
  readonly compact = input(false);
  readonly navigationOpen = input(false);
  readonly menuToggled = output();

  protected readonly farm = FARM;

  private readonly menu = viewChild<string, ElementRef<HTMLButtonElement>>('menu', {
    read: ElementRef,
  });

  focusMenuButton(): void {
    this.menu()?.nativeElement.focus();
  }

  menuButtonHasFocus(): boolean {
    const button = this.menu()?.nativeElement;
    return !!button && button === button.ownerDocument.activeElement;
  }
}
