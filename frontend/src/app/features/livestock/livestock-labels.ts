import { CollarStatus, LivestockListItem } from '../../api/livestock-api';

export const COLLAR_STATUS_LABELS: Record<CollarStatus, string> = {
  Online: 'Online',
  Offline: 'Offline',
  AwaitingFirstSignal: 'Awaiting first signal',
  Unassigned: 'No collar assigned',
};

/** Missing values are said, never left blank (AC-005.3). */
export const nameOf = (animal: LivestockListItem): string => animal.name ?? 'Name unavailable';

export const paddockOf = (animal: LivestockListItem): string =>
  animal.paddockName ?? 'Unassigned paddock';

export const alertsOf = ({ activeAlertCount: count }: LivestockListItem): string =>
  count === 0 ? 'None' : `${count.toString()} active`;
