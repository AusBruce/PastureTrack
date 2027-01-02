import { existsSync } from 'node:fs';
import { join, resolve } from 'node:path';

const repository = resolve(__dirname, '../../..');

export const API_PROJECT = join(repository, 'backend/src/PastureTrack.Api');
export const API_ASSEMBLY = join(API_PROJECT, 'bin/Release/net10.0/PastureTrack.Api.dll');
export const WEB_ROOT = join(repository, 'frontend/dist/pasturetrack/browser');

/** The journeys test what was built; they never build it themselves. */
export function requireBuilds(): void {
  const missing = [API_ASSEMBLY, join(WEB_ROOT, 'index.html')].filter((path) => !existsSync(path));
  if (missing.length) {
    throw new Error(`Build first (scripts/e2e.sh does): missing ${missing.join(' and ')}.`);
  }
}
