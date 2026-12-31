import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DeviceListItem } from '../../api/devices-api';
import { CollarStatusBadge } from '../../shared/collar-status-badge';
import { FarmTimePipe } from '../../shared/farm-time';
import { BatteryLevel } from './battery-level';

/** The same page of collars for a narrow screen. */
@Component({
  selector: 'app-device-cards',
  imports: [BatteryLevel, CollarStatusBadge, FarmTimePipe, RouterLink],
  template: `
    <ul aria-label="Devices">
      @for (device of devices(); track device.id) {
        <li>
          <h2>
            <a [routerLink]="['/devices', device.id]" queryParamsHandling="preserve">{{
              device.identifier
            }}</a>
          </h2>
          @if (device.label) {
            <p class="label">{{ device.label }}</p>
          }
          <dl>
            <dt>Assigned animal</dt>
            <dd>
              @if (device.livestock; as animal) {
                <a [routerLink]="['/livestock', animal.id]">{{ animal.identifier }}</a>
              } @else {
                Unassigned
              }
            </dd>
            <dt>Battery level</dt>
            <dd>
              <app-battery-level [percent]="device.batteryPercent" [low]="device.isLowBattery" />
            </dd>
            <dt>Connectivity</dt>
            <dd><app-collar-status-badge [status]="device.connectivity" /></dd>
            <dt>Last telemetry</dt>
            <dd>
              @if (device.lastReceivedAt; as received) {
                <time [attr.datetime]="received">{{ received | farmTime: timeZone() }}</time>
              } @else {
                Never received
              }
            </dd>
          </dl>
        </li>
      }
    </ul>
  `,
  styles: `
    ul {
      display: grid;
      gap: var(--pt-space-3);
      margin: 0;
      padding: 0;
      list-style: none;
    }
    li {
      padding: var(--pt-space-4);
      border: 1px solid var(--pt-border);
      border-radius: var(--pt-radius-card);
      background: var(--pt-surface);
    }
    h2 {
      margin: 0 0 var(--pt-space-2);
      font: var(--pt-font-section-title);
    }
    .label {
      margin: 0 0 var(--pt-space-2);
      color: var(--pt-text-secondary);
      overflow-wrap: anywhere;
    }
    a {
      display: inline-block;
      padding-block: var(--pt-space-2);
      color: var(--pt-secondary);
      overflow-wrap: anywhere;
    }
    dl {
      display: grid;
      grid-template-columns: auto minmax(0, 1fr);
      align-items: center;
      gap: var(--pt-space-1) var(--pt-space-3);
      margin: 0;
    }
    dt {
      color: var(--pt-text-secondary);
    }
    dd {
      margin: 0;
      overflow-wrap: anywhere;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DeviceCards {
  readonly devices = input.required<readonly DeviceListItem[]>();
  readonly timeZone = input.required<string>();
}
