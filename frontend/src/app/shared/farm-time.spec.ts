import { FarmTimePipe } from './farm-time';

describe('BR-012 farm time display', () => {
  const format = (utc: string, zone: string) => new FarmTimePipe().transform(utc, zone);

  it.each([
    ['Australia/Sydney', '15 January 2027 at 2:00 pm AEDT'],
    ['Australia/Brisbane', '15 January 2027 at 1:00 pm AEST'],
    ['Australia/Perth', '15 January 2027 at 11:00 am AWST'],
  ])('shows the time in %s', (zone, expected) => {
    expect(format('2027-01-15T03:00:00Z', zone)).toBe(expected);
  });

  it('tells the repeated hour apart when daylight saving ends', () => {
    expect(format('2027-04-03T15:30:00Z', 'Australia/Sydney')).toBe('4 April 2027 at 2:30 am AEDT');
    expect(format('2027-04-03T16:30:00Z', 'Australia/Sydney')).toBe('4 April 2027 at 2:30 am AEST');
  });
});
