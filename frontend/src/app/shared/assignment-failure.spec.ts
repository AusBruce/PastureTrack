import { HttpErrorResponse } from '@angular/common/http';
import { assignmentFailureOf } from './assignment-failure';

const refusal = (status: number, type?: string, extra: object = {}) =>
  new HttpErrorResponse({
    status,
    error: type ? { type: `urn:pasturetrack:problem:${type}`, ...extra } : extra,
  });

describe('assignmentFailureOf', () => {
  it.each([
    [409, 'animal-already-assigned', 'animal-assigned'],
    [409, 'assignment-changed', 'changed'],
    [409, 'assignment-ended', 'ended'],
    [409, 'assignment-time-conflict', 'time'],
    [409, 'livestock-archived', 'archived'],
    [404, 'livestock-not-found', 'not-found'],
    [404, 'device-not-found', 'not-found'],
    [404, 'assignment-not-found', 'not-found'],
    [503, 'database-busy', 'busy'],
    // Where writes are not allowed, the address is unknown and the problem has no type.
    [404, undefined, 'unavailable'],
    [403, undefined, 'unavailable'],
    [400, undefined, 'rejected'],
    [415, undefined, 'rejected'],
    [503, undefined, 'unknown'],
    [500, undefined, 'unknown'],
    [0, undefined, 'unknown'],
  ])('reads %i %s as %s', (status, type, kind) => {
    expect(assignmentFailureOf(refusal(status, type))).toEqual({ kind });
  });

  it('names the animal that has the collar', () => {
    const wearer = { id: 9, identifier: 'LV-0009' };

    expect(assignmentFailureOf(refusal(409, 'device-already-assigned', { wearer }))).toEqual({
      kind: 'device-assigned',
      wearer,
    });
  });

  it('cannot tell what happened when there was no answer to read', () => {
    expect(assignmentFailureOf(new Error('x'))).toEqual({ kind: 'unknown' });
  });
});
