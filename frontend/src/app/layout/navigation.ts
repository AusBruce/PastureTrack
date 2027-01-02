import { IconName } from '../core/icons';

export interface NavigationItem {
  readonly label: string;
  readonly path: string;
  readonly icon: IconName;
}

export const NAVIGATION_ITEMS: readonly NavigationItem[] = [
  { label: 'Dashboard', path: '/dashboard', icon: 'dashboard' },
  { label: 'Livestock', path: '/livestock', icon: 'livestock' },
  { label: 'Devices', path: '/devices', icon: 'devices' },
  { label: 'Farm Map', path: '/map', icon: 'map' },
  { label: 'Paddocks', path: '/paddocks', icon: 'paddocks' },
  { label: 'Alerts', path: '/alerts', icon: 'alerts' },
  { label: 'Settings', path: '/settings', icon: 'settings' },
];

export const FARM = { name: 'Willow Creek Farm', location: 'Victoria, AU' } as const;
