import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DeviceListItem } from '../../api/devices-api';
import { CollarStatusBadge } from '../../shared/collar-status-badge';
import { FarmTimePipe } from '../../shared/farm-time';
import { BatteryLevel } from './battery-level';

/** One page of collars as the server ordered it. */
@Component({
  selector: 'app-device-table',
  imports: [BatteryLevel, CollarStatusBadge, FarmTimePipe, RouterLink],
  template: `
    <table>
      <caption class="pt-visually-hidden">
        Devices
      </caption>
      <thead>
        <tr>
          <th scope="col">Device ID</th>
          <th scope="col">Assigned animal</th>
          <th scope="col">Battery level</th>
          <th scope="col">Connectivity</th>
          <th scope="col">Last telemetry</th>
        </tr>
      </thead>
      <tbody>
        @for (device of devices(); track device.id) {
          <tr>
            <th scope="row">
              <a [routerLink]="['/devices', device.id]" queryParamsHandling="preserve">{{
                device.identifier
              }}</a>
              @if (device.label) {
                <span class="label">{{ device.label }}</span>
              }
            </th>
            <td>
              <!-- No query parameters: this list's page is not the livestock list's. -->
              @if (device.livestock; as animal) {
                <a [routerLink]="['/livestock', animal.id]">{{ animal.identifier }}</a>
              } @else {
                <span class="missing">Unassigned</span>
              }
            </td>
            <td>
              <app-battery-level [percent]="device.batteryPercent" [low]="device.isLowBattery" />
            </td>
            <td><app-collar-status-badge [status]="device.connectivity" /></td>
            <td [class.missing]="!device.lastReceivedAt">
              @if (device.lastReceivedAt; as received) {
                <time [attr.datetime]="received">{{ received | farmTime: timeZone() }}</time>
              } @else {
                Never received
              }
            </td>
          </tr>
        }
      </tbody>
    </table>
  `,
  styles: `
    table {
      width: 100%;
      border-collapse: collapse;
    }
    th,
    td {
      padding: var(--pt-space-3);
      border-bottom: 1px solid var(--pt-border);
      text-align: left;
      overflow-wrap: anywhere;
    }
    thead th {
      color: var(--pt-text-secondary);
      font: var(--pt-font-metric-label);
    }
    tbody th {
      font-weight: 600;
    }
    a {
      display: inline-block;
      padding-block: var(--pt-space-1);
      color: var(--pt-secondary);
    }
    .label {
      display: block;
      /* A long label wraps instead of taking width from the other columns. */
      max-width: 16rem;
      color: var(--pt-text-secondary);
      font-weight: 400;
    }
    .missing {
      color: var(--pt-text-secondary);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DeviceTable {
  readonly devices = input.required<readonly DeviceListItem[]>();
  readonly timeZone = input.required<string>();
}
