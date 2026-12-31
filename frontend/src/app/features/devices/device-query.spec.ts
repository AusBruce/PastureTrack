import { convertToParamMap, Params } from '@angular/router';
import { DEFAULT_QUERY, needsCorrection, parseQuery, toParams } from './device-query';

const parse = (params: Params) => parseQuery(convertToParamMap(params));

describe('device query in the address', () => {
  it('is the first page when the address says nothing', () => {
    expect(parse({})).toEqual(DEFAULT_QUERY);
    expect(toParams(DEFAULT_QUERY)).toEqual({});
  });

  it('survives a round trip', () => {
    expect(toParams(parse({ page: '3', pageSize: '50' }))).toEqual({ page: 3, pageSize: 50 });
  });

  it.each(['0', '-1', '1.5', 'x', '1000001'])('replaces the page %s with the first', (page) => {
    expect(parse({ page }).page).toBe(1);
    expect(needsCorrection(convertToParamMap({ page }), parse({ page }))).toBe(true);
  });

  it('accepts only the offered page sizes', () => {
    expect(parse({ pageSize: '33' }).pageSize).toBe(25);
  });
});
