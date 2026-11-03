import { describe, expect, it } from 'vitest';
import {
  formatClock, formatDate, formatDayMonth, formatDuration, formatRange, formatTime, formatWeekdayDate, fromIsoDate,
  istDateOf, istInstant, istTimeInput, monthLabel, shiftMonth, timeAgo, todayIst, toIsoDate
} from './dates';

describe('dates (IST)', () => {
  it('shows a UTC instant as IST wall-clock time', () => {
    expect(formatTime('2026-11-03T04:00:00Z')).toBe('9:30 AM');
    expect(formatTime('2026-11-03T13:00:00Z')).toBe('6:30 PM');
    expect(formatTime(null)).toBe('');
  });

  it('crosses midnight correctly: 7 PM UTC is already tomorrow in India', () => {
    expect(istDateOf('2026-11-03T19:00:00Z')).toBe('2026-11-04');
    expect(istDateOf('2026-11-03T18:29:00Z')).toBe('2026-11-03');
  });

  it('works out today in IST whatever the browser time zone is', () => {
    expect(todayIst(new Date('2026-11-03T19:00:00Z'))).toBe('2026-11-04');
    expect(todayIst(new Date('2026-11-03T04:00:00Z'))).toBe('2026-11-03');
  });

  it('formats dates the way the design shows them', () => {
    expect(formatDate('2026-11-03')).toBe('03 Nov 2026');
    expect(formatDayMonth('2026-11-03')).toBe('3 Nov');
    expect(formatWeekdayDate('2026-11-03')).toBe('Tue, 3 Nov');
    expect(formatDate('')).toBe('');
  });

  it('formats leave ranges', () => {
    expect(formatRange('2026-11-10', '2026-11-10')).toBe('10 Nov');
    expect(formatRange('2026-11-10', '2026-11-11')).toBe('10–11 Nov');
    expect(formatRange('2026-11-30', '2026-12-02')).toBe('30 Nov – 2 Dec');
  });

  it('formats durations like the timesheet', () => {
    expect(formatDuration(483)).toBe('8h 03m');
    expect(formatDuration(480)).toBe('8h 00m');
    expect(formatDuration(45)).toBe('45m');
    expect(formatDuration(0)).toBe('0m');
    expect(formatDuration(null)).toBe('—');
    expect(formatDuration(-5)).toBe('0m');
  });

  it('formats the live work timer', () => {
    expect(formatClock(16338)).toBe('04:32:18');
    expect(formatClock(0)).toBe('00:00:00');
    expect(formatClock(-3)).toBe('00:00:00');
  });

  it('round-trips a picked date without shifting the day', () => {
    expect(toIsoDate(new Date(2026, 10, 3))).toBe('2026-11-03');
    expect(toIsoDate(fromIsoDate('2026-12-31'))).toBe('2026-12-31');
    expect(toIsoDate(fromIsoDate('2026-01-01'))).toBe('2026-01-01');
  });

  it('builds IST instants and reads them back for time inputs', () => {
    expect(istInstant('2026-11-03', '09:30')).toBe('2026-11-03T09:30:00+05:30');
    expect(istTimeInput('2026-11-03T04:00:00Z')).toBe('09:30');
    expect(new Date(istInstant('2026-11-03', '09:30')).toISOString()).toBe('2026-11-03T04:00:00.000Z');
  });

  it('moves between months across a year end', () => {
    expect(shiftMonth('2026-11', 1)).toBe('2026-12');
    expect(shiftMonth('2026-12', 1)).toBe('2027-01');
    expect(shiftMonth('2026-01', -1)).toBe('2025-12');
    expect(monthLabel('2026-11')).toBe('November 2026');
  });

  it('says how long ago something happened', () => {
    const now = new Date('2026-11-03T10:00:00Z');
    expect(timeAgo('2026-11-03T09:59:40Z', now)).toBe('just now');
    expect(timeAgo('2026-11-03T09:50:00Z', now)).toBe('10 minutes ago');
    expect(timeAgo('2026-11-03T09:59:00Z', now)).toBe('1 minute ago');
    expect(timeAgo('2026-11-03T08:00:00Z', now)).toBe('2 hours ago');
    expect(timeAgo('2026-11-01T08:00:00Z', now)).toBe('1 Nov');
  });
});
