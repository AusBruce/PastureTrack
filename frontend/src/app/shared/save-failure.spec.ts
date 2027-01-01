import { HttpErrorResponse } from '@angular/common/http';
import { saveFailureOf } from './save-failure';

const PROBLEM = 'urn:pasturetrack:problem:';

const failure = (status: number, error: unknown = null) =>
  saveFailureOf(new HttpErrorResponse({ status, error }));

describe('saveFailureOf', () => {
  it.each([
    [409, `${PROBLEM}version-conflict`, 'version-conflict'],
    [409, `${PROBLEM}livestock-archived`, 'archived'],
    [409, `${PROBLEM}farm-missing`, 'no-farm'],
    [409, 'about:blank', 'rejected'],
    [503, `${PROBLEM}database-busy`, 'busy'],
    [503, undefined, 'unknown'],
    [404, undefined, 'not-found'],
    [405, undefined, 'unavailable'],
    [400, undefined, 'rejected'],
    [415, undefined, 'rejected'],
    [0, undefined, 'unknown'],
    [500, undefined, 'unknown'],
    [502, undefined, 'unknown'],
    [504, undefined, 'unknown'],
  ])('reads %i %s as %s', (status, type, kind) => {
    expect(failure(status, { type })).toEqual({ kind });
  });

  it('keeps the messages for each field', () => {
    const errors = { name: ['Too long.'], type: ['Choose a type.'] };

    expect(failure(400, { errors })).toEqual({
      kind: 'invalid',
      errors: { name: 'Too long.', type: 'Choose a type.' },
    });
    expect(
      failure(409, {
        type: `${PROBLEM}duplicate-identifier`,
        errors: { identifier: ['In use.'] },
      }),
    ).toEqual({ kind: 'duplicate', errors: { identifier: 'In use.' } });
  });

  it.each([
    [17, 17],
    [null, undefined],
    ['17', undefined],
  ])('takes %s as the device that has the identifier only if it is a key', (sent, kept) => {
    const read = failure(409, { type: `${PROBLEM}duplicate-identifier`, existingDeviceId: sent });

    expect(read).toEqual({ kind: 'duplicate', errors: {}, existingDeviceId: kept });
  });

  it('cannot say whether anything was saved when the failure is not an answer', () => {
    expect(saveFailureOf(new Error('navigation'))).toEqual({ kind: 'unknown' });
  });
});
