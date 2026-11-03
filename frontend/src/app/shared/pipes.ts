import { Pipe, PipeTransform } from '@angular/core';
import {
  formatClock, formatDate, formatDayMonth, formatDuration, formatRange, formatTime, formatWeekdayDate, istDateOf, timeAgo
} from './dates';

/** 483 → "8h 03m" */
@Pipe({ name: 'duration' })
export class DurationPipe implements PipeTransform {
  transform(minutes: number | null | undefined): string { return formatDuration(minutes); }
}

/** 16338 → "04:32:18" */
@Pipe({ name: 'clock' })
export class ClockPipe implements PipeTransform {
  transform(seconds: number): string { return formatClock(seconds); }
}

/** UTC instant → "9:30 AM" in IST, or an em dash when there is none. */
@Pipe({ name: 'istTime' })
export class IstTimePipe implements PipeTransform {
  transform(utc: string | null | undefined): string { return utc ? formatTime(utc) : '—'; }
}

/** "2026-11-03" → "03 Nov 2026" */
@Pipe({ name: 'dateOnly' })
export class DateOnlyPipe implements PipeTransform {
  transform(iso: string | null | undefined): string { return formatDate(iso); }
}

/** "2026-11-03" → "3 Nov" */
@Pipe({ name: 'dayMonth' })
export class DayMonthPipe implements PipeTransform {
  transform(iso: string | null | undefined): string { return formatDayMonth(iso); }
}

/** "2026-11-03" → "Mon, 3 Nov" */
@Pipe({ name: 'weekdayDate' })
export class WeekdayDatePipe implements PipeTransform {
  transform(iso: string | null | undefined): string { return formatWeekdayDate(iso); }
}

/** from, to → "10–11 Nov" */
@Pipe({ name: 'dateRange' })
export class DateRangePipe implements PipeTransform {
  transform(from: string, to: string): string { return formatRange(from, to); }
}

/** UTC instant → "3 Nov" in IST */
@Pipe({ name: 'istDayMonth' })
export class IstDayMonthPipe implements PipeTransform {
  transform(utc: string | null | undefined): string { return utc ? formatDayMonth(istDateOf(utc)) : ''; }
}

/** UTC instant → "10 minutes ago" */
@Pipe({ name: 'timeAgo' })
export class TimeAgoPipe implements PipeTransform {
  transform(utc: string): string { return timeAgo(utc); }
}

export const PIPES = [DurationPipe, ClockPipe, IstTimePipe, DateOnlyPipe, DayMonthPipe, WeekdayDatePipe, DateRangePipe, IstDayMonthPipe, TimeAgoPipe];
