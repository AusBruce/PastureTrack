import { convertToParamMap, Params } from '@angular/router';
import { DEFAULT_QUERY, needsCorrection, parseQuery, toParams } from './livestock-query';

const parse = (params: Params) => parseQuery(convertToParamMap(params));

describe('livestock query in the address', () => {
  it('is all defaults when the address says nothing', () => {
    expect(parse({})).toEqual(DEFAULT_QUERY);
    expect(toParams(DEFAULT_QUERY)).toEqual({});
  });

  it('survives a round trip', () => {
    const params = {
      search: 'CT',
      paddockId: 3,
      type: 'Cattle',
      collarStatus: 'Online',
      alertState: 'Active',
      sort: '-name',
      page: 2,
      pageSize: 50,
    };
    const asText = Object.fromEntries(Object.entries(params).map(([k, v]) => [k, String(v)]));

    expect(toParams(parse(asText))).toEqual(params);
  });

  it.each([
    { paddockId: '0' },
    { paddockId: 'north' },
    { type: 'Goat' },
    { collarStatus: 'Lost' },
    { alertState: 'Open' },
    { sort: 'type' },
    { page: '-1' },
    { page: '1.5' },
    { page: '1000001' },
    { pageSize: '30' },
  ])('ignores %o and asks for the address to be corrected', (params) => {
    const map = convertToParamMap(params);

    expect(parseQuery(map)).toEqual(DEFAULT_QUERY);
    expect(needsCorrection(map, parseQuery(map))).toBe(true);
  });

  it('corrects the spelling of a known value', () => {
    const map = convertToParamMap({ type: 'cattle' });

    expect(parseQuery(map).type).toBe('Cattle');
    expect(needsCorrection(map, parseQuery(map))).toBe(true);
  });

  it('cuts an overlong search to what the server accepts', () => {
    expect(parse({ search: 'a'.repeat(150) }).search).toHaveLength(100);
  });
});
