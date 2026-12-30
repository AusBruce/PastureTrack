import { ParamMap, Params } from '@angular/router';
import {
  ALERT_STATES,
  COLLAR_STATUSES,
  LIVESTOCK_SORTS,
  LIVESTOCK_TYPES,
  LivestockQuery,
  PAGE_SIZES,
} from '../../api/livestock-api';

export const DEFAULT_QUERY: LivestockQuery = {
  search: '',
  paddockId: null,
  type: '',
  collarStatus: '',
  alertState: '',
  sort: 'identifier',
  page: 1,
  pageSize: 25,
};

const SEARCH_MAX_LENGTH = 100;
const MAX_PAGE = 1_000_000;

/** Reads the address. Anything missing or not understood becomes the default. */
export function parseQuery(params: ParamMap): LivestockQuery {
  const oneOf = <T extends string>(key: string, options: readonly T[]): T | undefined => {
    const text = params.get(key)?.toLowerCase();
    return options.find((option) => option.toLowerCase() === text);
  };
  const positive = (key: string, maximum = Number.MAX_SAFE_INTEGER): number | undefined => {
    const text = params.get(key) ?? '';
    const value = /^\d+$/.test(text) ? Number(text) : 0;
    return value >= 1 && value <= maximum ? value : undefined;
  };

  return {
    search: (params.get('search') ?? '').trim().slice(0, SEARCH_MAX_LENGTH),
    paddockId: positive('paddockId') ?? null,
    type: oneOf('type', LIVESTOCK_TYPES) ?? '',
    collarStatus: oneOf('collarStatus', COLLAR_STATUSES) ?? '',
    alertState: oneOf('alertState', ALERT_STATES) ?? '',
    sort: oneOf('sort', LIVESTOCK_SORTS) ?? DEFAULT_QUERY.sort,
    page: positive('page', MAX_PAGE) ?? 1,
    pageSize: PAGE_SIZES.find((size) => size === positive('pageSize')) ?? DEFAULT_QUERY.pageSize,
  };
}

const KEYS = Object.keys(DEFAULT_QUERY) as (keyof LivestockQuery)[];

export const sameQuery = (a: LivestockQuery, b: LivestockQuery): boolean =>
  KEYS.every((key) => a[key] === b[key]);

/** The address for a query: defaults are left out. */
export function toParams(query: LivestockQuery): Params {
  return Object.fromEntries(
    KEYS.filter((key) => query[key] !== DEFAULT_QUERY[key]).map((key) => [key, query[key]]),
  );
}

/** Whether the address says something other than what was understood from it. */
export function needsCorrection(params: ParamMap, query: LivestockQuery): boolean {
  return KEYS.some((key) => params.has(key) && params.get(key) !== String(query[key]));
}

export const activeFilterCount = (query: LivestockQuery): number =>
  [query.search, query.paddockId, query.type, query.collarStatus, query.alertState].filter(
    (value) => value !== '' && value !== null,
  ).length;
