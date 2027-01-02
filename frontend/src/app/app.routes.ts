import { Routes } from '@angular/router';
import { unsavedChangesGuard } from './shared/unsaved-changes';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  {
    path: 'dashboard',
    title: 'Farm overview',
    loadComponent: () => import('./features/dashboard/dashboard-page').then((m) => m.DashboardPage),
  },
  {
    path: 'livestock',
    title: 'Livestock',
    loadComponent: () => import('./features/livestock/livestock-page').then((m) => m.LivestockPage),
  },
  {
    path: 'livestock/new',
    title: 'Register animal',
    loadComponent: () =>
      import('./features/livestock/livestock-register-page').then((m) => m.LivestockRegisterPage),
  },
  {
    path: 'livestock/:id/edit',
    title: 'Edit animal',
    loadComponent: () =>
      import('./features/livestock/livestock-edit-page').then((m) => m.LivestockEditPage),
  },
  ...(['assign', 'replace'] as const).map((mode) => ({
    path: `livestock/:id/collar/${mode}`,
    title: mode === 'assign' ? 'Assign collar' : 'Replace collar',
    data: { mode },
    loadComponent: () =>
      import('./features/livestock/livestock-collar-page').then((m) => m.LivestockCollarPage),
  })),
  {
    path: 'livestock/:id/collar/remove',
    title: 'Remove collar',
    loadComponent: () =>
      import('./features/livestock/livestock-collar-remove-page').then(
        (m) => m.LivestockCollarRemovePage,
      ),
  },
  {
    path: 'livestock/:id/history',
    title: 'Collar history',
    loadComponent: () =>
      import('./features/livestock/livestock-history-page').then((m) => m.LivestockHistoryPage),
  },
  {
    path: 'livestock/:id/movements',
    title: 'Movement history',
    loadComponent: () =>
      import('./features/livestock/livestock-movements-page').then((m) => m.LivestockMovementsPage),
  },
  {
    path: 'livestock/:id',
    title: 'Livestock detail',
    loadComponent: () =>
      import('./features/livestock/livestock-detail-page').then((m) => m.LivestockDetailPage),
  },
  {
    path: 'devices',
    title: 'Devices',
    loadComponent: () => import('./features/devices/devices-page').then((m) => m.DevicesPage),
  },
  {
    path: 'devices/new',
    title: 'Register device',
    loadComponent: () =>
      import('./features/devices/device-register-page').then((m) => m.DeviceRegisterPage),
  },
  {
    path: 'devices/:id/edit',
    title: 'Edit device',
    loadComponent: () =>
      import('./features/devices/device-edit-page').then((m) => m.DeviceEditPage),
  },
  {
    path: 'devices/:id/assign',
    title: 'Assign to an animal',
    loadComponent: () =>
      import('./features/devices/device-assign-page').then((m) => m.DeviceAssignPage),
  },
  {
    path: 'devices/:id/unassign',
    title: 'Remove from animal',
    loadComponent: () =>
      import('./features/devices/device-unassign-page').then((m) => m.DeviceUnassignPage),
  },
  {
    path: 'devices/:id/history',
    title: 'Assignment history',
    loadComponent: () =>
      import('./features/devices/device-history-page').then((m) => m.DeviceHistoryPage),
  },
  {
    path: 'devices/:id',
    title: 'Device detail',
    loadComponent: () =>
      import('./features/devices/device-detail-page').then((m) => m.DeviceDetailPage),
  },
  {
    path: 'map',
    title: 'Farm map',
    loadComponent: () => import('./features/map/map-page').then((m) => m.MapPage),
  },
  {
    path: 'paddocks',
    title: 'Paddocks',
    loadComponent: () => import('./features/paddocks/paddocks-page').then((m) => m.PaddocksPage),
  },
  {
    path: 'paddocks/new',
    title: 'New paddock',
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () =>
      import('./features/paddocks/paddock-new-page').then((m) => m.PaddockNewPage),
  },
  {
    path: 'paddocks/assign',
    title: 'Assign animals',
    loadComponent: () =>
      import('./features/paddocks/paddock-assign-page').then((m) => m.PaddockAssignPage),
  },
  {
    path: 'paddocks/:id/edit',
    title: 'Edit paddock',
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () =>
      import('./features/paddocks/paddock-edit-page').then((m) => m.PaddockEditPage),
  },
  {
    path: 'paddocks/:id',
    title: 'Paddock detail',
    loadComponent: () =>
      import('./features/paddocks/paddock-detail-page').then((m) => m.PaddockDetailPage),
  },
  {
    path: 'alerts',
    title: 'Alerts',
    loadComponent: () => import('./features/alerts/alerts-page').then((m) => m.AlertsPage),
  },
  {
    path: 'settings',
    title: 'Settings',
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () => import('./features/settings/settings-page').then((m) => m.SettingsPage),
  },
  {
    path: '**',
    title: 'Page not found',
    loadComponent: () => import('./layout/not-found-page').then((m) => m.NotFoundPage),
  },
];
