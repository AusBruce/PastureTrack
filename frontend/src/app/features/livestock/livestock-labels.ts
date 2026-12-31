import { LivestockListItem } from '../../api/livestock-api';

/** Missing values are said, never left blank (AC-005.3). */
export const nameOf = (animal: LivestockListItem): string => animal.name ?? 'Name unavailable';

export const paddockOf = (animal: LivestockListItem): string =>
  animal.paddockName ?? 'Unassigned paddock';

export const alertsOf = ({ activeAlertCount: count }: LivestockListItem): string =>
  count === 0 ? 'None' : `${count.toString()} active`;
