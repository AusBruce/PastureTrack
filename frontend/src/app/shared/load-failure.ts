/** Why one record could not be shown. */
export type Failure = 'not-found' | 'unreachable' | 'server';

/** No answer at all, or a gateway saying that it got none. */
const UNREACHABLE = [0, 502, 503, 504];

export function failureOf(status: number | undefined): Failure {
  const code = status ?? 0;
  if (code === 404) {
    return 'not-found';
  }
  return UNREACHABLE.includes(code) ? 'unreachable' : 'server';
}

/** The key in an address, or null when it cannot be a record's. */
export function recordKey(text: string | null): number | null {
  const key = /^\d+$/.test(text ?? '') ? Number(text) : 0;
  return Number.isSafeInteger(key) && key > 0 ? key : null;
}
