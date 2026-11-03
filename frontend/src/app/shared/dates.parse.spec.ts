import { describe, expect, it } from 'vitest';
import { formatDuration, parseDuration } from './dates';

describe('parseDuration', () => {
  it.each([
    ['8h 00m', 480], ['8h', 480], ['8h 30m', 510], ['8:30', 510], ['08:00', 480], ['6h 15m', 375],
    ['45', 45], ['45m', 45], ['45 min', 45], ['45 minutes', 45], ['1.5h', 90], ['  4H  ', 240]
  ])('reads %s as %s minutes', (text, minutes) => expect(parseDuration(text)).toBe(minutes));

  it.each(['', '   ', 'abc', '8 hours and a bit', '-5', '8h 30', '::', 'h'])('rejects %j', text => expect(parseDuration(text)).toBeNull());

  it('round-trips what the app itself shows', () => {
    for (const minutes of [0, 15, 45, 60, 240, 360, 480, 483, 510]) expect(parseDuration(formatDuration(minutes))).toBe(minutes);
  });
});
