import { ParamMap, Params } from '@angular/router';
import {
  ALERT_PAGE_SIZES,
  ALERT_STATUS_FILTERS,
  ALERT_TYPES,
  AlertQuery,
} from '../../api/alerts-api';

export const DEFAULT_QUERY: AlertQuery = { page: 1, pageSize: 25, type: '', status: '' };

const MAX_PAGE = 1_000_000;

/** Reads the address. Anything missing or not understood becomes the default. */
export function parseQuery(params: ParamMap): AlertQuery {
  const whole = (key: string): number => {
    const text = params.get(key) ?? '';
    return /^\d+$/.test(text) ? Number(text) : 0;
  };
  const page = whole('page');
  return {
    page: page >= 1 && page <= MAX_PAGE ? page : DEFAULT_QUERY.page,
    pageSize: ALERT_PAGE_SIZES.find((size) => size === whole('pageSize')) ?? DEFAULT_QUERY.pageSize,
    type: ALERT_TYPES.find((type) => type === params.get('type')) ?? '',
    status: ALERT_STATUS_FILTERS.find((status) => status === params.get('status')) ?? '',
  };
}

const KEYS = Object.keys(DEFAULT_QUERY) as (keyof AlertQuery)[];

export const sameQuery = (a: AlertQuery, b: AlertQuery): boolean =>
  KEYS.every((key) => a[key] === b[key]);

/** The address for a query: defaults are left out. */
export function toParams(query: AlertQuery): Params {
  return Object.fromEntries(
    KEYS.filter((key) => query[key] !== DEFAULT_QUERY[key]).map((key) => [key, query[key]]),
  );
}

/** Whether the address says something other than what was understood from it. */
export function needsCorrection(params: ParamMap, query: AlertQuery): boolean {
  return KEYS.some((key) => params.has(key) && params.get(key) !== String(query[key]));
}
