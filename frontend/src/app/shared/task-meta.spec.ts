import { fromIsoDate, initials, toIsoDate } from './task-meta';

describe('task-meta helpers', () => {
  it('round-trips calendar dates without UTC day shifts', () => {
    const date = fromIsoDate('2030-03-09');
    expect(date?.getDate()).toBe(9);
    expect(toIsoDate(date ?? null)).toBe('2030-03-09');
  });

  it('rejects malformed dates', () => {
    expect(fromIsoDate('not-a-date')).toBeNull();
    expect(fromIsoDate(null)).toBeNull();
  });

  it('builds initials from up to two names', () => {
    expect(initials('ada lovelace byron')).toBe('AL');
    expect(initials('')).toBe('?');
  });
});
