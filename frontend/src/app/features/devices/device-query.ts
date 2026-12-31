import { ParamMap, Params } from '@angular/router';
import { DEVICE_PAGE_SIZES, DeviceQuery } from '../../api/devices-api';

export const DEFAULT_QUERY: DeviceQuery = { page: 1, pageSize: 25 };

const MAX_PAGE = 1_000_000;

/** Reads the address. Anything missing or not understood becomes the default. */
export function parseQuery(params: ParamMap): DeviceQuery {
  const whole = (key: string): number => {
    const text = params.get(key) ?? '';
    return /^\d+$/.test(text) ? Number(text) : 0;
  };
  const page = whole('page');
  return {
    page: page >= 1 && page <= MAX_PAGE ? page : DEFAULT_QUERY.page,
    pageSize:
      DEVICE_PAGE_SIZES.find((size) => size === whole('pageSize')) ?? DEFAULT_QUERY.pageSize,
  };
}

const KEYS = Object.keys(DEFAULT_QUERY) as (keyof DeviceQuery)[];

export const sameQuery = (a: DeviceQuery, b: DeviceQuery): boolean =>
  KEYS.every((key) => a[key] === b[key]);

/** The address for a query: defaults are left out. */
export function toParams(query: DeviceQuery): Params {
  return Object.fromEntries(
    KEYS.filter((key) => query[key] !== DEFAULT_QUERY[key]).map((key) => [key, query[key]]),
  );
}

/** Whether the address says something other than what was understood from it. */
export function needsCorrection(params: ParamMap, query: DeviceQuery): boolean {
  return KEYS.some((key) => params.has(key) && params.get(key) !== String(query[key]));
}
