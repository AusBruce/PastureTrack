import { EnvironmentProviders, inject, provideEnvironmentInitializer } from '@angular/core';
import { MatIconRegistry } from '@angular/material/icon';
import { DomSanitizer } from '@angular/platform-browser';

/** Original 24px stroke icons, bundled with the application so that nothing loads from a CDN. */
const ICONS = {
  dashboard:
    '<rect x="4" y="4" width="7" height="7" rx="1.5"/><rect x="13" y="4" width="7" height="7" rx="1.5"/><rect x="4" y="13" width="7" height="7" rx="1.5"/><rect x="13" y="13" width="7" height="7" rx="1.5"/>',
  livestock:
    '<path d="M8 8h8l-1 7a3 3 0 0 1-6 0z"/><path d="M8 9C5 9 4 7 4 5c2 0 3 2 5 3M16 9c3 0 4-2 4-4-2 0-3 2-5 3"/><path d="M10.5 15h.01M13.5 15h.01"/>',
  devices:
    '<circle cx="12" cy="12" r="2"/><path d="M8.5 8.5a5 5 0 0 0 0 7M15.5 8.5a5 5 0 0 1 0 7M5.6 5.6a9 9 0 0 0 0 12.8M18.4 5.6a9 9 0 0 1 0 12.8"/>',
  map: '<path d="M9 5 4 7v12l5-2 6 2 5-2V5l-5 2z"/><path d="M9 5v12M15 7v12"/>',
  paddocks: '<path d="m12 4 8 4-8 4-8-4z"/><path d="m4 12 8 4 8-4M4 16l8 4 8-4"/>',
  alerts: '<path d="M6 16v-5a6 6 0 0 1 12 0v5l1.5 2h-15z"/><path d="M10 20.5a2 2 0 0 0 4 0"/>',
  farm: '<path d="M4 20V10l8-6 8 6v10z"/><path d="M9 20v-6h6v6M9 14l6 6M15 14l-6 6"/>',
  settings:
    '<path d="M4 7h9M17 7h3M4 17h3M11 17h9"/><circle cx="15" cy="7" r="2"/><circle cx="9" cy="17" r="2"/>',
  menu: '<path d="M4 7h16M4 12h16M4 17h16"/>',
  close: '<path d="m6 6 12 12M18 6 6 18"/>',
  offline: '<circle cx="12" cy="12" r="8"/><path d="m6.5 6.5 11 11"/>',
  battery: '<rect x="3" y="8" width="16" height="8" rx="2"/><path d="M22 11v2M6.5 11v2"/>',
  simulated: '<circle cx="12" cy="12" r="8"/><path d="M12 11v5M12 8h.01"/>',
} as const;

export type IconName = keyof typeof ICONS;

export function provideAppIcons(): EnvironmentProviders {
  return provideEnvironmentInitializer(() => {
    const registry = inject(MatIconRegistry);
    const sanitizer = inject(DomSanitizer);

    for (const [name, body] of Object.entries(ICONS)) {
      const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${body}</svg>`;
      // Safe to trust: the markup is a constant in this file, never user input.
      registry.addSvgIconLiteral(name, sanitizer.bypassSecurityTrustHtml(svg));
    }
  });
}
